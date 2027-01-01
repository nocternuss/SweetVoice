using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace CanliCeviri;

public sealed class HistoryRow : INotifyPropertyChanged
{
	public const int YouSpeakerId = -2;

	private static readonly Color[] SpeakerPalette = new Color[]
	{
		Color.FromRgb(56, 189, 248),  // S1: Ice Cyan
		Color.FromRgb(52, 211, 153),  // S2: Emerald Mint
		Color.FromRgb(251, 191, 36),  // S3: Warm Amber
		Color.FromRgb(251, 113, 133), // S4: Coral Rose
		Color.FromRgb(96, 165, 250),  // S5: Crisp Sky
		Color.FromRgb(45, 212, 191)   // S6: Bright Teal
	};

	private static readonly Color YouSpeakerColor = Color.FromRgb(163, 230, 53); // Granola-inspired crisp lime for "You"
	private static readonly Color DefaultSpeakerColor = Color.FromRgb(203, 213, 225);

	private static readonly SolidColorBrush[] SpeakerBrushes = BuildBrushes(255);
	private static readonly SolidColorBrush[] PillBgBrushes = BuildBrushes(24);
	private static readonly SolidColorBrush[] PillBorderBrushes = BuildBrushes(76);

	private static readonly SolidColorBrush YouSpeakerBrush = Freeze(new SolidColorBrush(YouSpeakerColor));
	private static readonly SolidColorBrush YouPillBgBrush = Freeze(new SolidColorBrush(Color.FromArgb(26, 163, 230, 53)));
	private static readonly SolidColorBrush YouPillBorderBrush = Freeze(new SolidColorBrush(Color.FromArgb(84, 163, 230, 53)));

	private static readonly SolidColorBrush DefaultSpeakerBrush = Freeze(new SolidColorBrush(DefaultSpeakerColor));
	private static readonly SolidColorBrush DefaultPillBgBrush = Freeze(new SolidColorBrush(Color.FromArgb(20, 203, 213, 225)));
	private static readonly SolidColorBrush DefaultPillBorderBrush = Freeze(new SolidColorBrush(Color.FromArgb(56, 203, 213, 225)));

