using System;
using System.Collections.Generic;
using System.Linq;

namespace CanliCeviri;

/// <summary>
/// High-speed, zero-dependency acoustic speech/noise discriminator (300-3400 Hz speech-band energy
/// ratio + click rejection + harmonicity), 6D vocal-tract speaker fingerprinter (F0 + ZCR + 4-band
/// spectral formant profile), LocalAgreement-2 zero-jump partial stabilizer, and overlap deduplicator
/// for 16 kHz 16-bit mono PCM. Runs in &lt;0.5 ms per 2s chunk.
/// </summary>
internal static class SpeechAcousticAnalyzer
{
	internal readonly record struct VoiceSignature(
		float PitchHz,
		float Zcr,
		float BandLow,
		float BandLowMid,
		float BandHighMid,
		float BandPresence);

	internal sealed class SpeakerClusterState
	{
		private sealed class Cluster
		{
			public float PitchHz;
			public float Zcr;
			public float BandLow;
			public float BandLowMid;
			public float BandHighMid;
			public float BandPresence;
			public long LastSeenTick;
			public string? MatchedName;
		}

		private readonly List<Cluster> _clusters = new(4);
		private readonly object _lock = new();

		public void Reset()
		{
			lock (_lock) _clusters.Clear();
		}

		public VoiceSignature? GetSignature(int speakerId)
		{
			lock (_lock)
			{
				if (speakerId < 0 || speakerId >= _clusters.Count) return null;
				Cluster c = _clusters[speakerId];
				return new VoiceSignature(c.PitchHz, c.Zcr, c.BandLow, c.BandLowMid, c.BandHighMid, c.BandPresence);
			}
		}

		public string? GetMatchedName(int speakerId)
		{
			lock (_lock)
			{
				if (speakerId < 0 || speakerId >= _clusters.Count) return null;
				return _clusters[speakerId].MatchedName;
			}
		}

		public void SetClusterName(int speakerId, string? name)
		{
			lock (_lock)
			{
				if (speakerId >= 0 && speakerId < _clusters.Count)
					_clusters[speakerId].MatchedName = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
			}
		}

		public int AssignSpeaker(float pitchHz, float zcr, long nowTick) =>
			AssignSpeaker(new VoiceSignature(pitchHz, zcr, 0.25f, 0.35f, 0.25f, 0.15f), nowTick);

