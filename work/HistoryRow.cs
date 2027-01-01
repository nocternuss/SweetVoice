using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;

namespace CanliCeviri;

public sealed class HistoryRow : INotifyPropertyChanged
{
	private static readonly Color[] SpeakerPalette = new Color[]
	{
		Color.FromRgb(56, 189, 248),  // S1: Ice Cyan
		Color.FromRgb(52, 211, 153),  // S2: Emerald Mint
		Color.FromRgb(251, 191, 36),  // S3: Warm Amber
		Color.FromRgb(251, 113, 133), // S4: Coral Rose
		Color.FromRgb(96, 165, 250),  // S5: Crisp Sky
		Color.FromRgb(45, 212, 191)   // S6: Bright Teal
	};

	private static readonly Color DefaultSpeakerColor = Color.FromRgb(226, 232, 240);

	private static readonly SolidColorBrush[] SpeakerBrushes = BuildBrushes(255);
	private static readonly SolidColorBrush[] PillBgBrushes = BuildBrushes(30);
	private static readonly SolidColorBrush[] PillBorderBrushes = BuildBrushes(92);

	private static readonly SolidColorBrush DefaultSpeakerBrush = Freeze(new SolidColorBrush(DefaultSpeakerColor));
	private static readonly SolidColorBrush DefaultPillBgBrush = Freeze(new SolidColorBrush(Color.FromArgb(28, 226, 232, 240)));
	private static readonly SolidColorBrush DefaultPillBorderBrush = Freeze(new SolidColorBrush(Color.FromArgb(84, 226, 232, 240)));

