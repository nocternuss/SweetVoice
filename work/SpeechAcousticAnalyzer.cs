using System;
using System.Collections.Generic;
using System.Linq;

namespace CanliCeviri;

/// <summary>
/// Lightweight, zero-dependency acoustic speech/noise discriminator, online speaker
/// voice-clusterer (F0 pitch + spectral centroid proxy), and chunk-overlap deduplicator
/// for 16 kHz 16-bit mono PCM. Runs in &lt;0.3 ms per 2s chunk.
/// </summary>
internal static class SpeechAcousticAnalyzer
{
	internal sealed class SpeakerClusterState
	{
		private sealed class Cluster
		{
			public float PitchHz;
			public float Zcr;
			public long LastSeenTick;
		}

		private readonly List<Cluster> _clusters = new(4);
		private readonly object _lock = new();

		public void Reset()
		{
			lock (_lock) _clusters.Clear();
		}

		public int AssignSpeaker(float pitchHz, float zcr, long nowTick)
		{
			if (pitchHz <= 0f) return -1;
			lock (_lock)
			{
				// Expire long-silent sessions (>90s) so clusters stay fresh across calls
				if (_clusters.Count > 0 && nowTick - _clusters.Max(c => c.LastSeenTick) > 90_000)
					_clusters.Clear();

				int bestIdx = -1;
				float bestDist = float.MaxValue;
				for (int i = 0; i < _clusters.Count; i++)
				{
					Cluster c = _clusters[i];
					// Normalized semitone-like pitch distance + spectral brightness distance
					float pitchRatio = MathF.Abs(MathF.Log2(pitchHz / MathF.Max(60f, c.PitchHz)));
					float zcrDiff = MathF.Abs(zcr - c.Zcr);
					float dist = pitchRatio * 3.6f + zcrDiff * 2.2f;
					if (dist < bestDist)
					{
						bestDist = dist;
						bestIdx = i;
					}
				}

				// Same speaker threshold (~28% pitch/timbre drift allowed for natural intonation)
				if (bestIdx >= 0 && bestDist <= 0.92f)
				{
					Cluster hit = _clusters[bestIdx];
					hit.PitchHz = hit.PitchHz * 0.80f + pitchHz * 0.20f;
					hit.Zcr = hit.Zcr * 0.80f + zcr * 0.20f;
					hit.LastSeenTick = nowTick;
					return bestIdx;
				}

				if (_clusters.Count < 4)
				{
					_clusters.Add(new Cluster { PitchHz = pitchHz, Zcr = zcr, LastSeenTick = nowTick });
					return _clusters.Count - 1;
				}

				// Reuse least-recently-seen cluster when >4 distinct voices appear
				int lru = 0;
				for (int i = 1; i < _clusters.Count; i++)
					if (_clusters[i].LastSeenTick < _clusters[lru].LastSeenTick) lru = i;
				_clusters[lru].PitchHz = pitchHz;
				_clusters[lru].Zcr = zcr;
				_clusters[lru].LastSeenTick = nowTick;
				return lru;
			}
		}
	}