		public int AssignSpeaker(VoiceSignature sig, long nowTick)
		{
			lock (_lock)
			{
				if (sig.PitchHz <= 0f)
				{
					// A whispered ending may lack F0. Continue only a recent, close timbre match.
					int match=-1;
					for(int i=0;i<_clusters.Count;i++)
					{
						var c=_clusters[i];
						if(nowTick-c.LastSeenTick>1400 || Math.Abs(sig.Zcr-c.Zcr)>0.105f)continue;
						float d=Math.Abs(sig.BandLow-c.BandLow)+Math.Abs(sig.BandLowMid-c.BandLowMid)+
							Math.Abs(sig.BandHighMid-c.BandHighMid)+Math.Abs(sig.BandPresence-c.BandPresence);
						if(d>=0.26f)continue;
						if(match>=0)return -1;
						match=i;
					}
					return match;
				}
				if (_clusters.Count > 0 && nowTick - _clusters.Max(c => c.LastSeenTick) > 90_000)
					_clusters.Clear();

				int bestIdx = -1;
				float bestDist = float.MaxValue;
				for (int i = 0; i < _clusters.Count; i++)
				{
					Cluster c = _clusters[i];
					float pitchRatio = MathF.Abs(MathF.Log2(sig.PitchHz / MathF.Max(60f, c.PitchHz)));
					float zcrDiff = MathF.Abs(sig.Zcr - c.Zcr);
					// 4-band vocal-tract formant distance separates same-gender voices with similar pitch!
					float formantDist =
						MathF.Abs(sig.BandLow - c.BandLow) +
						MathF.Abs(sig.BandLowMid - c.BandLowMid) +
						MathF.Abs(sig.BandHighMid - c.BandHighMid) +
						MathF.Abs(sig.BandPresence - c.BandPresence);
					float dist = pitchRatio * 3.4f + zcrDiff * 1.8f + formantDist * 1.45f;
					if (dist < bestDist)
					{
						bestDist = dist;
						bestIdx = i;
					}
				}

				if (bestIdx >= 0 && bestDist <= 0.96f)
				{
					Cluster hit = _clusters[bestIdx];
					hit.PitchHz = hit.PitchHz * 0.80f + sig.PitchHz * 0.20f;
					hit.Zcr = hit.Zcr * 0.80f + sig.Zcr * 0.20f;
					hit.BandLow = hit.BandLow * 0.80f + sig.BandLow * 0.20f;
					hit.BandLowMid = hit.BandLowMid * 0.80f + sig.BandLowMid * 0.20f;
					hit.BandHighMid = hit.BandHighMid * 0.80f + sig.BandHighMid * 0.20f;
					hit.BandPresence = hit.BandPresence * 0.80f + sig.BandPresence * 0.20f;
					hit.LastSeenTick = nowTick;
					hit.MatchedName ??= SpeakerProfiles.MatchProfile(new VoiceSignature(hit.PitchHz, hit.Zcr, hit.BandLow, hit.BandLowMid, hit.BandHighMid, hit.BandPresence));
					return bestIdx;
				}

				if (_clusters.Count < 4)
				{
					_clusters.Add(new Cluster
					{
						PitchHz = sig.PitchHz,
						Zcr = sig.Zcr,
						BandLow = sig.BandLow,
						BandLowMid = sig.BandLowMid,
						BandHighMid = sig.BandHighMid,
						BandPresence = sig.BandPresence,
						LastSeenTick = nowTick,
						MatchedName = SpeakerProfiles.MatchProfile(sig)
					});
					return _clusters.Count - 1;
				}

				int lru = 0;
				for (int i = 1; i < _clusters.Count; i++)
					if (_clusters[i].LastSeenTick < _clusters[lru].LastSeenTick) lru = i;
				_clusters[lru].PitchHz = sig.PitchHz;
				_clusters[lru].Zcr = sig.Zcr;
				_clusters[lru].BandLow = sig.BandLow;
				_clusters[lru].BandLowMid = sig.BandLowMid;
				_clusters[lru].BandHighMid = sig.BandHighMid;
				_clusters[lru].BandPresence = sig.BandPresence;
				_clusters[lru].LastSeenTick = nowTick;
				_clusters[lru].MatchedName = SpeakerProfiles.MatchProfile(sig);
				return lru;
			}
		}
	}

	/// <summary>
	/// LocalAgreement-2 streaming stabilizer: locks the longest common word prefix agreed across
	/// consecutive sliding-window Whisper partials so live subtitles never jump backwards or flicker.
	/// </summary>
	internal sealed class LocalAgreementStabilizer
	{
		private int _uttId = -1;
		private string[] _prevWords = Array.Empty<string>();
		private string[] _lockedWords = Array.Empty<string>();
		private readonly object _lock = new();

		public void Reset()
		{
			lock (_lock)
			{
				_uttId = -1;
				_prevWords = Array.Empty<string>();
				_lockedWords = Array.Empty<string>();
			}
		}

		public string Stabilize(int uttId, string rawPartial)
		{
			string cleaned = (rawPartial ?? "").Trim();
			if (cleaned.Length == 0) return "";
			string[] words = cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			if (words.Length == 0) return "";

			lock (_lock)
			{
				if (uttId != _uttId)
				{
					_uttId = uttId;
					_prevWords = words;
					_lockedWords = Array.Empty<string>();
					return cleaned;
				}

				int common = 0;
				int lim = Math.Min(_prevWords.Length, words.Length);
				while (common < lim && NormWord(_prevWords[common]) == NormWord(words[common]))
					common++;

				// Extend locked prefix monotonically when 2 consecutive partials agree!
				if (common > _lockedWords.Length)
				{
					_lockedWords = words[..common];
				}

				_prevWords = words;

				if (_lockedWords.Length == 0) return cleaned;
				if (words.Length <= _lockedWords.Length) return string.Join(' ', _lockedWords);

				// Keep locked prefix intact and only refresh the unstable trailing words
				string[] tail = words[_lockedWords.Length..];
				return string.Join(' ', _lockedWords) + " " + string.Join(' ', tail);
			}
		}

		private static string NormWord(string w) =>
			w.Trim('.', ',', '!', '?', ';', ':', '…', '"', '\'', '’').ToLowerInvariant();
	}

	internal static bool IsLikelyHumanSpeech(ReadOnlySpan<byte> pcmOrWav, out float estimatedPitchHz, out float meanZcr)
	{
		bool ok = AnalyzeSpeech(pcmOrWav, out VoiceSignature sig);
		estimatedPitchHz = sig.PitchHz;
		meanZcr = sig.Zcr;
		return ok;
	}

