using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace CanliCeviri;

public partial class OverlayWindow : Window
{
	private AppSettings _cfg;
	private readonly TranslatorService _translator = new TranslatorService();
	private readonly AudioCapture _audio = new AudioCapture();
	private readonly TranslationEngine _engine;
	private AudioCapture? _micAudio;
	private TranslationEngine? _micEngine;
	private readonly Dictionary<(bool IsMic, int RawId), int> _unifiedUttMap = new();
	private int _unifiedUttSeq;
	private string _lastForeignLang = "en";
	private string _lastWord = "", _lastWordTrans = "", _lastWordSrc = "", _lastWordContext = "";
	private bool _isReplyOpen;
	private System.Threading.CancellationTokenSource? _wordCts;

	private readonly DispatcherTimer _uiTimer;
	private readonly DispatcherTimer _topMostTimer;
	private Win32TrayIcon? _trayIcon;
	private HwndSource? _hwndSource;

	private static readonly SolidColorBrush StatusOkBrush = FreezeBrush(System.Windows.Media.Color.FromRgb(48, 209, 88));
	private static readonly SolidColorBrush StatusOkHaloBrush = FreezeBrush(System.Windows.Media.Color.FromArgb(42, 48, 209, 88));
	private static readonly SolidColorBrush StatusErrBrush = FreezeBrush(System.Windows.Media.Color.FromRgb(255, 95, 87));
	private static readonly SolidColorBrush StatusErrHaloBrush = FreezeBrush(System.Windows.Media.Color.FromArgb(48, 255, 95, 87));
	private static readonly SolidColorBrush StatusPausedBrush = FreezeBrush(System.Windows.Media.Color.FromRgb(122, 132, 150));
	private static readonly SolidColorBrush StatusPausedHaloBrush = FreezeBrush(System.Windows.Media.Color.FromArgb(26, 122, 132, 150));
	private static readonly SolidColorBrush CleanHoverBarBrush = FreezeBrush(System.Windows.Media.Color.FromArgb(228, 6, 8, 13));
	private static readonly SolidColorBrush TransparentBrush = FreezeBrush(System.Windows.Media.Color.FromArgb(0, 0, 0, 0));
	private static readonly Brush WaveLiveBrush = FreezeLinear(Color.FromRgb(226, 232, 240), Color.FromRgb(48, 209, 88));
	private static readonly SolidColorBrush[] WaveIdleBrushes =
	{
		FreezeBrush(System.Windows.Media.Color.FromArgb(104, 210, 224, 245)),
		FreezeBrush(System.Windows.Media.Color.FromArgb(158, 226, 236, 250)),
		FreezeBrush(System.Windows.Media.Color.FromArgb(218, 240, 246, 255)),
		FreezeBrush(System.Windows.Media.Color.FromArgb(255, 255, 255, 255)),
		FreezeBrush(System.Windows.Media.Color.FromArgb(218, 240, 246, 255)),
		FreezeBrush(System.Windows.Media.Color.FromArgb(158, 226, 236, 250)),
		FreezeBrush(System.Windows.Media.Color.FromArgb(104, 210, 224, 245))
	};
	private static readonly float[] WaveWeights = { 0.42f, 0.72f, 0.94f, 1.0f, 0.94f, 0.72f, 0.42f };

