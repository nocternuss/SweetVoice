using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace CanliCeviri;

public sealed record AudioOutputOption(string Id, string DisplayName)
{
	public override string ToString() => DisplayName;
}

/// <summary>
/// Lightweight, zero-extra-NuGet live voice reply TTS engine.
/// Plays natural speech directly to any selected Windows audio output device (including VB-Audio Virtual Cable
/// for Discord voice chat) using NAudio WasapiOut + MediaFoundation MP3 decoding, with offline Windows SAPI fallback.
/// </summary>
internal static class SpeechTtsService
{
	private static readonly HttpClient Http = CreateClient();
	private static readonly object PlayLock = new();
	private static CancellationTokenSource? _activeCts;
	private static WasapiOut? _activeOut;

	private static HttpClient CreateClient()
	{
		var client = new HttpClient(TranslatorService.CreateFastIpv4Handler())
		{
			Timeout = TimeSpan.FromSeconds(7)
		};
		client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
		return client;
	}

	public static List<AudioOutputOption> ListOutputDevices()
	{
		var list = new List<AudioOutputOption>
		{
			new("default", Loc.Get("tts_default_out"))
		};
		try
		{
			using var enumerator = new MMDeviceEnumerator();
			foreach (MMDevice dev in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
			{
				try
				{
					string id = dev.ID;
					string name = dev.FriendlyName;
					if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(name))
						list.Add(new AudioOutputOption(id, name));
				}
				finally
				{
					dev.Dispose();
				}
			}
		}
		catch
		{
		}
		return list;
	}

	public static void Stop()
	{
		lock (PlayLock)
		{
			try { _activeCts?.Cancel(); } catch { }
			try { _activeCts?.Dispose(); } catch { }
			_activeCts = null;
			try { _activeOut?.Stop(); } catch { }
			try { _activeOut?.Dispose(); } catch { }
			_activeOut = null;
		}
	}

	public static async Task<bool> SpeakAsync(string text, string langIso, string? outputDeviceId, CancellationToken externalCt = default)
	{
		string clean = (text ?? "").Trim();
		if (clean.Length == 0) return false;

		Stop();
		var linked = CancellationTokenSource.CreateLinkedTokenSource(externalCt);
		lock (PlayLock) _activeCts = linked;
		CancellationToken ct = linked.Token;

		string tl = NormalizeTtsLang(langIso);
		var chunks = SplitIntoTtsChunks(clean, 180);
		bool playedAny = false;

		try
		{
			foreach (string chunk in chunks)
			{
				if (ct.IsCancellationRequested) break;
				byte[]? mp3 = await FetchTtsMp3Async(chunk, tl, ct).ConfigureAwait(false);
				if (mp3 != null && mp3.Length > 256)
				{
					await PlayMp3ToDeviceAsync(mp3, outputDeviceId, ct).ConfigureAwait(false);
					playedAny = true;
				}
				else
				{
					// Offline / network-down fallback: Windows SAPI COM
					await Task.Run(() => SpeakViaSapiFallback(chunk), ct).ConfigureAwait(false);
					playedAny = true;
				}
			}
			return playedAny;
		}
		catch (OperationCanceledException)
		{
			return playedAny;
		}
		catch
		{
			try
			{
				if (!ct.IsCancellationRequested && !playedAny)
				{
					await Task.Run(() => SpeakViaSapiFallback(clean), ct).ConfigureAwait(false);
					return true;
				}
			}
			catch
			{
			}
			return playedAny;
		}
	}

	internal static string NormalizeTtsLang(string? iso)
	{
		string s = (iso ?? "en").Trim().ToLowerInvariant();
		if (s.Contains('-')) s = s.Split('-')[0];
		return s switch
		{
			"fr" or "en" or "tr" or "de" or "es" or "it" or "pt" or "ru" or "nl" or "pl" or "sv" or "ro" or "ja" or "ko" or "ar" or "hi" => s,
			_ => "en"
		};
	}

	internal static List<string> SplitIntoTtsChunks(string text, int maxLen)
	{
		var res = new List<string>();
		string remaining = text.Trim();
		while (remaining.Length > maxLen)
		{
			int cut = remaining.LastIndexOfAny(new[] { '.', '!', '?', ',', ';', ' ' }, Math.Min(maxLen, remaining.Length - 1));
			if (cut < 20) cut = maxLen;
			res.Add(remaining[..cut].Trim());
			remaining = remaining[cut..].Trim();
		}
		if (remaining.Length > 0) res.Add(remaining);
		return res;
	}

	private static async Task<byte[]?> FetchTtsMp3Async(string chunk, string tl, CancellationToken ct)
	{
		try
		{
			string url = $"https://translate.googleapis.com/translate_tts?ie=UTF-8&client=tw-ob&tl={Uri.EscapeDataString(tl)}&q={Uri.EscapeDataString(chunk)}";
			using HttpResponseMessage resp = await Http.GetAsync(url, ct).ConfigureAwait(false);
			if (!resp.IsSuccessStatusCode) return null;
			return await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
		}
		catch
		{
			return null;
		}
	}

	private static async Task PlayMp3ToDeviceAsync(byte[] mp3Bytes, string? outputDeviceId, CancellationToken ct)
	{
		using var ms = new MemoryStream(mp3Bytes, writable: false);
		using var reader = new StreamMediaFoundationReader(ms);
		using var enumerator = new MMDeviceEnumerator();
		MMDevice? target = null;
		try
		{
			if (!string.IsNullOrWhiteSpace(outputDeviceId) && !outputDeviceId.Equals("default", StringComparison.OrdinalIgnoreCase))
			{
				try { target = enumerator.GetDevice(outputDeviceId); } catch { target = null; }
			}
			target ??= enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);

			using var output = new WasapiOut(target, AudioClientShareMode.Shared, useEventSync: true, latency: 80);
			var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			output.PlaybackStopped += (_, _) => done.TrySetResult(true);

			lock (PlayLock)
			{
				if (ct.IsCancellationRequested) return;
				_activeOut = output;
			}

			output.Init(reader);
			output.Play();

			using var reg = ct.Register(() =>
			{
				try { output.Stop(); } catch { }
				done.TrySetCanceled();
			});

			await done.Task.ConfigureAwait(false);
		}
		finally
		{
			lock (PlayLock) _activeOut = null;
			target?.Dispose();
		}
	}

	private static void SpeakViaSapiFallback(string text)
	{
		try
		{
			Type? sapiType = Type.GetTypeFromProgID("SAPI.SpVoice");
			if (sapiType == null) return;
			object? voice = Activator.CreateInstance(sapiType);
			if (voice == null) return;
			try
			{
				sapiType.InvokeMember("Speak", System.Reflection.BindingFlags.InvokeMethod, null, voice, new object[] { text, 0 });
			}
			finally
			{
				if (System.Runtime.InteropServices.Marshal.IsComObject(voice))
					System.Runtime.InteropServices.Marshal.ReleaseComObject(voice);
			}
		}
		catch
		{
		}
	}
}