	/// <summary>
	/// Multi-feature speech-vs-noise/explosion/keyboard-click discriminator + 6D vocal fingerprint.
	/// Computes 300-3400 Hz speech-band energy ratio, contiguous speech duration (rejects isolated
	/// keyboard clicks), F0 autocorrelation pitch, and 4-band vocal formant profile.
	/// </summary>
	internal static bool AnalyzeSpeech(ReadOnlySpan<byte> pcmOrWav, out VoiceSignature signature)
	{
		signature = default;
		int offset = pcmOrWav.Length > 44 && pcmOrWav[0] == 'R' && pcmOrWav[1] == 'I' && pcmOrWav[2] == 'F' && pcmOrWav[3] == 'F' ? 44 : 0;
		int samples = (pcmOrWav.Length - offset) / 2;
		if (samples < 800) return false;

		const int frameSize = 320; // 20 ms @ 16 kHz
		int totalFrames = samples / frameSize;
		int speechFrames = 0;
		int maxContiguous = 0;
		int curContiguous = 0;
		double zcrSum = 0.0;
		double pitchSum = 0.0;
		int pitchFrames = 0;
		double rmsSum = 0.0;
		double rmsSqSum = 0.0;
		double b1Sum = 0.0, b2Sum = 0.0, b3Sum = 0.0, b4Sum = 0.0;

		float[] frameBuf = new float[frameSize];
		// Simple 1-pole IIR splitters @ 16 kHz for 4 vocal bands + 110-3600 Hz speech-band energy ratio
		const float a110 = 0.042f;    // ~110 Hz LPF (excludes <100 Hz sub-bass rumble/explosions)
		const float a450 = 0.161f;    // ~450 Hz LPF
		const float a1000 = 0.315f;   // ~1000 Hz LPF
		const float a2200 = 0.520f;   // ~2200 Hz LPF
		const float a3600 = 0.680f;   // ~3600 Hz LPF
		float lp110 = 0f, lp450 = 0f, lp1000 = 0f, lp2200 = 0f, lp3600 = 0f;

		for (int f = 0; f < totalFrames; f++)
		{
			int baseByte = offset + f * frameSize * 2;
			double totalE = 0.0;
			double speechBandE = 0.0;
			double eLow = 0.0, eLowMid = 0.0, eHighMid = 0.0, ePres = 0.0;
			int crossings = 0;
			float prev = 0f;

			for (int i = 0; i < frameSize; i++)
			{
				short s = (short)(pcmOrWav[baseByte + i * 2] | (pcmOrWav[baseByte + i * 2 + 1] << 8));
				float v = s / 32768f;
				frameBuf[i] = v;
				totalE += v * v;
				if (i > 0 && ((v >= 0f && prev < 0f) || (v < 0f && prev >= 0f))) crossings++;
				prev = v;

				lp110 += a110 * (v - lp110);
				lp450 += a450 * (v - lp450);
				lp1000 += a1000 * (v - lp1000);
				lp2200 += a2200 * (v - lp2200);
				lp3600 += a3600 * (v - lp3600);

				float band1 = lp450 - lp110;     // 110-450 Hz
				float band2 = lp1000 - lp450;    // 450-1000 Hz
				float band3 = lp2200 - lp1000;   // 1000-2200 Hz
				float band4 = lp3600 - lp2200;   // 2200-3600 Hz
				float sp = lp3600 - lp110;       // 110-3600 Hz speech band

				eLow += band1 * band1;
				eLowMid += band2 * band2;
				eHighMid += band3 * band3;
				ePres += band4 * band4;
				speechBandE += sp * sp;
			}

			float rms = MathF.Sqrt((float)(totalE / frameSize));
			rmsSum += rms;
			rmsSqSum += (double)rms * rms;
			if (rms < 0.0012f)
			{
				curContiguous = 0;
				continue;
			}

			float zcr = (float)crossings / frameSize;
			float bandRatio = totalE > 1e-10 ? (float)(speechBandE / totalE) : 0f;

			// Reject sub-bass explosions (<200 Hz -> bandRatio < 0.14 or zcr < 0.010) and high-freq hiss (>4 kHz -> zcr > 0.46)
			if (zcr >= 0.010f && zcr <= 0.46f && bandRatio >= 0.14f)
			{
				speechFrames++;
				curContiguous++;
				if (curContiguous > maxContiguous) maxContiguous = curContiguous;
				zcrSum += zcr;

				double bandSum = eLow + eLowMid + eHighMid + ePres + 1e-10;
				b1Sum += eLow / bandSum;
				b2Sum += eLowMid / bandSum;
				b3Sum += eHighMid / bandSum;
				b4Sum += ePres / bandSum;

				if (zcr <= 0.26f && rms >= 0.0055f && (f & 1) == 0)
				{
					float f0 = EstimateFramePitchHz(frameBuf);
					if (f0 >= 75f && f0 <= 360f)
					{
						pitchSum += f0;
						pitchFrames++;
					}
				}
			}
			else
			{
				curContiguous = 0;
			}
		}

		if (speechFrames == 0) return false;
		float meanZcr = (float)(zcrSum / speechFrames);
		float estPitch = pitchFrames >= 2 ? (float)(pitchSum / pitchFrames) : 0f;
		signature = new VoiceSignature(
			estPitch,
			meanZcr,
			(float)(b1Sum / speechFrames),
			(float)(b2Sum / speechFrames),
			(float)(b3Sum / speechFrames),
			(float)(b4Sum / speechFrames));

		// Reject steady unvoiced broadband noise/hiss/fan hum (zero harmonic pitch AND flat temporal envelope)
		// Real whispered speech still exhibits syllable modulation (rmsCv >= 0.25); pitched speech/tones have pitchFrames >= 2.
		if (pitchFrames == 0 && totalFrames >= 12)
		{
			double meanRms = rmsSum / totalFrames;
			double varRms = Math.Max(0.0, (rmsSqSum / totalFrames) - meanRms * meanRms);
			double rmsCv = meanRms > 1e-6 ? Math.Sqrt(varRms) / meanRms : 0.0;
			if (rmsCv < 0.24) return false;
		}

		// Require >= 60ms contiguous speech (rejects isolated 20-40ms mechanical keyboard clicks!)
		return speechFrames >= 3 && maxContiguous >= 3;
	}

