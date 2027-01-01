using System;

namespace CanliCeviri;

/// <summary>
/// Broadcast voice-clarity DSP chain shared by system WASAPI loopback and per-process loopback:
/// 1) Second-order Butterworth high pass at 90 Hz
/// 2) Gentle voice-band presence peaking EQ (+1.6 dB @ 2.8 kHz, Q = 1.0) for consonant clarity
/// 3) Dual-speed noise-aware gated AGC (fast attack, gated hold during silence — never pumps noise!)
/// 4) Smooth soft-knee limiter (linear to 0.84, bounded strictly below 0.96 -> 0.00% hard clipping)
/// </summary>
internal sealed class VoiceDspChain
{
	private int _configuredSr;
	private float _peak, _decay;
	private bool _whisperBoost = true;

	public bool WhisperBoost
	{
		get => _whisperBoost;
		set
		{
			if (_whisperBoost != value)
			{
				_whisperBoost = value;
				if (_configuredSr > 0) ConfigureFilters(_configuredSr);
			}
		}
	}

	// Windows can apply a very low per-app volume before mixing. Retain
	// floating-point headroom until after leveling, including quiet syllables.
	// Slow 3.0s peak decay keeps gain at 1.0x across speech pauses so room hiss NEVER pumps!
	internal float Level(float input)
	{
		if (!float.IsFinite(input)) return 0;
		float amplitude = Math.Abs(input);
		_peak = Math.Max(amplitude, _peak * _decay);
		if (_peak < 1.2e-7f || amplitude < 1e-8f) return 0;
		float gain = Math.Clamp(0.015f / _peak, 1f, 4096f);
		return input * gain;
	}


	private float _hp1B0, _hp1B1, _hp1B2, _hp1A1, _hp1A2;
	private float _hp1Z1, _hp1Z2;


	// Biquad 2: 2.8 kHz Voice Consonant Presence Peaking EQ
	private float _eqB0, _eqB1, _eqB2, _eqA1, _eqA2;
	private float _eqZ1, _eqZ2;
	private bool _eqEnabled;

	// Biquad 3: 4.6 kHz Whisper Sibilance / Air Clarity Peaking EQ (critical for soft whispers)
	private float _airB0, _airB1, _airB2, _airA1, _airA2;
	private float _airZ1, _airZ2;
	private bool _airEnabled;

	// Noise-aware gated AGC state (transient-immune RMS-blended envelope for multi-speaker stability)
	private float _speechEnv = 0.06f;
	private float _rmsSqEnv = 0.002f;
	private float _noiseFloor = 0.0012f;
	private float _agcGain = 1.0f;
	private int _silentSamples;

	// Per-sample rate-normalized time constants
	private float _envAttack;
	private float _envRelease;
	private float _noiseDown;
	private float _noiseUp;
	private float _gainAttack;
	private float _gainRelease;
	private float _gainIdleDecay;
	private int _holdLimitSamples;

	public float CurrentGain => _agcGain;
	public float NoiseFloor => _noiseFloor;

	public void Reset(int sampleRate)
	{
		_configuredSr = Math.Max(8000, sampleRate);
		_peak = 0;
		_decay = MathF.Exp(-1f / (3.0f * _configuredSr));
		_hp1Z1 = 0f;
		_hp1Z2 = 0f;

		_eqZ1 = 0f;
		_eqZ2 = 0f;
		_airZ1 = 0f;
		_airZ2 = 0f;
		_speechEnv = 0.045f;
		_rmsSqEnv = 0.002f;
		_noiseFloor = 0.0006f;
		_agcGain = 1.0f;
		_silentSamples = 0;

		ConfigureFilters(_configuredSr);
		ConfigureAgcConstants(_configuredSr);
	}

