using System;

namespace CanliCeviri;

public sealed record LangOption(string Iso, string Name, string ShortLabel)
{
	public static readonly LangOption[] SourceLanguages = new LangOption[]
	{
		new LangOption("auto", "Auto Detect", "AUTO"),
		new LangOption("en", "English", "EN"),
		new LangOption("fr", "French", "FR"),
		new LangOption("tr", "Turkish", "TR"),
		new LangOption("de", "German", "DE"),
		new LangOption("es", "Spanish", "ES"),
		new LangOption("ru", "Russian", "RU"),
		new LangOption("it", "Italian", "IT"),
		new LangOption("pt", "Portuguese", "PT"),
		new LangOption("nl", "Dutch", "NL"),
		new LangOption("sv", "Swedish", "SV"),
		new LangOption("ro", "Romanian", "RO"),
		new LangOption("hi", "Hindi", "HI"),
		new LangOption("pl", "Polish", "PL"),
		new LangOption("ja", "Japanese", "JA"),
		new LangOption("ko", "Korean", "KO"),
		new LangOption("ar", "Arabic", "AR")
	};

	public static readonly LangOption[] TargetLanguages = new LangOption[]
	{
		new LangOption("tr", "Turkish", "TR"),
		new LangOption("en", "English", "EN"),
		new LangOption("fr", "French", "FR"),
		new LangOption("de", "German", "DE"),
		new LangOption("es", "Spanish", "ES"),
		new LangOption("ru", "Russian", "RU"),
		new LangOption("it", "Italian", "IT"),
		new LangOption("pt", "Portuguese", "PT"),
		new LangOption("nl", "Dutch", "NL"),
		new LangOption("sv", "Swedish", "SV"),
		new LangOption("ro", "Romanian", "RO"),
		new LangOption("hi", "Hindi", "HI"),
		new LangOption("pl", "Polish", "PL"),
		new LangOption("ar", "Arabic", "AR"),
		new LangOption("ja", "Japanese", "JA"),
		new LangOption("ko", "Korean", "KO")
	};

	public override string ToString() => Loc.LangName(Iso);

	public static string ShortFor(string iso)
	{
		if (string.IsNullOrWhiteSpace(iso) || iso.Equals("auto", StringComparison.OrdinalIgnoreCase))
		{
			return "AUTO";
		}
		if (iso.Equals("en+fr", StringComparison.OrdinalIgnoreCase) || iso.Equals("enfr-fast", StringComparison.OrdinalIgnoreCase))
		{
			return "FR";
		}
		return iso.Split('-')[0].ToUpperInvariant();
	}
}
