using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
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
	string? ReleaseNotes, string? Digest = null);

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
		if (root.TryGetProperty("draft",out var draft) && draft.ValueKind == JsonValueKind.True ||
		    root.TryGetProperty("prerelease",out var pre) && pre.ValueKind == JsonValueKind.True ||
		    !Regex.IsMatch(tag, @"^[vV]?[0-9]+(?:\.[0-9]+){0,2}$")) return null;
		string? assetUrl = null, digest = null;
		long assetSize = 0;
		if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
		{
			foreach (var item in assets.EnumerateArray())
			{
				if (!item.TryGetProperty("name", out var n) || n.GetString()!=PackageName) continue;
				if (item.TryGetProperty("browser_download_url",out var url) && url.GetString()==DownloadUrl(tag))
				{
					assetUrl = url.GetString();
					if (item.TryGetProperty("size",out var size)) size.TryGetInt64(out assetSize);
					if (item.TryGetProperty("digest",out var hash)) digest=hash.GetString();
					break;
				}
			}
		}
		return new UpdateInfo(current, latest, tag, htmlUrl, assetUrl, assetSize, notes, digest);
	}

	internal static async Task<UpdateInfo?> CheckLatestAsync(CancellationToken ct = default, HttpMessageHandler? handler = null, Version? currentOverride = null, bool reportErrors = false)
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
			resp.EnsureSuccessStatusCode();
			string json = await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
			Version current = currentOverride ?? CurrentVersion;
			UpdateInfo? info = ParseReleaseJson(json, current);
			if (info == null) throw new JsonException("Invalid release version");
			if (!IsNewerVersion(info.LatestVersion, current)) return null;
			return info;
		}
		catch when (!reportErrors)
		{
			return null;
		}
	}

	internal static string PackageName => "SweetVoice.exe";
	internal static string DownloadUrl(string tag) => $"https://github.com/nocternuss/SweetVoice/releases/download/{tag}/{PackageName}";
	private static int _busy;
	internal static string? RestartPath { get; private set; }

	internal static async Task StageAsync(UpdateInfo info, HttpClient http, string path, Action<int>? progress, CancellationToken ct)
	{
		if (!TryParseTagVersion(info.TagName,out var version) || version!=info.LatestVersion ||
		    !IsNewerVersion(version,info.CurrentVersion) || info.AssetUrl!=DownloadUrl(info.TagName) ||
		    info.AssetSize is < 1000000 or > 600000000 ||
		    !Regex.IsMatch(info.Digest ?? "", "^sha256:[a-fA-F0-9]{64}$")) throw new InvalidDataException();
		using var response=await http.GetAsync(info.AssetUrl,HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false);
		response.EnsureSuccessStatusCode();
		if (response.RequestMessage?.RequestUri is Uri uri &&
		    (uri.Scheme!="https" || uri.Host is not ("github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com")))
			throw new InvalidDataException();
		await using var src=await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
		using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		await using (var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072,true))
		{
			byte[] buffer=new byte[131072];
			long bytes=0;
			int previous=-1, read;
			while ((read=await src.ReadAsync(buffer,ct).ConfigureAwait(false))>0)
			{
				if ((bytes+=read)>info.AssetSize) throw new InvalidDataException();
				await file.WriteAsync(buffer.AsMemory(0,read),ct).ConfigureAwait(false);
				hash.AppendData(buffer,0,read);
				int pct=(int)(99*bytes/info.AssetSize);
				if (pct!=previous) progress?.Invoke(previous=pct);
			}
			if (bytes!=info.AssetSize || !Convert.ToHexString(hash.GetHashAndReset()).Equals(info.Digest![7..],StringComparison.OrdinalIgnoreCase))
				throw new InvalidDataException();
		}
		var meta=FileVersionInfo.GetVersionInfo(path);
		if (meta.ProductName!="SweetVoice" || meta.FileMajorPart!=version.Major || meta.FileMinorPart!=version.Minor ||
		    meta.FileBuildPart!=version.Build) throw new InvalidDataException();
	}

	internal static void Swap(string current,string stage,string backup)
	{
		File.Move(current,backup);
		try { File.Move(stage,current); }
		catch { File.Move(backup,current); throw; }
	}

	internal static async Task<bool> DownloadAndApplyUpdateAsync(UpdateInfo info, Action<int>? onProgress, CancellationToken ct)
	{
		if (info.CurrentVersion!=CurrentVersion || Interlocked.CompareExchange(ref _busy,1,0)!=0) return false;
		string? stage=null;
		try
		{
			var path=Environment.ProcessPath!;
			if (FileVersionInfo.GetVersionInfo(path).ProductName!="SweetVoice" || !path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) return false;
			stage=path+"."+Guid.NewGuid().ToString("N")+".download.exe";
			using var http=new HttpClient { Timeout=TimeSpan.FromMinutes(10) };
			http.DefaultRequestHeaders.UserAgent.ParseAdd($"SweetVoice/{CurrentVersionShort}");
			using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
			timeout.CancelAfter(TimeSpan.FromMinutes(15));
			await StageAsync(info,http,stage,onProgress,timeout.Token).ConfigureAwait(false);
			timeout.Token.ThrowIfCancellationRequested();
			string previous=path+".previous";
			if (File.Exists(previous))
			{
				if (FileVersionInfo.GetVersionInfo(previous).ProductName!="SweetVoice") return false;
				File.Delete(previous);
			}
			Swap(path,stage,previous);
			RestartPath=path;
			return true;
		}
		catch { return false; }
		finally
		{
			if (stage!=null) try { File.Delete(stage); } catch { }
			if (RestartPath==null) Interlocked.Exchange(ref _busy,0);
		}
	}
}
