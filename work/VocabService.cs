using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace CanliCeviri;

public sealed record VocabEntry(
	string Word,
	string Translation,
	string SourceLang,
	string TargetLang,
	string Context,
	DateTime SavedUtc);

public static class VocabService
{
	private static readonly object Gate = new();
	private static List<VocabEntry>? _cache;

	internal static string VocabPath => Path.Combine(AppSettings.SettingsDir, "vocab.json");

	internal static string? Match(string word,string src,string tgt)
	{
		lock(Gate)
		{
			if(_cache==null) LoadAll();
			return _cache?.FirstOrDefault(v=>v.SourceLang==src && v.TargetLang==tgt && v.Word.Equals(word.TrimEnd('!','?','.'),StringComparison.OrdinalIgnoreCase))?.Translation;
		}
	}

	public static List<VocabEntry> LoadAll()
	{
		lock (Gate)
		{
			if (_cache != null) return _cache.ToList();
			try
			{
				if (File.Exists(VocabPath))
				{
					var loaded = JsonSerializer.Deserialize<List<VocabEntry>>(File.ReadAllText(VocabPath));
					if (loaded != null)
					{
						_cache = loaded;
						return _cache.ToList();
					}
				}
			}
			catch
			{
			}
			_cache = new List<VocabEntry>();
			return new List<VocabEntry>();
		}
	}

	public static bool AddOrUpdate(string word, string translation, string srcLang, string tgtLang, string context)
	{
		word = (word ?? "").Trim();
		translation = (translation ?? "").Trim();
		if (word.Length == 0 || translation.Length == 0) return false;
		lock (Gate)
		{
			_cache ??= LoadAll();
			_cache.RemoveAll(e => e.Word.Equals(word, StringComparison.OrdinalIgnoreCase) &&
			                      e.TargetLang.Equals(tgtLang, StringComparison.OrdinalIgnoreCase));
			_cache.Insert(0, new VocabEntry(word, translation, srcLang ?? "", tgtLang ?? "", (context ?? "").Trim(), DateTime.UtcNow));
			if (_cache.Count > 500) _cache.RemoveRange(500, _cache.Count - 500);
			SaveLocked();
			return true;
		}
	}

	public static void Remove(VocabEntry entry)
	{
		lock (Gate)
		{
			_cache ??= LoadAll();
			_cache.RemoveAll(e => e.Word.Equals(entry.Word, StringComparison.OrdinalIgnoreCase) &&
			                      e.TargetLang.Equals(entry.TargetLang, StringComparison.OrdinalIgnoreCase));
			SaveLocked();
		}
	}

	public static string BuildAnkiCsv(IEnumerable<VocabEntry> entries)
	{
		static string Esc(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
		StringBuilder sb = new();
		sb.AppendLine("Front,Back,Context,Language");
		foreach (VocabEntry e in entries)
		{
			sb.AppendLine($"{Esc(e.Word)},{Esc(e.Translation)},{Esc(e.Context)},{Esc($"{e.SourceLang}->{e.TargetLang}")}");
		}
		return sb.ToString();
	}

	private static void SaveLocked()
	{
		try
		{
			Directory.CreateDirectory(AppSettings.SettingsDir);
			string tmp = VocabPath + ".tmp";
			File.WriteAllText(tmp, JsonSerializer.Serialize(_cache, new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8);
			File.Move(tmp, VocabPath, overwrite: true);
		}
		catch
		{
		}
	}
}
