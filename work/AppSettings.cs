using System.Security.Cryptography;
using System.Text;
using System;
using System.IO;
using System.Text.Json;

namespace CanliCeviri;

public sealed class AppSettings
{
	internal AppSettings Copy() => (AppSettings)MemberwiseClone();

	// Main menu opens in English by default; user can switch EN / TR / FR in 1 click
	public string UiLanguage { get; set; } = "en";
	public string SourceIso { get; set; } = "auto";
	public string TargetIso { get; set; } = "tr";
	public bool AllowEnglishMixing { get; set; } = false;

	// Comma-separated custom names/terms injected into ASR keyterms & protected from MT mistranslation
	public string CustomNames { get; set; } = "";

	// Appearance / UX preferences
	public string ThemePreset { get; set; } = "Carbon"; // Carbon | CinemaGlass | HighContrast | Frost
	public string DisplayMode { get; set; } = "Feed";   // Feed | Cinema | Compact | Clean
	public bool CleanNoBox { get; set; } = false;
	public bool HideFromCapture { get; set; } = false;
	public string TtsOutputDeviceId { get; set; } = "default";
	public bool AutoSpeakReplies { get; set; } = false;
	public bool OriginalOnTop { get; set; } = true;
	public bool UseSmallWhisperModel { get; set; }
	public string LocalModelTier { get; set; } = "base"; // base | small | turbo
	public bool EcoMode { get; set; } = true;
	public bool OfflineTranslation { get; set; }
	public string PersonalTerms { get; set; } = "";
	public bool EnableGpuAcceleration { get; set; } = true;
	public bool EnableSentenceStitching { get; set; } = true;
	public bool EnableGlassBlur { get; set; } = true;
	public bool AutoCheckUpdates { get; set; } = true;

	// "Auto" automatically selects the best available engine in ranked priority order
	public string EngineName { get; set; } = "Auto";

	public string DeepgramKeyOrUrl { get; set; } = "";
	public string SonioxKey { get; set; } = "";
	public string GeminiKey { get; set; } = "";
	public string GroqKey { get; set; } = "";
	public string DeepLKey { get; set; } = "";

	public string AudioSourceId { get; set; } = "default";
	public bool IncludeMic { get; set; }
	public bool FocusVocals { get; set; }
	public bool WhisperBoost { get; set; } = true;

	public bool ShowOriginal { get; set; } = true;
	public bool ShowPreviousLine { get; set; } = true;
	public bool AskOnStartup { get; set; } = true;
	public bool NaturalColloquial { get; set; } = true;

	public int FontSize { get; set; } = 17;
	public int OpacityPct { get; set; } = 82;
	public double BarX { get; set; } = -1.0;
	public double BarY { get; set; } = -1.0;
	public double BarW { get; set; } = 820.0;
	public double BarH { get; set; } = 224.0;

	public static string SettingsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SweetVoice");
	public static string LegacySettingsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CanliCeviri");
	public static string SettingsPath => Path.Combine(SettingsDir, "settings.json");

	/// <summary>
	/// Resolves the active speech engine in ranked quality/speed priority order when EngineName == "Auto":
	/// 1. Soniox Realtime (~90ms native ASR + translation)
	/// 2. Deepgram Nova-3 EU/US (16kHz live streaming + diarization)
	/// 3. Groq Whisper v3 Turbo + Llama-3.1-8B
	/// 4. Gemini 2.5 Flash Direct Audio
	/// 5. Built-in Free Mode
	/// </summary>
	public string ResolveEffectiveEngine()
	{
		if (OfflineTranslation) return "FreeBuiltIn";
		if (!string.IsNullOrWhiteSpace(EngineName) &&
		    !EngineName.Equals("Auto", StringComparison.OrdinalIgnoreCase))
		{
			return EngineName;
		}

		if (!string.IsNullOrWhiteSpace(SonioxKey)) return "SonioxRealtime";
		if (!string.IsNullOrWhiteSpace(DeepgramKeyOrUrl)) return "DeepgramNova3";
		if (!string.IsNullOrWhiteSpace(GroqKey)) return "GroqWhisper";
		if (!string.IsNullOrWhiteSpace(GeminiKey)) return "GeminiAudio";
		return "FreeBuiltIn";
	}

	public string DescribeActiveBoost()
	{
		if (!string.IsNullOrWhiteSpace(DeepLKey)) return "DeepL";
		if (!string.IsNullOrWhiteSpace(GroqKey)) return "Groq AI";
		if (!string.IsNullOrWhiteSpace(GeminiKey)) return "Gemini AI";
		return "Fast MT";
	}

