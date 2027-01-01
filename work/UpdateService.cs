using System;
using System.Diagnostics;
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
	private const string LatestReleaseApi = "https://api.github.com/repos/nocternuss/SweetVoice/releases/latest";
	private const string FallbackReleaseUrl = "https://github.com/nocternuss/SweetVoice/releases/latest";

	internal static Version CurrentVersion =>
		Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0, 0);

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
		if (parts.Length == 1) cleaned += ".0.0";
		else if (parts.Length == 2) cleaned += ".0";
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
				if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
				    name.Equals("SweetVoice.exe", StringComparison.OrdinalIgnoreCase) ||
				    name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
				{
					if (a.TryGetProperty("browser_download_url", out JsonElement dlEl) && dlEl.ValueKind == JsonValueKind.String)
					{
						assetUrl = dlEl.GetString();
						assetSize = a.TryGetProperty("size", out JsonElement sEl) && sEl.TryGetInt64(out long sz) ? sz : 0;
						if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) break;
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
			http.DefaultRequestHeaders.UserAgent.ParseAdd($"SweetVoice/{CurrentVersionShort}");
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
			if (!target.StartsWith("https://github.com/nocternuss/SweetVoice", StringComparison.OrdinalIgnoreCase))
				target = FallbackReleaseUrl;
			Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
		}
		catch
		{
		}
	}

	internal static Task<bool> DownloadAndApplyUpdateAsync(UpdateInfo info, Action<int>? onProgress, CancellationToken ct)
	{
		// Open the official GitHub release page directly in the user's browser instead of dropping
		// hidden cmd.exe self-replacement scripts into %TEMP% (eliminates antivirus/Safe Browsing false positives).
		OpenReleasePage(info.ReleaseUrl);
		return Task.FromResult(false);
	}
}