	private static void ComputeHpfBiquad(int sr, double cutoffHz, double q, out float b0, out float b1, out float b2, out float a1, out float a2)
	{
		double w0 = 2.0 * Math.PI * cutoffHz / sr;
		double cosW0 = Math.Cos(w0);
		double sinW0 = Math.Sin(w0);
		double alpha = sinW0 / (2.0 * q);
		double a0 = 1.0 + alpha;

		b0 = (float)(((1.0 + cosW0) * 0.5) / a0);
		b1 = (float)(-(1.0 + cosW0) / a0);
		b2 = (float)(((1.0 + cosW0) * 0.5) / a0);
		a1 = (float)((-2.0 * cosW0) / a0);
		a2 = (float)((1.0 - alpha) / a0);
	}

	private static void ComputePeakingBiquad(int sr, double centerHz, double q, double gainDb, out float b0, out float b1, out float b2, out float a1, out float a2)
	{
		double w0 = 2.0 * Math.PI * centerHz / sr;
		double cosW0 = Math.Cos(w0);
		double sinW0 = Math.Sin(w0);
		double A = Math.Pow(10.0, gainDb / 40.0);
		double alpha = sinW0 / (2.0 * q);
		double a0 = 1.0 + alpha / A;

		b0 = (float)((1.0 + alpha * A) / a0);
		b1 = (float)((-2.0 * cosW0) / a0);
		b2 = (float)((1.0 - alpha * A) / a0);
		a1 = (float)((-2.0 * cosW0) / a0);
		a2 = (float)((1.0 - alpha / A) / a0);
	}

	private void ConfigureFilters(int sr)
	{
		// 85 Hz 2nd-order Butterworth HPF: eliminates sub-bass rumble/hum while preserving quiet vocal fundamentals
		ComputeHpfBiquad(sr, 85.0, Math.Sqrt(0.5), out _hp1B0, out _hp1B1, out _hp1B2, out _hp1A1, out _hp1A2);

		// 2. Consonant presence peaking EQ (+2.2 dB in Whisper Boost, +1.6 dB standard @ 2800 Hz)
		_eqEnabled = sr >= 14000;
		if (_eqEnabled)
		{
			ComputePeakingBiquad(sr, 2800.0, 0.95, _whisperBoost ? 2.2 : 1.6, out _eqB0, out _eqB1, out _eqB2, out _eqA1, out _eqA2);
		}

		// 3. Whisper sibilance/breath-consonant clarity lift (+1.8 dB @ 4600 Hz) so whispered fricatives stay intelligible
		_airEnabled = _whisperBoost && sr >= 16000;
		if (_airEnabled)
		{
			ComputePeakingBiquad(sr, 4600.0, 0.85, 1.8, out _airB0, out _airB1, out _airB2, out _airA1, out _airA2);
		}
	}

	private void ConfigureAgcConstants(int sr)
	{
		// Sample-rate-invariant 1-pole time constants: alpha = 1 - exp(-1 / (tau * sr))
		static float AlphaForMs(double ms, int rate) => (float)(1.0 - Math.Exp(-1.0 / (Math.Max(1.0, ms) * 0.001 * rate)));

		_envAttack = AlphaForMs(10.0, sr);       // Fast 10ms speech peak tracking
		_envRelease = AlphaForMs(65.0, sr);      // Crisp 65ms envelope release so whispers right after loud sounds lift immediately
		_noiseDown = AlphaForMs(180.0, sr);      // Track quiet floor down smoothly
		_noiseUp = AlphaForMs(3200.0, sr);       // Creep noise floor up very slowly on steady ambience
		_gainAttack = AlphaForMs(5.0, sr);       // Fast 5ms gain reduction on loud bursts (anti-clip)
		_gainRelease = AlphaForMs(75.0, sr);     // Responsive 75ms gain lift on whispered onset
		_gainIdleDecay = AlphaForMs(900.0, sr);  // Smooth return toward 1.0x during silence so room hiss stays quiet
		_holdLimitSamples = (int)(sr * 0.65);    // Hold gain briefly across natural breath pauses, then relax
	}

