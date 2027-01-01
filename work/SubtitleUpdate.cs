using System;

namespace CanliCeviri;

public sealed class SubtitleUpdate
{
	public int UttId { get; init; }

	public int SpeakerId { get; init; } = -1;

	public string SpeakerName { get; init; } = "";

	public string DetectedLang { get; init; } = "";

	public string OriginalText { get; init; } = "";

	public string TranslatedText { get; init; } = "";

	public bool IsFinal { get; init; }

	public int LatencyMs { get; init; }

	public DateTime Timestamp { get; init; } = DateTime.Now;

	public string MetaTag
	{
		get
		{
			string text = ((SpeakerId >= 0) ? $"S{SpeakerId + 1}" : "");
			string text2 = (string.IsNullOrWhiteSpace(DetectedLang) ? "" : DetectedLang.Split('-')[0].ToUpperInvariant());
			if (text.Length > 0 && text2.Length > 0)
			{
				return text + " · " + text2;
			}
			if (text.Length > 0)
			{
				return text;
			}
			if (text2.Length > 0)
			{
				return text2;
			}
			return Loc.Get("tag_live");
		}
	}
}