	private static SolidColorBrush FreezeBrush(System.Windows.Media.Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
	private static LinearGradientBrush FreezeLinear(Color top, Color bottom) { var b = new LinearGradientBrush(top, bottom, 90); b.Freeze(); return b; }

	private bool _isLocked;
	private bool _isPaused;
	private bool _isHistoryOpen;
	private bool _isSettingsOpen;
	private bool _isCompactCollapsed;
	private bool _updatingQuickTune;
	private bool _waveWasActive;
	private bool _hasError;
	private bool _mouseInside;
	private bool _userScrolledUp;
	private double _collapsedHeight;
	private double _expandedWidth;
	private double _wavePhase;
	private string _baseStatusText = "Nova-3 EU";
	private string _lastReplySpokenText = "";
	private string _lastReplySpokenLang = "en";
	private int _toastSeq;
	private int _lockBadgeSeq;
	private long _lastCrestTick;
	private bool _crestTinted;
	private Motion.Spring _levelSpring = Motion.Spring.At(0.0, 26.0);
	private Motion.Spring _micSpring = Motion.Spring.At(0.0, 28.0);
	private long _lastSpringTick;
	private readonly Motion.Spring[] _barSprings = Enumerable.Range(0, 7).Select(i => Motion.Spring.At(i is 3 ? 10.5 : i is 2 or 4 ? 8.0 : i is 1 or 5 ? 5.5 : 3.5, 30.0)).ToArray();
	private readonly float[] _lastMicBars = new float[3];
	private Border[] _micBars = Array.Empty<Border>();

	private readonly Dictionary<int, UtteranceSlot> _slots = new Dictionary<int, UtteranceSlot>();
	private readonly Dictionary<int, string> _speakerNames = new Dictionary<int, string>();
	private int _clearedThrough = -1;
	private int _activeUttId = -1;
	private int _renamingSpeakerId = -1;
	private volatile int _session;
	private readonly DualMicEchoGate _echoGate = new();
	private readonly ObservableCollection<HistoryRow> _history = new ObservableCollection<HistoryRow>();
	private ICollectionView? _historyView;
	private UpdateInfo? _pendingUpdate;
	private readonly float[] _lastBars = new float[7];
	private Border[] _waveBars = Array.Empty<Border>();

	private const double DrawerExtraHeight = 40.0;
	private const double ReplyExtraHeight = 56.0;

	private double ExtraChromeHeight => (_isHistoryOpen ? DrawerExtraHeight : 0.0) + (_isReplyOpen ? ReplyExtraHeight : 0.0);

	public OverlayWindow(AppSettings cfg)
	{
		InitializeComponent();
		_waveBars = new[] { Bar1, Bar2, Bar3, Bar4, Bar5, Bar6, Bar7 };
		_micBars = new[] { MicBar1, MicBar2, MicBar3 };
		HoverToolbar.SizeChanged += (_,_) => UpdateHeaderLayout();
		_cfg = cfg;
		Loc.Current = _cfg.UiLanguage;
		_engine = new TranslationEngine(_translator);
		_historyView = System.Windows.Data.CollectionViewSource.GetDefaultView(_history);
		_historyView.Filter = obj => obj is HistoryRow row && row.MatchesFilter(TxtHistorySearch.Text);
		FeedList.ItemsSource = _historyView;
		ApplyWindowBounds();
		ApplyLocalization();
		ApplyVisualSettings();

		_audio.OnAudioChunk += (byte[] nativePcm, int sr, byte[] pcm16k, float rms) =>
		{
			_echoGate.RecordSystemRms(rms, Environment.TickCount64);
			_engine.PushAudio(nativePcm, sr, pcm16k, rms);
		};
		_engine.OnSubtitle += (SubtitleUpdate upd) =>
		{
			if (!string.IsNullOrWhiteSpace(upd.OriginalText))
				_echoGate.RecordSystemTranscript(upd.OriginalText, Environment.TickCount64);
			int session=_session;
			Dispatcher.BeginInvoke(() => {
				if (session != _session) return;
				if (!string.IsNullOrWhiteSpace(upd.DetectedLang) && !upd.DetectedLang.Equals(_cfg.TargetIso, StringComparison.OrdinalIgnoreCase))
				{
					if (upd.IsFinal && upd.DetectedLang.Length == 2)
					{
						_lastForeignLang = upd.DetectedLang;
						if (_cfg.SourceIso is "auto" or "")
							_micEngine?.SetReplyTarget(ResolveReplyTargetIso());
					}
					UpdateReplyDirectionLabel();
				}
				int mappedId = MapUnifiedUttId(isMic: false, upd.UttId);
				SubtitleUpdate mapped = new SubtitleUpdate
				{
					UttId = mappedId, SpeakerId = upd.SpeakerId, SpeakerName = upd.SpeakerName, DetectedLang = upd.DetectedLang,
					OriginalText = upd.OriginalText, TranslatedText = upd.TranslatedText,
					IsFinal = upd.IsFinal, LatencyMs = upd.LatencyMs
				};
				if (_isPaused && (!mapped.IsFinal || !_slots.ContainsKey(mapped.UttId))) return;
				HandleSubtitleUpdate(mapped);
			});
		};
		_engine.OnStatus += (string msg, bool isErr) =>
		{
			int session=_session;
			Dispatcher.BeginInvoke(() => { if(session==_session) SetStatus(msg, isErr); });
		};

		_uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
		_uiTimer.Tick += (_, _) => UpdateVisualizerAndIdleFade();
		_uiTimer.Start();

		_topMostTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
		_topMostTimer.Tick += (_, _) =>
		{
			if (IsVisible && !_isSettingsOpen)
			{
				Win32Helper.KeepTopMost(this);
			}
		};
		_topMostTimer.Start();

		Loaded += OverlayWindow_Loaded;
		Closing += OverlayWindow_Closing;
	}

	private void OverlayWindow_Loaded(object sender, RoutedEventArgs e)
	{
		Win32Helper.SetOverlayStyle(this, clickThrough: false);
		Win32Helper.SetCaptureExcluded(this, _cfg.HideFromCapture);
		Win32Helper.KeepTopMost(this);
		ApplyGlassBackdrop();
		nint handle = new WindowInteropHelper(this).Handle;
		_hwndSource = HwndSource.FromHwnd(handle);
		_hwndSource?.AddHook(WndProc);

		Win32Helper.RegisterHotKey(handle, Win32Helper.HOTKEY_HIDE, 0u, Win32Helper.VK_F8);
		Win32Helper.RegisterHotKey(handle, Win32Helper.HOTKEY_PAUSE, 0u, Win32Helper.VK_F9);
		Win32Helper.RegisterHotKey(handle, Win32Helper.HOTKEY_LOCK, 0u, Win32Helper.VK_F10);
		Win32Helper.RegisterHotKey(handle, Win32Helper.HOTKEY_REPLY, Win32Helper.MOD_ALT, Win32Helper.VK_R);
		Win32Helper.RegisterHotKey(handle, Win32Helper.HOTKEY_COPY, Win32Helper.MOD_ALT, Win32Helper.VK_C);
		Win32Helper.RegisterHotKey(handle, Win32Helper.HOTKEY_SUMMARY, Win32Helper.MOD_ALT, Win32Helper.VK_S);
		Win32Helper.RegisterHotKey(handle, Win32Helper.HOTKEY_SPEAK, Win32Helper.MOD_ALT, Win32Helper.VK_T);

		SetupTrayIcon();
		StartPipeline();
		AnimateHeaderOpacity(0.94);
		Motion.AnimateWindowEnter(OuterRim, OverlayScale, OverlayRise);
		if (_cfg.AutoCheckUpdates)
		{
			_ = System.Threading.Tasks.Task.Run(async () =>
			{
				UpdateInfo? info = await UpdateService.CheckLatestAsync().ConfigureAwait(false);
				if (info != null)
				{
					_ = Dispatcher.BeginInvoke(() => ShowUpdateBanner(info));
				}
			});
		}
	}

	private void ShowUpdateBanner(UpdateInfo info)
	{
		_pendingUpdate = info;
		TxtUpdateMsg.Text = string.Format(Loc.Get("upd_available"), info.TagName);
		BtnUpdateNow.Content = Loc.Get("upd_btn");
		UpdateBanner.Visibility = Visibility.Visible;
	}

	private async void BtnUpdateNow_Click(object sender, RoutedEventArgs e)
	{
		if (_pendingUpdate == null) return;
		BtnUpdateNow.IsEnabled = false;
		BtnUpdateNow.Content = "0%";
		bool relaunch = await UpdateService.DownloadAndApplyUpdateAsync(
			_pendingUpdate,
			pct => Dispatcher.BeginInvoke(() => { if (!BtnUpdateNow.IsEnabled) BtnUpdateNow.Content = $"{pct}%"; }),
			System.Threading.CancellationToken.None);
		if (relaunch)
		{
			Close();
			Application.Current.Shutdown();
		}
		else
		{
			BtnUpdateNow.Content = Loc.Get("upd_btn");
			BtnUpdateNow.IsEnabled = true;
			TxtUpdateMsg.Text = Loc.Get("upd_failed");
		}
	}

	private void BtnUpdateDismiss_Click(object sender, RoutedEventArgs e)
	{
		UpdateBanner.Visibility = Visibility.Collapsed;
	}

	public void BringToFrontClean()
	{
		try
		{
			if (_isLocked) ToggleClickThrough();
			WindowState = WindowState.Normal;
			Opacity = 1.0;
			SubtitleArea.Opacity = 1.0;
			if (!IsVisible) Show();
			Activate();
			Win32Helper.KeepTopMost(this);
			AnimateHeaderOpacity(1.0);
		}
		catch
		{
		}
	}

	private void ApplyWindowBounds()
	{
		Rect workArea = SystemParameters.WorkArea;
		Width = Math.Clamp(_cfg.BarW, MinWidth, Math.Max(MinWidth, workArea.Width - 40.0));
		_expandedWidth = Width;
		_collapsedHeight = Math.Clamp(_cfg.BarH, MinHeight, 640.0);
		Height = _isHistoryOpen ? (_collapsedHeight + DrawerExtraHeight) : _collapsedHeight;

		if (_cfg.BarX >= workArea.Left && _cfg.BarY >= workArea.Top &&
		    _cfg.BarX < workArea.Right - 120.0 && _cfg.BarY < workArea.Bottom - 80.0)
		{
			Left = Math.Min(_cfg.BarX,workArea.Right-Width);
			Top = Math.Min(_cfg.BarY,workArea.Bottom-Height);
		}
		else
		{
			Left = workArea.Left + (workArea.Width - Width) / 2.0;
			Top = workArea.Bottom - Height - 48.0;
		}
	}

	private void SyncStatusDisplay(string text)
	{
		TxtStatus.Text = text;
		if (TxtStatusInline != null) TxtStatusInline.Text = text;
	}

	private void UpdateHeaderLayout()
	{
		double w = HoverToolbar.ActualWidth;
		if (w <= 0) w = ActualWidth > 0 ? ActualWidth - 20 : Width - 20;

		// Collapse audio text cleanly to icon-only below 565px so Row 0 pills NEVER collide with right buttons!
		bool hideAudioLabel = w < 565;
		if (TxtAudioPill != null) TxtAudioPill.Visibility = hideAudioLabel ? Visibility.Collapsed : Visibility.Visible;

		// Dock status readout to Row 1 when below 650px (non-collapsed) so nothing ever truncates or overlaps!
		bool secondRow = !_isCompactCollapsed && w < 650;
		if (TxtStatusInline != null) TxtStatusInline.Visibility = secondRow ? Visibility.Collapsed : Visibility.Visible;
		TxtStatus.Visibility = secondRow ? Visibility.Visible : Visibility.Collapsed;
	}

	private string DisplayModeShortLabel(string mode) => mode switch
	{
		"Cinema" => Loc.Get("mode_cinema_short"),
		"Compact" => Loc.Get("mode_compact_short"),
		"Clean" => Loc.Get("mode_clean_short"),
		_ => Loc.Get("mode_feed_short")
	};

	private void ApplyVisualSettings()
	{
		bool isCinema = _cfg.DisplayMode == "Cinema";
		bool isCompact = _cfg.DisplayMode == "Compact";
		bool isClean = _cfg.DisplayMode == "Clean";
		string theme = _cfg.ThemePreset ?? "Carbon";
		TxtDisplayMode.Text = DisplayModeShortLabel(_cfg.DisplayMode);
		if (!isCompact && _isCompactCollapsed) SetCompactCollapsed(false, animate: false);

		if (isClean)
		{
			OuterRim.BorderThickness = new Thickness(0);
			GlassRoot.Background = TransparentBrush;
			SheenOverlay.Visibility = Visibility.Collapsed;
			TopSpecularLine.Visibility = Visibility.Collapsed;
			ResizeGrip.Visibility = _mouseInside ? Visibility.Visible : Visibility.Collapsed;
			bool showBar = _mouseInside || _isReplyOpen || _isHistoryOpen || _isPaused || _hasError || TunePopup.IsOpen;
			HeaderChrome.Background = showBar ? CleanHoverBarBrush : TransparentBrush;
			HoverToolbar.Opacity = showBar ? 1.0 : 0.0;
		}
		else if (theme == "HighContrast")
		{
			OuterRim.BorderThickness = new Thickness(1);
			OuterRim.BorderBrush = FreezeBrush(Color.FromArgb(245, 255, 255, 255));
			GlassRoot.Background = FreezeBrush(Color.FromArgb(250, 0, 0, 0));
			SheenOverlay.Visibility = Visibility.Collapsed;
			TopSpecularLine.Visibility = Visibility.Collapsed;
			HeaderChrome.Background = TransparentBrush;
			ResizeGrip.Visibility = _isCompactCollapsed ? Visibility.Collapsed : Visibility.Visible;
		}
		else if (theme == "Frost")
		{
			OuterRim.BorderThickness = new Thickness(1);
			OuterRim.BorderBrush = FreezeBrush(Color.FromArgb(46, 15, 23, 42));
			byte aTop = (byte)Math.Clamp((int)(_cfg.OpacityPct * 2.75), 205, 246);
			byte aBot = (byte)Math.Clamp(aTop + 6, 212, 252);
			GlassRoot.Background = FreezeLinear(Color.FromArgb(aTop, 244, 247, 252), Color.FromArgb(aBot, 230, 235, 244));
			SheenOverlay.Visibility = Visibility.Visible;
			TopSpecularLine.Visibility = Visibility.Visible;
			HeaderChrome.Background = TransparentBrush;
			ResizeGrip.Visibility = _isCompactCollapsed ? Visibility.Collapsed : Visibility.Visible;
		}
		else if (theme == "CinemaGlass" || isCinema)
		{
			OuterRim.BorderThickness = new Thickness(1);
			OuterRim.BorderBrush = (Brush)FindResource("WindowOuterRimBrush");
			byte aTop = (byte)Math.Clamp((int)(_cfg.OpacityPct * 2.15), 140, 224);
			byte aBot = (byte)Math.Clamp(aTop + 14, 154, 240);
			GlassRoot.Background = FreezeLinear(Color.FromArgb(aTop, 8, 11, 17), Color.FromArgb(aBot, 4, 5, 9));
			SheenOverlay.Visibility = Visibility.Visible;
			TopSpecularLine.Visibility = Visibility.Visible;
			HeaderChrome.Background = TransparentBrush;
			ResizeGrip.Visibility = _isCompactCollapsed ? Visibility.Collapsed : Visibility.Visible;
		}
		else
		{
			OuterRim.BorderThickness = new Thickness(1);
			OuterRim.BorderBrush = (Brush)FindResource("WindowOuterRimBrush");
			byte aTop = (byte)Math.Clamp((int)(_cfg.OpacityPct * 2.75), 192, 246);
			byte aBot = (byte)Math.Clamp(aTop + 8, 204, 252);
			GlassRoot.Background = FreezeLinear(Color.FromArgb(aTop, 10, 13, 20), Color.FromArgb(aBot, 4, 5, 9));
			SheenOverlay.Visibility = Visibility.Visible;
			TopSpecularLine.Visibility = Visibility.Visible;
			HeaderChrome.Background = TransparentBrush;
			ResizeGrip.Visibility = _isCompactCollapsed ? Visibility.Collapsed : Visibility.Visible;
		}
		ApplyGlassBackdrop();
		Win32Helper.SetCaptureExcluded(this, _cfg.HideFromCapture);
		bool isFrost = theme == "Frost" && !isClean;
		var statusFg = isFrost ? FreezeBrush(Color.FromRgb(71, 85, 105)) : FreezeBrush(Color.FromRgb(138, 150, 173));
		TxtStatus.Foreground = statusFg;
		if (TxtStatusInline != null) TxtStatusInline.Foreground = statusFg;
		MicMeterPanel.Visibility = _cfg.IncludeMic && !_cfg.AudioSourceId.Equals("mic:default", StringComparison.OrdinalIgnoreCase)
			? Visibility.Visible
			: Visibility.Collapsed;

		bool compactTwo = isCinema || isClean;
		bool showPrev = compactTwo ? true : _cfg.ShowPreviousLine;
		foreach (HistoryRow row in _history)
		{
			row.FontSize = _cfg.FontSize;
			row.ShowOriginal = _cfg.ShowOriginal;
			row.OriginalOnTop = _cfg.OriginalOnTop;
			row.IsCinemaMode = isCinema;
			row.IsCleanMode = isClean;
			row.CleanNoBox = _cfg.CleanNoBox;
			row.ThemePreset = theme;
			row.ShowWhenInactive = showPrev;
		}
		ApplyCinemaVisibility();
		UpdateHistoryAgeRanks();

		string srcPill = LangOption.ShortFor(_cfg.SourceIso);
		if (_cfg.AllowEnglishMixing && _cfg.SourceIso is not ("auto" or "en" or "")) srcPill += "+EN";
		TxtLangPill.Text = srcPill + " → " + LangOption.ShortFor(_cfg.TargetIso);
		TxtAudioPill.Text = SourceShortLabel();
		UpdateHeaderLayout();
	}

	private void ApplyGlassBackdrop()
	{
		string theme = _cfg.ThemePreset ?? "Carbon";
		bool blurOn = _cfg.EnableGlassBlur && theme != "HighContrast" && _cfg.DisplayMode != "Clean";
		byte alpha = (theme == "CinemaGlass" || _cfg.DisplayMode == "Cinema")
			? (byte)Math.Clamp((int)(_cfg.OpacityPct * 1.35), 48, 165)
			: (byte)Math.Clamp((int)(_cfg.OpacityPct * 2.05), 80, 215);
		if (theme == "Frost")
			Win32Helper.SetGlassBlur(this, blurOn, alpha, 238, 242, 248);
		else
			Win32Helper.SetGlassBlur(this, blurOn, alpha, 4, 6, 10);
	}

	private void ApplyCinemaVisibility()
	{
		bool compactTwo = _cfg.DisplayMode is "Cinema" or "Clean";
		int total = _history.Count;
		for (int i = 0; i < total; i++)
		{
			HistoryRow row = _history[i];
			if (compactTwo)
			{
				row.ShowWhenInactive = i >= total - 2;
			}
			else
			{
				row.ShowWhenInactive = _cfg.ShowPreviousLine;
			}
		}
	}

	private void UpdateHistoryAgeRanks()
	{
		int total = _history.Count;
		for (int i = 0; i < total; i++)
		{
			_history[i].AgeRank = total - 1 - i;
		}
	}

	private void SetCompactCollapsed(bool collapsed, bool animate)
	{
		if (_isCompactCollapsed == collapsed) return;
		_isCompactCollapsed = collapsed;

		const double pillHeight = 46.0;
		const double pillWidth = 316.0;
		double expandedHeight = Math.Max(130.0, _collapsedHeight) + ExtraChromeHeight;
		double expandedW = Math.Max(460.0, _expandedWidth > 100 ? _expandedWidth : _cfg.BarW);
		double targetH = collapsed ? pillHeight : expandedHeight;
		double targetW = collapsed ? pillWidth : expandedW;
		double currentH = ActualHeight > 10 ? ActualHeight : Height;
		double currentW = ActualWidth > 10 ? ActualWidth : Width;
		if (collapsed && currentW >= 440) _expandedWidth = currentW;

		Rect wa = SystemParameters.WorkArea;
		bool bottomAnchored = (Top + currentH * 0.5) > (wa.Top + wa.Height * 0.5);
		double targetTop = bottomAnchored ? Math.Clamp(Top + (currentH - targetH), wa.Top, wa.Bottom - targetH) : Top;
		double centerX = Left + currentW * 0.5;
		double targetLeft = Math.Clamp(centerX - targetW * 0.5, wa.Left, wa.Right - targetW);

		MinHeight = collapsed ? 42.0 : 130.0;
		MinWidth = collapsed ? 260.0 : 460.0;
		OuterRim.MaxWidth = collapsed ? pillWidth : double.PositiveInfinity;
		OuterRim.HorizontalAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
		OuterRim.CornerRadius = new CornerRadius(collapsed ? 22 : 18);
		GlassRoot.CornerRadius = new CornerRadius(collapsed ? 21 : 17);
		SheenOverlay.CornerRadius = new CornerRadius(collapsed ? 21 : 17);
		HeaderChrome.Margin = collapsed ? new Thickness(10, 3, 10, 3) : new Thickness(8, 3, 8, 2);
		BtnAudioPill.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
		ToolbarButtons.Visibility = collapsed || _isLocked ? Visibility.Collapsed : Visibility.Visible;
		SubtitleArea.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
		ResizeGrip.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
		UpdateHeaderLayout();

		if (animate && IsLoaded)
		{
			BeginAnimation(Window.HeightProperty, new DoubleAnimation(targetH, Motion.Morph) { EasingFunction = Motion.EaseOut });
			BeginAnimation(Window.WidthProperty, new DoubleAnimation(targetW, Motion.Morph) { EasingFunction = Motion.EaseOut });
			if (Math.Abs(targetLeft - Left) > 0.5)
				BeginAnimation(Window.LeftProperty, new DoubleAnimation(targetLeft, Motion.Morph) { EasingFunction = Motion.EaseOut });
			if (bottomAnchored && Math.Abs(targetTop - Top) > 0.5)
				BeginAnimation(Window.TopProperty, new DoubleAnimation(targetTop, Motion.Morph) { EasingFunction = Motion.EaseOut });
			AnimateHeaderOpacity(collapsed ? 0.96 : (_mouseInside ? 1.0 : 0.80));
		}
		else
		{
			BeginAnimation(Window.HeightProperty, null);
			BeginAnimation(Window.WidthProperty, null);
			BeginAnimation(Window.LeftProperty, null);
			BeginAnimation(Window.TopProperty, null);
			Height = targetH;
			if (IsLoaded) { Width = targetW; Left = targetLeft; }
			if (bottomAnchored) Top = targetTop;
		}
	}

	private void ApplyLocalization()
	{
		Title = Loc.Get("win_overlay_title");
		TxtLockedBadge.Text = Loc.Get("badge_locked");
		TxtHistoryTitle.Text = Loc.Get("history_title");
		TxtHistoryCount.Text = $"· {_history.Count} {Loc.Get("history_unit")}";
		BtnCopyHistory.Content = Loc.Get("btn_copy");
		BtnSaveHistory.Content = Loc.Get("btn_save_txt");
		BtnClearHistory.Content = Loc.Get("btn_clear");
		TxtJumpLatest.Text = Loc.Get("btn_jump_latest");

		BtnLangPill.ToolTip = Loc.Get("tip_lang_pill");
		BtnAudioPill.ToolTip = Loc.Get("tip_audio_pill");
		BtnDisplayMode.ToolTip = Loc.Get("tip_display_mode");
		TxtDisplayMode.Text = DisplayModeShortLabel(_cfg.DisplayMode);
		BtnCopyLast.ToolTip = Loc.Get("tip_copy_last");
		BtnTune.ToolTip = Loc.Get("tip_tune");
		BtnReplyToggle.ToolTip = Loc.Get("tip_reply");
		BtnReplySpeak.ToolTip = Loc.Get("tip_speak_reply");
		LblQuickFont.Text = Loc.Get("lbl_font_size");
		LblQuickOpacity.Text = Loc.Get("lbl_opacity");
		LblQuickModel.Text = Loc.Get("tune_model");
		LblQuickEco.Text = Loc.Get("tune_eco");
		LblQuickEn.Text = Loc.Get("universal_en_note");
		BtnToggleHistory.ToolTip = Loc.Get("tip_history");
		BtnLock.ToolTip = Loc.Get("tip_lock");
		BtnPause.ToolTip = Loc.Get("tip_pause");
		BtnMore.ToolTip = Loc.Get("tip_more");
		BtnClose.ToolTip = Loc.Get("tip_exit");
		TxtHistorySearchPlaceholder.Text = Loc.Get("history_search_hint");
		BtnSummarize.Content = Loc.Get("btn_summarize");
		TxtSummaryTitle.Text = Loc.Get("summary_title");
		BtnCopySummary.Content = Loc.Get("btn_copy");
		BtnWordSave.Content = Loc.Get("btn_save_word");
		BtnWordCopy.Content = Loc.Get("btn_copy");
		UpdateReplyDirectionLabel();
		if (_pendingUpdate != null)
		{
			TxtUpdateMsg.Text = string.Format(Loc.Get("upd_available"), _pendingUpdate.TagName);
			BtnUpdateNow.Content = Loc.Get("upd_btn");
		}

		TxtPlaceholder.Text = Loc.Get("listening_placeholder");
		if (_trayIcon != null)
		{
			RebuildTrayMenu();
		}
	}

	private void BtnLangPill_Click(object sender, RoutedEventArgs e)
	{
		System.Windows.Controls.ContextMenu cm = new System.Windows.Controls.ContextMenu
		{
			Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(14, 17, 23)),
			BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(64, 255, 255, 255)),
			Foreground = System.Windows.Media.Brushes.White
		};

