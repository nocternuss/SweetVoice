using System;
using System.Collections.Generic;
using System.Linq;

namespace CanliCeviri;

/// <summary>
/// Prevents broken mid-sentence subtitle splits by merging dangling/incomplete clauses from
/// the same speaker within a short continuation window into a single natural utterance,
/// and provides dual-mic acoustic echo bleed suppression (RMS envelope + lexical overlap).
/// </summary>
internal sealed class SentenceStitcher
{
	private static readonly HashSet<string> DanglingTailWords = new(StringComparer.OrdinalIgnoreCase)
	{
		// English
		"and", "or", "but", "so", "because", "that", "which", "who", "when", "while", "if",
		"to", "of", "in", "on", "at", "for", "with", "about", "from", "into", "the", "a", "an",
		"my", "your", "his", "her", "our", "their", "this", "these", "those", "is", "are", "was",
		"were", "will", "would", "can", "could", "should", "have", "has", "had", "just", "like",
		// French
		"et", "ou", "mais", "donc", "parce", "que", "qui", "quand", "si", "pour", "avec", "dans",
		"sur", "de", "du", "des", "le", "la", "les", "un", "une", "mon", "ton", "son", "ce", "cette",
		"est", "sont", "vais", "va", "faut", "vraiment", "genre", "coup",
		// Turkish
		"ve", "veya", "ama", "fakat", "ancak", "çünkü", "ki", "için", "ile", "gibi", "kadar",
		"bir", "bu", "şu", "o", "eğer", "diye", "yani", "aslında", "rağmen", "çünkü", "şayet", "bence", "mesela", "sanırım", "hem", "belki", "quand", "puisque", "lorsque", "même", "although", "unless", "despite",
		// German & Spanish
		"und", "oder", "aber", "weil", "dass", "wenn", "mit", "für", "der", "die", "das",
		"y", "pero", "porque", "que", "cuando", "si", "para", "con", "el", "la", "los", "las"
	};

	private readonly object _lock = new();
	private int _lastUttId = -1;
	private int _lastSpeakerId = -999;
	private string _lastLang = "";
	private string _lastText = "";
	private long _lastTick;

	internal void Reset()
	{
		lock (_lock)
		{
			_lastUttId = -1;
			_lastSpeakerId = -999;
			_lastLang = "";
			_lastText = "";
			_lastTick = 0;
		}
	}