	private const string Prefix="dpapi1:";
	private static string Secret(string? value, bool save)
	{
		if (string.IsNullOrEmpty(value)) return "";
		if (save) return Prefix + Convert.ToBase64String(ProtectedData.Protect(
			Encoding.UTF8.GetBytes(value),null,DataProtectionScope.CurrentUser));
		if (!value.StartsWith(Prefix,StringComparison.Ordinal)) return value;
		return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value[Prefix.Length..]),
			null,DataProtectionScope.CurrentUser));
	}
	private AppSettings TransformKeys(bool save)
	{
		var copy=(AppSettings)MemberwiseClone();
		copy.DeepgramKeyOrUrl=Secret(DeepgramKeyOrUrl,save);
		copy.GroqKey=Secret(GroqKey,save);
		copy.GeminiKey=Secret(GeminiKey,save);
		copy.SonioxKey=Secret(SonioxKey,save);
		copy.DeepLKey=Secret(DeepLKey,save);
		return copy;
	}
	internal static bool LoadFailed { get; private set; }
	public static AppSettings Load()
	{
		try
		{
			string legacyPath = Path.Combine(LegacySettingsDir, "settings.json");
			if (!File.Exists(SettingsPath) && File.Exists(legacyPath))
			{
				Directory.CreateDirectory(SettingsDir);
				File.Copy(legacyPath, SettingsPath, overwrite: false);
			}
			if (File.Exists(SettingsPath))
			{
				AppSettings? cfg = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath), new JsonSerializerOptions
				{
					PropertyNameCaseInsensitive = true
				});
				if (cfg != null)
				{
					cfg.FontSize = Math.Clamp(cfg.FontSize, 13, 32);
					cfg.OpacityPct = Math.Clamp(cfg.OpacityPct, 35, 98);
					cfg.BarW = Math.Clamp(cfg.BarW, 460.0, 1600.0);
					cfg.BarH = Math.Clamp(cfg.BarH, 130.0, 640.0);
					if (string.IsNullOrWhiteSpace(cfg.UiLanguage)) cfg.UiLanguage = "en";
					if (string.IsNullOrWhiteSpace(cfg.SourceIso)) cfg.SourceIso = "auto";
					// Auto-migrate legacy v3 en+fr / enfr-fast modes cleanly to fr (which keeps universal English active!)
					if (cfg.SourceIso.Equals("en+fr", StringComparison.OrdinalIgnoreCase) ||
					    cfg.SourceIso.Equals("enfr-fast", StringComparison.OrdinalIgnoreCase))
					{
						cfg.SourceIso = "fr";
					}
					if (string.IsNullOrWhiteSpace(cfg.TargetIso)) cfg.TargetIso = "tr";
					if (string.IsNullOrWhiteSpace(cfg.EngineName)) cfg.EngineName = "Auto";
					if (string.IsNullOrWhiteSpace(cfg.AudioSourceId)) cfg.AudioSourceId = "default";
					cfg.CustomNames ??= "";
					if (cfg.ThemePreset is not ("Carbon" or "CinemaGlass" or "HighContrast" or "Frost")) cfg.ThemePreset = "Carbon";
					if (cfg.DisplayMode == "Island") cfg.DisplayMode = "Compact";
					else if (cfg.DisplayMode == "Netflix") cfg.DisplayMode = "Clean";
					if (cfg.DisplayMode is not ("Feed" or "Cinema" or "Compact" or "Clean")) cfg.DisplayMode = "Feed";
					if (string.IsNullOrWhiteSpace(cfg.TtsOutputDeviceId)) cfg.TtsOutputDeviceId = "default";
					if (string.IsNullOrWhiteSpace(cfg.LocalModelTier) || cfg.LocalModelTier is not ("base" or "small" or "turbo"))
						cfg.LocalModelTier = cfg.UseSmallWhisperModel ? "small" : "base";
					else if (cfg.LocalModelTier == "base" && cfg.UseSmallWhisperModel)
						cfg.LocalModelTier = "small";
					cfg.UseSmallWhisperModel = cfg.LocalModelTier == "small";
					cfg.SonioxKey ??= "";
					cfg.DeepgramKeyOrUrl ??= "";
					cfg.GeminiKey ??= "";
					cfg.GroqKey ??= "";
					cfg.DeepLKey ??= "";
					return cfg.TransformKeys(false);
				}
			}
		}
		catch { LoadFailed=true; }
		return new AppSettings();
	}

	public void Save()
	{
		try
		{
			if (LoadFailed) return;
			Directory.CreateDirectory(SettingsDir);
			string json = JsonSerializer.Serialize(TransformKeys(true), new JsonSerializerOptions { WriteIndented = true });
			string tmpPath = SettingsPath + ".tmp";
			File.WriteAllText(tmpPath, json);
			File.Move(tmpPath, SettingsPath, overwrite: true);
		}
		catch
		{
		}
	}
}