	// Liquid glass editorial surfaces — zero card soup!
	private static readonly Brush ActiveRowBg = FreezeGrad(Color.FromArgb(20, 255, 255, 255), Color.FromArgb(10, 255, 255, 255));
	private static readonly SolidColorBrush SettledRowBg = Freeze(new SolidColorBrush(Color.FromArgb(0, 255, 255, 255)));
	private static readonly SolidColorBrush ActiveRowBorder = Freeze(new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)));
	private static readonly SolidColorBrush SettledRowBorder = Freeze(new SolidColorBrush(Color.FromArgb(12, 255, 255, 255)));
	private static readonly Brush CinemaRowBg = FreezeGrad(Color.FromArgb(182, 8, 11, 17), Color.FromArgb(196, 4, 5, 9));
	private static readonly Brush CleanRowBg = FreezeGrad(Color.FromArgb(234, 9, 12, 18), Color.FromArgb(244, 3, 4, 8));
	private static readonly Brush CleanRowBorder = FreezeGrad(Color.FromArgb(50, 255, 255, 255), Color.FromArgb(18, 255, 255, 255));
	private static readonly SolidColorBrush CinemaRowBorder = Freeze(new SolidColorBrush(Color.FromArgb(0, 255, 255, 255)));
	private static readonly SolidColorBrush ContrastRowBg = Freeze(new SolidColorBrush(Color.FromArgb(248, 0, 0, 0)));
	private static readonly SolidColorBrush ContrastRowBorder = Freeze(new SolidColorBrush(Color.FromArgb(210, 255, 255, 255)));
	private static readonly SolidColorBrush TransparentRowBrush = Freeze(new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)));

	// Frost (Light Frosted Glass) theme brushes
	private static readonly Brush FrostActiveRowBg = FreezeGrad(Color.FromArgb(22, 15, 23, 42), Color.FromArgb(10, 15, 23, 42));
	private static readonly SolidColorBrush FrostActiveBorder = Freeze(new SolidColorBrush(Color.FromArgb(30, 15, 23, 42)));
	private static readonly SolidColorBrush FrostSettledBorder = Freeze(new SolidColorBrush(Color.FromArgb(14, 15, 23, 42)));
	private static readonly Brush FrostCleanRowBg = FreezeGrad(Color.FromArgb(236, 245, 247, 251), Color.FromArgb(244, 232, 237, 245));
	private static readonly Brush FrostCleanRowBorder = FreezeGrad(Color.FromArgb(46, 15, 23, 42), Color.FromArgb(20, 15, 23, 42));
	private static readonly SolidColorBrush FrostActiveText = Freeze(new SolidColorBrush(Color.FromRgb(11, 16, 26)));
	private static readonly SolidColorBrush FrostSettledText = Freeze(new SolidColorBrush(Color.FromRgb(30, 41, 59)));
	private static readonly SolidColorBrush FrostOrigBrush = Freeze(new SolidColorBrush(Color.FromRgb(82, 95, 118)));
	private static readonly SolidColorBrush FrostTimeBrush = Freeze(new SolidColorBrush(Color.FromRgb(100, 116, 139)));
	private static readonly SolidColorBrush DarkTimeBrush = Freeze(new SolidColorBrush(Color.FromRgb(114, 126, 148)));

	private static readonly SolidColorBrush ActiveFinalText = Freeze(new SolidColorBrush(Color.FromRgb(248, 250, 252)));
	private static readonly SolidColorBrush ActiveLiveText = Freeze(new SolidColorBrush(Color.FromRgb(234, 240, 248)));
	private static readonly SolidColorBrush SettledText = Freeze(new SolidColorBrush(Color.FromRgb(220, 226, 236)));
	private static readonly SolidColorBrush OrigBrush = Freeze(new SolidColorBrush(Color.FromRgb(148, 159, 178)));
	private static readonly SolidColorBrush ContrastOrigBrush = Freeze(new SolidColorBrush(Color.FromRgb(253, 224, 71)));
	private static readonly Effect CinematicShadow = FreezeEffect(new DropShadowEffect { Color = Colors.Black, BlurRadius = 7, ShadowDepth = 1.5, Direction = 270, Opacity = 0.96 });

	private static SolidColorBrush Freeze(SolidColorBrush b) { b.Freeze(); return b; }
	private static LinearGradientBrush FreezeGrad(Color top, Color bot) { var b = new LinearGradientBrush(top, bot, 90); b.Freeze(); return b; }
	private static Effect FreezeEffect(Effect e) { e.Freeze(); return e; }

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
	private bool _isCleanMode;
	private bool _cleanNoBox;
	private int _ageRank;
	private string _themePreset = "Carbon";
	private double _fontSize = 16.0;

	public int UttId { get; init; }
	public string TimeStr { get; init; } = "";
	public DateTime CreatedUtc { get; init; } = DateTime.UtcNow;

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

	public bool IsCleanMode
	{
		get => _isCleanMode;
		set
		{
			if (_isCleanMode != value)
			{
				_isCleanMode = value;
				Notify(nameof(RowBgBrush));
				Notify(nameof(RowBorderBrush));
				Notify(nameof(StripeVis));
				Notify(nameof(RowAlign));
				Notify(nameof(TextAlign));
				Notify(nameof(RowCorner));
				Notify(nameof(RowPad));
				Notify(nameof(RowMargin));
				Notify(nameof(RowBorderThick));
				Notify(nameof(RowOpacity));
				Notify(nameof(RowTextEffect));
			}
		}
	}

	public bool CleanNoBox
	{
		get => _cleanNoBox;
		set
		{
			if (_cleanNoBox != value)
			{
				_cleanNoBox = value;
				Notify(nameof(RowBgBrush));
				Notify(nameof(RowBorderBrush));
				Notify(nameof(RowBorderThick));
				Notify(nameof(RowTextEffect));
				Notify(nameof(TopBrush));
				Notify(nameof(BottomBrush));
			}
		}
	}

	public int AgeRank
	{
		get => _ageRank;
		set
		{
			if (_ageRank != value)
			{
				_ageRank = value;
				Notify(nameof(RowOpacity));
			}
		}
	}

	public Visibility StripeVis => _isCleanMode ? Visibility.Collapsed : Visibility.Visible;
	public HorizontalAlignment RowAlign => _isCleanMode ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
	public TextAlignment TextAlign => _isCleanMode ? TextAlignment.Center : TextAlignment.Left;
	public CornerRadius RowCorner => _isCleanMode ? new CornerRadius(12) : new CornerRadius(9);
	public Thickness RowPad => _isCleanMode ? (_cleanNoBox ? new Thickness(12, 4, 12, 5) : new Thickness(18, 8, 18, 9)) : new Thickness(10, 7, 12, 8);
	public Thickness RowMargin => _isCleanMode ? new Thickness(0, 0, 0, 7) : new Thickness(0, 0, 4, 4);
	public Thickness RowBorderThick => _isCleanMode ? (_cleanNoBox ? new Thickness(0) : new Thickness(1)) : (_themePreset == "HighContrast" ? new Thickness(1) : new Thickness(0, 0, 0, 1));
	public Effect? RowTextEffect => (_isCleanMode && _cleanNoBox) ? CinematicShadow : null;
	public SolidColorBrush TimeBrush => (_themePreset == "Frost" && !(_isCleanMode && _cleanNoBox)) ? FrostTimeBrush : DarkTimeBrush;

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
				Notify(nameof(TimeBrush));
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
	private SolidColorBrush EffectiveOrigBrush =>
		(_isCleanMode && _cleanNoBox) ? ActiveLiveText :
		_themePreset == "HighContrast" ? ContrastOrigBrush :
		_themePreset == "Frost" ? FrostOrigBrush : OrigBrush;

	public SolidColorBrush TopBrush => _originalOnTop ? EffectiveOrigBrush : TranslatedBrush;
	public SolidColorBrush BottomBrush => _originalOnTop ? TranslatedBrush : EffectiveOrigBrush;
	public FontWeight TopWeight => _originalOnTop ? FontWeights.Normal : FontWeights.SemiBold;
	public FontWeight BottomWeight => _originalOnTop ? FontWeights.SemiBold : FontWeights.Normal;
	public Visibility TopVis => _originalOnTop ? OrigVis : TrVis;
	public Visibility BottomVis => _originalOnTop ? TrVis : OrigVis;

	public SolidColorBrush SpeakerBrush => _speakerId == YouSpeakerId
		? YouSpeakerBrush
		: (_speakerId >= 0 ? SpeakerBrushes[_speakerId % SpeakerBrushes.Length] : DefaultSpeakerBrush);

	public SolidColorBrush PillBgBrush => _speakerId == YouSpeakerId
		? YouPillBgBrush
		: (_speakerId >= 0 ? PillBgBrushes[_speakerId % PillBgBrushes.Length] : DefaultPillBgBrush);

	public SolidColorBrush PillBorderBrush => _speakerId == YouSpeakerId
		? YouPillBorderBrush
		: (_speakerId >= 0 ? PillBorderBrushes[_speakerId % PillBorderBrushes.Length] : DefaultPillBorderBrush);

	public Brush RowBgBrush
	{
		get
		{
			if (_isCleanMode && _cleanNoBox) return TransparentRowBrush;
			if (_themePreset == "HighContrast") return ContrastRowBg;
			if (_themePreset == "Frost")
				return _isCleanMode ? FrostCleanRowBg : (_isActive ? FrostActiveRowBg : SettledRowBg);
			return _isCleanMode ? CleanRowBg : (_isCinemaMode ? CinemaRowBg : (_isActive ? ActiveRowBg : SettledRowBg));
		}
	}

	public Brush RowBorderBrush
	{
		get
		{
			if (_isCleanMode && _cleanNoBox) return TransparentRowBrush;
			if (_themePreset == "HighContrast") return ContrastRowBorder;
			if (_themePreset == "Frost")
				return _isCleanMode ? FrostCleanRowBorder : (_isCinemaMode ? CinemaRowBorder : (_isActive ? FrostActiveBorder : FrostSettledBorder));
			return _isCleanMode ? CleanRowBorder : (_isCinemaMode ? CinemaRowBorder : (_isActive ? ActiveRowBorder : SettledRowBorder));
		}
	}

	// Progressive focus fade: latest line 100%, previous 86%, older 70%, oldest 54% (full opacity in Clean/Cinema)
	public double RowOpacity => (_isCleanMode || _isCinemaMode || _isActive)
		? 1.0
		: (_ageRank <= 1 ? 0.86 : _ageRank == 2 ? 0.70 : 0.56);

	public SolidColorBrush TranslatedBrush
	{
		get
		{
			if (_themePreset == "Frost" && !(_isCleanMode && _cleanNoBox))
				return _isActive ? FrostActiveText : FrostSettledText;
			return _isActive ? (_isFinal ? ActiveFinalText : ActiveLiveText) : SettledText;
		}
	}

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
