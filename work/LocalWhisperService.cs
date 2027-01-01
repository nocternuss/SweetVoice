using System;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Whisper.net;

namespace CanliCeviri;

/// <summary>
/// 100% free, zero-API-key, on-device Whisper AI speech recognizer (Whisper.net / whisper.cpp).
/// Automatically downloads the compact quantized multilingual model (~57 MB, ggml-base-q5_1.bin)
/// once into %APPDATA%\CanliCeviri\models\ and runs locally on any Windows 10/11 PC with no
/// API keys, no accounts, and no Windows Speech language packs required.
/// </summary>
internal static class LocalWhisperService
{
	private const string ModelFileName = "ggml-base-q5_1.bin";
	private const string SmallModelFileName = "ggml-small-q5_1.bin";
	private const string EmbeddedResourceName = "CanliCeviri.ggml-base-q5_1.bin";
	private const string ModelUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base-q5_1.bin?download=true";
	private const string SmallModelUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small-q5_1.bin?download=true";
	private const long MinValidModelBytes = 40L * 1024L * 1024L;
	private const long MinValidSmallModelBytes = 150L * 1024L * 1024L;

	private static readonly SemaphoreSlim InitGate = new(1, 1);
	private static readonly SemaphoreSlim InferGate = new(1, 1);
	private static WhisperFactory? _factory;
	private static bool _loadedIsSmall;
	private static bool _vcrtPreloaded;
	internal static bool PreferSmallModel { get; set; }

