using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace CanliCeviri;

/// <summary>
/// 100% free, zero-API-key, on-device Whisper AI speech recognizer (Whisper.net / whisper.cpp)
/// with automatic Vulkan GPU acceleration (NVIDIA / AMD / Intel) and zero-crash CPU fallback.
/// Supports 3 local model tiers: base-q5_1 (embedded, ~57 MB), small-q5_1 (~181 MB),
/// and large-v3-turbo-q5_0 (~547 MB, near-studio accuracy at ~250ms on GPU).
/// </summary>
internal static class LocalWhisperService
{
	private const string BaseModelFileName = "ggml-base-q5_1.bin";
	private const string SmallModelFileName = "ggml-small-q5_1.bin";
	private const string TurboModelFileName = "ggml-large-v3-turbo-q5_0.bin";
	private const string EmbeddedResourceName = "CanliCeviri.ggml-base-q5_1.bin";

	private const string BaseModelUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base-q5_1.bin?download=true";
	private const string SmallModelUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small-q5_1.bin?download=true";
	private const string TurboModelUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q5_0.bin?download=true";

	private const long MinValidBaseBytes = 40L * 1024L * 1024L;
	private const long MinValidSmallBytes = 120L * 1024L * 1024L;
	private const long MinValidTurboBytes = 380L * 1024L * 1024L;

	private static readonly SemaphoreSlim InitGate = new(1, 1);
	private static readonly SemaphoreSlim InferGate = new(1, 1);
	private static WhisperFactory? _factory;
	private static string _loadedTier = "";
	private static bool _loadedGpu;
	private static bool _requestedGpu;
	private static long LastActive;
	private static readonly Timer IdleTimer=new(_=>ReleaseIdle(),null,30000,30000);
	private static void ReleaseIdle()
	{
		if(Environment.TickCount64-Interlocked.Read(ref LastActive)<90000 || !InitGate.Wait(0))return;
		try
		{
			if(!InferGate.Wait(0))return;
			try
			{
				if(_factory!=null && Environment.TickCount64-Interlocked.Read(ref LastActive)>=90000)
				{
					var old=_factory;
					_factory=null;
					_loadedTier="";
					old.Dispose();
				}
			}
			finally { InferGate.Release(); }
		}
		catch { }
		finally { InitGate.Release(); }
	}
	private static bool _vcrtPreloaded;
	private static bool _runtimeConfigured;

	internal static bool PreferGpu { get; set; } = true;

	internal static string PreferredTier { get; set; } = "base"; // base | small | turbo
	private static int _autoLatinStreak;
	internal static bool PreferSmallModel
	{
		get => PreferredTier == "small";
		set { if (value) PreferredTier = "small"; else if (PreferredTier == "small") PreferredTier = "base"; }
	}

	internal static bool HasVulkanDriver { get; } = DetectVulkanDriver();
	internal static string ActiveBackend { get; private set; } = DetectVulkanDriver() ? "Vulkan GPU" : "CPU";
	internal static string LoadedTier => string.IsNullOrEmpty(_loadedTier) ? PreferredTier : _loadedTier;

	private static bool DetectVulkanDriver()
	{
		try
		{
			string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
			return File.Exists(Path.Combine(sys, "vulkan-1.dll"));
		}
		catch { return false; }
	}

	private static void ConfigureRuntimeOrder(bool allowGpu)
	{
		if (_runtimeConfigured && allowGpu) return;
		try
		{
			RuntimeOptions.RuntimeLibraryOrder = allowGpu && HasVulkanDriver
				? new List<RuntimeLibrary> { RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx }
				: new List<RuntimeLibrary> { RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx };
			_runtimeConfigured = true;
		}
		catch { }
	}