	private static readonly SolidColorBrush ActiveRowBg = Freeze(new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)));
	private static readonly SolidColorBrush SettledRowBg = Freeze(new SolidColorBrush(Color.FromArgb(10, 255, 255, 255)));
	private static readonly SolidColorBrush ActiveRowBorder = Freeze(new SolidColorBrush(Color.FromArgb(48, 255, 255, 255)));
	private static readonly SolidColorBrush SettledRowBorder = Freeze(new SolidColorBrush(Color.FromArgb(18, 255, 255, 255)));
	private static readonly SolidColorBrush CinemaRowBg = Freeze(new SolidColorBrush(Color.FromArgb(130, 3, 4, 6)));
	private static readonly SolidColorBrush CinemaRowBorder = Freeze(new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)));
	private static readonly SolidColorBrush ContrastRowBg = Freeze(new SolidColorBrush(Color.FromArgb(245, 0, 0, 0)));
	private static readonly SolidColorBrush ContrastRowBorder = Freeze(new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)));

	private static readonly SolidColorBrush ActiveFinalText = Freeze(new SolidColorBrush(Colors.White));
	private static readonly SolidColorBrush ActiveLiveText = Freeze(new SolidColorBrush(Color.FromRgb(236, 242, 250)));
	private static readonly SolidColorBrush SettledText = Freeze(new SolidColorBrush(Color.FromRgb(226, 232, 240)));
	private static readonly SolidColorBrush OrigBrush = Freeze(new SolidColorBrush(Color.FromRgb(148, 163, 184)));
	private static readonly SolidColorBrush ContrastOrigBrush = Freeze(new SolidColorBrush(Color.FromRgb(253, 224, 71)));

	private static SolidColorBrush Freeze(SolidColorBrush b) { b.Freeze(); return b; }

	private static SolidColorBrush[] BuildBrushes(byte alpha)
	{
		SolidColorBrush[] arr = new SolidColorBrush[SpeakerPalette.Length];
		for (int i = 0; i < SpeakerPalette.Length; i++)
		{
			Color c = SpeakerPalette[i];
			arr[i] = Freeze(new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B)));
		}
		return arr;
	}

	private string _metaTag = "";
	private string _originalText = "";
	private string _translatedText = "";
	private int _speakerId = -1;
	private bool _isActive = true;
	private bool _isFinal;
	private bool _showOriginal = true;
	private bool _showWhenInactive = true;
	private bool _originalOnTop = true;
	private bool _isCinemaMode;
	private string _themePreset = "Carbon";
	private double _fontSize = 16.0;

	public int UttId { get; init; }
	public string TimeStr { get; init; } = "";

	public int SpeakerId
	{
		get => _speakerId;
		set
		{
			if (_speakerId != value)
			{
				_speakerId = value;
				Notify(nameof(SpeakerId));
				Notify(nameof(SpeakerBrush));
				Notify(nameof(PillBgBrush));
				Notify(nameof(PillBorderBrush));
			}
		}
	}

	public bool IsActive
	{
		get => _isActive;
		set
		{
			if (_isActive != value)
			{
				_isActive = value;
				Notify(nameof(IsActive));
				Notify(nameof(RowOpacity));
				Notify(nameof(TranslatedBrush));
				Notify(nameof(TopBrush));
				Notify(nameof(BottomBrush));
				Notify(nameof(RowBgBrush));
				Notify(nameof(RowBorderBrush));
				Notify(nameof(LiveDotVis));
				Notify(nameof(RowVis));
			}
		}
	}

	public bool IsFinal
	{
		get => _isFinal;
		set
		{
			if (_isFinal != value)
			{
				_isFinal = value;
				Notify(nameof(IsFinal));
				Notify(nameof(TranslatedBrush));
				Notify(nameof(TopBrush));
				Notify(nameof(BottomBrush));
				Notify(nameof(LiveDotVis));
			}
		}
	}

	public bool ShowOriginal
	{
		get => _showOriginal;
		set
		{
			if (_showOriginal != value)
			{
				_showOriginal = value;
				Notify(nameof(ShowOriginal));
				Notify(nameof(OrigVis));
				Notify(nameof(TopVis));
				Notify(nameof(BottomVis));
			}
		}
	}

	public bool OriginalOnTop
	{
		get => _originalOnTop;
		set
		{
			if (_originalOnTop != value)
			{
				_originalOnTop = value;
				Notify(nameof(OriginalOnTop));
				Notify(nameof(TopText));
				Notify(nameof(BottomText));
				Notify(nameof(TopFontSize));
				Notify(nameof(BottomFontSize));
				Notify(nameof(TopBrush));
				Notify(nameof(BottomBrush));
				Notify(nameof(TopWeight));
				Notify(nameof(BottomWeight));
				Notify(nameof(TopVis));
				Notify(nameof(BottomVis));
			}
		}
	}

	public bool IsCinemaMode
	{
		get => _isCinemaMode;
		set
		{
			if (_isCinemaMode != value)
			{
				_isCinemaMode = value;
				Notify(nameof(RowBgBrush));
				Notify(nameof(RowBorderBrush));
			}
		}
	}

	public string ThemePreset
	{
		get => _themePreset;
		set
		{
			if (_themePreset != value)
			{
				_themePreset = value;
				Notify(nameof(RowBgBrush));
				Notify(nameof(RowBorderBrush));
				Notify(nameof(TopBrush));
				Notify(nameof(BottomBrush));
			}
		}
	}

	public bool ShowWhenInactive
	{
		get => _showWhenInactive;
		set
		{
			if (_showWhenInactive != value)
			{
				_showWhenInactive = value;
				Notify(nameof(ShowWhenInactive));
				Notify(nameof(RowVis));
			}
		}
	}

	public double FontSize
	{
		get => _fontSize;
		set
		{
			if (Math.Abs(_fontSize - value) > 0.1)
			{
				_fontSize = value;
				Notify(nameof(FontSize));
				Notify(nameof(OrigFontSize));
				Notify(nameof(TopFontSize));
				Notify(nameof(BottomFontSize));
			}
		}
	}

	public double OrigFontSize => Math.Max(11.0, _fontSize - 3.5);

	public string TopText => _originalOnTop ? _originalText : _translatedText;
	public string BottomText => _originalOnTop ? _translatedText : _originalText;
	public double TopFontSize => _originalOnTop ? OrigFontSize : _fontSize;
	public double BottomFontSize => _originalOnTop ? _fontSize : OrigFontSize;
	public SolidColorBrush TopBrush => _originalOnTop ? (_themePreset == "HighContrast" ? ContrastOrigBrush : OrigBrush) : TranslatedBrush;
	public SolidColorBrush BottomBrush => _originalOnTop ? TranslatedBrush : (_themePreset == "HighContrast" ? ContrastOrigBrush : OrigBrush);
	public FontWeight TopWeight => _originalOnTop ? FontWeights.Normal : FontWeights.SemiBold;
	public FontWeight BottomWeight => _originalOnTop ? FontWeights.SemiBold : FontWeights.Normal;
	public Visibility TopVis => _originalOnTop ? OrigVis : TrVis;
	public Visibility BottomVis => _originalOnTop ? TrVis : OrigVis;

	public SolidColorBrush SpeakerBrush => _speakerId >= 0
		? SpeakerBrushes[_speakerId % SpeakerBrushes.Length]
		: DefaultSpeakerBrush;

	public SolidColorBrush PillBgBrush => _speakerId >= 0
		? PillBgBrushes[_speakerId % PillBgBrushes.Length]
		: DefaultPillBgBrush;

	public SolidColorBrush PillBorderBrush => _speakerId >= 0
		? PillBorderBrushes[_speakerId % PillBorderBrushes.Length]
		: DefaultPillBorderBrush;

	public SolidColorBrush RowBgBrush => _themePreset == "HighContrast"
		? ContrastRowBg
		: (_isCinemaMode ? CinemaRowBg : (_isActive ? ActiveRowBg : SettledRowBg));

	public SolidColorBrush RowBorderBrush => _themePreset == "HighContrast"
		? ContrastRowBorder
		: (_isCinemaMode ? CinemaRowBorder : (_isActive ? ActiveRowBorder : SettledRowBorder));

	public double RowOpacity => _isActive ? 1.0 : 0.84;

	public SolidColorBrush TranslatedBrush => _isActive
		? (_isFinal ? ActiveFinalText : ActiveLiveText)
		: SettledText;

	public string MetaTag
	{
		get => _metaTag;
		set { if (_metaTag != value) { _metaTag = value; Notify(nameof(MetaTag)); } }
	}

	public string OriginalText
	{
		get => _originalText;
		set
		{
			if (_originalText != value)
			{
				_originalText = value;
				Notify(nameof(OriginalText));
				Notify(nameof(OrigVis));
				Notify(nameof(TopText));
				Notify(nameof(BottomText));
				Notify(nameof(TopVis));
				Notify(nameof(BottomVis));
			}
		}
	}

	public string TranslatedText
	{
		get => _translatedText;
		set
		{
			if (_translatedText != value)
			{
				_translatedText = value;
				Notify(nameof(TranslatedText));
				Notify(nameof(TrVis));
				Notify(nameof(TopText));
				Notify(nameof(BottomText));
				Notify(nameof(TopVis));
				Notify(nameof(BottomVis));
			}
		}
	}

	public bool MatchesFilter(string? query)
	{
		if (string.IsNullOrWhiteSpace(query)) return true;
		string q = query.Trim();
		return _originalText.Contains(q, StringComparison.OrdinalIgnoreCase) ||
		       _translatedText.Contains(q, StringComparison.OrdinalIgnoreCase) ||
		       _metaTag.Contains(q, StringComparison.OrdinalIgnoreCase);
	}

	public Visibility LiveDotVis => (_isActive && !_isFinal) ? Visibility.Visible : Visibility.Collapsed;

	public Visibility RowVis => (_isActive || _showWhenInactive) ? Visibility.Visible : Visibility.Collapsed;

	public Visibility OrigVis => (_showOriginal && !string.IsNullOrWhiteSpace(_originalText))
		? Visibility.Visible
		: Visibility.Collapsed;

	public Visibility TrVis => string.IsNullOrWhiteSpace(_translatedText)
		? Visibility.Collapsed
		: Visibility.Visible;

	public event PropertyChangedEventHandler? PropertyChanged;

	private void Notify(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

	public static Color GetSpeakerColor(int speakerId) => speakerId >= 0
		? SpeakerPalette[speakerId % SpeakerPalette.Length]
		: DefaultSpeakerColor;
}