		void AddPair(string labelKey, string srcIso, string tgtIso)
		{
			bool active = _cfg.SourceIso.Equals(srcIso, StringComparison.OrdinalIgnoreCase) &&
			              _cfg.TargetIso.Equals(tgtIso, StringComparison.OrdinalIgnoreCase);
			System.Windows.Controls.MenuItem mi = new System.Windows.Controls.MenuItem
			{
				Header = (active ? "●  " : "    ") + Loc.Get(labelKey),
				Foreground = active ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248)) : System.Windows.Media.Brushes.White,
				Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(14, 17, 23))
			};
			mi.Click += (_, _) =>
			{
				if (!active)
				{
					_cfg.SourceIso = srcIso;
					_cfg.TargetIso = tgtIso;
					_cfg.Save();
					ApplyVisualSettings();
					StartPipeline();
				}
			};
			cm.Items.Add(mi);
		}

		AddPair("quick_auto_tr", "auto", "tr");
		AddPair("quick_fr_tr", "fr", "tr");
		AddPair("quick_en_tr", "en", "tr");
		AddPair("quick_de_tr", "de", "tr");
		AddPair("quick_es_tr", "es", "tr");
		AddPair("quick_tr_fr", "tr", "fr");
		AddPair("quick_tr_en", "tr", "en");
		AddPair("quick_fr_en", "fr", "en");
		AddPair("quick_en_fr", "en", "fr");

		if (_cfg.SourceIso is not ("auto" or "en" or ""))
		{
			cm.Items.Add(new Separator());
			System.Windows.Controls.MenuItem enMixItem = new System.Windows.Controls.MenuItem
			{
				Header = (_cfg.AllowEnglishMixing ? "●  " : "    ") + Loc.Get("universal_en_note"),
				Foreground = _cfg.AllowEnglishMixing ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(163, 230, 53)) : System.Windows.Media.Brushes.White,
				Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(14, 17, 23))
			};
			enMixItem.Click += (_, _) =>
			{
				_cfg.AllowEnglishMixing = !_cfg.AllowEnglishMixing;
				_cfg.Save();
				ApplyVisualSettings();
				StartPipeline();
			};
			cm.Items.Add(enMixItem);
		}

		cm.Items.Add(new Separator());

		System.Windows.Controls.MenuItem uiMenu = new System.Windows.Controls.MenuItem
		{
			Header = "    " + Loc.Get("lbl_menu_lang") + " (EN / TR / FR)",
			Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(203, 213, 225)),
			Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(10, 12, 16))
		};
		AddUiLangToSubmenu(uiMenu, "English", "en");
		AddUiLangToSubmenu(uiMenu, "Türkçe", "tr");
		AddUiLangToSubmenu(uiMenu, "Français", "fr");
		cm.Items.Add(uiMenu);

		System.Windows.Controls.MenuItem settingsItem = new System.Windows.Controls.MenuItem
		{
			Header = "    " + Loc.Get("quick_open_settings"),
			Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184)),
			Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(14, 17, 23))
		};
		settingsItem.Click += (_, _) => BtnSettings_Click(this, new RoutedEventArgs());
		cm.Items.Add(settingsItem);

		cm.PlacementTarget = BtnLangPill;
		cm.Placement = PlacementMode.Bottom;
		cm.IsOpen = true;
	}

	private void AddUiLangToSubmenu(System.Windows.Controls.MenuItem parent, string label, string uiCode)
	{
		bool active = Loc.Current == uiCode;
		System.Windows.Controls.MenuItem mi = new System.Windows.Controls.MenuItem
		{
			Header = (active ? "●  " : "    ") + label,
			Foreground = active ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(52, 211, 153)) : System.Windows.Media.Brushes.White,
			Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(14, 17, 23))
		};
		mi.Click += (_, _) =>
		{
			_cfg.UiLanguage = uiCode;
			Loc.Current = uiCode;
			_cfg.Save();
			ApplyLocalization();
			SetStatus(EngineShortLabel() + " · " + SourceShortLabel(), isErr: false);
		};
		parent.Items.Add(mi);
	}

	private void BtnAudioPill_Click(object sender, RoutedEventArgs e)
	{
		ContextMenu cm = new ContextMenu
		{
			Background = new SolidColorBrush(Color.FromRgb(14, 17, 23)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(64, 255, 255, 255)),
			Foreground = Brushes.White
		};
		foreach (AudioSourceOption opt in AudioCapture.ListSources().Take(12))
		{
			bool active = _cfg.AudioSourceId.Equals(opt.Id, StringComparison.OrdinalIgnoreCase);
			MenuItem mi = new MenuItem
			{
				Header = (active ? "●  " : "    ") + opt.DisplayName,
				Foreground = active ? StatusOkBrush : Brushes.White,
				Background = new SolidColorBrush(Color.FromRgb(14, 17, 23))
			};
			mi.Click += (_, _) =>
			{
				if (!active)
				{
					_cfg.AudioSourceId = opt.Id;
					_cfg.Save();
					ApplyVisualSettings();
					StartPipeline();
				}
			};
			cm.Items.Add(mi);
		}
		if (!_cfg.AudioSourceId.Equals("mic:default", StringComparison.OrdinalIgnoreCase))
		{
			cm.Items.Add(new Separator());
			MenuItem dualMi = new MenuItem
			{
				Header = (_cfg.IncludeMic ? "●  " : "    ") + Loc.Get("chk_dual_mic"),
				Foreground = _cfg.IncludeMic ? new SolidColorBrush(Color.FromRgb(163, 230, 53)) : Brushes.White,
				Background = new SolidColorBrush(Color.FromRgb(14, 17, 23))
			};
			dualMi.Click += (_, _) =>
			{
				_cfg.IncludeMic = !_cfg.IncludeMic;
				_cfg.Save();
				ApplyVisualSettings();
				StartPipeline();
			};
			cm.Items.Add(dualMi);
		}
		cm.PlacementTarget = BtnAudioPill;
		cm.Placement = PlacementMode.Bottom;
		cm.IsOpen = true;
	}

	private void BtnMore_Click(object sender, RoutedEventArgs e)
	{
		ContextMenu cm = new ContextMenu
		{
			Background = new SolidColorBrush(Color.FromRgb(14, 17, 23)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(64, 255, 255, 255)),
			Foreground = Brushes.White
		};
		MenuItem AddItem(string header, Action click)
		{
			MenuItem mi = new MenuItem { Header = header, Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(14, 17, 23)) };
			mi.Click += (_, _) => click();
			cm.Items.Add(mi);
			return mi;
		}
		AddItem((_cfg.ShowOriginal ? "●  " : "    ") + Loc.Get("chk_show_orig"), () =>
		{
			_cfg.ShowOriginal = !_cfg.ShowOriginal;
			_cfg.Save();
			ApplyVisualSettings();
		});
		AddItem((!_cfg.OriginalOnTop ? "●  " : "    ") + Loc.Get("lbl_line_order"), () =>
		{
			_cfg.OriginalOnTop = !_cfg.OriginalOnTop;
			_cfg.Save();
			ApplyVisualSettings();
		});
		AddItem("    " + Loc.Get("tip_font_up") + " (A+)", () => BtnFontUp_Click(sender, e));
		AddItem("    " + Loc.Get("tip_font_down") + " (A-)", () => BtnFontDown_Click(sender, e));
		cm.Items.Add(new Separator());
		MenuItem themeMenu = new MenuItem
		{
			Header = "    " + Loc.Get("lbl_theme_preset"),
			Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
			Background = new SolidColorBrush(Color.FromRgb(10, 12, 16))
		};
		foreach (var (id, key) in new[] { ("Carbon", "theme_carbon"), ("CinemaGlass", "theme_cinema"), ("HighContrast", "theme_contrast"), ("Frost", "theme_frost") })
		{
			bool active = _cfg.ThemePreset == id;
			MenuItem t = new MenuItem
			{
				Header = (active ? "●  " : "    ") + Loc.Get(key),
				Foreground = active ? new SolidColorBrush(Color.FromRgb(56, 189, 248)) : Brushes.White,
				Background = new SolidColorBrush(Color.FromRgb(14, 17, 23))
			};
			t.Click += (_, _) => { _cfg.ThemePreset = id; _cfg.Save(); ApplyVisualSettings(); };
			themeMenu.Items.Add(t);
		}
		cm.Items.Add(themeMenu);
		MenuItem presetMenu = new MenuItem
		{
			Header = "    " + Loc.Get("preset_menu"),
			Foreground = new SolidColorBrush(Color.FromRgb(163, 230, 53)),
			Background = new SolidColorBrush(Color.FromRgb(10, 12, 16))
		};
		MenuItem MakePreset(string key, Action apply)
		{
			MenuItem p = new MenuItem { Header = "    " + Loc.Get(key), Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(14, 17, 23)) };
			p.Click += (_, _) => { apply(); _cfg.Save(); ApplyVisualSettings(); StartPipeline(); };
			return p;
		}
		presetMenu.Items.Add(MakePreset("preset_gaming", () =>
		{
			_cfg.DisplayMode = "Clean"; _cfg.ThemePreset = "CinemaGlass"; _cfg.FocusVocals = true;
			_cfg.IncludeMic = false; _cfg.EnableGlassBlur = true; _cfg.EnableSentenceStitching = true;
		}));
		presetMenu.Items.Add(MakePreset("preset_media", () =>
		{
			_cfg.DisplayMode = "Compact"; _cfg.ThemePreset = "Carbon"; _cfg.FocusVocals = false;
			_cfg.IncludeMic = false; _cfg.EnableGlassBlur = true; _cfg.EnableSentenceStitching = true;
		}));
		presetMenu.Items.Add(MakePreset("preset_meeting", () =>
		{
			_cfg.DisplayMode = "Feed"; _cfg.ThemePreset = "Carbon"; _cfg.FocusVocals = false;
			_cfg.IncludeMic = true; _cfg.EnableGlassBlur = true; _cfg.EnableSentenceStitching = true;
			if (!_isHistoryOpen) BtnToggleHistory_Click(this, new RoutedEventArgs());
		}));
		cm.Items.Add(presetMenu);
		AddItem((_cfg.CleanNoBox ? "●  " : "    ") + Loc.Get("chk_clean_nobox"), () =>
		{
			_cfg.CleanNoBox = !_cfg.CleanNoBox;
			_cfg.Save();
			ApplyVisualSettings();
		});
		AddItem((_cfg.HideFromCapture ? "●  " : "    ") + Loc.Get("chk_hide_capture"), () =>
		{
			_cfg.HideFromCapture = !_cfg.HideFromCapture;
			_cfg.Save();
			Win32Helper.SetCaptureExcluded(this, _cfg.HideFromCapture);
			ShowBriefToast(Loc.Get(_cfg.HideFromCapture ? "toast_capture_hidden" : "toast_capture_visible"));
		});
		AddItem((_cfg.EnableGlassBlur ? "●  " : "    ") + Loc.Get("lbl_glass_blur"), () =>
		{
			_cfg.EnableGlassBlur = !_cfg.EnableGlassBlur;
			_cfg.Save();
			ApplyVisualSettings();
		});
		AddItem((_cfg.EnableSentenceStitching ? "●  " : "    ") + Loc.Get("lbl_sentence_stitch"), () =>
		{
			_cfg.EnableSentenceStitching = !_cfg.EnableSentenceStitching;
			_cfg.Save();
		});
		cm.Items.Add(new Separator());
		AddItem("    " + Loc.Get("tip_settings"), () => BtnSettings_Click(this, new RoutedEventArgs()));
		AddItem("    " + Loc.Get("tip_minimize"), () => Hide());
		cm.PlacementTarget = BtnMore;
		cm.Placement = PlacementMode.Bottom;
		cm.IsOpen = true;
	}

	private void BtnDisplayMode_Click(object sender, RoutedEventArgs e)
	{
		_cfg.DisplayMode = _cfg.DisplayMode switch
		{
			"Feed" => "Cinema",
			"Cinema" => "Compact",
			"Compact" => "Clean",
			_ => "Feed"
		};
		_cfg.Save();
		ApplyVisualSettings();
		try
		{
			OuterRim.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.76, 1.0, Motion.Quick) { EasingFunction = Motion.EaseOut });
		}
		catch { }
		if (_cfg.DisplayMode is "Cinema" or "Clean" && !_mouseInside && !_isHistoryOpen && !_isReplyOpen && !_isPaused && !_hasError && !TunePopup.IsOpen)
			AnimateHeaderOpacity(0.0);
		else
			AnimateHeaderOpacity(1.0);
	}

	private void BtnCopyLast_Click(object sender, RoutedEventArgs e) => CopyLatestTranslation();

	private void CopyLatestTranslation()
	{
		for (int i = _history.Count - 1; i >= 0; i--)
		{
			string txt = !string.IsNullOrWhiteSpace(_history[i].TranslatedText) ? _history[i].TranslatedText : _history[i].OriginalText;
			if (!string.IsNullOrWhiteSpace(txt))
			{
				CopyTextWithToast(txt);
				return;
			}
		}
	}

	private void BtnTune_Click(object sender, RoutedEventArgs e)
	{
		if (BtnTune.IsChecked == true)
		{
			if (_isCompactCollapsed) SetCompactCollapsed(false, animate: true);
			_updatingQuickTune = true;
			SldQuickFont.Value = _cfg.FontSize;
			TxtQuickFontVal.Text = $"{_cfg.FontSize} px";
			SldQuickOpacity.Value = _cfg.OpacityPct;
			TxtQuickOpacityVal.Text = $"{_cfg.OpacityPct}%";
			RbQuickSmall.IsEnabled = LocalWhisperService.IsSmallModelDownloaded;
			RbQuickTurbo.IsEnabled = LocalWhisperService.IsTurboModelDownloaded;
			RbQuickBase.IsChecked = _cfg.LocalModelTier == "base";
			RbQuickSmall.IsChecked = _cfg.LocalModelTier == "small" && RbQuickSmall.IsEnabled;
			RbQuickTurbo.IsChecked = _cfg.LocalModelTier == "turbo" && RbQuickTurbo.IsEnabled;
			if (RbQuickSmall.IsChecked != true && RbQuickTurbo.IsChecked != true) RbQuickBase.IsChecked = true;
			ChkQuickEco.IsChecked = _cfg.EcoMode;
			ChkQuickEn.IsChecked = _cfg.AllowEnglishMixing;
			QuickEnRow.Visibility = _cfg.SourceIso is "auto" or "en" or "" ? Visibility.Collapsed : Visibility.Visible;
			_updatingQuickTune = false;
			TunePopup.IsOpen = true;
			AnimateHeaderOpacity(1.0);
		}
		else
		{
			TunePopup.IsOpen = false;
		}
	}

	private void TunePopup_Closed(object? sender, EventArgs e)
	{
		BtnTune.IsChecked = false;
		if (!_mouseInside && !_isHistoryOpen && !_isReplyOpen && !_isPaused && !_hasError)
		{
			if (_cfg.DisplayMode == "Clean") HeaderChrome.Background = TransparentBrush;
			AnimateHeaderOpacity(_cfg.DisplayMode is "Cinema" or "Clean" ? 0.0 : 0.24);
		}
	}

	private void QuickTuneSliders_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
	{
		if (_updatingQuickTune || _cfg == null) return;
		_cfg.FontSize = (int)Math.Round(SldQuickFont.Value);
		_cfg.OpacityPct = (int)Math.Round(SldQuickOpacity.Value);
		TxtQuickFontVal.Text = $"{_cfg.FontSize} px";
		TxtQuickOpacityVal.Text = $"{_cfg.OpacityPct}%";
		_cfg.Save();
		ApplyVisualSettings();
	}

	private void QuickModel_Click(object sender, RoutedEventArgs e)
	{
		if (_updatingQuickTune) return;
		string tier = RbQuickTurbo.IsChecked == true ? "turbo" : RbQuickSmall.IsChecked == true ? "small" : "base";
		if (_cfg.LocalModelTier == tier) return;
		_cfg.LocalModelTier = tier;
		_cfg.UseSmallWhisperModel = tier == "small";
		_cfg.Save();
		StartPipeline();
	}

	private void QuickEco_Click(object sender, RoutedEventArgs e)
	{
		if (_updatingQuickTune) return;
		_cfg.EcoMode = ChkQuickEco.IsChecked == true;
		_cfg.Save();
		StartPipeline();
	}

	private void QuickEn_Click(object sender, RoutedEventArgs e)
	{
		if (_updatingQuickTune) return;
		_cfg.AllowEnglishMixing = ChkQuickEn.IsChecked == true;
		_cfg.Save();
		ApplyVisualSettings();
		StartPipeline();
	}

	private string SourceShortLabel()
	{
		string baseLabel;
		if (_cfg.AudioSourceId.Equals("mic:default", StringComparison.OrdinalIgnoreCase)) baseLabel = Loc.Get("src_mic");
		else if (_cfg.AudioSourceId.StartsWith("proc:", StringComparison.OrdinalIgnoreCase))
		{
			string proc = _cfg.AudioSourceId.Substring("proc:".Length);
			if (proc.Equals("RobloxPlayerBeta", StringComparison.OrdinalIgnoreCase)) baseLabel = "Roblox";
			else if (proc.Equals("discord_media", StringComparison.OrdinalIgnoreCase)) baseLabel = "Discord Voice";
			else baseLabel = proc;
		}
		else if (_cfg.AudioSourceId=="primary" || _audio.RouteState=="fallback") baseLabel = Loc.Get("primary");
		else if (_cfg.AudioSourceId.StartsWith("device:")) baseLabel = _audio.DeviceName ?? Loc.Get("src_system");
		else baseLabel = Loc.Get("src_system");

		if (_cfg.IncludeMic && !_cfg.AudioSourceId.Equals("mic:default", StringComparison.OrdinalIgnoreCase))
			return baseLabel + " " + Loc.Get("src_dual_tag");
		return baseLabel;
	}

	private int MapUnifiedUttId(bool isMic, int rawId)
	{
		var key = (isMic, rawId);
		if (_unifiedUttMap.TryGetValue(key, out int existing)) return existing;
		int id = ++_unifiedUttSeq;
		_unifiedUttMap[key] = id;
		if (_unifiedUttMap.Count > 500)
		{
			foreach (var old in _unifiedUttMap.OrderBy(kv => kv.Value).Take(200).ToList())
				_unifiedUttMap.Remove(old.Key);
		}
		return id;
	}

	private void StopMicPipeline()
	{
		try { _micEngine?.Stop(); } catch { }
		try { _micEngine?.Dispose(); } catch { }
		_micEngine = null;
		try { _micAudio?.Dispose(); } catch { }
		_micAudio = null;
	}

	private void StartMicPipeline(int session)
	{
		StopMicPipeline();
		if (!_cfg.IncludeMic || _cfg.AudioSourceId.Equals("mic:default", StringComparison.OrdinalIgnoreCase)) return;
		try
		{
			var micAudio = new AudioCapture { FocusVocals = false, WhisperBoost = _cfg.WhisperBoost };
			var micEngine = new TranslationEngine(_translator);
			_micAudio = micAudio;
			_micEngine = micEngine;
			string replyTarget = ResolveReplyTargetIso();
			var micCfg = new AppSettings
			{
				UiLanguage = _cfg.UiLanguage,
				SourceIso = _cfg.TargetIso,
				TargetIso = replyTarget,
				CustomNames = _cfg.CustomNames,
				EngineName = _cfg.EngineName,
				DeepgramKeyOrUrl = _cfg.DeepgramKeyOrUrl,
				SonioxKey = _cfg.SonioxKey,
				GroqKey = _cfg.GroqKey,
				GeminiKey = _cfg.GeminiKey,
				DeepLKey = _cfg.DeepLKey,
				AudioSourceId = "mic:default",
				WhisperBoost = _cfg.WhisperBoost,
				NaturalColloquial = _cfg.NaturalColloquial,
				UseSmallWhisperModel = _cfg.UseSmallWhisperModel,
				LocalModelTier = _cfg.LocalModelTier,
				EnableGpuAcceleration = _cfg.EnableGpuAcceleration,
				EcoMode = _cfg.EcoMode,
				OfflineTranslation = _cfg.OfflineTranslation,
				EnableSentenceStitching = _cfg.EnableSentenceStitching
			};
			// Upgraded dual-mic acoustic echo bleed gate (rolling 320ms system envelope + lexical overlap filter)
			micAudio.OnAudioChunk += (native, sr, pcm16k, rms) =>
			{
				long now = Environment.TickCount64;
				float gatedRms = _echoGate.IsLikelyAcousticBleed(rms, now) ? 0f : rms;
				micEngine.PushAudio(native, sr, pcm16k, gatedRms);
			};
			micEngine.OnSubtitle += upd =>
			{
				if (_echoGate.IsLikelyEchoTranscript(upd.OriginalText, Environment.TickCount64)) return;
				Dispatcher.BeginInvoke(() =>
				{
					if (session != _session) return;
					int mappedId = MapUnifiedUttId(isMic: true, upd.UttId);
					SubtitleUpdate youUpd = new SubtitleUpdate
					{
						UttId = mappedId,
						SpeakerId = HistoryRow.YouSpeakerId,
						DetectedLang = string.IsNullOrWhiteSpace(upd.DetectedLang) ? _cfg.TargetIso : upd.DetectedLang,
						OriginalText = upd.OriginalText,
						TranslatedText = upd.TranslatedText,
						IsFinal = upd.IsFinal,
						LatencyMs = upd.LatencyMs
					};
					if (_isPaused && (!youUpd.IsFinal || !_slots.ContainsKey(youUpd.UttId))) return;
					HandleSubtitleUpdate(youUpd);
					if (youUpd.IsFinal && _cfg.AutoSpeakReplies && !string.IsNullOrWhiteSpace(youUpd.TranslatedText))
					{
						_lastReplySpokenText = youUpd.TranslatedText;
						_lastReplySpokenLang = ResolveReplyTargetIso();
						_ = SpeakReplyTextAsync(_lastReplySpokenText, _lastReplySpokenLang);
					}
				});
			};
			int sr = micAudio.Start("mic:default");
			micEngine.Start(micCfg, sr, _isPaused, configureTranslator: false);
		}
		catch
		{
			StopMicPipeline();
		}
	}

	private string EngineShortLabel()
	{
		return _cfg.ResolveEffectiveEngine() switch
		{
			"SonioxRealtime" => "Soniox",
			"GeminiAudio" => "Gemini",
			"GroqWhisper" => "Groq",
			"FreeBuiltIn" => Loc.Get("eng_free") + (_cfg.EnableGpuAcceleration && LocalWhisperService.HasVulkanDriver ? " · GPU" : ""),
			_ => "Nova-3 EU"
		};
	}

	private void StartPipeline()
	{
		try
		{
			// Detach the old destination before the first frame of the new source.
			_engine.Stop();
			StopMicPipeline();
			_echoGate.Reset();
			_unifiedUttMap.Clear();
			_session++;
			_signalStart=_recognized=0;
			_audio.FocusVocals=_cfg.FocusVocals;
			_audio.WhisperBoost=_cfg.WhisperBoost;
			_translator.Configure(_cfg);
			if (SpeechCheck.ConfigurationIssue(_cfg) is string issue) { _audio.Stop(); SetStatus(issue,true); return; }
			int sampleRate = _audio.Start(_cfg.AudioSourceId);
			_engine.Start(_cfg, sampleRate,_isPaused);
			StartMicPipeline(_session);
			SetStatus(EngineShortLabel() + " · " + SourceShortLabel(), isErr: false);
		}
		catch (Exception ex)
		{
			SetStatus(_cfg.AudioSourceId.StartsWith("device:") ? Loc.Get("missing_output") :
				Loc.Get("audio_error_prefix") + ex.GetType().Name, isErr: true);
		}
	}

	private void SetStatus(string msg, bool isErr)
	{
		if (_hasError && !isErr && msg.EndsWith("…")) return;
		_hasError = isErr;
		_lastError = isErr ? msg : "";
		if (msg.Contains("Whisper AI (Built-in)", StringComparison.OrdinalIgnoreCase))
			msg = msg.Replace("Whisper AI (Built-in)", "Whisper · Built-in", StringComparison.OrdinalIgnoreCase);
		else if (msg.Contains("Whisper AI (Dahili)", StringComparison.OrdinalIgnoreCase))
			msg = msg.Replace("Whisper AI (Dahili)", "Whisper · Dahili", StringComparison.OrdinalIgnoreCase);
		else if (msg.Contains("Whisper AI (Intégré)", StringComparison.OrdinalIgnoreCase))
			msg = msg.Replace("Whisper AI (Intégré)", "Whisper · Intégré", StringComparison.OrdinalIgnoreCase);
		if (!isErr && !_isPaused)
		{
			_baseStatusText = msg.Contains('·') ? msg : (msg + " · " + SourceShortLabel());
		}

		if (_isPaused)
		{
			SyncStatusDisplay(Loc.Get("status_paused"));
			StatusDot.Fill = StatusPausedBrush;
			StatusHalo.Fill = StatusPausedHaloBrush;
		}
		else
		{
			SyncStatusDisplay(isErr ? msg : _baseStatusText);
			StatusDot.Fill = isErr ? StatusErrBrush : StatusOkBrush;
			StatusHalo.Fill = isErr ? StatusErrHaloBrush : StatusOkHaloBrush;
		}

		if (isErr)
		{
			AnimateHeaderOpacity(1.0);
		}
	}

	private bool _showHint;
	private long _lastCheck, _signalStart, _recognized;
	private string _lastError="";
	private void UpdateHint()
	{
		long now=Environment.TickCount64;
		if (now-_lastCheck<150) return;
		_lastCheck=now;
		bool signal=_audio.HasSignal;
		if (!signal || _isPaused) _signalStart=0;
		else if (_signalStart==0) _signalStart=now;
		string title=_audio.RouteState switch {
			_ when _isPaused=>"audio_pause",
			"waiting"=>"audio_waiting",
			"unavailable" when _cfg.AudioSourceId.StartsWith("proc:")=>"audio_unavailable",
			"unavailable"=>"missing_output",
			_ when _hasError && signal=>"audio_ok",
			_ when _recognized!=0 && now-_recognized<1800 && !_hasError=>"translating",
			_ when !signal=>_audio.HasFrames?"audio_quiet":"audio_missing",
			_ when now-_signalStart<3500=>"audio_ok",
			_=>"audio_only"
		};
		if (PlaceholderPanel.Visibility!=Visibility.Visible)
		{
			if(!_hasError && !_isPaused)
			{
				string note=title is "waiting" or "audio_waiting" or "audio_unavailable" or "missing_output" ? Loc.Get(title) :
					signal && now-_signalStart>6000 && now-_recognized>6000 ? Loc.Get("audio_only") :
					!signal && now-_recognized>4000 ? Loc.Get("audio_quiet") : "";
				if(note.Length>0) { SyncStatusDisplay(note); _showHint=true; }
				else if(_showHint) { SyncStatusDisplay(_baseStatusText); _showHint=false; }
			}
			return;
		}
		TxtPlaceholder.Text=Loc.Get(title);
		TxtPlaceholder.Foreground=signal && !_isPaused ? StatusOkBrush : System.Windows.Media.Brushes.LightSteelBlue;
		TxtHelp.Text=_isPaused ? "" : _hasError ? (signal ? Loc.Get("audio_link") : Loc.Get("audio_hint")) : title switch {
			"audio_ok"=>Loc.Get("asr_wait"),
			"audio_only" or "audio_quiet" or "audio_missing"=>Loc.Get("audio_hint"),
			"waiting"=>SourceShortLabel(),
			_=>""
		};
	}

	private void UpdateVisualizerAndIdleFade()
	{
		UpdateHint();
		long nowTick = Environment.TickCount64;
		double dt = _lastSpringTick == 0 ? 0.05 : Math.Clamp((nowTick - _lastSpringTick) / 1000.0, 0.008, 0.25);
		_lastSpringTick = nowTick;

		float target = _isPaused ? 0f : _audio.CurrentLevel;
		// Critically damped spring envelope (fast attack, silky organic release)
		_levelSpring.Omega = target > _levelSpring.Value ? 30.0 : 14.0;
		_levelSpring.Target = target;
		float smoothLevel = (float)_levelSpring.Step(dt);
		if (smoothLevel < 0.002f) smoothLevel = 0f;

		bool active = smoothLevel >= 0.025f;
		if (active) _wavePhase += dt * 7.8;

		if (active != _waveWasActive)
		{
			_waveWasActive = active;
			for (int i = 0; i < _waveBars.Length; i++)
				_waveBars[i].Background = active ? WaveLiveBrush : WaveIdleBrushes[i];
		}

		// Delta-gated 7-bar spring-sculpted acoustic waveform (zero idle CPU writes)
		float[] idleRest = { 3.5f, 5.5f, 8.0f, 10.5f, 8.0f, 5.5f, 3.5f };
		for (int i = 0; i < _waveBars.Length; i++)
		{
			float mod = active ? (0.72f + 0.28f * (float)Math.Sin(_wavePhase + i * 0.88)) : 1f;
			double barTarget = active ? Math.Clamp(3.5f + smoothLevel * 10.5f * WaveWeights[i] * mod, 3.5f, 14f) : idleRest[i];
			_barSprings[i].Omega = active ? 34.0 : 16.0;
			_barSprings[i].Target = barTarget;
			float h = (float)_barSprings[i].Step(dt);
			if (MathF.Abs(h - _lastBars[i]) >= 0.02f)
			{
				_lastBars[i] = h;
				_waveBars[i].Height = h;
			}
		}

		// Dual-channel independent microphone live level meter
		if (_micAudio != null && MicMeterPanel.Visibility == Visibility.Visible)
		{
			float micTarget = _isPaused ? 0f : _micAudio.CurrentLevel;
			_micSpring.Omega = micTarget > _micSpring.Value ? 32.0 : 14.0;
			_micSpring.Target = micTarget;
			float mLevel = (float)_micSpring.Step(dt);
			float[] micWeights = { 0.65f, 1.0f, 0.65f };
			for (int i = 0; i < _micBars.Length; i++)
			{
				float mh = Math.Clamp(3f + mLevel * 10.5f * micWeights[i], 3f, 13.5f);
				if (MathF.Abs(mh - _lastMicBars[i]) >= 0.04f)
				{
					_lastMicBars[i] = mh;
					_micBars[i].Height = mh;
				}
			}
		}

		// Gently restore top specular crest to calm platinum after 4s of silence
		if (_crestTinted && nowTick - _lastCrestTick > 4000)
		{
			_crestTinted = false;
			TopSpecularLine.Background = (Brush)FindResource("TopSpecularHighlightBrush");
		}

		if (_cfg.DisplayMode == "Compact" && IsLoaded)
		{
			long now = Environment.TickCount64;
			bool shouldCollapse = !_mouseInside && !_isHistoryOpen && !_isReplyOpen && !_hasError && !_isPaused && !_isLocked && !TunePopup.IsOpen &&
				(_recognized == 0 || now - _recognized > 4500);
			if (shouldCollapse != _isCompactCollapsed)
			{
				SetCompactCollapsed(shouldCollapse, animate: true);
				if (shouldCollapse && !_hasError && !_isPaused)
					SyncStatusDisplay(Loc.Get("compact_idle"));
				else if (!shouldCollapse && !_hasError && !_isPaused && TxtStatus.Text == Loc.Get("compact_idle"))
					SyncStatusDisplay(_baseStatusText);
			}
		}
	}

	private void HandleSubtitleUpdate(SubtitleUpdate upd)
	{
		if (upd.UttId <= _clearedThrough) return;
		if (_hasError && TxtStatus.Text == Loc.Get("mt_error") && upd.TranslatedText.Length>0)
			SetStatus(_baseStatusText,false);


		if (string.IsNullOrWhiteSpace(upd.OriginalText) && string.IsNullOrWhiteSpace(upd.TranslatedText))
		{
			return;
		}

		_recognized=Environment.TickCount64;
		if (_isCompactCollapsed) SetCompactCollapsed(false, animate: true);
		if (upd.SpeakerId >= 0 && !string.IsNullOrWhiteSpace(upd.SpeakerName) && !_speakerNames.ContainsKey(upd.SpeakerId))
			_speakerNames[upd.SpeakerId] = upd.SpeakerName;
		if (!_slots.TryGetValue(upd.UttId, out UtteranceSlot? slot))
		{
			slot = new UtteranceSlot { UttId = upd.UttId };
			_slots[upd.UttId] = slot;
			if (_slots.Count > 240)
			{
				int oldestKey = _slots.Keys.Min();
				_slots.Remove(oldestKey);
			}
		}

		if (slot.IsFinal && !upd.IsFinal) return;
		bool bundled=_cfg.ResolveEffectiveEngine()=="SonioxRealtime";
		bool staleTranslation = !bundled && !upd.IsFinal && upd.TranslatedText.Length > 0 &&
			slot.OriginalText.Length > 0 && slot.OriginalText != upd.OriginalText;
		if (staleTranslation && !TranslationEngine.CanExtend(upd.OriginalText,slot.OriginalText)) return;
		if (upd.SpeakerId >= 0 || upd.SpeakerId == HistoryRow.YouSpeakerId) slot.SpeakerId = upd.SpeakerId;
		if (!string.IsNullOrWhiteSpace(upd.MetaTag) &&
		    !upd.MetaTag.Equals("LIVE", StringComparison.OrdinalIgnoreCase) &&
		    !upd.MetaTag.Equals(Loc.Get("tag_live"), StringComparison.OrdinalIgnoreCase))
		{
			slot.MetaTag = upd.MetaTag;
		}
		else if (string.IsNullOrWhiteSpace(slot.MetaTag))
		{
			slot.MetaTag = upd.MetaTag;
		}
		if (!staleTranslation && !string.IsNullOrWhiteSpace(upd.OriginalText) && slot.OriginalText!=upd.OriginalText)
		{
			slot.OriginalText=upd.OriginalText;
			slot.TextSeenAt=Environment.TickCount64;
			slot.FirstTranslationMs=null;
			if(!_hasError && !_isPaused && upd.UttId>=_activeUttId) SyncStatusDisplay(_baseStatusText);
		}
		if (!string.IsNullOrWhiteSpace(upd.TranslatedText))
		{
			if (!staleTranslation && !bundled && upd.UttId>=_activeUttId && !_isPaused && !_hasError)
			{
				slot.FirstTranslationMs??=slot.TextSeenAt==0 || _cfg.ResolveEffectiveEngine()=="GeminiAudio"
					? upd.LatencyMs : (int)Math.Max(0,Environment.TickCount64-slot.TextSeenAt);
				var ms=slot.FirstTranslationMs.Value;
				string measured=ms<1?"<1":ms.ToString();
				_showHint=false;
				SyncStatusDisplay($"{_baseStatusText} · {measured} ms");
			}
			slot.TranslatedSource = upd.OriginalText;
			slot.TranslatedText = upd.TranslatedText;
		}
		else if (!bundled && slot.TranslatedSource != slot.OriginalText && (upd.IsFinal ||
			(slot.TranslatedSource.Length>0 && !TranslationEngine.CanExtend(slot.TranslatedSource,slot.OriginalText))))
		{
			// A failed correction must never leave the old translation attached to new words.
			slot.TranslatedText = _cfg.ShowOriginal ? "" : slot.OriginalText;
			slot.TranslatedSource="";
			if (slot.HistoryRef != null) slot.HistoryRef.TranslatedText=slot.TranslatedText;
		}
		if (upd.IsFinal) {
			slot.IsFinal = true;
			if (!_cfg.ShowOriginal && slot.TranslatedText.Length==0) slot.TranslatedText=slot.OriginalText;
		}

		// Never flash an empty bubble if ShowOriginal is off and translation hasn't returned yet (~120ms)
		if (!_cfg.ShowOriginal && string.IsNullOrWhiteSpace(slot.TranslatedText) && slot.HistoryRef == null)
		{
			return;
		}

		// When a newer utterance arrives, mark the previous active row as settled (it STAYS visible right above!)
		if (upd.UttId > _activeUttId)
		{
			if (_activeUttId >= 0 && _slots.TryGetValue(_activeUttId, out UtteranceSlot? prevSlot) && prevSlot.HistoryRef != null)
			{
				prevSlot.HistoryRef.IsActive = false;
			}
			_activeUttId = upd.UttId;
		}

		EnsureHistoryRow(slot, isActive: slot.UttId == _activeUttId);
		TintTopCrestForSpeaker(slot.SpeakerId);

		if (_history.Count > 0 && FeedScroll.Visibility != Visibility.Visible)
		{
			PlaceholderPanel.Visibility = Visibility.Collapsed;
			FeedScroll.Visibility = Visibility.Visible;
		}

		if (!_userScrolledUp)
		{
			FeedScroll.ScrollToEnd();
			Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
			{
				if (!_userScrolledUp) FeedScroll.ScrollToEnd();
			});
			BtnJumpLatest.Visibility = Visibility.Collapsed;
		}
		else
		{
			BtnJumpLatest.Visibility = Visibility.Visible;
		}
	}

	private void FeedScroll_ScrollChanged(object sender, ScrollChangedEventArgs e)
	{
		if (FeedScroll.Visibility != Visibility.Visible || FeedScroll.ScrollableHeight <= 12.0)
		{
			_userScrolledUp = false;
			BtnJumpLatest.Visibility = Visibility.Collapsed;
			return;
		}
		// Only treat scroll position changes as manual user scrolling when layout extent did not just grow!
		if (Math.Abs(e.ExtentHeightChange) < 0.5)
		{
			bool nearBottom = FeedScroll.VerticalOffset >= (FeedScroll.ScrollableHeight - 24.0);
			_userScrolledUp = !nearBottom;
		}
		else if (!_userScrolledUp)
		{
			FeedScroll.ScrollToEnd();
		}
		BtnJumpLatest.Visibility = _userScrolledUp ? Visibility.Visible : Visibility.Collapsed;
	}

	private void BtnJumpLatest_Click(object sender, RoutedEventArgs e)
	{
		_userScrolledUp = false;
		FeedScroll.ScrollToEnd();
		BtnJumpLatest.Visibility = Visibility.Collapsed;
	}

	private string FormatMetaTag(int speakerId, string rawMeta)
	{
		if (speakerId == HistoryRow.YouSpeakerId)
		{
			int dot = rawMeta.IndexOf('·');
			return dot >= 0 ? $"{Loc.Get("speaker_you")} {rawMeta[dot..]}" : Loc.Get("speaker_you");
		}
		if (speakerId >= 0 && _speakerNames.TryGetValue(speakerId, out string? custom) && !string.IsNullOrWhiteSpace(custom))
		{
			int dot = rawMeta.IndexOf('·');
			return dot >= 0 ? $"{custom} {rawMeta[dot..]}" : custom;
		}
		return rawMeta;
	}

	private void EnsureHistoryRow(UtteranceSlot slot, bool isActive)
	{
		string displayMeta = FormatMetaTag(slot.SpeakerId, slot.MetaTag);
		if (slot.HistoryRef != null)
		{
			slot.HistoryRef.SpeakerId = slot.SpeakerId;
			slot.HistoryRef.MetaTag = displayMeta;
			slot.HistoryRef.IsFinal = slot.IsFinal;
			slot.HistoryRef.IsActive = isActive;
			slot.HistoryRef.OriginalOnTop = _cfg.OriginalOnTop;
			slot.HistoryRef.IsCinemaMode = _cfg.DisplayMode == "Cinema";
			slot.HistoryRef.IsCleanMode = _cfg.DisplayMode == "Clean";
			slot.HistoryRef.CleanNoBox = _cfg.CleanNoBox;
			slot.HistoryRef.ThemePreset = _cfg.ThemePreset;
			if (_cfg.DisplayMode is not ("Cinema" or "Clean")) slot.HistoryRef.ShowWhenInactive = _cfg.ShowPreviousLine;
			if (!string.IsNullOrWhiteSpace(slot.OriginalText)) slot.HistoryRef.OriginalText = slot.OriginalText;
			if (!string.IsNullOrWhiteSpace(slot.TranslatedText)) slot.HistoryRef.TranslatedText = slot.TranslatedText;
			return;
		}

		HistoryRow row = new HistoryRow
		{
			UttId = slot.UttId,
			SpeakerId = slot.SpeakerId,
			TimeStr = DateTime.Now.ToString("HH:mm:ss"),
			MetaTag = displayMeta,
			OriginalText = slot.OriginalText,
			TranslatedText = slot.TranslatedText,
			IsFinal = slot.IsFinal,
			IsActive = isActive,
			ShowOriginal = _cfg.ShowOriginal,
			OriginalOnTop = _cfg.OriginalOnTop,
			IsCinemaMode = _cfg.DisplayMode == "Cinema",
			IsCleanMode = _cfg.DisplayMode == "Clean",
			CleanNoBox = _cfg.CleanNoBox,
			ThemePreset = _cfg.ThemePreset,
			ShowWhenInactive = _cfg.ShowPreviousLine,
			FontSize = _cfg.FontSize
		};
		slot.HistoryRef = row;
		int index=_history.Count;
		while (index>0 && _history[index-1].UttId > row.UttId) index--;
		_history.Insert(index,row);

		while (_history.Count > 200)
		{
			_history.RemoveAt(0);
		}
		if (_cfg.DisplayMode is "Cinema" or "Clean") ApplyCinemaVisibility();
		UpdateHistoryAgeRanks();

		TxtHistoryCount.Text = $"· {_history.Count} {Loc.Get("history_unit")}";
	}

	private void SpeakerPill_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
	{
		e.Handled = true;
		if (_isLocked || sender is not FrameworkElement fe || fe.DataContext is not HistoryRow row || row.SpeakerId < 0) return;
		_renamingSpeakerId = row.SpeakerId;
		TxtSpeakerRename.Text = _speakerNames.TryGetValue(row.SpeakerId, out string? existing) ? existing : $"S{row.SpeakerId + 1}";
		SpeakerRenamePopup.PlacementTarget = fe;
		SpeakerRenamePopup.IsOpen = true;
		TxtSpeakerRename.Focus();
		TxtSpeakerRename.SelectAll();
	}

	private void TxtSpeakerRename_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Enter) { SaveSpeakerRename(); e.Handled = true; }
		else if (e.Key == Key.Escape) { SpeakerRenamePopup.IsOpen = false; e.Handled = true; }
	}

	private void BtnSpeakerRenameSave_Click(object sender, RoutedEventArgs e) => SaveSpeakerRename();

	private void SaveSpeakerRename()
	{
		SpeakerRenamePopup.IsOpen = false;
		if (_renamingSpeakerId < 0) return;
		string name = (TxtSpeakerRename.Text ?? "").Trim();
		if (name.Length > 20) name = name[..20];
		if (name.Length == 0) _speakerNames.Remove(_renamingSpeakerId);
		else _speakerNames[_renamingSpeakerId] = name;
		_engine.RememberSpeakerName(_renamingSpeakerId, name);
		foreach (HistoryRow r in _history.Where(x => x.SpeakerId == _renamingSpeakerId))
		{
			string baseMeta = _slots.TryGetValue(r.UttId, out var slot) ? slot.MetaTag : r.MetaTag;
			int dot = baseMeta.IndexOf('·');
			string langSuffix = dot >= 0 ? " " + baseMeta[dot..] : "";
			r.MetaTag = (name.Length > 0 ? name : $"S{_renamingSpeakerId + 1}") + langSuffix;
		}
		if (name.Length > 0) ShowBriefToast(Loc.Get("speaker_saved_toast"));
		_renamingSpeakerId = -1;
	}

	private void TintTopCrestForSpeaker(int speakerId)
	{
		if (_cfg.DisplayMode == "Clean" || _cfg.ThemePreset == "HighContrast") return;
		Color c = speakerId == HistoryRow.YouSpeakerId
			? Color.FromRgb(163, 230, 53)
			: HistoryRow.GetSpeakerColor(speakerId);
		var grad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
		grad.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 0));
		grad.GradientStops.Add(new GradientStop(Color.FromArgb(165, c.R, c.G, c.B), 0.32));
		grad.GradientStops.Add(new GradientStop(Color.FromArgb(225, c.R, c.G, c.B), 0.50));
		grad.GradientStops.Add(new GradientStop(Color.FromArgb(165, c.R, c.G, c.B), 0.68));
		grad.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
		grad.Freeze();
		TopSpecularLine.Background = grad;
		_lastCrestTick = Environment.TickCount64;
		_crestTinted = true;
	}

	private async void ShowBriefToast(string label)
	{
		try
		{
			int seq = ++_toastSeq;
			TxtFloatingToast.Text = label;
			FloatingToast.Visibility = Visibility.Visible;
			FloatingToast.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, Motion.Quick) { EasingFunction = Motion.EaseOut });
			ToastSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-6.0, 0.0, Motion.Quick) { EasingFunction = Motion.EaseOut });
			await System.Threading.Tasks.Task.Delay(1350);
			if (seq != _toastSeq) return;
			var fadeOut = new DoubleAnimation(0.0, Motion.Quick) { EasingFunction = Motion.EaseIn };
			fadeOut.Completed += (_, _) => { if (seq == _toastSeq) FloatingToast.Visibility = Visibility.Collapsed; };
			FloatingToast.BeginAnimation(UIElement.OpacityProperty, fadeOut);
			ToastSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-4.0, Motion.Quick) { EasingFunction = Motion.EaseIn });
		}
		catch
		{
		}
	}

	private void CopyTextWithToast(string text)
	{
		if (string.IsNullOrWhiteSpace(text)) return;
		try
		{
			Clipboard.SetText(text);
			ShowBriefToast(Loc.Get("row_copied"));
		}
		catch
		{
		}
	}

	private void RowCopy_Click(object sender, RoutedEventArgs e)
	{
		e.Handled = true;
		if (sender is FrameworkElement fe && fe.DataContext is HistoryRow row)
		{
			string txt = !string.IsNullOrWhiteSpace(row.TranslatedText) ? row.TranslatedText : row.OriginalText;
			CopyTextWithToast(txt);
		}
	}

	private void RowSpeak_Click(object sender, RoutedEventArgs e)
	{
		e.Handled = true;
		if (sender is FrameworkElement fe && fe.DataContext is HistoryRow row)
		{
			string txt = !string.IsNullOrWhiteSpace(row.TranslatedText) ? row.TranslatedText : row.OriginalText;
			if (!string.IsNullOrWhiteSpace(txt))
				_ = SpeakReplyTextAsync(txt, _cfg.TargetIso);
		}
	}

	private void SubtitleLine_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
	{
		if (_isLocked || sender is not TextBlock tb || tb.DataContext is not HistoryRow row) return;
		e.Handled = true;
		bool isOriginalLine = (tb.Tag as string == "Top" && row.OriginalOnTop) || (tb.Tag as string == "Bottom" && !row.OriginalOnTop);
		if (isOriginalLine)
		{
			string? word = ExtractWordAtPoint(tb, e.GetPosition(tb));
			if (!string.IsNullOrWhiteSpace(word) && word.Length >= 2)
			{
				OpenWordDictionary(word, row);
				return;
			}
		}
		string copy = !string.IsNullOrWhiteSpace(row.TranslatedText) ? row.TranslatedText : row.OriginalText;
		CopyTextWithToast(copy);
	}

	private static string? ExtractWordAtPoint(TextBlock tb, Point pt)
	{
		try
		{
			string text = tb.Text ?? "";
			if (text.Length == 0) return null;
			var ptr = tb.GetPositionFromPoint(pt, snapToText: true);
			if (ptr == null) return null;
			string before = ptr.GetTextInRun(System.Windows.Documents.LogicalDirection.Backward);
			int idx = Math.Clamp(before.Length, 0, Math.Max(0, text.Length - 1));
			if (!char.IsLetter(text[idx]) && idx > 0 && char.IsLetter(text[idx - 1])) idx--;
			if (!char.IsLetter(text[idx])) return null;
			int start = idx, end = idx;
			while (start > 0 && (char.IsLetter(text[start - 1]) || text[start - 1] is '\'' or '’' or '-')) start--;
			while (end < text.Length - 1 && (char.IsLetter(text[end + 1]) || text[end + 1] is '\'' or '’' or '-')) end++;
			return text.Substring(start, end - start + 1).Trim('\'', '’', '-');
		}
		catch
		{
			return null;
		}
	}

	private async void OpenWordDictionary(string word, HistoryRow row)
	{
		_wordCts?.Cancel();
		_wordCts?.Dispose();
		_wordCts = new System.Threading.CancellationTokenSource(_cfg.OfflineTranslation ? 30000 : 4000);
		var ct = _wordCts.Token;

		string srcLang = "auto";
		int dot = row.MetaTag.IndexOf('·');
		if (dot >= 0)
		{
			string code = row.MetaTag[(dot + 1)..].Trim().ToLowerInvariant();
			if (code.Length == 2) srcLang = code;
		}
		_lastWord = word;
		_lastWordSrc = srcLang;
		_lastWordContext = row.OriginalText;
		_lastWordTrans = "";

		TxtWordOrig.Text = word;
		TxtWordLang.Text = $"{LangOption.ShortFor(srcLang)} → {LangOption.ShortFor(_cfg.TargetIso)}";
		TxtWordTrans.Text = Loc.Get("word_looking_up");
		BtnWordSave.Content = Loc.Get("btn_save_word");
		BtnWordSave.IsEnabled = false;
		WordPopup.IsOpen = true;

		try
		{
			var res = await _translator.TranslateAsync(word, srcLang, _cfg.TargetIso, isFinal: true, ct, srcLang);
			if (ct.IsCancellationRequested) return;
			_lastWordTrans = res.Success ? res.TranslatedText : Loc.Get("mt_error");
			TxtWordTrans.Text = _lastWordTrans;
			BtnWordSave.IsEnabled = res.Success && _lastWordTrans.Length > 0;
		}
		catch
		{
			if (!ct.IsCancellationRequested) TxtWordTrans.Text = Loc.Get("mt_error");
		}
	}

	private void BtnWordSave_Click(object sender, RoutedEventArgs e)
	{
		if (VocabService.AddOrUpdate(_lastWord, _lastWordTrans, _lastWordSrc, _cfg.TargetIso, _lastWordContext))
		{
			BtnWordSave.Content = Loc.Get("word_saved");
			BtnWordSave.IsEnabled = false;
		}
	}

	private void BtnWordCopy_Click(object sender, RoutedEventArgs e)
	{
		if (!string.IsNullOrWhiteSpace(_lastWordTrans)) CopyTextWithToast($"{_lastWord} — {_lastWordTrans}");
		WordPopup.IsOpen = false;
	}

	// Quick-Reply Translator (Two-Way Chat)
	private string ResolveReplyTargetIso()
	{
		string s = (_cfg.SourceIso ?? "auto").Trim().ToLowerInvariant();
		if (s is "en+fr" or "enfr-fast") s = "auto";
		if (s is not ("auto" or "") && !s.Equals(_cfg.TargetIso, StringComparison.OrdinalIgnoreCase)) return s;
		if (!string.IsNullOrWhiteSpace(_lastForeignLang) && !_lastForeignLang.Equals(_cfg.TargetIso, StringComparison.OrdinalIgnoreCase))
			return _lastForeignLang;
		return _cfg.TargetIso == "en" ? "fr" : "en";
	}

	private void UpdateReplyDirectionLabel()
	{
		if (TxtReplyDir == null) return;
		string tgt = ResolveReplyTargetIso();
		TxtReplyDir.Text = $"{LangOption.ShortFor(_cfg.TargetIso)} → {LangOption.ShortFor(tgt)}";
		TxtReplyPlaceholder.Text = string.Format(Loc.Get("reply_placeholder"), Loc.LangName(_cfg.TargetIso));
	}

	private void BtnReplyToggle_Click(object sender, RoutedEventArgs e)
	{
		_isReplyOpen = BtnReplyToggle.IsChecked == true;
		if (_isReplyOpen && _isCompactCollapsed) SetCompactCollapsed(false, animate: false);
		ReplyBar.Visibility = _isReplyOpen ? Visibility.Visible : Visibility.Collapsed;
		BeginAnimation(Window.HeightProperty, null);
		Height = _collapsedHeight + ExtraChromeHeight;
		UpdateReplyDirectionLabel();
		if (_isReplyOpen)
		{
			if (_cfg.DisplayMode == "Clean") HeaderChrome.Background = CleanHoverBarBrush;
			AnimateHeaderOpacity(1.0);
			TxtReplyInput.Focus();
		}
		else if (!_mouseInside && !_isHistoryOpen)
		{
			if (_cfg.DisplayMode == "Clean") HeaderChrome.Background = TransparentBrush;
			AnimateHeaderOpacity(_cfg.DisplayMode is "Cinema" or "Clean" ? 0.0 : 0.24);
		}
	}

	private void TxtReplyInput_TextChanged(object sender, TextChangedEventArgs e)
	{
		TxtReplyPlaceholder.Visibility = string.IsNullOrEmpty(TxtReplyInput.Text) ? Visibility.Visible : Visibility.Collapsed;
	}

	private void TxtReplyInput_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Enter) { e.Handled = true; TranslateQuickReplyAsync(); }
		else if (e.Key == Key.Escape) { BtnReplyToggle.IsChecked = false; BtnReplyToggle_Click(sender, e); }
	}

	private void BtnReplySend_Click(object sender, RoutedEventArgs e) => TranslateQuickReplyAsync(forceSpeak: false);

	private void BtnReplySpeak_Click(object sender, RoutedEventArgs e)
	{
		if (!string.IsNullOrWhiteSpace(TxtReplyInput.Text))
			TranslateQuickReplyAsync(forceSpeak: true);
		else if (!string.IsNullOrWhiteSpace(_lastReplySpokenText))
			_ = SpeakReplyTextAsync(_lastReplySpokenText, _lastReplySpokenLang);
	}

	private async System.Threading.Tasks.Task SpeakReplyTextAsync(string text, string langIso)
	{
		if (string.IsNullOrWhiteSpace(text)) return;
		ShowBriefToast(Loc.Get("tts_speaking"));
		await SpeechTtsService.SpeakAsync(text, langIso, _cfg.TtsOutputDeviceId);
	}

	private async void TranslateQuickReplyAsync(bool forceSpeak = false)
	{
		string input = (TxtReplyInput.Text ?? "").Trim();
		if (input.Length == 0) return;
		string tgt = ResolveReplyTargetIso();
		BtnReplySend.IsEnabled = false;
		try
		{
			using var cts = new System.Threading.CancellationTokenSource(_cfg.OfflineTranslation ? 30000 : 4500);
			var res = await _translator.TranslateAsync(input, _cfg.TargetIso, tgt, isFinal: true, cts.Token, _cfg.TargetIso);
			if (res.Success && !string.IsNullOrWhiteSpace(res.TranslatedText))
			{
				_lastReplySpokenText = res.TranslatedText;
				_lastReplySpokenLang = tgt;
				TxtReplyOutput.Text = res.TranslatedText;
				TxtReplyOutput.Visibility = Visibility.Visible;
				CopyTextWithToast(res.TranslatedText);
				TxtReplyInput.Clear();
				if (forceSpeak || _cfg.AutoSpeakReplies)
					_ = SpeakReplyTextAsync(res.TranslatedText, tgt);
			}
			else
			{
				TxtReplyOutput.Text = Loc.Get("mt_error");
				TxtReplyOutput.Visibility = Visibility.Visible;
			}
		}
		catch
		{
			TxtReplyOutput.Text = Loc.Get("mt_error");
			TxtReplyOutput.Visibility = Visibility.Visible;
		}
		finally
		{
			BtnReplySend.IsEnabled = true;
			TxtReplyInput.Focus();
		}
	}

	// Granola-Style AI Meeting Brief / Summary
	private async void BtnSummarize_Click(object sender, RoutedEventArgs e)
	{
		if (_history.Count == 0)
		{
			TxtSummaryBody.Text = Loc.Get("summary_empty");
			SummaryPanel.Visibility = Visibility.Visible;
			return;
		}
		BtnSummarize.IsEnabled = false;
		TxtSummaryBody.Text = Loc.Get("summary_loading");
		SummaryPanel.Visibility = Visibility.Visible;
		try
		{
			using var cts = new System.Threading.CancellationTokenSource(14000);
			var (summary, _) = await SummaryService.SummarizeAsync(_history.ToList(), _cfg, cts.Token);
			TxtSummaryBody.Text = summary;
		}
		catch
		{
			TxtSummaryBody.Text = SummaryService.BuildLocalBrief(_history.ToList(), _cfg.UiLanguage);
		}
		finally
		{
			BtnSummarize.IsEnabled = true;
		}
	}

	private void BtnCopySummary_Click(object sender, RoutedEventArgs e)
	{
		if (!string.IsNullOrWhiteSpace(TxtSummaryBody.Text))
			CopyTextWithToast(TxtSummaryBody.Text);
	}

	private void BtnCloseSummary_Click(object sender, RoutedEventArgs e)
	{
		SummaryPanel.Visibility = Visibility.Collapsed;
	}

	private void SubtitleRow_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
	{
		if (_isLocked || sender is not FrameworkElement fe || fe.DataContext is not HistoryRow row) return;
		e.Handled = true;
		ContextMenu cm = new ContextMenu
		{
			Background = new SolidColorBrush(Color.FromRgb(14, 17, 23)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(64, 255, 255, 255)),
			Foreground = Brushes.White
		};
		void Add(string label, string text)
		{
			if (string.IsNullOrWhiteSpace(text)) return;
			MenuItem mi = new MenuItem { Header = label, Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(14, 17, 23)) };
			mi.Click += (_, _) => CopyTextWithToast(text);
			cm.Items.Add(mi);
		}
		Add(Loc.Get("copy_tr"), row.TranslatedText);
		Add(Loc.Get("copy_orig"), row.OriginalText);
		Add(Loc.Get("copy_both"), $"{row.OriginalText}\n{row.TranslatedText}".Trim());
		cm.PlacementTarget = fe;
		cm.IsOpen = true;
	}

	private void TxtHistorySearch_TextChanged(object sender, TextChangedEventArgs e)
	{
		TxtHistorySearchPlaceholder.Visibility = string.IsNullOrEmpty(TxtHistorySearch.Text) ? Visibility.Visible : Visibility.Collapsed;
		_historyView?.Refresh();
	}

	private void Window_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
	{
		_mouseInside = true;
		if (_isCompactCollapsed) SetCompactCollapsed(false, animate: true);
		if (_cfg.DisplayMode == "Clean")
		{
			HeaderChrome.Background = CleanHoverBarBrush;
			ResizeGrip.Visibility = Visibility.Visible;
		}
		AnimateHeaderOpacity(1.0);
	}

	private void Window_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
	{
		_mouseInside = false;
		if (!_isHistoryOpen && !_isReplyOpen && !_isPaused && !_hasError && !_isLocked && !TunePopup.IsOpen)
		{
			if (_cfg.DisplayMode == "Clean")
			{
				HeaderChrome.Background = TransparentBrush;
				ResizeGrip.Visibility = Visibility.Collapsed;
			}
			AnimateHeaderOpacity(_cfg.DisplayMode is "Cinema" or "Clean" ? 0.0 : 0.24);
		}
	}

	private void AnimateHeaderOpacity(double to)
	{
		DoubleAnimation anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(180))
		{
			EasingFunction = new QuadraticEase()
		};
		HoverToolbar.BeginAnimation(UIElement.OpacityProperty, anim);
	}

	private void GlassRoot_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (_isLocked || e.LeftButton != MouseButtonState.Pressed) return;
		try
		{
			DragMove();
			SnapToScreenEdges();
			SaveBounds();
		}
		catch
		{
		}
	}

	private void SnapToScreenEdges()
	{
		const double snapPx = 18.0;
		Rect wa = SystemParameters.WorkArea;
		double centerX = wa.Left + (wa.Width - Width) / 2.0;
		if (Math.Abs(Left - wa.Left) <= snapPx) Left = wa.Left;
		else if (Math.Abs((Left + Width) - wa.Right) <= snapPx) Left = wa.Right - Width;
		else if (Math.Abs(Left - centerX) <= snapPx) Left = centerX;

		if (Math.Abs(Top - wa.Top) <= snapPx) Top = wa.Top;
		else if (Math.Abs((Top + Height) - wa.Bottom) <= snapPx) Top = wa.Bottom - Height;
	}

	private void ResizeRight_DragDelta(object sender, DragDeltaEventArgs e)
	{
		if (_isLocked) return;
		Width = Math.Clamp(Width + e.HorizontalChange, MinWidth, 1600.0);
		SaveBounds();
	}

	private void ResizeLeft_DragDelta(object sender, DragDeltaEventArgs e)
	{
		if (_isLocked) return;
		double nextW = Math.Clamp(Width - e.HorizontalChange, MinWidth, 1600.0);
		Left += Width - nextW;
		Width = nextW;
		SaveBounds();
	}

	private void ResizeBottom_DragDelta(object sender, DragDeltaEventArgs e)
	{
		if (_isLocked) return;
		double extra = ExtraChromeHeight;
		double minH = MinHeight + extra;
		Height = Math.Clamp(Height + e.VerticalChange, minH, 640.0 + extra);
		_collapsedHeight = Height - extra;
		SaveBounds();
	}

	private void ResizeCorner_DragDelta(object sender, DragDeltaEventArgs e)
	{
		ResizeRight_DragDelta(sender, e);
		ResizeBottom_DragDelta(sender, e);
	}

	private void SaveBounds()
	{
		_cfg.BarX = Left;
		_cfg.BarY = Top;
		if (!_isCompactCollapsed)
		{
			_cfg.BarW = Width;
			_expandedWidth = Width;
			_cfg.BarH = _collapsedHeight;
		}
		_cfg.Save();
	}

	private void BtnToggleHistory_Click(object sender, RoutedEventArgs e)
	{
		_isHistoryOpen = BtnToggleHistory.IsChecked == true;
		if (_isHistoryOpen && _isCompactCollapsed) SetCompactCollapsed(false, animate: false);
		HistoryDrawer.Visibility = _isHistoryOpen ? Visibility.Visible : Visibility.Collapsed;
		BeginAnimation(Window.HeightProperty, null);
		Height = _collapsedHeight + ExtraChromeHeight;
		if (_isHistoryOpen)
		{
			if (_cfg.DisplayMode == "Clean") HeaderChrome.Background = CleanHoverBarBrush;
			AnimateHeaderOpacity(1.0);
			FeedScroll.ScrollToEnd();
		}
		else if (!_mouseInside && !_isReplyOpen)
		{
			if (_cfg.DisplayMode == "Clean") HeaderChrome.Background = TransparentBrush;
			AnimateHeaderOpacity(_cfg.DisplayMode is "Cinema" or "Clean" ? 0.0 : 0.24);
		}
	}

	private void BtnFontDown_Click(object sender, RoutedEventArgs e)
	{
		_cfg.FontSize = Math.Clamp(_cfg.FontSize - 1, 13, 32);
		_cfg.Save();
		ApplyVisualSettings();
	}

	private void BtnFontUp_Click(object sender, RoutedEventArgs e)
	{
		_cfg.FontSize = Math.Clamp(_cfg.FontSize + 1, 13, 32);
		_cfg.Save();
		ApplyVisualSettings();
	}

	private void BtnLock_Click(object sender, RoutedEventArgs e) => ToggleClickThrough();

	private async void ToggleClickThrough()
	{
		_isLocked = !_isLocked;
		BtnLock.IsChecked = _isLocked;
		ToolbarButtons.Visibility = _isLocked || _isCompactCollapsed ? Visibility.Collapsed : Visibility.Visible;
		Win32Helper.SetOverlayStyle(this, _isLocked);
		AnimateHeaderOpacity(_isLocked ? 0.34 : 1.0);
		ShowBriefToast(Loc.Get(_isLocked ? "toast_locked" : "toast_unlocked"));

		int seq = ++_lockBadgeSeq;
		if (_isLocked)
		{
			LockedBadge.Visibility = Visibility.Visible;
			LockedBadge.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, Motion.Quick) { EasingFunction = Motion.EaseOut });
			await System.Threading.Tasks.Task.Delay(2100);
			if (seq != _lockBadgeSeq || !_isLocked) return;
			var fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(260)) { EasingFunction = Motion.EaseIn };
			fade.Completed += (_, _) => { if (seq == _lockBadgeSeq && _isLocked) LockedBadge.Visibility = Visibility.Collapsed; };
			LockedBadge.BeginAnimation(UIElement.OpacityProperty, fade);
		}
		else
		{
			LockedBadge.BeginAnimation(UIElement.OpacityProperty, null);
			LockedBadge.Visibility = Visibility.Collapsed;
		}
	}

	private void BtnPause_Click(object sender, RoutedEventArgs e) => TogglePause();

	private void TogglePause()
	{
		_isPaused = !_isPaused;
		_engine.IsPaused = _isPaused;
		if (_micEngine != null) _micEngine.IsPaused = _isPaused;
		BtnPause.IsChecked = _isPaused;
		PauseIcon.Data = Geometry.Parse(_isPaused ? "M4,2.5 L11.5,7 L4,11.5 Z" : "M4.5,3 L4.5,11 M9.5,3 L9.5,11");
		SetStatus(_hasError ? _lastError : _baseStatusText, _hasError);
		if (_isPaused) AnimateHeaderOpacity(1.0);
	}

	private void ToggleVisibility()
	{
		if (IsVisible)
		{
			Motion.AnimateWindowExit(OuterRim, OverlayScale, () => Hide());
		}
		else
		{
			Show();
			Win32Helper.KeepTopMost(this);
			Motion.AnimateWindowEnter(OuterRim, OverlayScale, OverlayRise);
		}
	}

	private void BtnSettings_Click(object sender, RoutedEventArgs e)
	{
		if (_isSettingsOpen) return;
		_isSettingsOpen = true;
		try
		{
			if (_isLocked) ToggleClickThrough();

			SettingsWindow dlg = new SettingsWindow(_cfg, isStartup: false);
			if (dlg.ShowDialog() == true)
			{
				bool restartPipeline =
					_cfg.SourceIso != dlg.ResultSettings.SourceIso ||
					_cfg.TargetIso != dlg.ResultSettings.TargetIso ||
					_cfg.EngineName != dlg.ResultSettings.EngineName ||
					_cfg.DeepgramKeyOrUrl != dlg.ResultSettings.DeepgramKeyOrUrl ||
					_cfg.SonioxKey != dlg.ResultSettings.SonioxKey ||
					_cfg.GeminiKey != dlg.ResultSettings.GeminiKey ||
					_cfg.GroqKey != dlg.ResultSettings.GroqKey ||
					_cfg.DeepLKey != dlg.ResultSettings.DeepLKey ||
					_cfg.AudioSourceId != dlg.ResultSettings.AudioSourceId ||
					_cfg.IncludeMic != dlg.ResultSettings.IncludeMic ||
					_cfg.FocusVocals != dlg.ResultSettings.FocusVocals ||
					_cfg.WhisperBoost != dlg.ResultSettings.WhisperBoost ||
					_cfg.NaturalColloquial != dlg.ResultSettings.NaturalColloquial ||
					_cfg.EcoMode != dlg.ResultSettings.EcoMode ||
					_cfg.OfflineTranslation != dlg.ResultSettings.OfflineTranslation ||
					_cfg.LocalModelTier != dlg.ResultSettings.LocalModelTier ||
					_cfg.EnableGpuAcceleration != dlg.ResultSettings.EnableGpuAcceleration ||
					_cfg.AllowEnglishMixing != dlg.ResultSettings.AllowEnglishMixing ||
					_cfg.EnableSentenceStitching != dlg.ResultSettings.EnableSentenceStitching;

				bool customNamesOnly = !restartPipeline && _cfg.CustomNames != dlg.ResultSettings.CustomNames;

				_cfg = dlg.ResultSettings;
				Loc.Current = _cfg.UiLanguage;
				_cfg.BarX = Left;
				_cfg.BarY = Top;
				_cfg.BarW = Width;
				_cfg.BarH = _collapsedHeight;
				_cfg.Save();

				_translator.Configure(_cfg);
				ApplyLocalization();
				ApplyVisualSettings();

				if (restartPipeline)
				{
					StartPipeline();
				}
				else if (customNamesOnly)
				{
					_engine.UpdateCustomNames(_cfg.CustomNames);
				}
			}
		}
		finally
		{
			_isSettingsOpen = false;
			Win32Helper.KeepTopMost(this);
		}
	}

	private string BuildTranscriptText()
	{
		StringBuilder sb = new StringBuilder();
		foreach (HistoryRow item in _history)
		{
			sb.Append($"[{item.TimeStr}] ({item.MetaTag}) ");
			if (!string.IsNullOrWhiteSpace(item.OriginalText))
			{
				sb.Append($"{item.OriginalText} -> ");
			}
			sb.AppendLine(item.TranslatedText);
		}
		return sb.ToString();
	}

	private async void BtnCopyHistory_Click(object sender, RoutedEventArgs e)
	{
		if (_history.Count == 0) return;
		try
		{
			System.Windows.Clipboard.SetText(BuildTranscriptText());
			BtnCopyHistory.Content = Loc.Get("btn_copied");
			await System.Threading.Tasks.Task.Delay(1200);
			BtnCopyHistory.Content = Loc.Get("btn_copy");
		}
		catch
		{
		}
	}

	private string BuildTranscriptSrt()
	{
		if (_history.Count == 0) return "";
		StringBuilder sb = new StringBuilder();
		DateTime t0 = _history[0].CreatedUtc;
		static string Fmt(TimeSpan ts)
		{
			if (ts < TimeSpan.Zero) ts = TimeSpan.Zero;
			return $"{(int)ts.TotalHours:00}:{ts.Minutes:00}:{ts.Seconds:00},{ts.Milliseconds:000}";
		}
		for (int i = 0; i < _history.Count; i++)
		{
			var item = _history[i];
			TimeSpan start = item.CreatedUtc - t0;
			TimeSpan end = (i + 1 < _history.Count)
				? TimeSpan.FromSeconds(Math.Clamp((_history[i + 1].CreatedUtc - t0 - start).TotalSeconds, 1.2, 6.0)) + start
				: start + TimeSpan.FromSeconds(3.2);
			sb.AppendLine((i + 1).ToString());
			sb.AppendLine($"{Fmt(start)} --> {Fmt(end)}");
			if (!string.IsNullOrWhiteSpace(item.MetaTag)) sb.Append($"[{item.MetaTag}] ");
			sb.AppendLine(!string.IsNullOrWhiteSpace(item.TranslatedText) ? item.TranslatedText : item.OriginalText);
			if (_cfg.ShowOriginal && !string.IsNullOrWhiteSpace(item.OriginalText) && item.OriginalText != item.TranslatedText)
				sb.AppendLine(item.OriginalText);
			sb.AppendLine();
		}
		return sb.ToString();
	}

	private string BuildTranscriptMarkdown()
	{
		StringBuilder sb = new StringBuilder();
		sb.AppendLine($"# SweetVoice Transcript ({DateTime.Now:yyyy-MM-dd HH:mm})");
		sb.AppendLine();
		foreach (HistoryRow item in _history)
		{
			sb.AppendLine($"- **`{item.TimeStr}` · {item.MetaTag}:** {item.TranslatedText}");
			if (!string.IsNullOrWhiteSpace(item.OriginalText) && item.OriginalText != item.TranslatedText)
				sb.AppendLine($"  > {item.OriginalText}");
		}
		return sb.ToString();
	}

	private void BtnSaveHistory_Click(object sender, RoutedEventArgs e)
	{
		if (_history.Count == 0) return;
		try
		{
			Microsoft.Win32.SaveFileDialog sfd = new Microsoft.Win32.SaveFileDialog
			{
				Filter = Loc.Get("save_txt_filter"),
				FileName = $"SweetVoice_{DateTime.Now:yyyyMMdd_HHmm}.txt"
			};
			if (sfd.ShowDialog() == true)
			{
				string ext = Path.GetExtension(sfd.FileName).ToLowerInvariant();
				string content = ext switch
				{
					".srt" => BuildTranscriptSrt(),
					".md" => BuildTranscriptMarkdown(),
					_ => BuildTranscriptText()
				};
				File.WriteAllText(sfd.FileName, content, Encoding.UTF8);
				ShowBriefToast(Loc.Get("toast_exported"));
			}
		}
		catch
		{
		}
	}

	private void BtnClearHistory_Click(object sender, RoutedEventArgs e)
	{
		if (_slots.Count > 0) _clearedThrough = Math.Max(_clearedThrough, _slots.Keys.Max());
		_history.Clear();
		_slots.Clear();
		_activeUttId = -1;
		_userScrolledUp = false;
		TxtHistoryCount.Text = $"· 0 {Loc.Get("history_unit")}";
		BtnJumpLatest.Visibility = Visibility.Collapsed;
		FeedScroll.Visibility = Visibility.Collapsed;
		PlaceholderPanel.Visibility = Visibility.Visible;
	}

	private void BtnMinimize_Click(object sender, RoutedEventArgs e) => Hide();

	private void BtnClose_Click(object sender, RoutedEventArgs e)
	{
		Close();
		System.Windows.Application.Current.Shutdown();
	}

	private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
	{
		if (_trayIcon != null && _trayIcon.HandleMessage(msg, lParam))
		{
			handled = true;
			return IntPtr.Zero;
		}
		if (msg == Win32Helper.WM_HOTKEY)
		{
			switch (((IntPtr)wParam).ToInt32())
			{
				case Win32Helper.HOTKEY_HIDE:
					ToggleVisibility();
					handled = true;
					break;
				case Win32Helper.HOTKEY_PAUSE:
					TogglePause();
					handled = true;
					break;
				case Win32Helper.HOTKEY_LOCK:
					ToggleClickThrough();
					handled = true;
					break;
				case Win32Helper.HOTKEY_REPLY:
					if (!IsVisible) Show();
					if (_isLocked) ToggleClickThrough();
					BtnReplyToggle.IsChecked = !_isReplyOpen;
					BtnReplyToggle_Click(this, new RoutedEventArgs());
					if (_isReplyOpen) Activate();
					handled = true;
					break;
				case Win32Helper.HOTKEY_COPY:
					CopyLatestTranslation();
					handled = true;
					break;
				case Win32Helper.HOTKEY_SUMMARY:
					if (!IsVisible) Show();
					if (_isLocked) ToggleClickThrough();
					if (!_isHistoryOpen) { BtnToggleHistory.IsChecked = true; BtnToggleHistory_Click(this, new RoutedEventArgs()); }
					BtnSummarize_Click(this, new RoutedEventArgs());
					handled = true;
					break;
				case Win32Helper.HOTKEY_SPEAK:
					if (!string.IsNullOrWhiteSpace(_lastReplySpokenText))
						_ = SpeakReplyTextAsync(_lastReplySpokenText, _lastReplySpokenLang);
					else if (_history.Count > 0)
					{
						var last = _history[^1];
						string txt = !string.IsNullOrWhiteSpace(last.TranslatedText) ? last.TranslatedText : last.OriginalText;
						_ = SpeakReplyTextAsync(txt, _cfg.TargetIso);
					}
					handled = true;
					break;
			}
		}
		return IntPtr.Zero;
	}

	private void SetupTrayIcon()
	{
		nint handle = new WindowInteropHelper(this).Handle;
		_trayIcon = new Win32TrayIcon(handle, Loc.Get("tray_tooltip"));
		RebuildTrayMenu();
		_trayIcon.DoubleClicked += () => Dispatcher.Invoke(() =>
		{
			Show();
			Win32Helper.KeepTopMost(this);
		});
	}

	private void RebuildTrayMenu()
	{
		if (_trayIcon == null) return;
		_trayIcon.UpdateTooltip(Loc.Get("tray_tooltip"));
		_trayIcon.SetMenuItems(new (string?, Action?)[]
		{
			(Loc.Get("tray_show"), () => Dispatcher.Invoke(ToggleVisibility)),
			(Loc.Get("tray_lock"), () => Dispatcher.Invoke(ToggleClickThrough)),
			(Loc.Get("tray_pause"), () => Dispatcher.Invoke(TogglePause)),
			(Loc.Get("tray_settings"), () => Dispatcher.Invoke(() =>
			{
				Show();
				BtnSettings_Click(this, new RoutedEventArgs());
			})),
			(null, null),
			(Loc.Get("tray_exit"), () => Dispatcher.Invoke(() =>
			{
				Close();
				System.Windows.Application.Current.Shutdown();
			}))
		});
	}

	private void OverlayWindow_Closing(object? sender, CancelEventArgs e)
	{
		_uiTimer.Stop();
		_topMostTimer.Stop();
		SaveBounds();
		try
		{
			nint handle = new WindowInteropHelper(this).Handle;
			Win32Helper.UnregisterHotKey(handle, Win32Helper.HOTKEY_HIDE);
			Win32Helper.UnregisterHotKey(handle, Win32Helper.HOTKEY_PAUSE);
			Win32Helper.UnregisterHotKey(handle, Win32Helper.HOTKEY_LOCK);
			Win32Helper.UnregisterHotKey(handle, Win32Helper.HOTKEY_REPLY);
			Win32Helper.UnregisterHotKey(handle, Win32Helper.HOTKEY_COPY);
			Win32Helper.UnregisterHotKey(handle, Win32Helper.HOTKEY_SUMMARY);
			Win32Helper.UnregisterHotKey(handle, Win32Helper.HOTKEY_SPEAK);
			_hwndSource?.RemoveHook(WndProc);
		}
		catch
		{
		}
		SpeechTtsService.Stop();
		_wordCts?.Cancel();
		_wordCts?.Dispose();
		StopMicPipeline();
		_audio.Dispose();
		_engine.Dispose();
		_translator.Dispose();
		if (_trayIcon != null)
		{
			_trayIcon.Dispose();
			_trayIcon = null;
		}
	}
}
