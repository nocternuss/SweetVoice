using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CanliCeviri;

internal sealed record UpdateInfo(
	Version CurrentVersion,
	Version LatestVersion,
	string TagName,
	string ReleaseUrl,
	string? AssetUrl,
	long AssetSize,
	string? ReleaseNotes);

internal static class UpdateService
{
	private const string LatestReleaseApi = "https://api.github.com/repos/nocternuss/CanliCeviri/releases/latest";
	private const string FallbackReleaseUrl = "https://github.com/nocternuss/CanliCeviri/releases/latest";
	private const long MinValidExeBytes = 10L * 1024L * 1024L;

	internal static Version CurrentVersion =>
		Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 1, 0, 0);

	internal static string CurrentVersionShort
	{
		get
		{
			Version v = CurrentVersion;
			return $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
		}
	}

	internal static bool TryParseTagVersion(string? tag, out Version version)
	{
		version = new Version(0, 0, 0);
		if (string.IsNullOrWhiteSpace(tag)) return false;
		string cleaned = tag.Trim().TrimStart('v', 'V');
		int dash = cleaned.IndexOfAny(new[] { '-', '+' });
		if (dash > 0) cleaned = cleaned[..dash];
		string[] parts = cleaned.Split('.');
		if (parts.Length == 2) cleaned += ".0";
		return Version.TryParse(cleaned, out Version? parsed) && parsed != null && (version = parsed) != null;
	}

	internal static bool IsNewerVersion(Version latest, Version current)
	{
		Version l = new(latest.Major, Math.Max(0, latest.Minor), Math.Max(0, latest.Build));
		Version c = new(current.Major, Math.Max(0, current.Minor), Math.Max(0, current.Build));
		return l > c;
	}

	internal static UpdateInfo? ParseReleaseJson(string json, Version current)
	{
		using JsonDocument doc = JsonDocument.Parse(json);
		JsonElement root = doc.RootElement;
		if (root.ValueKind != JsonValueKind.Object) return null;
		string tag = root.TryGetProperty("tag_name", out JsonElement tEl) && tEl.ValueKind == JsonValueKind.String
			? (tEl.GetString() ?? "")
			: "";
		if (!TryParseTagVersion(tag, out Version latest)) return null;
		string htmlUrl = root.TryGetProperty("html_url", out JsonElement uEl) && uEl.ValueKind == JsonValueKind.String
			? (uEl.GetString() ?? FallbackReleaseUrl)
			: FallbackReleaseUrl;
		string? notes = root.TryGetProperty("body", out JsonElement bEl) && bEl.ValueKind == JsonValueKind.String
			? bEl.GetString()
			: null;
		string? assetUrl = null;
		long assetSize = 0;
		if (root.TryGetProperty("assets", out JsonElement assets) && assets.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement a in assets.EnumerateArray())
			{
				if (a.ValueKind != JsonValueKind.Object) continue;
				string name = a.TryGetProperty("name", out JsonElement nEl) && nEl.ValueKind == JsonValueKind.String
					? (nEl.GetString() ?? "")
					: "";
				if (name.Equals("CanliCeviri.exe", StringComparison.OrdinalIgnoreCase) ||
				    name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
				{
					if (a.TryGetProperty("browser_download_url", out JsonElement dlEl) && dlEl.ValueKind == JsonValueKind.String)
					{
						assetUrl = dlEl.GetString();
						assetSize = a.TryGetProperty("size", out JsonElement sEl) && sEl.TryGetInt64(out long sz) ? sz : 0;
						if (name.Equals("CanliCeviri.exe", StringComparison.OrdinalIgnoreCase)) break;
					}
				}
			}
		}
		return new UpdateInfo(current, latest, tag, htmlUrl, assetUrl, assetSize, notes);
	}

	internal static async Task<UpdateInfo?> CheckLatestAsync(CancellationToken ct = default, HttpMessageHandler? handler = null, Version? currentOverride = null)
	{
		try
		{
			using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
			timeout.CancelAfter(TimeSpan.FromSeconds(4));
			using HttpClient http = handler != null
				? new HttpClient(handler, disposeHandler: false)
				: new HttpClient(TranslatorService.CreateFastIpv4Handler());
			http.Timeout = TimeSpan.FromSeconds(4);
			http.DefaultRequestHeaders.UserAgent.ParseAdd($"CanliCeviri/{CurrentVersionShort}");
			http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
			using HttpResponseMessage resp = await http.GetAsync(LatestReleaseApi, timeout.Token).ConfigureAwait(false);
			if (!resp.IsSuccessStatusCode) return null;
			string json = await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
			Version current = currentOverride ?? CurrentVersion;
			UpdateInfo? info = ParseReleaseJson(json, current);
			if (info == null || !IsNewerVersion(info.LatestVersion, current)) return null;
			return info;
		}
		catch
		{
			return null;
		}
	}

	internal static void OpenReleasePage(string? url = null)
	{
		try
		{
			string target = string.IsNullOrWhiteSpace(url) ? FallbackReleaseUrl : url;
			if (!target.StartsWith("https://github.com/nocternuss/CanliCeviri", StringComparison.OrdinalIgnoreCase))
				target = FallbackReleaseUrl;
			Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
		}
		catch
		{
		}
	}

	internal static async Task<bool> DownloadAndApplyUpdateAsync(UpdateInfo info, Action<int>? onProgress, CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(info.AssetUrl) ||
		    !info.AssetUrl.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
		{
			OpenReleasePage(info.ReleaseUrl);
			return false;
		}

		string? currentExe = Environment.ProcessPath;
		if (string.IsNullOrWhiteSpace(currentExe) || !File.Exists(currentExe) ||
		    !currentExe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
		    Path.GetFileName(currentExe).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
		{
			OpenReleasePage(info.ReleaseUrl);
			return false;
		}

		string tempExe = Path.Combine(Path.GetTempPath(), $"CanliCeviri_{info.TagName.TrimStart('v', 'V')}.exe.tmp");
		string cmdPath = Path.Combine(Path.GetTempPath(), "CanliCeviri_apply_update.cmd");
		try
		{
			using HttpClient http = new(TranslatorService.CreateFastIpv4Handler()) { Timeout = TimeSpan.FromMinutes(5) };
			http.DefaultRequestHeaders.UserAgent.ParseAdd($"CanliCeviri/{CurrentVersionShort}");
			using HttpResponseMessage resp = await http.GetAsync(info.AssetUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
			resp.EnsureSuccessStatusCode();
			long total = resp.Content.Headers.ContentLength ?? info.AssetSize;
			await using (Stream src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
			await using (FileStream dst = new(tempExe, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
			{
				byte[] buf = new byte[65536];
				long written = 0;
				int lastPct = -1;
				int n;
				while ((n = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
				{
					await dst.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
					written += n;
					int pct = total > 0 ? (int)Math.Clamp((written * 100L) / total, 0, 99) : 0;
					if (pct >= lastPct + 2 || lastPct < 0)
					{
						lastPct = pct;
						onProgress?.Invoke(pct);
					}
				}
			}

			FileInfo fi = new(tempExe);
			if (fi.Length < MinValidExeBytes || (info.AssetSize > 0 && Math.Abs(fi.Length - info.AssetSize) > 1024))
			{
				try { File.Delete(tempExe); } catch { }
				OpenReleasePage(info.ReleaseUrl);
				return false;
			}
			// Verify PE header ("MZ")
			byte[] hdr = new byte[2];
			await using (FileStream check = File.OpenRead(tempExe))
			{
				if (await check.ReadAsync(hdr, ct).ConfigureAwait(false) != 2 || hdr[0] != 'M' || hdr[1] != 'Z')
				{
					try { File.Delete(tempExe); } catch { }
					OpenReleasePage(info.ReleaseUrl);
					return false;
				}
			}

			onProgress?.Invoke(100);
			int pid = Environment.ProcessId;
			string script = $"""
				@echo off
				chcp 65001 >NUL
				setlocal
				:wait
				tasklist /FI "PID eq {pid}" 2>NUL | find /I "{pid}" >NUL
				if not errorlevel 1 (
				  ping -n 2 127.0.0.1 >NUL
				  goto wait
				)
				move /Y "{tempExe}" "{currentExe}" >NUL 2>&1
				if errorlevel 1 (
				  ping -n 2 127.0.0.1 >NUL
				  move /Y "{tempExe}" "{currentExe}" >NUL 2>&1
				)
				start "" "{currentExe}"
				del "%~f0" >NUL 2>&1
				""";
			// Write UTF-8 WITHOUT BOM so cmd.exe + chcp 65001 handles Turkish/Unicode usernames cleanly!
			await File.WriteAllTextAsync(cmdPath, script, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false), ct).ConfigureAwait(false);
			Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{cmdPath}\"")
			{
				CreateNoWindow = true,
				UseShellExecute = false,
				WindowStyle = ProcessWindowStyle.Hidden
			});
			return true;
		}
		catch
		{
			try { if (File.Exists(tempExe)) File.Delete(tempExe); } catch { }
			OpenReleasePage(info.ReleaseUrl);
			return false;
		}
	}
}