	private static void PreloadBundledNativeRuntimes()
	{
		if (_vcrtPreloaded) return;
		_vcrtPreloaded = true;
		try
		{
			// Pre-load bundled Microsoft VC++ & OpenMP runtimes right from our extracted runtimes\win-x64 folder
			// so whisper.dll / ggml-*.dll load on bare Windows 10/11 PCs even with ZERO VC++ Redistributable installed!
			string rtDir = Path.Combine(AppContext.BaseDirectory, "runtimes", "win-x64");
			if (!Directory.Exists(rtDir)) return;
			foreach (string dll in new[] { "vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "vcomp140.dll" })
			{
				string full = Path.Combine(rtDir, dll);
				if (File.Exists(full))
				{
					NativeLibrary.TryLoad(full, out _);
				}
			}
		}
		catch
		{
		}
	}

	private static readonly Regex BracketNoiseRx = new(
		@"(\[[^\]]*\]|\([^\)]*\)|\*[^\*]*\*|♪+|🎵+)",
		RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex MultiSpaceRx = new(@"\s{2,}", RegexOptions.Compiled);

	internal static string ModelDir => Path.Combine(AppSettings.SettingsDir, "models");
	internal static string ModelPath => Path.Combine(ModelDir, ModelFileName);
	internal static string BundledModelPath => Path.Combine(AppContext.BaseDirectory, "models", ModelFileName);
	internal static string SmallModelPath => Path.Combine(ModelDir, SmallModelFileName);
	internal static bool HasEmbeddedModel => typeof(LocalWhisperService).Assembly.GetManifestResourceInfo(EmbeddedResourceName) != null;
	internal static bool HasBundledModel => File.Exists(BundledModelPath) && new FileInfo(BundledModelPath).Length >= MinValidModelBytes;
	internal static bool IsSmallModelDownloaded => File.Exists(SmallModelPath) && new FileInfo(SmallModelPath).Length >= MinValidSmallModelBytes;
	internal static bool IsModelCached => HasEmbeddedModel || HasBundledModel || IsSmallModelDownloaded || (File.Exists(ModelPath) && new FileInfo(ModelPath).Length >= MinValidModelBytes);

	internal static async Task<bool> DownloadSmallModelAsync(Action<int, string>? onProgress, CancellationToken ct)
	{
		Directory.CreateDirectory(ModelDir);
		string tmpPath = SmallModelPath + ".downloading";
		try
		{
			onProgress?.Invoke(0, $"{Loc.Get("lbl_small_downloading")} 0%");
			using HttpClient dlHttp = new(TranslatorService.CreateFastIpv4Handler()) { Timeout = TimeSpan.FromMinutes(10) };
			dlHttp.DefaultRequestHeaders.UserAgent.ParseAdd($"SweetVoice/{UpdateService.CurrentVersionShort}");
			using HttpResponseMessage resp = await dlHttp.GetAsync(SmallModelUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
			resp.EnsureSuccessStatusCode();
			long total = resp.Content.Headers.ContentLength ?? 190_000_000L;
			await using Stream src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
			await using (FileStream dst = new(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
			{
				byte[] buf = new byte[65536];
				long written = 0;
				int lastPct = -1;
				int read;
				while ((read = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
				{
					await dst.WriteAsync(buf.AsMemory(0, read), ct).ConfigureAwait(false);
					written += read;
					int pct = total > 0 ? (int)Math.Clamp((written * 100L) / total, 0, 99) : 0;
					if (pct >= lastPct + 2 || lastPct < 0)
					{
						lastPct = pct;
						onProgress?.Invoke(pct, $"{Loc.Get("lbl_small_downloading")} {pct}%");
					}
				}
			}
			if (new FileInfo(tmpPath).Length < MinValidSmallModelBytes)
				throw new InvalidDataException("Downloaded small Whisper model is incomplete.");
			File.Move(tmpPath, SmallModelPath, overwrite: true);
			onProgress?.Invoke(100, Loc.Get("lbl_small_ready"));
			return true;
		}
		catch
		{
			try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
			throw;
		}
	}

	internal static async Task<bool> EnsureReadyAsync(Action<string>? onStatus, CancellationToken ct)
	{
		bool wantSmall = PreferSmallModel && IsSmallModelDownloaded;
		if (_factory != null && _loadedIsSmall == wantSmall) return true;

		await InitGate.WaitAsync(ct).ConfigureAwait(false);
		try
		{
			wantSmall = PreferSmallModel && IsSmallModelDownloaded;
			if (_factory != null && _loadedIsSmall == wantSmall) return true;

			PreloadBundledNativeRuntimes();

			// Dispose previous model safely only when inference is idle
			if (_factory != null)
			{
				await InferGate.WaitAsync(ct).ConfigureAwait(false);
				try { _factory.Dispose(); _factory = null; }
				finally { InferGate.Release(); }
			}

			// Optional user-upgraded small-q5_1 model for highest multilingual / French accuracy
			if (wantSmall)
			{
				onStatus?.Invoke(Loc.Get("whisper_loading"));
				byte[] smallBytes = await File.ReadAllBytesAsync(SmallModelPath, ct).ConfigureAwait(false);
				_factory = await Task.Run(() => WhisperFactory.FromBuffer(smallBytes), ct).ConfigureAwait(false);
				_loadedIsSmall = true;
				onStatus?.Invoke(Loc.Get("whisper_ready") + " (Small)");
				return true;
			}

			// Portable folder path (non-SFX zip build): load bundled model next to SweetVoice.exe via FromBuffer!
			if (HasBundledModel)
			{
				onStatus?.Invoke(Loc.Get("whisper_loading"));
				byte[] modelBytes = await File.ReadAllBytesAsync(BundledModelPath, ct).ConfigureAwait(false);
				_factory = await Task.Run(() => WhisperFactory.FromBuffer(modelBytes), ct).ConfigureAwait(false);
				_loadedIsSmall = false;
				onStatus?.Invoke(Loc.Get("whisper_ready"));
				return true;
			}

			// Primary path (shipped all-in-one EXE): load embedded model DIRECTLY from RAM via FromBuffer!
			// Zero disk write, zero download, 100% immune to Turkish/Unicode Windows usernames (fopen ANSI bug)
			// and 100% immune to antivirus Controlled Folder Access locks on %APPDATA%!
			if (HasEmbeddedModel)
			{
				onStatus?.Invoke(Loc.Get("whisper_loading"));
				await using Stream? resStream = typeof(LocalWhisperService).Assembly.GetManifestResourceStream(EmbeddedResourceName);
				if (resStream != null)
				{
					using MemoryStream ms = new((int)Math.Min(resStream.Length, 70_000_000));
					await resStream.CopyToAsync(ms, ct).ConfigureAwait(false);
					byte[] modelBytes = ms.ToArray();
					_factory = await Task.Run(() => WhisperFactory.FromBuffer(modelBytes), ct).ConfigureAwait(false);
					_loadedIsSmall = false;
					onStatus?.Invoke(Loc.Get("whisper_ready"));
					return true;
				}
			}

			bool onDisk = File.Exists(ModelPath) && new FileInfo(ModelPath).Length >= MinValidModelBytes;
			if (!onDisk)
			{
				Directory.CreateDirectory(ModelDir);
				onStatus?.Invoke(Loc.Get("whisper_downloading") + " 0%");

				using HttpClient dlHttp = new(TranslatorService.CreateFastIpv4Handler())
				{
					Timeout = TimeSpan.FromMinutes(6)
				};
				dlHttp.DefaultRequestHeaders.UserAgent.ParseAdd($"SweetVoice/{UpdateService.CurrentVersionShort}");

				string tmpPath = ModelPath + ".downloading";
				try
				{
					using HttpResponseMessage resp = await dlHttp.GetAsync(ModelUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
					resp.EnsureSuccessStatusCode();
					long total = resp.Content.Headers.ContentLength ?? 59_700_000L;

					await using Stream src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
					await using (FileStream dst = new(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
					{
						byte[] buf = new byte[65536];
						long written = 0;
						int lastPct = -1;
						int read;
						while ((read = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
						{
							await dst.WriteAsync(buf.AsMemory(0, read), ct).ConfigureAwait(false);
							written += read;
							int pct = total > 0 ? (int)Math.Clamp((written * 100L) / total, 0, 99) : 0;
							if (pct >= lastPct + 3 || lastPct < 0)
							{
								lastPct = pct;
								onStatus?.Invoke($"{Loc.Get("whisper_downloading")} {pct}%");
							}
						}
					}

					if (new FileInfo(tmpPath).Length < MinValidModelBytes)
					{
						throw new InvalidDataException("Downloaded Whisper model is incomplete.");
					}
					File.Move(tmpPath, ModelPath, overwrite: true);
				}
				catch
				{
					try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
					throw;
				}
			}

			onStatus?.Invoke(Loc.Get("whisper_loading"));
			// Read via C# (100% Unicode/Turkish path safe) and pass buffer to whisper_init_from_buffer
			byte[] diskBytes = await File.ReadAllBytesAsync(ModelPath, ct).ConfigureAwait(false);
			_factory = await Task.Run(() => WhisperFactory.FromBuffer(diskBytes), ct).ConfigureAwait(false);
			_loadedIsSmall = false;
			onStatus?.Invoke(Loc.Get("whisper_ready"));
			return true;
		}
		finally
		{
			InitGate.Release();
		}
	}

	internal static async Task<(string Text, string DetectedLang)> TranscribeWavAsync(
		byte[] wav,
		string sourceIso,
		Action<string>? onStatus,
		CancellationToken ct,
		bool isPartial = false,
		string? customNames = null)
	{
		if (wav == null || wav.Length <= 44) return ("", "");

		if (isPartial && _factory == null) return ("", "");
		await EnsureReadyAsync(onStatus, ct).ConfigureAwait(false);
		WhisperFactory? factory = _factory;
		if (factory == null) return ("", "");

		// Convert 16kHz 16-bit mono PCM (after 44-byte RIFF header) directly to float[]
		int pcmBytes = wav.Length - 44;
		int sampleCount = pcmBytes / 2;
		if (sampleCount < (isPartial ? 12800 : 1600)) return ("", "");

		float[] samples = new float[sampleCount];
		for (int i = 0; i < sampleCount; i++)
		{
			short s = (short)(wav[44 + i * 2] | (wav[44 + i * 2 + 1] << 8));
			samples[i] = s / 32768f;
		}

		string normSrc = (sourceIso ?? "auto").Trim().ToLowerInvariant();
		if (normSrc is "en+fr" or "enfr-fast") normSrc = "fr";
		string lockedIso = normSrc is "auto" or "" ? "" : normSrc.Split('-')[0];
		string whisperLang = lockedIso.Length == 2 ? lockedIso : "auto";

		// Non-blocking try-acquire for live partial previews so final utterances never wait behind stale previews
		if (isPartial)
		{
			if (!await InferGate.WaitAsync(0, ct).ConfigureAwait(false)) return ("", "");
		}
		else
		{
			await InferGate.WaitAsync(ct).ConfigureAwait(false);
		}
		try
		{
			ct.ThrowIfCancellationRequested();
			int threads = Math.Clamp(Environment.ProcessorCount - 2, 4, 8);
			var builder = factory.CreateBuilder()
				.WithLanguage(whisperLang)
				.WithThreads(threads)
				.WithNoContext()
				.WithNoSpeechThreshold(isPartial ? 0.60f : 0.52f)
				.WithTemperature(0.0f);
			// Single-segment only for fast partials; let finals segment naturally when 2 speakers talk back-to-back!
			if (isPartial) builder.WithSingleSegment();

			string prompt = BuildPrompt(lockedIso, customNames);
			if (prompt.Length > 0) builder.WithPrompt(prompt);

			// B1 fix: WhisperProcessor MUST be disposed asynchronously to avoid "Cannot dispose while processing"
			await using WhisperProcessor processor = builder.Build();
			StringBuilder sb = new();
			string detected = whisperLang == "auto" ? "" : whisperLang;

			try
			{
				await foreach (SegmentData seg in processor.ProcessAsync(samples, ct).ConfigureAwait(false))
				{
					if (string.IsNullOrEmpty(detected) && !string.IsNullOrWhiteSpace(seg.Language))
					{
						detected = seg.Language.Trim().ToLowerInvariant();
					}
					string cleaned = CleanSegmentText(seg.Text);
					if (cleaned.Length == 0) continue;
					if (sb.Length > 0) sb.Append(' ');
					sb.Append(cleaned);
				}
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				return ("", "");
			}

			string finalText = sb.ToString().Trim();
			// B4 fix: prevent random 3rd-language drift when user selected a language; allow English code-switching
			if (lockedIso.Length == 2 && lockedIso != "en" && finalText.Length > 0)
			{
				if (detected != lockedIso && detected != "en") detected = lockedIso;
				string lexical = LangDetector.Detect(finalText, "auto", lockedIso, lockedIso == "tr" ? "en" : "tr");
				detected = lexical == "en" ? "en" : lockedIso;
			}
			else if (lockedIso == "en")
			{
				detected = "en";
			}
			return (finalText, detected);
		}
		finally
		{
			InferGate.Release();
		}
	}

	private static string BuildPrompt(string lockedIso, string? customNames)
	{
		StringBuilder sb = new();
		if (lockedIso == "fr") sb.Append("Français et quelques mots d'anglais.");
		else if (lockedIso == "en") sb.Append("Natural spoken English.");
		else if (lockedIso.Length == 2) sb.Append($"Natural speech with occasional English terms.");
		if (!string.IsNullOrWhiteSpace(customNames))
		{
			var names = customNames.Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			if (names.Length > 0)
			{
				if (sb.Length > 0) sb.Append(' ');
				sb.Append("Names: ");
				sb.Append(string.Join(", ", names));
				sb.Append('.');
			}
		}
		return sb.ToString();
	}

	private static string CleanSegmentText(string? raw)
	{
		if (string.IsNullOrWhiteSpace(raw)) return "";
		string s = BracketNoiseRx.Replace(raw, " ");
		s = MultiSpaceRx.Replace(s, " ").Trim();
		if (s.Length <= 1) return "";
		return s;
	}
}