	private static void PreloadBundledNativeRuntimes()
	{
		if (_vcrtPreloaded) return;
		_vcrtPreloaded = true;
		try
		{
			string rtDir = Path.Combine(AppContext.BaseDirectory, "runtimes", "win-x64");
			if (!Directory.Exists(rtDir)) return;
			foreach (string dll in new[] { "vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "vcomp140.dll" })
			{
				string full = Path.Combine(rtDir, dll);
				if (File.Exists(full)) NativeLibrary.TryLoad(full, out _);
			}
		}
		catch { }
	}

	private static readonly Regex BracketNoiseRx = new(
		@"(\[[^\]]*\]|\([^\)]*\)|\*(?:music|laughter|applause|cough|sigh|cheering|noise|silence|müzik|alkış|gülüşme)\*|♪+|🎵+)",
		RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

	private static readonly Regex MultiSpaceRx = new(@"\s{2,}", RegexOptions.Compiled);

	internal static string ModelDir => Path.Combine(AppSettings.SettingsDir, "models");
	internal static string ModelPath => Path.Combine(ModelDir, BaseModelFileName);
	internal static string BundledModelPath => Path.Combine(AppContext.BaseDirectory, "models", BaseModelFileName);
	internal static string SmallModelPath => Path.Combine(ModelDir, SmallModelFileName);
	internal static string SmallCompressedPath => SmallModelPath + ".gz";
	internal static string TurboModelPath => Path.Combine(ModelDir, TurboModelFileName);
	internal static string TurboCompressedPath => TurboModelPath + ".gz";

	internal static bool HasEmbeddedModel => typeof(LocalWhisperService).Assembly.GetManifestResourceInfo(EmbeddedResourceName) != null;
	internal static bool HasBundledModel => File.Exists(BundledModelPath) && new FileInfo(BundledModelPath).Length >= MinValidBaseBytes;
	internal static bool IsSmallModelDownloaded =>
		(File.Exists(SmallCompressedPath) && new FileInfo(SmallCompressedPath).Length >= MinValidSmallBytes) ||
		(File.Exists(SmallModelPath) && new FileInfo(SmallModelPath).Length >= MinValidSmallBytes);
	internal static bool IsTurboModelDownloaded =>
		(File.Exists(TurboCompressedPath) && new FileInfo(TurboCompressedPath).Length >= MinValidTurboBytes) ||
		(File.Exists(TurboModelPath) && new FileInfo(TurboModelPath).Length >= MinValidTurboBytes);
	internal static bool IsModelCached => HasEmbeddedModel || HasBundledModel || IsSmallModelDownloaded || IsTurboModelDownloaded ||
		(File.Exists(ModelPath) && new FileInfo(ModelPath).Length >= MinValidBaseBytes);

	internal static bool IsTierDownloaded(string tier) => tier switch
	{
		"turbo" => IsTurboModelDownloaded,
		"small" => IsSmallModelDownloaded,
		_ => HasEmbeddedModel || HasBundledModel || (File.Exists(ModelPath) && new FileInfo(ModelPath).Length >= MinValidBaseBytes)
	};

	internal static async Task<bool> DeleteModelAsync(string tier, CancellationToken ct = default)
	{
		string path = tier switch
		{
			"turbo" => TurboModelPath,
			"small" => SmallModelPath,
			_ => ""
		};
		if (string.IsNullOrEmpty(path)) return false;

		await InitGate.WaitAsync(ct).ConfigureAwait(false);
		try
		{
			if (_loadedTier == tier && _factory != null)
			{
				await InferGate.WaitAsync(ct).ConfigureAwait(false);
				try { _factory.Dispose(); _factory = null; _loadedTier = ""; }
				finally { InferGate.Release(); }
			}
			if (PreferredTier == tier) PreferredTier = "base";
			if (File.Exists(path)) File.Delete(path);
			if (File.Exists(path + ".gz")) File.Delete(path + ".gz");
			string partial = path + ".downloading";
			if (File.Exists(partial)) File.Delete(partial);
			string partialGz = path + ".gz.downloading";
			if (File.Exists(partialGz)) File.Delete(partialGz);
			return !File.Exists(path) && !File.Exists(path + ".gz");
		}
		catch
		{
			return false;
		}
		finally
		{
			InitGate.Release();
		}
	}

	internal static Task<bool> DownloadSmallModelAsync(Action<int, string>? onProgress, CancellationToken ct) =>
		DownloadTierModelAsync("small", onProgress, ct);

	internal static async Task<bool> DownloadTierModelAsync(string tier, Action<int, string>? onProgress, CancellationToken ct)
	{
		(string url, string dstPath, long minBytes, long estBytes) = tier switch
		{
			"turbo" => (TurboModelUrl, TurboModelPath, MinValidTurboBytes, 574_000_000L),
			"small" => (SmallModelUrl, SmallModelPath, MinValidSmallBytes, 190_000_000L),
			_ => (BaseModelUrl, ModelPath, MinValidBaseBytes, 59_700_000L)
		};

		Directory.CreateDirectory(ModelDir);
		bool compressOnDisk = tier is "small" or "turbo";
		string finalPath = compressOnDisk ? (dstPath + ".gz") : dstPath;
		string tmpPath = finalPath + ".downloading";
		try
		{
			onProgress?.Invoke(0, $"{Loc.Get("lbl_small_downloading")} 0%");
			using HttpClient dlHttp = new(TranslatorService.CreateFastIpv4Handler()) { Timeout = TimeSpan.FromMinutes(15) };
			dlHttp.DefaultRequestHeaders.UserAgent.ParseAdd($"SweetVoice/{UpdateService.CurrentVersionShort}");
			using HttpResponseMessage resp = await dlHttp.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
			resp.EnsureSuccessStatusCode();
			long total = resp.Content.Headers.ContentLength ?? estBytes;
			long written = 0;
			await using Stream src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
			await using (FileStream rawDst = new(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 131072, useAsync: true))
			await using (Stream dst = compressOnDisk ? new GZipStream(rawDst, CompressionLevel.Optimal, leaveOpen: true) : rawDst)
			{
				byte[] buf = new byte[65536];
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
			long onDiskBytes = new FileInfo(tmpPath).Length;
			if (onDiskBytes < minBytes || (resp.Content.Headers.ContentLength is long expected && expected != written))
				throw new InvalidDataException($"Downloaded {tier} Whisper model is incomplete.");
			File.Move(tmpPath, finalPath, overwrite: true);
			if (compressOnDisk && File.Exists(dstPath)) try { File.Delete(dstPath); } catch { }
			onProgress?.Invoke(100, Loc.Get("lbl_small_ready"));
			return true;
		}
		catch
		{
			try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
			throw;
		}
	}

	private static WhisperFactory CreateFactoryWithGpuFallback(byte[] modelBytes, bool wantGpu)
	{
		if (wantGpu && HasVulkanDriver)
		{
			try
			{
				ConfigureRuntimeOrder(allowGpu: true);
				WhisperFactoryOptions opts = new() { UseGpu = true, UseFlashAttention = true };
				WhisperFactory gpuFactory = WhisperFactory.FromBuffer(modelBytes, opts);
				ActiveBackend = RuntimeOptions.LoadedLibrary == RuntimeLibrary.Vulkan ? "Vulkan GPU" : "CPU";
				return gpuFactory;
			}
			catch
			{
				// Graceful zero-crash fallback to CPU on incompatible GPU drivers
			}
		}

		ConfigureRuntimeOrder(allowGpu: false);
		WhisperFactoryOptions cpuOpts = new() { UseGpu = false };
		WhisperFactory cpuFactory = WhisperFactory.FromBuffer(modelBytes, cpuOpts);
		ActiveBackend = "CPU";
		return cpuFactory;
	}

	internal static async Task<byte[]> ReadModelBytesAsync(string gzPath, string rawPath, CancellationToken ct)
	{
		if (File.Exists(gzPath))
		{
			await using FileStream fs = new(gzPath, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, useAsync: true);
			await using GZipStream gz = new(fs, CompressionMode.Decompress);
			using MemoryStream ms = new();
			await gz.CopyToAsync(ms, 131072, ct).ConfigureAwait(false);
			return ms.ToArray();
		}
		return await File.ReadAllBytesAsync(rawPath, ct).ConfigureAwait(false);
	}

	private static string ResolveEffectiveTier()
	{
		if (PreferredTier == "turbo" && IsTurboModelDownloaded) return "turbo";
		if (PreferredTier == "small" && IsSmallModelDownloaded) return "small";
		return "base";
	}

	internal static string FormatReadyStatus()
	{
		string tierTag = LoadedTier switch
		{
			"turbo" => "Ultra",
			"small" => "Small",
			_ => "Base"
		};
		return $"{Loc.Get("whisper_ready")} · {tierTag} ({ActiveBackend})";
	}

	internal static async Task<bool> EnsureReadyAsync(Action<string>? onStatus, CancellationToken ct)
	{
		Interlocked.Exchange(ref LastActive,Environment.TickCount64);
		string wantTier = ResolveEffectiveTier();
		bool wantGpu = PreferGpu && HasVulkanDriver;
		if (_factory != null && _loadedTier == wantTier && _requestedGpu == wantGpu) return true;

		await InitGate.WaitAsync(ct).ConfigureAwait(false);
		try
		{
			wantTier = ResolveEffectiveTier();
			wantGpu = PreferGpu && HasVulkanDriver;
			if (_factory != null && _loadedTier == wantTier && _requestedGpu == wantGpu) return true;

			PreloadBundledNativeRuntimes();

			if (_factory != null)
			{
				await InferGate.WaitAsync(ct).ConfigureAwait(false);
				try { _factory.Dispose(); _factory = null; _loadedTier = ""; }
				finally { InferGate.Release(); }
			}

			onStatus?.Invoke(Loc.Get("whisper_loading"));
			byte[] modelBytes;

			if (wantTier == "turbo")
			{
				modelBytes = await ReadModelBytesAsync(TurboCompressedPath, TurboModelPath, ct).ConfigureAwait(false);
			}
			else if (wantTier == "small")
			{
				modelBytes = await ReadModelBytesAsync(SmallCompressedPath, SmallModelPath, ct).ConfigureAwait(false);
			}
			else if (HasBundledModel)
			{
				modelBytes = await File.ReadAllBytesAsync(BundledModelPath, ct).ConfigureAwait(false);
			}
			else if (HasEmbeddedModel)
			{
				await using Stream? resStream = typeof(LocalWhisperService).Assembly.GetManifestResourceStream(EmbeddedResourceName);
				if (resStream == null) return false;
				using MemoryStream ms = new((int)Math.Min(resStream.Length, 70_000_000));
				await resStream.CopyToAsync(ms, ct).ConfigureAwait(false);
				modelBytes = ms.ToArray();
			}
			else
			{
				if (!File.Exists(ModelPath) || new FileInfo(ModelPath).Length < MinValidBaseBytes)
				{
					await DownloadTierModelAsync("base", (_, msg) => onStatus?.Invoke(msg), ct).ConfigureAwait(false);
				}
				modelBytes = await File.ReadAllBytesAsync(ModelPath, ct).ConfigureAwait(false);
			}

			_factory = await Task.Run(() => CreateFactoryWithGpuFallback(modelBytes, wantGpu), ct).ConfigureAwait(false);
			_loadedTier = wantTier;
			_requestedGpu = wantGpu;
			_loadedGpu = wantGpu && ActiveBackend.Contains("GPU", StringComparison.OrdinalIgnoreCase);
			onStatus?.Invoke(FormatReadyStatus());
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
		string? customNames = null, bool allowEnglishMixing = false, bool eco=false)
	{
		if (wav == null || wav.Length <= 44) return ("", "");

		if (isPartial && _factory == null) return ("", "");
		await EnsureReadyAsync(onStatus, ct).ConfigureAwait(false);
		

		int pcmBytes = wav.Length - 44;
		int sampleCount = pcmBytes / 2;
		if (sampleCount < (isPartial ? 11200 : 1600)) return ("", "");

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
			WhisperFactory? factory = _factory;
			if (factory == null || _loadedTier != ResolveEffectiveTier()) return ("", "");
			int threads = _loadedGpu ? 4 : Math.Clamp(Environment.ProcessorCount - 2, 4, 8);
			var builder = factory.CreateBuilder()
				.WithLanguage(whisperLang)
				.WithThreads(threads)
				.WithNoContext()
				.WithProbabilities()
				.WithNoSpeechThreshold(isPartial ? 0.60f : 0.52f)
				.WithLogProbThreshold(-0.90f)
				.WithEntropyThreshold(2.20f)
				.WithMaxTokensPerSegment(48)
				.WithTemperature(0.0f)
				.WithTemperatureInc(0.0f);
			if (isPartial) builder.WithSingleSegment();

			string prompt = BuildPrompt(lockedIso, customNames, allowEnglishMixing);
			if (prompt.Length > 0) builder.WithPrompt(prompt);

			await using WhisperProcessor processor = builder.Build();
			StringBuilder sb = new();
			string detected = whisperLang == "auto" ? "" : whisperLang;
			float bestFirstProb = 0f;
			float sumMeanProb = 0f;
			int acceptedSegs = 0;

			try
			{
				await foreach (SegmentData seg in processor.ProcessAsync(samples, ct).ConfigureAwait(false))
				{
					string cleaned = CleanSegmentText(seg.Text);
					if (cleaned.Length == 0) continue;
					ComputeContentTokenStats(seg, out float firstProb, out float meanProb, out int contentCount);
					if (ShouldRejectSegment(cleaned, seg.NoSpeechProbability, seg.Probability, seg.MaxProbability, firstProb, meanProb, contentCount, isPartial))
						continue;
					if (string.IsNullOrEmpty(detected) && !string.IsNullOrWhiteSpace(seg.Language))
					{
						detected = seg.Language.Trim().ToLowerInvariant();
					}
					if (firstProb > bestFirstProb) bestFirstProb = firstProb;
					sumMeanProb += meanProb;
					acceptedSegs++;
					if (sb.Length > 0) sb.Append(' ');
					sb.Append(cleaned);
				}
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				return ("", "");
			}

			string finalText = sb.ToString().Trim();
			if (finalText.Length == 0) return ("", detected);

			// Guard 1: When user locked a Latin-script language (e.g. FR/TR/EN/DE/ES),
			// reject any non-Latin Whisper hallucination (Arabic/Cyrillic/CJK/Hindi)!
			if (IsLatinLang(lockedIso) && ContainsNonLatinScript(finalText))
			{
				return ("", "");
			}

			// Guard 1b: When user locked a language (strict mode, AllowEnglishMixing OFF) and audio
			// is clearly in a different language (e.g. English song playing while FR/TR is locked),
			// Whisper produces low-start-confidence cross-language gibberish. Drop it cleanly.
			if (lockedIso.Length == 2 && !allowEnglishMixing && acceptedSegs > 0)
			{
				float avgMeanProb = sumMeanProb / acceptedSegs;
				int wc = finalText.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
				if (wc >= 3 && bestFirstProb > 0f && bestFirstProb < 0.42f)
				{
					string lex = LangDetector.Detect(finalText, "auto", "", "");
					if (lex.Length == 2 && lex != lockedIso && avgMeanProb < 0.80f)
						return ("", "");
				}
			}

			// Guard 2: In Auto mode, once Latin speech is established, drop short noisy non-Latin
			// hallucinations (e.g. Whisper guessing Arabic/Welsh/CJK on a 1s French breath/slang clip).
			if (whisperLang == "auto")
			{
				if (ContainsNonLatinScript(finalText))
				{
					int wc = finalText.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
					if (_autoLatinStreak >= 2 && wc <= 4) return ("", "");
					_autoLatinStreak = 0;
				}
				else if (finalText.Length >= 4)
				{
					_autoLatinStreak = Math.Min(10, _autoLatinStreak + 1);
				}
			}

			if (lockedIso.Length == 2 && lockedIso != "en")
			{
				if (!allowEnglishMixing)
				{
					detected = lockedIso;
				}
				else
				{
					if (detected != lockedIso && detected != "en") detected = lockedIso;
					string lexical = LangDetector.Detect(finalText, "auto", lockedIso, lockedIso == "tr" ? "en" : "tr");
					detected = lexical == "en" ? "en" : lockedIso;
				}
			}
			else if (lockedIso == "en")
			{
				detected = "en";
			}
			Interlocked.Exchange(ref LastActive,Environment.TickCount64);
			return (finalText, detected);
		}
		finally
		{
			InferGate.Release();
		}
	}

	internal static void ResetSessionBias() => _autoLatinStreak = 0;

	internal static bool IsLatinLang(string? iso) => iso is
		"en" or "fr" or "tr" or "de" or "es" or "it" or "pt" or "nl" or "pl" or "sv" or "ro";

	internal static bool ContainsNonLatinScript(string text)
	{
		if (string.IsNullOrEmpty(text)) return false;
		int nonLatin = 0, latin = 0;
		foreach (char c in text)
		{
			if ((c >= '\u0600' && c <= '\u06FF') || // Arabic
			    (c >= '\u0750' && c <= '\u077F') || // Arabic Supplement
			    (c >= '\u0400' && c <= '\u04FF') || // Cyrillic
			    (c >= '\u0900' && c <= '\u097F') || // Devanagari
			    (c >= '\u3040' && c <= '\u30FF') || // Kana
			    (c >= '\uAC00' && c <= '\uD7AF') || // Hangul
			    (c >= '\u4E00' && c <= '\u9FFF'))   // CJK
			{
				nonLatin++;
			}
			else if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '\u00C0' && c <= '\u024F'))
			{
				latin++;
			}
		}
		return nonLatin >= 2 && (latin == 0 || nonLatin * 3 >= latin);
	}

	private static string BuildPrompt(string lockedIso, string? customNames, bool allowEnglishMixing)
	{
		// Only send a Whisper prompt when custom names/terms are provided!
		// Generic language boilerplate prompts ("Natural spoken English.") cause Whisper to echo
		// or hallucinate lyrics/phrases during instrumental song intros and quiet gaps.
		if (string.IsNullOrWhiteSpace(customNames)) return "";
		var names = customNames.Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		if (names.Length == 0) return "";
		return "Names: " + string.Join(", ", names) + ".";
	}

	private static readonly HashSet<string> AmbiguousShortPhantoms = new(StringComparer.Ordinal)
	{
		"thank you", "thanks", "thank you very much", "thank you so much", "you're welcome",
		"bye", "bye bye", "goodbye", "good bye", "see you", "see you next time",
		"yes", "yeah", "yep", "no", "oh", "ah", "uh", "um", "hmm", "okay", "ok", "hey", "you", "so", "well", "right",
		"evet", "hayır", "tamam", "teşekkürler", "teşekkür ederim", "çok teşekkürler", "görüşürüz", "hoşça kalın", "iyi günler", "merhaba",
		"merci", "merci beaucoup", "oui", "ouais", "non", "au revoir", "à bientôt", "salut", "bonjour", "d'accord",
		"danke", "vielen dank", "tschüss", "ja", "nein",
		"gracias", "muchas gracias", "adiós", "sí",
		"grazie", "ciao", "obrigado", "obrigada", "спасибо", "да", "нет"
	};

	private static void ComputeContentTokenStats(SegmentData seg, out float firstProb, out float meanProb, out int contentCount)
	{
		firstProb = 0f;
		meanProb = 0f;
		contentCount = 0;
		var toks = seg.Tokens;
		if (toks == null || toks.Length == 0) return;

		double sum = 0.0;
		int count = 0;
		float first = 0f;
		for (int i = 0; i < toks.Length; i++)
		{
			var t = toks[i];
			// Special tokens (>= 50257) include timestamps & control tokens; skip common punctuation/space BPE IDs
			if (t.Id >= 50257) continue;
			if (t.Id is 0 or 11 or 12 or 13 or 25 or 26 or 30 or 220 or 986 or 2644) continue;
			float p = t.Probability;
			if (count == 0) first = p;
			sum += p;
			count++;
		}
		if (count == 0)
		{
			for (int i = 0; i < toks.Length; i++)
			{
				if (toks[i].Id >= 50257) continue;
				if (count == 0) first = toks[i].Probability;
				sum += toks[i].Probability;
				count++;
			}
		}
		if (count > 0)
		{
			firstProb = first;
			meanProb = (float)(sum / count);
			contentCount = count;
		}
	}

	internal static bool ShouldRejectSegment(
		string cleanedText,
		float noSpeechProb,
		float segProb,
		float segMaxProb,
		float firstContentProb,
		float meanContentProb,
		int contentTokenCount,
		bool isPartial)
	{
		if (string.IsNullOrWhiteSpace(cleanedText)) return true;
		if (TranslationEngine.IsHallucination(cleanedText)) return true;

		// Models where NoSpeechProbability is populated (base/small)
		if (noSpeechProb >= 0.60f) return true;
		if (noSpeechProb >= 0.42f && meanContentProb > 0f && meanContentProb < 0.62f) return true;

		if (contentTokenCount > 0)
		{
			// Reject wrong-language forced-decode gibberish and noise/instrumental guesses
			// (Empirical large-v3-turbo: wrong-lang=0.06..0.07, pink noise=0.14, instrumental=0.16..0.25, real speech=0.55..0.95)
			if (firstContentProb < (isPartial ? 0.28f : 0.22f)) return true;
			if (meanContentProb < (isPartial ? 0.48f : 0.42f)) return true;
			if (firstContentProb < 0.35f && meanContentProb < 0.66f) return true;

			// Single/short 1-2 word silence/music favorite phantoms ("Thank you.", "Evet.", "Bye.", "Merci.")
			// pass ONLY when clearly spoken with high content-token confidence!
			string norm = cleanedText.Replace('İ', 'i').Replace('’', '\'').ToLowerInvariant()
				.Replace("\u0307", "").Trim('.', '!', '?', ' ', '…', '-', '—', '"', '\'');
			if (AmbiguousShortPhantoms.Contains(norm))
			{
				if (firstContentProb < 0.56f || meanContentProb < 0.60f) return true;
			}
			else if (contentTokenCount <= 2)
			{
				if (firstContentProb < 0.42f || meanContentProb < 0.48f) return true;
			}
		}
		else
		{
			if (noSpeechProb >= 0.45f && segProb > 0f && segProb < 0.50f) return true;
			if (segProb > 0f && segProb < 0.30f && segMaxProb < 0.58f) return true;
		}
		return false;
	}

	private static string CleanSegmentText(string? raw)
	{
		if (string.IsNullOrWhiteSpace(raw)) return "";
		string s = BracketNoiseRx.Replace(raw, " ");
		s = MultiSpaceRx.Replace(s, " ").Trim();
		return s;
	}
}
