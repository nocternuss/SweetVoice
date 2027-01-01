using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace CanliCeviri;

public sealed record SavedSpeakerProfile(
	string Name,
	float PitchHz,
	float Zcr,
	float BandLow,
	float BandLowMid,
	float BandHighMid,
	float BandPresence,
	DateTime UpdatedUtc);

/// <summary>
/// Persists named 6D vocal-tract speaker signatures (F0 + ZCR + 4 spectral formants) in
/// %APPDATA%\SweetVoice\speakers.json so renamed speakers are recognized automatically in future sessions.
/// </summary>
internal static class SpeakerProfiles
{
	private const int MaxProfiles = 24;
	private static readonly object Sync = new();
	private static List<SavedSpeakerProfile>? _cache;
	private static string? _overridePath;

	internal static string ProfilesPath => _overridePath ?? Path.Combine(AppSettings.SettingsDir, "speakers.json");

	internal static void SetPathForTest(string? path)
	{
		lock (Sync)
		{
			_overridePath = path;
			_cache = null;
		}
	}

	internal static List<SavedSpeakerProfile> LoadAll()
	{
		lock (Sync)
		{
			if (_cache != null) return _cache.ToList();
			try
			{
				if (File.Exists(ProfilesPath))
				{
					var loaded = JsonSerializer.Deserialize<List<SavedSpeakerProfile>>(File.ReadAllText(ProfilesPath),
						new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
					if (loaded != null)
					{
						_cache = loaded
							.Where(p => !string.IsNullOrWhiteSpace(p.Name) && p.PitchHz > 40f && p.PitchHz < 500f)
							.Take(MaxProfiles)
							.ToList();
						return _cache.ToList();
					}
				}
			}
			catch
			{
			}
			_cache = new List<SavedSpeakerProfile>();
			return new List<SavedSpeakerProfile>();
		}
	}

	internal static string? MatchProfile(SpeechAcousticAnalyzer.VoiceSignature sig)
	{
		if (sig.PitchHz <= 40f) return null;
		lock (Sync)
		{
			if (_cache == null) _ = LoadAll();
			if (_cache == null || _cache.Count == 0) return null;

			string? bestName = null;
			float bestDist = float.MaxValue;
			foreach (var p in _cache)
			{
				float pitchRatio = MathF.Abs(MathF.Log2(sig.PitchHz / MathF.Max(60f, p.PitchHz)));
				float zcrDiff = MathF.Abs(sig.Zcr - p.Zcr);
				float formantDist =
					MathF.Abs(sig.BandLow - p.BandLow) +
					MathF.Abs(sig.BandLowMid - p.BandLowMid) +
					MathF.Abs(sig.BandHighMid - p.BandHighMid) +
					MathF.Abs(sig.BandPresence - p.BandPresence);
				float dist = pitchRatio * 3.4f + zcrDiff * 1.8f + formantDist * 1.45f;
				if (dist < bestDist)
				{
					bestDist = dist;
					bestName = p.Name;
				}
			}
			return bestDist <= 0.82f ? bestName : null;
		}
	}

	internal static void SaveOrUpdate(string name, SpeechAcousticAnalyzer.VoiceSignature sig)
	{
		string clean = (name ?? "").Trim();
		if (clean.Length == 0 || sig.PitchHz <= 40f) return;
		if (clean.Length > 20) clean = clean[..20];

		lock (Sync)
		{
			if (_cache == null) _ = LoadAll();
			_cache ??= new List<SavedSpeakerProfile>();
			int idx = _cache.FindIndex(p => p.Name.Equals(clean, StringComparison.OrdinalIgnoreCase));
			if (idx >= 0)
			{
				var old = _cache[idx];
				_cache[idx] = new SavedSpeakerProfile(
					clean,
					old.PitchHz * 0.70f + sig.PitchHz * 0.30f,
					old.Zcr * 0.70f + sig.Zcr * 0.30f,
					old.BandLow * 0.70f + sig.BandLow * 0.30f,
					old.BandLowMid * 0.70f + sig.BandLowMid * 0.30f,
					old.BandHighMid * 0.70f + sig.BandHighMid * 0.30f,
					old.BandPresence * 0.70f + sig.BandPresence * 0.30f,
					DateTime.UtcNow);
			}
			else
			{
				_cache.Insert(0, new SavedSpeakerProfile(
					clean,
					sig.PitchHz,
					sig.Zcr,
					sig.BandLow,
					sig.BandLowMid,
					sig.BandHighMid,
					sig.BandPresence,
					DateTime.UtcNow));
				if (_cache.Count > MaxProfiles)
					_cache = _cache.OrderByDescending(x => x.UpdatedUtc).Take(MaxProfiles).ToList();
			}
			SaveLocked();
		}
	}

	internal static void Remove(string name)
	{
		if (string.IsNullOrWhiteSpace(name)) return;
		lock (Sync)
		{
			if (_cache == null) _ = LoadAll();
			if (_cache == null) return;
			if (_cache.RemoveAll(p => p.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)) > 0)
				SaveLocked();
		}
	}

	private static void SaveLocked()
	{
		try
		{
			string? dir = Path.GetDirectoryName(ProfilesPath);
			if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
			string tmp = ProfilesPath + ".tmp";
			File.WriteAllText(tmp, JsonSerializer.Serialize(_cache, new JsonSerializerOptions { WriteIndented = true }));
			File.Move(tmp, ProfilesPath, overwrite: true);
		}
		catch
		{
		}
	}
}
