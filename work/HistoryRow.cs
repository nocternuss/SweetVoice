using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace CanliCeviri;

public sealed class HistoryRow : INotifyPropertyChanged
{
	public const int YouSpeakerId = -2;

	private static readonly Color[] DarkSpeakerPalette = new Color[]
	{
		Color.FromRgb(56, 189, 248),  // S1: Ice Cyan
		Color.FromRgb(52, 211, 153),  // S2: Emerald Mint
		Color.FromRgb(251, 191, 36),  // S3: Warm Amber
		Color.FromRgb(251, 113, 133), // S4: Coral Rose
		Color.FromRgb(96, 165, 250),  // S5: Crisp Sky
		Color.FromRgb(45, 212, 191)   // S6: Bright Teal
	};
	private static readonly Color[] LightSpeakerPalette = new Color[]
	{
		Color.FromRgb(2, 132, 199),   // S1: Deep Sky
		Color.FromRgb(5, 150, 105),   // S2: Deep Emerald
		Color.FromRgb(180, 83, 9),    // S3: Warm Ochre
		Color.FromRgb(190, 18, 60),   // S4: Crimson
		Color.FromRgb(37, 99, 235),   // S5: Cobalt
		Color.FromRgb(15, 118, 110)   // S6: Deep Teal
	};

	private static readonly SolidColorBrush[] SpeakerBrushes = BuildBrushes(DarkSpeakerPalette, 255);
	private static readonly SolidColorBrush[] LightSpeakerBrushes = BuildBrushes(LightSpeakerPalette, 255);
	private static readonly SolidColorBrush YouSpeakerBrush = Freeze(new SolidColorBrush(Color.FromRgb(163, 230, 53)));
	private static readonly SolidColorBrush LightYouSpeakerBrush = Freeze(new SolidColorBrush(Color.FromRgb(21, 128, 61)));
	private static readonly SolidColorBrush DefaultSpeakerBrush = Freeze(new SolidColorBrush(Color.FromRgb(203, 213, 225)));
	private static readonly SolidColorBrush LightDefaultSpeakerBrush = Freeze(new SolidColorBrush(Color.FromRgb(87, 83, 78)));