	/// <summary>
	/// Processes a single mono float sample (in [-1..1]) and returns the filtered,
	/// noise-aware AGC leveled, soft-limited output sample plus the pre-AGC filtered magnitude.
	/// </summary>
	public float ProcessSample(float input, out float filteredPreAgc)
	{
		if (_configuredSr == 0) Reset(48000);

		// Flush denormals to zero
		if (!float.IsFinite(input) || MathF.Abs(input) < 1e-18f) input = 0f;
		float hp1 = _hp1B0 * input + _hp1Z1;
		_hp1Z1 = _hp1B1 * input - _hp1A1 * hp1 + _hp1Z2;
		_hp1Z2 = _hp1B2 * input - _hp1A2 * hp1;

		float hp = hp1;

		// Stage 2: Voice consonant presence EQ + optional whisper air lift
		float sig = hp;
		if (_eqEnabled)
		{
			sig = _eqB0 * hp + _eqZ1;
			_eqZ1 = _eqB1 * hp - _eqA1 * sig + _eqZ2;
			_eqZ2 = _eqB2 * hp - _eqA2 * sig;
		}
		if (_airEnabled)
		{
			float airIn = sig;
			sig = _airB0 * airIn + _airZ1;
			_airZ1 = _airB1 * airIn - _airA1 * sig + _airZ2;
			_airZ2 = _airB2 * airIn - _airA2 * sig;
		}

		filteredPreAgc = sig;
		float abs = MathF.Abs(sig);

		// Stage 3: Whisper-sensitive dual-speed noise-aware gated AGC
		// Compute speech gate BEFORE creeping noise floor up so soft/whispered speech never inflates the noise floor,
		// while steady -66 dB background hiss stays strictly below gate and is NEVER amplified to speech level!
		float minGate = _whisperBoost ? 0.00075f : 0.0011f;
		float floorMult = _whisperBoost ? 2.1f : 2.3f;
		float speechGate = Math.Max(minGate, _noiseFloor * floorMult);
		bool isSpeech = abs > speechGate;

		if (!isSpeech)
		{
			float noiseRate = abs < _noiseFloor ? _noiseDown : _noiseUp;
			_noiseFloor = Math.Clamp(_noiseFloor + noiseRate * (abs - _noiseFloor), 0.00008f, 0.009f);
		}
		else if (abs < _noiseFloor)
		{
			_noiseFloor = Math.Clamp(_noiseFloor + _noiseDown * (abs - _noiseFloor), 0.00008f, 0.009f);
		}

		if (isSpeech)
		{
			_silentSamples = 0;
			// Multi-speaker protection: blend 20ms RMS with transient-clamped envelope so sudden plosives,
			// gunshots, or a loud Speaker A spike don't slam gain down and crush a quiet overlapping Speaker B!
			_rmsSqEnv += _envAttack * (sig * sig - _rmsSqEnv);
			float rmsMag = MathF.Sqrt(MathF.Max(0f, _rmsSqEnv)) * 1.414f;
			float clampedAbs = MathF.Min(abs, _speechEnv * 3.2f + 0.045f);
			float detector = MathF.Max(rmsMag, clampedAbs * 0.65f);
			float envRate = detector > _speechEnv ? _envAttack : _envRelease;
			_speechEnv += envRate * (detector - _speechEnv);

			// Up to 13.5x (+22.6 dB) clean lift in Whisper Boost mode (6x standard) — lifts whispers cleanly without squashing overlapping voices!
			float targetLevel = _whisperBoost ? 0.20f : 0.18f;
			float envFloor = _whisperBoost ? 0.0080f : 0.012f;
			float maxGain = _whisperBoost ? 13.5f : 6.0f;
			// Floor gain at 0.68x (instead of 0.50x) so loud bursts rely on smooth soft-knee limiter rather than crushing quiet voices
			float targetGain = Math.Clamp(targetLevel / Math.Max(_speechEnv, envFloor), 0.68f, maxGain);
			float gRate = targetGain < _agcGain ? _gainAttack : _gainRelease;
			_agcGain += gRate * (targetGain - _agcGain);
		}
		else
		{
			_silentSamples++;
			_rmsSqEnv += _envRelease * (sig * sig - _rmsSqEnv);
			// Relax speech envelope promptly during silence (35ms) so a whisper right after a shout gets full lift!
			if (_silentSamples > (_configuredSr / 28))
			{
				float idleEnv = _whisperBoost ? 0.010f : 0.022f;
				_speechEnv += _envRelease * (idleEnv - _speechEnv);
			}
			// During silence: NEVER pump gain up! Hold briefly for natural breath pauses, then gently relax to 1.0x
			if (_silentSamples > _holdLimitSamples)
			{
				_agcGain += _gainIdleDecay * (1.0f - _agcGain);
			}
		}

		// Stage 4: Smooth soft-knee limiter (linear up to 0.84, bounded strictly < 0.96 -> 0.00% hard clipping)
		float boosted = sig * _agcGain;
		float absB = MathF.Abs(boosted);
		if (absB > 0.84f)
		{
			const float knee = 0.84f;
			const float headroom = 0.12f;
			float shaped = knee + headroom * MathF.Tanh((absB - knee) / headroom);
			boosted = boosted >= 0f ? shaped : -shaped;
		}

		return boosted;
	}

