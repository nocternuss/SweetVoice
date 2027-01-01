namespace CanliCeviri;

internal sealed class UtteranceSlot
{
	public int UttId { get; init; }
	public int SpeakerId { get; set; } = -1;
	public string MetaTag { get; set; } = "";
	public string OriginalText { get; set; } = "";
	public string TranslatedText { get; set; } = "";
	public string TranslatedSource { get; set; } = "";
	public long TextSeenAt { get; set; }
	public int? FirstTranslationMs { get; set; }
	public bool IsFinal { get; set; }
	public HistoryRow? HistoryRef { get; set; }
}