	internal static bool IsLikelyIncompleteClause(string text)
	{
		string s = (text ?? "").Trim();
		if (s.Length == 0 || s.Length >= 135) return false;
		char last = s[^1];
		if (last is '!' or '?' or '。' or '！' or '？') return false;
		if(last=='.')return DanglingTailWords.Contains(s.TrimEnd('.').Split(' ')[^1]);
		if (last is ',' or ';' or ':' or '—' or '-') return true;

		string[] words = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (words.Length == 0) return false;
		string tail = words[^1].Trim('.', ',', '!', '?', ';', ':', '…', '"', '\'', '’');
		if (DanglingTailWords.Contains(tail)) return true;
		return words.Length <= 3 && !new[]{"evet","hayır","tamam","dur","gel","gelme","yes","no","ok","okay","stop","oui","non","merci","salut"}.Contains(tail,StringComparer.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Decides whether a newly finalized Whisper chunk continues the previous dangling clause
	/// from the same speaker. If so, returns the previous UttId + merged full sentence so the
	/// overlay updates the existing row with one fluent translation instead of splitting into 2 rows.
	/// </summary>
	internal (int UttId, string MergedText, bool Stitched) TryStitch(
		int candidateUttId,
		int speakerId,
		string lang,
		string text,
		long nowTick,
		bool enabled = true)
	{
		string clean = (text ?? "").Trim();
		if (clean.Length == 0) return (candidateUttId, "", false);

		lock (_lock)
		{
			bool sameSpeaker = speakerId == _lastSpeakerId || speakerId < 0 || _lastSpeakerId < 0;
			bool sameLang = string.IsNullOrEmpty(lang) || string.IsNullOrEmpty(_lastLang) ||
				lang.Equals(_lastLang, StringComparison.OrdinalIgnoreCase);
			bool recent = _lastUttId > 0 && (nowTick - _lastTick) <= 1900;

			if (enabled && recent && sameSpeaker && sameLang &&
				_lastText.Length > 0 && (_lastText.Length + clean.Length) <= 195 &&
				IsLikelyIncompleteClause(_lastText))
			{
				string head=_lastText.TrimEnd().TrimEnd('.', '…');
				string tail=SpeechAcousticAnalyzer.DeduplicateOverlap(head,clean);
				string merged = Conversation.Repair((head + " " + tail).Trim(),lang??"");
				_lastText = merged;
				_lastTick = nowTick;
				if (!string.IsNullOrEmpty(lang)) _lastLang = lang;
				if (speakerId >= 0) _lastSpeakerId = speakerId;
				return (_lastUttId, merged, true);
			}

			_lastUttId = candidateUttId;
			_lastSpeakerId = speakerId;
			_lastLang = lang ?? "";
			_lastText = clean;
			_lastTick = nowTick;
			return (candidateUttId, clean, false);
		}
	}
}

/// <summary>
/// Dual-mic acoustic echo bleed suppressor: combines rolling 300ms System audio envelope
/// ratio gating with normalized lexical overlap detection so speaker bleed into the user's
/// microphone is suppressed without blocking the user's own voice.
/// </summary>
internal sealed class DualMicEchoGate
{
	private readonly object _lock = new();
	private readonly float[] _sysRing = new float[16]; // ~320ms @ 20ms frames
	private int _ringIdx;
	private long _lastSysTick;
	private readonly Queue<(long Tick, string NormText, HashSet<string> Words)> _recentSysTexts = new();

	internal void Reset()
	{
		lock (_lock)
		{
			Array.Clear(_sysRing);
			_ringIdx = 0;
			_lastSysTick = 0;
			_recentSysTexts.Clear();
		}
	}

	internal void RecordSystemRms(float sysRms, long nowTick)
	{
		lock (_lock)
		{
			_sysRing[_ringIdx] = sysRms;
			_ringIdx = (_ringIdx + 1) & 15;
			_lastSysTick = nowTick;
		}
	}

	/// <summary>
	/// Returns true when incoming mic audio is likely acoustic bleed from speakers rather than
	/// direct near-field speech from the user.
	/// </summary>
	internal bool IsLikelyAcousticBleed(float micRms, long nowTick)
	{
		lock (_lock)
		{
			if (nowTick - _lastSysTick > 350) return false;
			float sysPeak = 0f;
			for (int i = 0; i < _sysRing.Length; i++)
				if (_sysRing[i] > sysPeak) sysPeak = _sysRing[i];
			// Only gate when system audio is clearly loud AND mic energy sits in typical speaker-bleed range
			return sysPeak >= 0.030f && micRms > 0.0005f && micRms < sysPeak * 0.48f;
		}
	}

	internal void RecordSystemTranscript(string text, long nowTick)
	{
		if (string.IsNullOrWhiteSpace(text)) return;
		HashSet<string> words = Tokenize(text);
		if (words.Count == 0) return;
		string norm = string.Join(' ', words);
		lock (_lock)
		{
			_recentSysTexts.Enqueue((nowTick, norm, words));
			while (_recentSysTexts.Count > 10 || (_recentSysTexts.Count > 0 && nowTick - _recentSysTexts.Peek().Tick > 4500))
				_recentSysTexts.Dequeue();
		}
	}

	internal bool IsLikelyEchoTranscript(string micText, long nowTick)
	{
		if (string.IsNullOrWhiteSpace(micText)) return false;
		HashSet<string> micWords = Tokenize(micText);
		if (micWords.Count == 0) return false;
		lock (_lock)
		{
			foreach (var entry in _recentSysTexts)
			{
				if (nowTick - entry.Tick > 4000) continue;
				int shared = 0;
				foreach (string w in micWords)
					if (entry.Words.Contains(w)) shared++;
				double overlap = (double)shared / Math.Min(micWords.Count, entry.Words.Count);
				if (overlap >= 0.65 && (shared >= 2 || micWords.Count == 1))
					return true;
			}
			return false;
		}
	}

	private static HashSet<string> Tokenize(string s)
	{
		HashSet<string> set = new(StringComparer.OrdinalIgnoreCase);
		foreach (string raw in s.Split(' ', StringSplitOptions.RemoveEmptyEntries))
		{
			string w = raw.Trim('.', ',', '!', '?', ';', ':', '…', '"', '\'', '’', '(', ')').ToLowerInvariant();
			if (w.Length >= 2) set.Add(w);
		}
		return set;
	}
}