	/// <summary>
	/// Advances silence/AGC idle-decay and rings down filter states when WASAPI delivers
	/// an AUDCLNT_BUFFERFLAGS_SILENT frame so gain never freezes high across silent gaps.
	/// </summary>
	public void ProcessSilence(int sampleCount)
	{
		if (sampleCount <= 0) return;
		if (_configuredSr == 0) Reset(16000);

		// Ring down biquad states cleanly over up to 64 zero samples
		int ring = Math.Min(sampleCount, 64);
		for (int i = 0; i < ring; i++)
		{
			ProcessSample(0f, out _);
		}
		int remaining = sampleCount - ring;
		if (remaining <= 0) return;

		_silentSamples += remaining;
		double envDecay = Math.Pow(1.0 - _envRelease, remaining);
		_speechEnv = 0.025f + (float)((_speechEnv - 0.025f) * envDecay);
		if (_silentSamples > _holdLimitSamples)
		{
			int decaySamples = Math.Min(remaining, _silentSamples - _holdLimitSamples);
			double decayFactor = Math.Pow(1.0 - _gainIdleDecay, decaySamples);
			_agcGain = 1.0f + (float)((_agcGain - 1.0f) * decayFactor);
		}
	}

	/// <summary>
	/// Computes a 97-tap linear-phase Blackman-windowed Sinc low-pass FIR filter
	/// for exact 48 kHz -> 16 kHz decimation (cutoff 6.4 kHz, &gt;50 dB stopband rejection, exact unity DC gain).
	/// </summary>
	public static float[] BuildFir48To16()
	{
		const int taps = 97;
		const int half = (taps - 1) / 2;
		const double fcNorm = 6400.0 / 48000.0; // Normalized cutoff frequency (< 8 kHz Nyquist)

		double[] h = new double[taps];
		double sum = 0.0;
		for (int n = 0; n < taps; n++)
		{
			int k = n - half;
			double sinc = k == 0
				? 2.0 * fcNorm
				: Math.Sin(2.0 * Math.PI * fcNorm * k) / (Math.PI * k);

			// Exact Blackman window for >70 dB ultimate stopband attenuation
			double w = 0.42
			           - 0.50 * Math.Cos(2.0 * Math.PI * n / (taps - 1))
			           + 0.08 * Math.Cos(4.0 * Math.PI * n / (taps - 1));
			h[n] = sinc * w;
			sum += h[n];
		}

		float[] coeffs = new float[taps];
		for (int n = 0; n < taps; n++)
		{
			coeffs[n] = (float)(h[n] / sum);
		}
		return coeffs;
	}
}