	/// <summary>
	/// Fast speech-band vs non-speech noise/explosion/hiss gate on 16 kHz Int16 PCM (raw or WAV).
	/// Returns true for speech (including soft whispers), false for sub-bass thuds, pure hiss, or silence.
	/// </summary>
	internal static bool IsLikelyHumanSpeech(ReadOnlySpan<byte> pcmOrWav, out float estimatedPitchHz, out float meanZcr)
	{
		estimatedPitchHz = 0f;
		meanZcr = 0f;
		int offset = pcmOrWav.Length > 44 && pcmOrWav[0] == 'R' && pcmOrWav[1] == 'I' && pcmOrWav[2] == 'F' && pcmOrWav[3] == 'F' ? 44 : 0;
		int samples = (pcmOrWav.Length - offset) / 2;
		if (samples < 800) return false;

		const int frameSize = 320; // 20 ms @ 16 kHz
		int totalFrames = samples / frameSize;
		int speechFrames = 0;
		double zcrSum = 0.0;
		double pitchSum = 0.0;
		int pitchFrames = 0;

		float[] frameBuf = new float[frameSize];

		for (int f = 0; f < totalFrames; f++)
		{
			int baseByte = offset + f * frameSize * 2;
			double energy = 0.0;
			int crossings = 0;
			float prev = 0f;
			for (int i = 0; i < frameSize; i++)
			{
				short s = (short)(pcmOrWav[baseByte + i * 2] | (pcmOrWav[baseByte + i * 2 + 1] << 8));
				float v = s / 32768f;
				frameBuf[i] = v;
				energy += v * v;
				if (i > 0 && ((v >= 0f && prev < 0f) || (v < 0f && prev >= 0f))) crossings++;
				prev = v;
			}
			float rms = MathF.Sqrt((float)(energy / frameSize));
			if (rms < 0.0012f) continue;

			float zcr = (float)crossings / frameSize;
			// Human speech (voiced vowels + unvoiced fricatives/whispers) falls cleanly within 0.010..0.46 ZCR.
			// Pure 30-60Hz rumble/explosions fall below 0.010; high-freq static/aliasing exceeds 0.48.
			if (zcr >= 0.010f && zcr <= 0.46f)
			{
				speechFrames++;
				zcrSum += zcr;
				if (zcr <= 0.24f && rms >= 0.006f && (f & 1) == 0)
				{
					float f0 = EstimateFramePitchHz(frameBuf);
					if (f0 >= 75f && f0 <= 360f)
					{
						pitchSum += f0;
						pitchFrames++;
					}
				}
			}
		}

		if (speechFrames == 0) return false;
		meanZcr = (float)(zcrSum / speechFrames);
		if (pitchFrames >= 2) estimatedPitchHz = (float)(pitchSum / pitchFrames);
		// Require at least 60ms (3 frames) of speech-like spectral activity
		return speechFrames >= 3 || (totalFrames <= 6 && speechFrames >= 2);
	}

	private static float EstimateFramePitchHz(float[] frame)
	{
		// Autocorrelation lag 44..210 @ 16 kHz -> 76 Hz..363 Hz vocal fundamental range (step 2 for speed)
		double r0 = 0.0;
		for (int i = 0; i < frame.Length; i += 2) r0 += frame[i] * frame[i];
		if (r0 < 1e-6) return 0f;

		int bestLag = 0;
		double bestCorr = 0.0;
		for (int lag = 44; lag <= 210; lag += 2)
		{
			double sum = 0.0;
			int lim = frame.Length - lag;
			for (int i = 0; i < lim; i += 2) sum += frame[i] * frame[i + lag];
			double norm = sum / r0;
			if (norm > bestCorr)
			{
				bestCorr = norm;
				bestLag = lag;
			}
		}
		return bestCorr >= 0.38 && bestLag > 0 ? 16000f / bestLag : 0f;
	}

	/// <summary>
	/// Strips 1..4 duplicated boundary words caused by the 250ms chunk overlap between consecutive Whisper chunks.
	/// </summary>
	internal static string DeduplicateOverlap(string prevText, string nextText)
	{
		if (string.IsNullOrWhiteSpace(prevText) || string.IsNullOrWhiteSpace(nextText)) return nextText?.Trim() ?? "";
		string[] prevWords = prevText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		string[] nextWords = nextText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (prevWords.Length == 0 || nextWords.Length == 0) return nextText.Trim();

		static string Norm(string w) => w.Trim('.', ',', '!', '?', ';', ':', '…', '"', '\'', '’').ToLowerInvariant();

		int maxOverlap = Math.Min(4, Math.Min(prevWords.Length, nextWords.Length));
		for (int k = maxOverlap; k >= 1; k--)
		{
			bool match = true;
			for (int i = 0; i < k; i++)
			{
				string a = Norm(prevWords[prevWords.Length - k + i]);
				string b = Norm(nextWords[i]);
				if (a.Length == 0 || a != b) { match = false; break; }
			}
			if (match)
			{
				if (k >= nextWords.Length) return "";
				return string.Join(' ', nextWords.Skip(k)).Trim();
			}
		}
		return nextText.Trim();
	}
}