	// 3-Theme row surfaces: G1 Smoked Liquid Glass, D2 Matte Graphite, W3 Warm Alabaster
	private static readonly Brush GlassActiveBg = FreezeGrad(Color.FromArgb(28, 255, 255, 255), Color.FromArgb(14, 255, 255, 255));
	private static readonly SolidColorBrush GlassActiveBorder = Freeze(new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)));
	private static readonly SolidColorBrush GlassSettledBorder = Freeze(new SolidColorBrush(Color.FromArgb(16, 255, 255, 255)));
	private static readonly Brush GlassCleanBg = FreezeGrad(Color.FromArgb(216, 18, 22, 32), Color.FromArgb(232, 10, 13, 20));
	private static readonly Brush GlassCleanBorder = FreezeGrad(Color.FromArgb(60, 255, 255, 255), Color.FromArgb(20, 255, 255, 255));

	private static readonly SolidColorBrush DarkActiveBg = Freeze(new SolidColorBrush(Color.FromRgb(28, 30, 36)));
	private static readonly SolidColorBrush DarkActiveBorder = Freeze(new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)));
	private static readonly SolidColorBrush DarkSettledBorder = Freeze(new SolidColorBrush(Color.FromArgb(12, 255, 255, 255)));
	private static readonly SolidColorBrush DarkCleanBg = Freeze(new SolidColorBrush(Color.FromArgb(244, 20, 21, 25)));
	private static readonly SolidColorBrush DarkCleanBorder = Freeze(new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)));

	private static readonly SolidColorBrush WhiteActiveBg = Freeze(new SolidColorBrush(Color.FromRgb(255, 255, 255)));
	private static readonly SolidColorBrush WhiteActiveBorder = Freeze(new SolidColorBrush(Color.FromArgb(28, 68, 60, 50)));
	private static readonly SolidColorBrush WhiteSettledBorder = Freeze(new SolidColorBrush(Color.FromArgb(16, 68, 60, 50)));
	private static readonly SolidColorBrush WhiteCleanBg = Freeze(new SolidColorBrush(Color.FromArgb(246, 250, 248, 245)));
	private static readonly SolidColorBrush WhiteCleanBorder = Freeze(new SolidColorBrush(Color.FromArgb(38, 68, 60, 50)));

	private static readonly Brush CinemaRowBg = FreezeGrad(Color.FromArgb(176, 12, 15, 22), Color.FromArgb(196, 8, 10, 16));
	private static readonly SolidColorBrush TransparentRowBrush = Freeze(new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)));

	private static readonly SolidColorBrush ActiveFinalText = Freeze(new SolidColorBrush(Color.FromRgb(248, 250, 252)));
	private static readonly SolidColorBrush ActiveLiveText = Freeze(new SolidColorBrush(Color.FromRgb(234, 240, 248)));
	private static readonly SolidColorBrush SettledText = Freeze(new SolidColorBrush(Color.FromRgb(220, 224, 232)));
	private static readonly SolidColorBrush OrigBrush = Freeze(new SolidColorBrush(Color.FromRgb(162, 172, 190)));
	private static readonly SolidColorBrush DarkTimeBrush = Freeze(new SolidColorBrush(Color.FromRgb(126, 134, 150)));

	private static readonly SolidColorBrush WhiteActiveText = Freeze(new SolidColorBrush(Color.FromRgb(28, 25, 23)));
	private static readonly SolidColorBrush WhiteSettledText = Freeze(new SolidColorBrush(Color.FromRgb(54, 49, 45)));
	private static readonly SolidColorBrush WhiteOrigBrush = Freeze(new SolidColorBrush(Color.FromRgb(87, 83, 78)));
	private static readonly SolidColorBrush WhiteTimeBrush = Freeze(new SolidColorBrush(Color.FromRgb(120, 113, 108)));
	private static readonly Effect CinematicShadow = FreezeEffect(new DropShadowEffect { Color = Colors.Black, BlurRadius = 7, ShadowDepth = 1.5, Direction = 270, Opacity = 0.96 });

	private static SolidColorBrush Freeze(SolidColorBrush b) { b.Freeze(); return b; }
	private static LinearGradientBrush FreezeGrad(Color top, Color bot) { var b = new LinearGradientBrush(top, bot, 90); b.Freeze(); return b; }
	private static Effect FreezeEffect(Effect e) { e.Freeze(); return e; }

	private static SolidColorBrush[] BuildBrushes(Color[] palette, byte alpha)
	{
		SolidColorBrush[] arr = new SolidColorBrush[palette.Length];
		for (int i = 0; i < palette.Length; i++)
		{
			Color c = palette[i];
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
	private string _themePreset = "Glass";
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
	public Thickness RowBorderThick => _isCleanMode ? (_cleanNoBox ? new Thickness(0) : new Thickness(1)) : (_isActive ? new Thickness(1) : new Thickness(0, 0, 0, 1));
	public Effect? RowTextEffect => (_isCleanMode && _cleanNoBox) ? CinematicShadow : null;
	private bool IsLightText => _themePreset == "White" && !(_isCleanMode && _cleanNoBox);
	public SolidColorBrush TimeBrush => IsLightText ? WhiteTimeBrush : DarkTimeBrush;

	public string ThemePreset
	{
		get => _themePreset;
		set
		{
			string norm = ThemePalette.Normalize(value);
			if (_themePreset != norm)
			{
				_themePreset = norm;
				Notify(nameof(RowBgBrush));
				Notify(nameof(RowBorderBrush));
				Notify(nameof(TopBrush));
				Notify(nameof(BottomBrush));
				Notify(nameof(TimeBrush));
				Notify(nameof(SpeakerBrush));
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
		IsLightText ? WhiteOrigBrush : OrigBrush;

	public SolidColorBrush TopBrush => _originalOnTop ? EffectiveOrigBrush : TranslatedBrush;
	public SolidColorBrush BottomBrush => _originalOnTop ? TranslatedBrush : EffectiveOrigBrush;
	public FontWeight TopWeight => _originalOnTop ? FontWeights.Normal : FontWeights.SemiBold;
	public FontWeight BottomWeight => _originalOnTop ? FontWeights.SemiBold : FontWeights.Normal;
	public Visibility TopVis => _originalOnTop ? OrigVis : TrVis;
	public Visibility BottomVis => _originalOnTop ? TrVis : OrigVis;

	public SolidColorBrush SpeakerBrush
	{
		get
		{
			if (IsLightText)
				return _speakerId == YouSpeakerId ? LightYouSpeakerBrush
					: (_speakerId >= 0 ? LightSpeakerBrushes[_speakerId % LightSpeakerBrushes.Length] : LightDefaultSpeakerBrush);
			return _speakerId == YouSpeakerId ? YouSpeakerBrush
				: (_speakerId >= 0 ? SpeakerBrushes[_speakerId % SpeakerBrushes.Length] : DefaultSpeakerBrush);
		}
	}

	public Brush RowBgBrush
	{
		get
		{
			if (_isCleanMode && _cleanNoBox) return TransparentRowBrush;
			if (_themePreset == "White")
				return _isCleanMode ? WhiteCleanBg : (_isActive ? WhiteActiveBg : TransparentRowBrush);
			if (_themePreset == "Dark")
				return _isCleanMode ? DarkCleanBg : (_isCinemaMode ? CinemaRowBg : (_isActive ? DarkActiveBg : TransparentRowBrush));
			return _isCleanMode ? GlassCleanBg : (_isCinemaMode ? CinemaRowBg : (_isActive ? GlassActiveBg : TransparentRowBrush));
		}
	}

	public Brush RowBorderBrush
	{
		get
		{
			if (_isCleanMode && _cleanNoBox) return TransparentRowBrush;
			if (_themePreset == "White")
				return _isCleanMode ? WhiteCleanBorder : (_isCinemaMode ? TransparentRowBrush : (_isActive ? WhiteActiveBorder : WhiteSettledBorder));
			if (_themePreset == "Dark")
				return _isCleanMode ? DarkCleanBorder : (_isCinemaMode ? TransparentRowBrush : (_isActive ? DarkActiveBorder : DarkSettledBorder));
			return _isCleanMode ? GlassCleanBorder : (_isCinemaMode ? TransparentRowBrush : (_isActive ? GlassActiveBorder : GlassSettledBorder));
		}
	}

	// Progressive focus fade: latest line 100%, previous 86%, older 70%, oldest 56% (full opacity in Clean/Cinema)
	public double RowOpacity => (_isCleanMode || _isCinemaMode || _isActive)
		? 1.0
		: (_ageRank <= 1 ? 0.86 : _ageRank == 2 ? 0.70 : 0.56);

	public SolidColorBrush TranslatedBrush
	{
		get
		{
			if (IsLightText)
				return _isActive ? WhiteActiveText : WhiteSettledText;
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

	public static Color GetSpeakerColor(int speakerId) => speakerId == YouSpeakerId
		? Color.FromRgb(163, 230, 53)
		: (speakerId >= 0 ? DarkSpeakerPalette[speakerId % DarkSpeakerPalette.Length] : Color.FromRgb(203, 213, 225));
}