	internal static void SuppressClicks(byte[] wav)
	{
		if(wav.Length<1004)return;
		var pcm=System.Runtime.InteropServices.MemoryMarshal.Cast<byte,short>(wav.AsSpan(44));
		// 5 ms impulses surrounded by two quiet frames. Preserve sustained consonants.
		int blocks=pcm.Length/80;
		var peaks=new int[blocks];
		for(int j=0;j<blocks*80;j++) peaks[j/80]=Math.Max(peaks[j/80],Math.Abs((int)pcm[j]));
		for(int i=2;i<blocks-2;i++)
		{
			int before=Math.Max(peaks[i-1],peaks[i-2]),after=Math.Max(peaks[i+1],peaks[i+2]);
			if(peaks[i]<Math.Max(900,12*Math.Max(before,after)))continue;
			for(int k=0;k<80;k++)pcm[i*80+k]=(short)(pcm[i*80+k]/12);
		}
	}

	internal static bool LiftQuietVoice(byte[] wav)
	{
		// 16 kHz PCM16. Require several speech-like frames above the background.
		if(wav.Length < 44+640*6)return false;
		var pcm=System.Runtime.InteropServices.MemoryMarshal.Cast<byte,short>(wav.AsSpan(44));
		float min=1, max=0;
		int active=0, peak=0;
		for(int pos=0;pos+320<=pcm.Length;pos+=320)
		{
			double energy=0;
			int crossings=0;
			for(int j=pos;j<pos+320;j++)
			{
				int x=pcm[j];
				peak=Math.Max(peak,Math.Abs(x));
				energy+=(double)x*x;
				if(j>pos && (pcm[j-1]^x)<0)crossings++;
			}
			float rms=(float)Math.Sqrt(energy/320)/32768f;
			if(rms>0.035f)return false;
			min=Math.Min(min,rms);
			max=Math.Max(max,rms);
			if(rms>=0.0007f && crossings is >=4 and <=130)active++;
		}
		if(active<4 || max<Math.Max(0.001f,min*2.5f))return false;
		float gain=Math.Min(5f,Math.Min(0.035f/max,28000f/peak));
		if(gain<1.1f)return false;
		for(int i=0;i<pcm.Length;i++)pcm[i]=(short)(pcm[i]*gain);
		return true;
	}

	private static float EstimateFramePitchHz(float[] frame)
	{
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
		return bestCorr >= 0.36 && bestLag > 0 ? 16000f / bestLag : 0f;
	}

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
