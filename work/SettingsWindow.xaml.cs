using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CanliCeviri;

public partial class SettingsWindow : Window
{
	private sealed record EngineModeOption(string Id, string Label)
	{
		public override string ToString() => Label;
	}

	private bool _initializing = true;
	private readonly bool _isStartup;
	private readonly System.Windows.Threading.DispatcherTimer _previewTimer = new(){ Interval=TimeSpan.FromMilliseconds(75) };
	private AudioCapture? _preview;
	private int _previewVersion;
	private bool _closed;
	private double _shownLevel;
	private long _previewSince;
	private UpdateInfo? _pendingUpdate;

	private void PreviewSelected()
	{
		// Always begin on a dispatcher callback, even on programmatic selection changes.
		if (!_closed && IsLoaded) Dispatcher.BeginInvoke(StartPreview);
	}
	private async void StartPreview()
	{
		if(_closed || !IsLoaded || CmbAudio.SelectedItem is not AudioSourceOption selected) return;
		int version=++_previewVersion;
		_previewTimer.Stop();
		var old=_preview;
		_preview=null;
		_shownLevel=SignalFill.Width=0;
		SignalLabel.Text=Loc.Get("checking_audio");
		SignalLabel.Foreground=Brushes.LightSlateGray;
		if(old!=null) await Task.Run(old.Dispose);
		await Task.Delay(130);
		if(version!=_previewVersion || _closed) return;
		var input=new AudioCapture{FocusVocals=ChkFocus.IsChecked==true, WhisperBoost=ChkWhisper.IsChecked==true};
		try
		{
			// Meter only. No engine attachment or recording.
			await Task.Run(()=>input.Start(selected.Id));
			if(version!=_previewVersion || _closed) { await Task.Run(input.Dispose); return; }
			_preview=input;
			_previewSince=Environment.TickCount64;
			_previewTimer.Start();
			UpdateMeter();
		}
		catch
		{
			input.Dispose();
			if(version==_previewVersion && !_closed) SignalLabel.Text=Loc.Get("missing_output");
		}
	}

	private void UpdateMeter()
	{
		var input=_preview;
		if(input==null) return;
		_shownLevel=Math.Max(input.CurrentLevel,_shownLevel*.74);
		SignalFill.Width=112*_shownLevel;
		string key=input.RouteState switch {
			"waiting"=>"audio_waiting",
			"unavailable"=>CmbAudio.SelectedItem is AudioSourceOption a && a.Id.StartsWith("proc:") ? "audio_unavailable" : "missing_output",
			_ when input.HasSignal=>"audio_ok",
			_ when Environment.TickCount64-_previewSince<900=>"checking_audio",
			_ when input.HasFrames=>"audio_quiet",
			_=>"audio_missing"
		};
		SignalLabel.Foreground=input.HasSignal ? SignalFill.Background : Brushes.LightSteelBlue;
		SignalLabel.Text=Loc.Get(key)+(input.RouteState=="fallback"?" · "+Loc.Get("primary"):"");
	}

	public AppSettings ResultSettings { get; private set; }

	private string CurrentUiLang
	{
		get
		{
			if (RbUiTr.IsChecked == true) return "tr";
			if (RbUiFr.IsChecked == true) return "fr";
			return "en";
		}
	}

	private string SelectedEngineModeId => (CmbEngineMode.SelectedItem as EngineModeOption)?.Id ?? "Auto";

	public SettingsWindow(AppSettings current, bool isStartup)
	{
		_isStartup = isStartup;
		InitializeComponent();
		LoadCrispBrandLogo();
		MaxHeight = SystemParameters.WorkArea.Height;

		ResultSettings = current.Copy();

		Loc.Current = ResultSettings.UiLanguage;
		switch (Loc.Current)
		{
			case "tr": RbUiTr.IsChecked = true; break;
			case "fr": RbUiFr.IsChecked = true; break;
			default: RbUiEn.IsChecked = true; break;
		}

		PwdDg.Text = ResultSettings.DeepgramKeyOrUrl ?? "";
		PwdGroq.Text = ResultSettings.GroqKey ?? "";
		PwdDeepL.Text = ResultSettings.DeepLKey ?? "";
		PwdSoniox.Text = ResultSettings.SonioxKey ?? "";
		PwdGemini.Text = ResultSettings.GeminiKey ?? "";
		TxtCustomNames.Text = ResultSettings.CustomNames ?? "";
		switch (ResultSettings.ThemePreset)
		{
			case "CinemaGlass": RbThemeCinema.IsChecked = true; break;
			case "HighContrast": RbThemeContrast.IsChecked = true; break;
			case "Frost": RbThemeFrost.IsChecked = true; break;
			default: RbThemeCarbon.IsChecked = true; break;
		}
		switch (ResultSettings.DisplayMode)
		{
			case "Cinema": RbModeCinema.IsChecked = true; break;
			case "Compact": RbModeCompact.IsChecked = true; break;
			case "Clean": RbModeClean.IsChecked = true; break;
			default: RbModeFeed.IsChecked = true; break;
		}
		ChkCleanNoBox.IsChecked = ResultSettings.CleanNoBox;
		ChkHideCapture.IsChecked = ResultSettings.HideFromCapture;
		ChkDualMic.IsChecked = ResultSettings.IncludeMic;
		ChkAutoSpeak.IsChecked = ResultSettings.AutoSpeakReplies;
		ChkAllowEnMix.IsChecked = ResultSettings.AllowEnglishMixing;
		ChkTrOnTop.IsChecked = !ResultSettings.OriginalOnTop;
		ChkGlassBlur.IsChecked = ResultSettings.EnableGlassBlur;
		EcoSwitch.IsChecked = ResultSettings.EcoMode;
		OfflineSwitch.IsChecked = ResultSettings.OfflineTranslation;
		TermsBox.Text = ResultSettings.PersonalTerms ?? "";
		ChkEnableGpu.IsChecked = ResultSettings.EnableGpuAcceleration && LocalWhisperService.HasVulkanDriver;
		ChkEnableGpu.IsEnabled = LocalWhisperService.HasVulkanDriver;
		ChkStitch.IsChecked = ResultSettings.EnableSentenceStitching;
		SelectModelTierRadio(ResultSettings.LocalModelTier);
		RefreshSmallModelUi();
		RefreshVocabList();

		BindLanguageCombos(ResultSettings.SourceIso, ResultSettings.TargetIso);
		BindEngineModeCombo(ResultSettings.EngineName);
		RefreshAudioSources(ResultSettings.AudioSourceId);
		RefreshTtsOutputs(ResultSettings.TtsOutputDeviceId);

		SldOpacity.Value = ResultSettings.OpacityPct;
		SldFont.Value = ResultSettings.FontSize;
		TxtOpacityVal.Text = $"{ResultSettings.OpacityPct}%";
		TxtFontVal.Text = $"{ResultSettings.FontSize} px";
		ChkShowOriginal.IsChecked = ResultSettings.ShowOriginal;
		ChkFocus.IsChecked=ResultSettings.FocusVocals;
		ChkFocus.Click+=(_,_)=>PreviewSelected();
		ChkWhisper.IsChecked=ResultSettings.WhisperBoost;
		ChkWhisper.Click+=(_,_)=>PreviewSelected();
		ChkSlang.IsChecked=ResultSettings.NaturalColloquial;
		ChkShowPrevious.IsChecked = ResultSettings.ShowPreviousLine;
		ChkAskStartup.IsChecked = ResultSettings.AskOnStartup;

		_initializing = false;
		ApplyLocalization();
		RefreshEngineSummary();
		UpdateAppearancePreview();
		_previewTimer.Tick+=(_,_)=>UpdateMeter();
		Loaded+=(_,_)=>{
			Win32Helper.SetGlassBlur(this, ResultSettings.EnableGlassBlur, 0xCC, 6, 7, 10);
			AnimateWindowEntrance();
			PreviewSelected();
			if (ResultSettings.AutoCheckUpdates) _ = CheckUpdatesAsync(false);
		};
		CmbAudio.SelectionChanged+=(_,_)=>PreviewSelected();
		CmbSource.SelectionChanged+=(_,_)=>RefreshEngineSummary();
		CmbTarget.SelectionChanged+=(_,_)=>RefreshEngineSummary();
		Closed+=(_,_)=>{
			_closed=true;
			_pull?.Cancel();
			_probe?.Cancel();
			_previewVersion++;
			_previewTimer.Stop();
			_preview?.Dispose();
			_preview=null;
		};
		Closing += (_, _) =>
		{
			if (DialogResult != true) Loc.Current = ResultSettings.UiLanguage;
		};
	}

	private void LoadCrispBrandLogo()
	{
		try
		{
			var uri = new Uri("pack://application:,,,/SweetVoice;component/app.ico", UriKind.Absolute);
			var decoder = System.Windows.Media.Imaging.BitmapDecoder.Create(
				uri,
				System.Windows.Media.Imaging.BitmapCreateOptions.None,
				System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
			System.Windows.Media.Imaging.BitmapFrame? best = decoder.Frames
				.OrderByDescending(f => f.PixelWidth)
				.FirstOrDefault();
			if (best != null) BrandLogoImg.Source = best;
		}
		catch
		{
		}
	}

	private void BindLanguageCombos(string? preferredSrc, string? preferredTgt)
	{
		CmbSource.ItemsSource = null;
		CmbSource.ItemsSource = LangOption.SourceLanguages;
		CmbSource.SelectedItem = LangOption.SourceLanguages.FirstOrDefault(x => x.Iso.Equals(preferredSrc, StringComparison.OrdinalIgnoreCase)) ?? LangOption.SourceLanguages[0];

		CmbTarget.ItemsSource = null;
		CmbTarget.ItemsSource = LangOption.TargetLanguages;
		CmbTarget.SelectedItem = LangOption.TargetLanguages.FirstOrDefault(x => x.Iso.Equals(preferredTgt, StringComparison.OrdinalIgnoreCase)) ?? LangOption.TargetLanguages[0];
	}

	private void BindEngineModeCombo(string? preferredId)
	{
		List<EngineModeOption> modes = new List<EngineModeOption>
		{
			new EngineModeOption("Auto", Loc.Get("mode_auto")),
			new EngineModeOption("DeepgramNova3", "Deepgram Nova-3 EU"),
			new EngineModeOption("SonioxRealtime", "Soniox Realtime"),
			new EngineModeOption("GroqWhisper", "Groq Whisper v3 Turbo"),
			new EngineModeOption("GeminiAudio", "Google Gemini 3.5 Flash-Lite"),
			new EngineModeOption("FreeBuiltIn", Loc.Get("mode_free"))
		};
		CmbEngineMode.ItemsSource = modes;
		CmbEngineMode.SelectedItem = modes.FirstOrDefault(m => m.Id.Equals(preferredId, StringComparison.OrdinalIgnoreCase)) ?? modes[0];
	}

	private void ApplyLocalization()
	{
		Title = Loc.Get("win_settings_title") + " v" + UpdateService.CurrentVersionShort;
		TxtHeaderTitle.Text = Loc.Get("header_title");
		TxtHeaderSub.Text = "v" + UpdateService.CurrentVersionShort + (Loc.Current == "tr" ? " · Yerel AI" : Loc.Current == "fr" ? " · IA locale" : " · Local AI");
		BtnCheckUpdates.Content = Loc.Get("upd_check");
		TxtCheckStatus.Text = "";
		if (_pendingUpdate != null) ShowAvailableUpdate(_pendingUpdate);
		TxtNavAudio.Text = Loc.Get("nav_audio");
		TxtNavAppearance.Text = Loc.Get("nav_appearance");
		TxtNavEngines.Text = Loc.Get("nav_engines");
		TxtNavVocab.Text = Loc.Get("nav_vocab");
		UpdatePageTitle();
		LblDualMic.Text = Loc.Get("chk_dual_mic");
		DualMicRow.ToolTip = Loc.Get("dual_mic_tip");
		LblPreview.Text = Loc.Get("lbl_preview");
		LblQuickStart.Text = Loc.Get("lbl_quickstart");
		TxtQsGamingTitle.Text = Loc.Get("qs_gaming_title");
		TxtQsGamingSub.Text = Loc.Get("qs_gaming_sub");
		TxtQsMediaTitle.Text = Loc.Get("qs_media_title");
		TxtQsMediaSub.Text = Loc.Get("qs_media_sub");
		TxtQsMeetingTitle.Text = Loc.Get("qs_meeting_title");
		TxtQsMeetingSub.Text = Loc.Get("qs_meeting_sub");
		LblTtsOut.Text = Loc.Get("lbl_tts_out");
		LblAutoSpeak.Text = Loc.Get("chk_auto_speak");
		AutoSpeakRow.ToolTip = Loc.Get("tts_tip");
		CmbTtsOutput.ToolTip = Loc.Get("tts_tip");
		LblDisplayMode.Text = Loc.Get("lbl_display_mode");
		TxtModeFeedTitle.Text = Loc.Get("mode_feed_short");
		TxtModeFeedDesc.Text = Loc.Get("layout_feed_desc");
		TxtModeCinemaTitle.Text = Loc.Get("mode_cinema_short");
		TxtModeCinemaDesc.Text = Loc.Get("layout_cinema_desc");
		TxtModeCompactTitle.Text = Loc.Get("mode_compact_short");
		TxtModeCompactDesc.Text = Loc.Get("layout_compact_desc");
		TxtModeCleanTitle.Text = Loc.Get("mode_clean_short");
		TxtModeCleanDesc.Text = Loc.Get("layout_clean_desc");
		LblChkCleanNoBox.Text = Loc.Get("chk_clean_nobox");
		LblChkHideCapture.Text = Loc.Get("chk_hide_capture");
		BtnShortcuts.Content = Loc.Get("btn_shortcuts");
		TxtShortcutsTitle.Text = Loc.Get("shortcuts_title");
		TxtStatAccelLbl.Text = Loc.Get("stat_accel");
		TxtStatModelLbl.Text = Loc.Get("stat_model");
		TxtStatPipeLbl.Text = Loc.Get("stat_pipeline");
		BtnExportAnki.Content = Loc.Get("btn_export_anki");
		TxtVocabEmpty.Text = Loc.Get("vocab_empty");
		BtnProbe.Content=Loc.Get("probe_button");
		ProbeNote.Text=Loc.Get("probe_note");
		TxtUniversalEnNote.Text = Loc.Get("universal_en_note");
		LblCustomNames.Text = Loc.Get("lbl_custom_names");
		TxtCustomNames.ToolTip = Loc.Get("custom_names_tip");
		LblChkGlassBlur.Text = Loc.Get("lbl_glass_blur");
		LblChkGpu.Text = Loc.Get("lbl_gpu_accel");
		LblChkStitch.Text = Loc.Get("lbl_sentence_stitch");
		LblModelTierHeader.Text = Loc.Get("lbl_model_tier");
		RbModelBase.Content = Loc.Get("model_base_desc");
		TxtBaseBadge.Text = LocalWhisperService.HasEmbeddedModel ? Loc.Get("model_builtin") : "Lite";
		EcoLabel.Text = Loc.Get("eco");
		OfflineLabel.Text = Loc.Get("offline");
		OfflineHint.Text = Loc.Get("offline_hint");
		PullModel.Content = Loc.Get("pull");
		TermsLabel.Text = Loc.Get("terms");
		TermsHint.Text = Loc.Get("terms_hint");
		CmbEngineMode.IsEnabled = OfflineSwitch.IsChecked != true;
		RbModelSmall.Content = Loc.Get("model_small_desc");
		RbModelTurbo.Content = Loc.Get("model_turbo_desc");
		BtnDownloadSmall.Content = Loc.Get("btn_dl_small");
		BtnDownloadTurbo.Content = Loc.Get("btn_dl_small");
		BtnDeleteSmall.Content = Loc.Get("btn_delete_model");
		BtnDeleteTurbo.Content = Loc.Get("btn_delete_model");
		LblThemePreset.Text = Loc.Get("lbl_theme_preset");
		RbThemeCarbon.Content = Loc.Get("theme_carbon");
		RbThemeCinema.Content = Loc.Get("theme_cinema");
		RbThemeContrast.Content = Loc.Get("theme_contrast");
		RbThemeFrost.Content = Loc.Get("theme_frost");
		LblChkTrOnTop.Text = Loc.Get("lbl_line_order");
		if (_pendingUpdate != null)
		{
			TxtUpdateMsg.Text = string.Format(Loc.Get("upd_available"), _pendingUpdate.TagName);
			BtnUpdateNow.Content = Loc.Get("upd_btn");
		}
		RefreshSmallModelUi();
		TxtVersionChip.Text = "v" + UpdateService.CurrentVersionShort;
		BtnSwapLang.ToolTip = Loc.Get("tip_swap");
		BtnCloseDot.ToolTip = Loc.Get("tip_close");
		TxtHkHide.Text = Loc.Get("hk_hide");
		TxtHkPause.Text = Loc.Get("hk_pause");
		TxtHkLock.Text = Loc.Get("hk_lock");
		TxtHkReply.Text = Loc.Get("hk_reply");
		TxtHkCopy.Text = Loc.Get("hk_copy");
		TxtHkBrief.Text = Loc.Get("hk_brief");
		TxtHkSpeak.Text = Loc.Get("hk_speak");

		LblSourceLang.Text = Loc.Get("lbl_source_lang");
		LblTargetLang.Text = Loc.Get("lbl_target_lang");
		LblAudioSource.Text = Loc.Get("lbl_audio_source");
		AudioMonitor.ToolTip=Loc.Get("audio_tip");
		LblFocus.Text=Loc.Get("vocal_focus");
		FocusRow.ToolTip=Loc.Get("vocal_tip");
		LblWhisper.Text=Loc.Get("whisper_boost");
		WhisperRow.ToolTip=Loc.Get("whisper_tip");
		if(_preview==null) SignalLabel.Text=Loc.Get("checking_audio");
		BtnRefreshAudio.ToolTip = Loc.Get("tip_refresh_audio");

		LblEngineMode.Text = Loc.Get("lbl_engine_mode");
		LblKeyDg.Text = Loc.Get("lbl_key_dg");
		LblKeyGroq.Text = Loc.Get("lbl_key_groq");
		LblKeyDeepL.Text = Loc.Get("lbl_key_deepl");
		LblKeySoniox.Text = Loc.Get("lbl_key_soniox");
		LblKeyGemini.Text = Loc.Get("lbl_key_gemini");
		TxtApiHint.Text = Loc.Get("api_hint");
		string pasteTip = Loc.Get("tip_paste");
		BtnPasteDg.ToolTip = pasteTip;
		BtnPasteGroq.ToolTip = pasteTip;
		BtnPasteDeepL.ToolTip = pasteTip;
		BtnPasteSoniox.ToolTip = pasteTip;
		BtnPasteGemini.ToolTip = pasteTip;

		BtnToggleApi.Content = Loc.Get("btn_api_keys");

		LblOpacity.Text = Loc.Get("lbl_opacity");
		LblFontSize.Text = Loc.Get("lbl_font_size");
		LblChkSlang.Text = Loc.Get("chk_slang");
		SlangRow.ToolTip = Loc.Get("slang_tip");
		LblChkShowOrig.Text = Loc.Get("chk_show_orig");
		LblChkShowPrev.Text = Loc.Get("chk_show_prev");
		LblChkAskStartup.Text = Loc.Get("chk_ask_startup");

		TxtFooterHotkeys.Text = Loc.Get("footer_hotkeys");
		BtnTestConn.Content = Loc.Get("btn_test");
		BtnStart.Content = _isStartup ? Loc.Get("btn_start") : Loc.Get("btn_save");
		RefreshEngineSummary();
	}

	private void RefreshEngineSummary()
	{
		if (_initializing) return;
		_probe?.Cancel();
		ProbeResult.Visibility=Visibility.Collapsed;
		TxtTestResult.Text="";
		AppSettings preview = BuildPreviewSettings();
		string resolved = preview.ResolveEffectiveEngine();
		bool isAuto = preview.EngineName.Equals("Auto", StringComparison.OrdinalIgnoreCase);

		TxtEngineHeadline.Text = resolved == "FreeBuiltIn"
			? Loc.Get("lbl_zero_api_badge")
			: (isAuto ? Loc.Get("engine_auto_title") : Loc.Get("engine_manual_title"));

		string niceEngine = resolved switch
		{
			"SonioxRealtime" => "Soniox Realtime",
			"DeepgramNova3" => $"Deepgram Nova-3 · {preview.DescribeActiveBoost()}",
			"GroqWhisper" => "Groq Whisper + Llama AI",
			"GeminiAudio" => "Gemini 3.5 Flash-Lite",
			_ => Loc.Get("eng_free")
		};

		TxtEngineActiveDetail.Text = $"{Loc.Get("engine_active_prefix")} {niceEngine}";
		TxtFooterEngine.Text = niceEngine;
		var issue=SpeechCheck.ConfigurationIssue(preview);
		ProbeNote.Text=issue ?? Loc.Get("probe_note");
		ProbeNote.Foreground=issue==null ? Brushes.LightSteelBlue : Brushes.Orange;
		var dotBrush = new SolidColorBrush(issue != null
			? Color.FromRgb(251, 191, 36)
			: Color.FromRgb(52, 211, 153));
		EngineStatusDot.Fill = dotBrush;
		FooterEngineDot.Fill = dotBrush;
		RefreshStatusCards(preview, resolved);
	}

	private void RefreshStatusCards(AppSettings preview, string resolved)
	{
		if (TxtStatAccelVal == null) return;
		bool gpuOn = preview.EnableGpuAcceleration && LocalWhisperService.HasVulkanDriver;
		TxtStatAccelVal.Text = gpuOn ? Loc.Get("stat_gpu_ready") : Loc.Get("stat_cpu_only");
		TxtStatAccelSub.Text = gpuOn ? Loc.Get("stat_gpu_sub") : Loc.Get("stat_cpu_sub");
		StatAccelDot.Fill = new SolidColorBrush(gpuOn ? Color.FromRgb(48, 200, 112) : Color.FromRgb(148, 163, 184));

		string tier = preview.LocalModelTier;
		TxtStatModelVal.Text = tier switch
		{
			"turbo" => "Ultra · Turbo",
			"small" => "Small · 157 MB",
			_ => "Base · 57 MB"
		};
		TxtStatModelSub.Text = tier == "base"
			? (LocalWhisperService.HasEmbeddedModel ? Loc.Get("model_builtin") : "Lite")
			: Loc.Get("lbl_small_ready");

		if (preview.OfflineTranslation)
		{
			TxtStatPipeVal.Text = Loc.Get("stat_offline_ai");
			TxtStatPipeSub.Text = "Ollama · Gemma 3";
		}
		else if (resolved == "FreeBuiltIn")
		{
			TxtStatPipeVal.Text = Loc.Get("stat_builtin_ai");
			TxtStatPipeSub.Text = Loc.Get("stat_no_key");
		}
		else
		{
			TxtStatPipeVal.Text = Loc.Get("stat_cloud_ai");
			TxtStatPipeSub.Text = resolved;
		}
	}

	private void EngineOption_Changed(object sender, RoutedEventArgs e)
	{
		if (!_initializing) RefreshEngineSummary();
	}

	private void BtnShortcuts_Click(object sender, RoutedEventArgs e)
	{
		ShortcutsPopup.IsOpen = BtnShortcuts.IsChecked == true;
	}

	private void ShortcutsPopup_Closed(object? sender, EventArgs e)
	{
		BtnShortcuts.IsChecked = false;
	}

	private void UiLang_Changed(object sender, RoutedEventArgs e)
	{
		if (_initializing) return;
		Loc.Current = CurrentUiLang;

		string? curSrc = (CmbSource.SelectedItem as LangOption)?.Iso ?? ResultSettings.SourceIso;
		string? curTgt = (CmbTarget.SelectedItem as LangOption)?.Iso ?? ResultSettings.TargetIso;
		string? curAudio = (CmbAudio.SelectedItem as AudioSourceOption)?.Id ?? ResultSettings.AudioSourceId;
		string? curTts = (CmbTtsOutput.SelectedItem as AudioOutputOption)?.Id ?? ResultSettings.TtsOutputDeviceId;
		string curEng = SelectedEngineModeId;

		_initializing = true;
		BindLanguageCombos(curSrc, curTgt);
		BindEngineModeCombo(curEng);
		RefreshAudioSources(curAudio);
		RefreshTtsOutputs(curTts);
		_initializing = false;

		ApplyLocalization();
	}

	private void BtnSwapLang_Click(object sender, RoutedEventArgs e)
	{
		string srcIso = (CmbSource.SelectedItem as LangOption)?.Iso ?? "auto";
		string tgtIso = (CmbTarget.SelectedItem as LangOption)?.Iso ?? "tr";
		if (srcIso is "auto" or "en+fr" or "enfr-fast")
		{
			// Swap Auto -> TR into TR -> EN
			string nextTgt = tgtIso == "en" ? "tr" : "en";
			BindLanguageCombos(tgtIso, nextTgt);
		}
		else
		{
			BindLanguageCombos(tgtIso, srcIso);
		}
	}

	private void BtnToggleApi_Click(object sender, RoutedEventArgs e)
	{
		ApiDrawer.Visibility = BtnToggleApi.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
	}

	private void CmbEngineMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (!_initializing) RefreshEngineSummary();
	}

	private void ApiKey_Changed(object sender, RoutedEventArgs e)
	{
		if (!_initializing) RefreshEngineSummary();
	}

	private void BtnPasteKey_Click(object sender, RoutedEventArgs e)
	{
		if (sender is not Button btn || btn.Tag is not string boxName) return;
		if (FindName(boxName) is not TextBox target) return;
		try
		{
			if (!Clipboard.ContainsText()) return;
			string clip = (Clipboard.GetText() ?? "").Trim();
			if (clip.Length == 0) return;
			target.Text = clip;
			target.Focus();
			target.CaretIndex = target.Text.Length;
		}
		catch
		{
		}
	}

	private void RefreshAudioSources(string? preferredId)
	{
		List<AudioSourceOption> list = AudioCapture.ListSources();
		if (preferredId!=null && preferredId.StartsWith("proc:",StringComparison.OrdinalIgnoreCase) &&
			!list.Any(s=>s.Id.Equals(preferredId,StringComparison.OrdinalIgnoreCase)))
			list.Add(new AudioSourceOption(preferredId,Loc.Get("src_app_prefix")+" "+preferredId[5..],preferredId[5..]));
		if (preferredId!=null && preferredId.StartsWith("device:",StringComparison.OrdinalIgnoreCase) &&
			!list.Any(s=>s.Id.Equals(preferredId,StringComparison.OrdinalIgnoreCase)))
			list.Add(new AudioSourceOption(preferredId,Loc.Get("missing_output"),Loc.Get("missing_output")));
		CmbAudio.ItemsSource = list;
		AudioSourceOption? match = list.FirstOrDefault(s => s.Id.Equals(preferredId, StringComparison.OrdinalIgnoreCase));
		CmbAudio.SelectedItem = match ?? list[0];
	}

	private void RefreshTtsOutputs(string? preferredId)
	{
		List<AudioOutputOption> outputs = SpeechTtsService.ListOutputDevices();
		CmbTtsOutput.ItemsSource = outputs;
		CmbTtsOutput.SelectedItem = outputs.FirstOrDefault(o => o.Id.Equals(preferredId, StringComparison.OrdinalIgnoreCase)) ?? outputs[0];
	}

	private void BtnQuickStart_Click(object sender, RoutedEventArgs e)
	{
		if (sender is not Button btn || btn.Tag is not string tag) return;
		if (tag == "gaming")
		{
			RbModeClean.IsChecked = true;
			RbThemeCinema.IsChecked = true;
			ChkFocus.IsChecked = true;
			ChkDualMic.IsChecked = false;
			ChkGlassBlur.IsChecked = true;
			ChkStitch.IsChecked = true;
		}
		else if (tag == "media")
		{
			RbModeCompact.IsChecked = true;
			RbThemeCarbon.IsChecked = true;
			ChkFocus.IsChecked = false;
			ChkDualMic.IsChecked = false;
			ChkGlassBlur.IsChecked = true;
			ChkStitch.IsChecked = true;
		}
		else if (tag == "meeting")
		{
			RbModeFeed.IsChecked = true;
			RbThemeCarbon.IsChecked = true;
			ChkFocus.IsChecked = false;
			ChkDualMic.IsChecked = true;
			ChkGlassBlur.IsChecked = true;
			ChkStitch.IsChecked = true;
		}
		HighlightQuickStartCard(tag);
		UpdateAppearancePreview();
		PreviewSelected();
	}

	private void HighlightQuickStartCard(string activeTag)
	{
		var onBorder = new SolidColorBrush(Color.FromArgb(140, 255, 255, 255));
		var offBorder = (Brush)FindResource("CardBorderBrush");
		BtnQsGaming.BorderBrush = activeTag == "gaming" ? onBorder : offBorder;
		BtnQsMedia.BorderBrush = activeTag == "media" ? onBorder : offBorder;
		BtnQsMeeting.BorderBrush = activeTag == "meeting" ? onBorder : offBorder;
	}

	private void BtnRefreshAudio_Click(object sender, RoutedEventArgs e)
	{
		string? preferredId = (CmbAudio.SelectedItem as AudioSourceOption)?.Id;
		RefreshAudioSources(preferredId);
	}

	private void Sliders_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
	{
		if (!_initializing)
		{
			TxtOpacityVal.Text = $"{(int)Math.Round(SldOpacity.Value)}%";
			TxtFontVal.Text = $"{(int)Math.Round(SldFont.Value)} px";
			UpdateAppearancePreview();
		}
	}

	private void AnimateWindowEntrance()
	{
		Motion.AnimateWindowEnter(WindowShell, WindowScale, WindowRise);
	}

	private void AnimatePanelIn(StackPanel panel)
	{
		if (!IsLoaded) return;
		Motion.AnimatePanelIn(panel);
	}

	private void BtnMinDot_Click(object sender, RoutedEventArgs e)
	{
		WindowState = WindowState.Minimized;
	}

	private void NavTab_Changed(object sender, RoutedEventArgs e)
	{
		if (_initializing || PanelAudio == null) return;
		PanelAudio.Visibility = NavAudio.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
		PanelAppearance.Visibility = NavAppearance.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
		PanelEngines.Visibility = NavEngines.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
		PanelVocab.Visibility = NavVocab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
		if (NavAudio.IsChecked == true) AnimatePanelIn(PanelAudio);
		else if (NavAppearance.IsChecked == true) { UpdateAppearancePreview(); AnimatePanelIn(PanelAppearance); }
		else if (NavEngines.IsChecked == true) AnimatePanelIn(PanelEngines);
		else if (NavVocab.IsChecked == true) { RefreshVocabList(); AnimatePanelIn(PanelVocab); }
		UpdatePageTitle();
	}

	internal void SelectTab(int index)
	{
		switch (index)
		{
			case 1: NavAppearance.IsChecked = true; break;
			case 2: NavEngines.IsChecked = true; break;
			case 3: NavVocab.IsChecked = true; break;
			default: NavAudio.IsChecked = true; break;
		}
	}

	private void UpdatePageTitle()
	{
		if (TxtPageTitle == null) return;
		if (NavAppearance.IsChecked == true)
		{
			TxtPageTitle.Text = Loc.Get("nav_appearance");
			if (TxtPageSub != null) TxtPageSub.Text = Loc.Get("sub_appearance");
		}
		else if (NavEngines.IsChecked == true)
		{
			TxtPageTitle.Text = Loc.Get("nav_engines");
			if (TxtPageSub != null) TxtPageSub.Text = Loc.Get("sub_engines");
		}
		else if (NavVocab.IsChecked == true)
		{
			TxtPageTitle.Text = Loc.Get("nav_vocab");
			if (TxtPageSub != null) TxtPageSub.Text = Loc.Get("sub_vocab");
		}
		else
		{
			TxtPageTitle.Text = Loc.Get("nav_audio");
			if (TxtPageSub != null) TxtPageSub.Text = Loc.Get("sub_audio");
		}
	}

	private void AppearancePreview_Changed(object sender, RoutedEventArgs e)
	{
		if (!_initializing) UpdateAppearancePreview();
	}

	private void UpdateAppearancePreview()
	{
		if (PreviewSurface == null) return;
		string theme = CurrentThemePreset;
		int op = (int)Math.Round(SldOpacity.Value);
		int fs = (int)Math.Round(SldFont.Value);
		bool showOrig = ChkShowOriginal.IsChecked == true;
		bool trTop = ChkTrOnTop.IsChecked == true;
		bool cleanNoBox = CurrentDisplayMode == "Clean" && ChkCleanNoBox.IsChecked == true;
		if (cleanNoBox)
		{
			PreviewSurface.CornerRadius = new CornerRadius(12);
			PreviewSurface.Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
			PreviewSurface.BorderBrush = new SolidColorBrush(Color.FromArgb(36, 255, 255, 255));
		}
		else if (theme == "HighContrast")
		{
			PreviewSurface.CornerRadius = new CornerRadius(13);
			PreviewSurface.Background = new SolidColorBrush(Color.FromArgb(252, 0, 0, 0));
			PreviewSurface.BorderBrush = Brushes.White;
		}
		else if (theme == "Frost")
		{
			PreviewSurface.CornerRadius = new CornerRadius(14);
			PreviewSurface.Background = new LinearGradientBrush(Color.FromArgb(242, 244, 247, 252), Color.FromArgb(248, 229, 234, 243), 90);
			PreviewSurface.BorderBrush = new SolidColorBrush(Color.FromArgb(42, 15, 23, 42));
		}
		else if (CurrentDisplayMode == "Clean")
		{
			PreviewSurface.CornerRadius = new CornerRadius(12);
			PreviewSurface.Background = new LinearGradientBrush(Color.FromArgb(236, 8, 10, 16), Color.FromArgb(244, 4, 5, 8), 90);
			PreviewSurface.BorderBrush = (Brush)FindResource("CardBorderBrush");
		}
		else if (CurrentDisplayMode == "Compact")
		{
			byte a = (byte)Math.Clamp((int)(op * 2.75), 180, 248);
			PreviewSurface.CornerRadius = new CornerRadius(22);
			PreviewSurface.Background = new LinearGradientBrush(Color.FromArgb(a, 10, 13, 20), Color.FromArgb((byte)Math.Min(252, a + 6), 4, 5, 8), 90);
			PreviewSurface.BorderBrush = (Brush)FindResource("WindowOuterRimBrush");
		}
		else if (theme == "CinemaGlass")
		{
			PreviewSurface.CornerRadius = new CornerRadius(14);
			byte a = (byte)Math.Clamp((int)(op * 2.15), 140, 215);
			PreviewSurface.Background = new LinearGradientBrush(Color.FromArgb(a, 8, 11, 17), Color.FromArgb((byte)Math.Min(232, a + 12), 4, 5, 9), 90);
			PreviewSurface.BorderBrush = (Brush)FindResource("WindowOuterRimBrush");
		}
		else
		{
			PreviewSurface.CornerRadius = new CornerRadius(14);
			byte a = (byte)Math.Clamp((int)(op * 2.82), 195, 250);
			PreviewSurface.Background = new LinearGradientBrush(Color.FromArgb(a, 10, 13, 20), Color.FromArgb((byte)Math.Min(252, a + 4), 4, 5, 8), 90);
			PreviewSurface.BorderBrush = (Brush)FindResource("WindowOuterRimBrush");
		}
		string orig = "Attends, je suis juste derrière toi.";
		string tr = Loc.Current == "tr" ? "Bekle, hemen arkandayım." : "Wait, I'm right behind you.";
		bool frostText = theme == "Frost" && !cleanNoBox;
		Brush origBr = frostText ? new SolidColorBrush(Color.FromRgb(82, 95, 118))
			: (theme == "HighContrast" ? new SolidColorBrush(Color.FromRgb(253, 224, 71)) : new SolidColorBrush(Color.FromRgb(148, 159, 178)));
		Brush trBr = frostText ? new SolidColorBrush(Color.FromRgb(11, 16, 26)) : Brushes.White;
		var shadow = cleanNoBox ? new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 7, ShadowDepth = 1.5, Direction = 270, Opacity = 0.96 } : null;
		PreviewLine1.Effect = shadow;
		PreviewLine2.Effect = shadow;
		double origFs = Math.Max(11.0, fs - 3.5);
		if (trTop)
		{
			PreviewLine1.Text = tr; PreviewLine1.Foreground = trBr; PreviewLine1.FontSize = fs; PreviewLine1.FontWeight = FontWeights.SemiBold; PreviewLine1.Visibility = Visibility.Visible;
			PreviewLine2.Text = orig; PreviewLine2.Foreground = origBr; PreviewLine2.FontSize = origFs; PreviewLine2.FontWeight = FontWeights.Normal; PreviewLine2.Visibility = showOrig ? Visibility.Visible : Visibility.Collapsed;
		}
		else
		{
			PreviewLine1.Text = orig; PreviewLine1.Foreground = origBr; PreviewLine1.FontSize = origFs; PreviewLine1.FontWeight = FontWeights.Normal; PreviewLine1.Visibility = showOrig ? Visibility.Visible : Visibility.Collapsed;
			PreviewLine2.Text = tr; PreviewLine2.Foreground = trBr; PreviewLine2.FontSize = fs; PreviewLine2.FontWeight = FontWeights.SemiBold; PreviewLine2.Visibility = Visibility.Visible;
		}
	}

	private void RefreshVocabList()
	{
		if (VocabList == null) return;
		var items = VocabService.LoadAll();
		VocabList.ItemsSource = items;
		TxtVocabEmpty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
		string unit = Loc.Current == "tr" ? "kelime" : Loc.Current == "fr" ? "mots" : "words";
		TxtVocabCount.Text = $"{items.Count} {unit}";
	}

	private void BtnDeleteVocab_Click(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement fe && fe.DataContext is VocabEntry entry)
		{
			VocabService.Remove(entry);
			RefreshVocabList();
		}
	}

	private void BtnExportAnki_Click(object sender, RoutedEventArgs e)
	{
		var items = VocabService.LoadAll();
		if (items.Count == 0) return;
		try
		{
			Microsoft.Win32.SaveFileDialog sfd = new()
			{
				Filter = "CSV File (*.csv)|*.csv",
				FileName = $"SweetVoice_Vocab_{DateTime.Now:yyyyMMdd}.csv"
			};
			if (sfd.ShowDialog() == true)
			{
				System.IO.File.WriteAllText(sfd.FileName, VocabService.BuildAnkiCsv(items), System.Text.Encoding.UTF8);
			}
		}
		catch
		{
		}
	}

	private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (e.LeftButton == MouseButtonState.Pressed) DragMove();
	}

	private string CurrentThemePreset =>
		RbThemeFrost.IsChecked == true ? "Frost" :
		RbThemeCinema.IsChecked == true ? "CinemaGlass" :
		RbThemeContrast.IsChecked == true ? "HighContrast" : "Carbon";

	private string CurrentDisplayMode =>
		RbModeClean.IsChecked == true ? "Clean" :
		RbModeCompact.IsChecked == true ? "Compact" :
		RbModeCinema.IsChecked == true ? "Cinema" : "Feed";

	private string SelectedModelTier =>
		RbModelTurbo.IsChecked == true && LocalWhisperService.IsTurboModelDownloaded ? "turbo" :
		RbModelSmall.IsChecked == true && LocalWhisperService.IsSmallModelDownloaded ? "small" : "base";

	private void SelectModelTierRadio(string? tier)
	{
		if (tier == "turbo" && LocalWhisperService.IsTurboModelDownloaded) RbModelTurbo.IsChecked = true;
		else if (tier == "small" && LocalWhisperService.IsSmallModelDownloaded) RbModelSmall.IsChecked = true;
		else RbModelBase.IsChecked = true;
	}

	private CancellationTokenSource? _pull;
	private void Offline_Click(object sender,RoutedEventArgs e)
	{
		CmbEngineMode.IsEnabled = OfflineSwitch.IsChecked != true;
		RefreshEngineSummary();
	}

	private async void Pull_Click(object sender,RoutedEventArgs e)
	{
		if (_pull!=null) { _pull.Cancel(); return; }
		using var cts = _pull = new CancellationTokenSource(TimeSpan.FromHours(2));
		PullModel.Content = Loc.Get("cancel_pull");
		PullStatus.Text = "Ollama…";
		try
		{
			await LocalTranslation.PullAsync(new Progress<string>(s=>{ if(_pull!=null) PullStatus.Text=s; }),cts.Token);
			PullStatus.Text = "✓ gemma3:4b";
		}
		catch(OperationCanceledException) { PullStatus.Text=""; }
		catch { PullStatus.Text=Loc.Get("pull_error"); }
		finally { _pull=null; PullModel.Content=Loc.Get("pull"); }
	}

	private void ModelTier_Click(object sender, RoutedEventArgs e)
	{
		if (sender == RbModelSmall && !LocalWhisperService.IsSmallModelDownloaded)
		{
			BtnDownloadSmall_Click(BtnDownloadSmall, e);
		}
		else if (sender == RbModelTurbo && !LocalWhisperService.IsTurboModelDownloaded)
		{
			BtnDownloadTurbo_Click(BtnDownloadTurbo, e);
		}
		else BindEngineModeCombo("FreeBuiltIn");
		RefreshEngineSummary();
	}

	private void RefreshSmallModelUi()
	{
		bool hasSmall = LocalWhisperService.IsSmallModelDownloaded;
		bool hasTurbo = LocalWhisperService.IsTurboModelDownloaded;

		BtnDownloadSmall.Visibility = hasSmall ? Visibility.Collapsed : Visibility.Visible;
		BtnDeleteSmall.Visibility = hasSmall ? Visibility.Visible : Visibility.Collapsed;
		TxtSmallModelStatus.Visibility = hasSmall ? Visibility.Visible : Visibility.Collapsed;
		if (hasSmall) TxtSmallModelStatus.Text = Loc.Get("lbl_small_ready");

		BtnDownloadTurbo.Visibility = hasTurbo ? Visibility.Collapsed : Visibility.Visible;
		BtnDeleteTurbo.Visibility = hasTurbo ? Visibility.Visible : Visibility.Collapsed;
		TxtTurboModelStatus.Visibility = hasTurbo ? Visibility.Visible : Visibility.Collapsed;
		if (hasTurbo) TxtTurboModelStatus.Text = Loc.Get("lbl_small_ready");

		if (RbModelSmall.IsChecked == true && !hasSmall) RbModelBase.IsChecked = true;
		if (RbModelTurbo.IsChecked == true && !hasTurbo) RbModelBase.IsChecked = true;
	}

	private void SetModelDownloading(bool busy)
	{
		BtnStart.IsEnabled = RbModelBase.IsEnabled = RbModelSmall.IsEnabled = RbModelTurbo.IsEnabled =
			BtnDownloadSmall.IsEnabled = BtnDownloadTurbo.IsEnabled = BtnDeleteSmall.IsEnabled = BtnDeleteTurbo.IsEnabled = !busy;
	}

	private async void BtnDownloadSmall_Click(object sender, RoutedEventArgs e)
	{
		SetModelDownloading(true);
		TxtSmallModelStatus.Visibility = Visibility.Visible;
		TxtSmallModelStatus.Foreground = Brushes.LightSteelBlue;
		try
		{
			await LocalWhisperService.DownloadTierModelAsync("small",
				(pct, msg) => Dispatcher.BeginInvoke(() => TxtSmallModelStatus.Text = msg),
				CancellationToken.None);
			RbModelSmall.IsChecked = true;
			BindEngineModeCombo("FreeBuiltIn");
			TxtSmallModelStatus.Foreground = Brushes.MediumAquamarine;
			RefreshSmallModelUi();
		}
		catch (Exception ex)
		{
			TxtSmallModelStatus.Foreground = Brushes.LightSalmon;
			TxtSmallModelStatus.Text = ex.GetType().Name;
			SelectModelTierRadio(ResultSettings.LocalModelTier);
		}
		finally
		{
			SetModelDownloading(false);
		}
	}

	private async void BtnDeleteSmall_Click(object sender, RoutedEventArgs e)
	{
		BtnDeleteSmall.IsEnabled = false;
		try
		{
			await LocalWhisperService.DeleteModelAsync("small");
			if (RbModelSmall.IsChecked == true) RbModelBase.IsChecked = true;
			RefreshSmallModelUi();
		}
		finally
		{
			BtnDeleteSmall.IsEnabled = true;
		}
	}

	private async void BtnDownloadTurbo_Click(object sender, RoutedEventArgs e)
	{
		SetModelDownloading(true);
		TxtTurboModelStatus.Visibility = Visibility.Visible;
		TxtTurboModelStatus.Foreground = Brushes.LightSteelBlue;
		try
		{
			await LocalWhisperService.DownloadTierModelAsync("turbo",
				(pct, msg) => Dispatcher.BeginInvoke(() => TxtTurboModelStatus.Text = msg),
				CancellationToken.None);
			RbModelTurbo.IsChecked = true;
			BindEngineModeCombo("FreeBuiltIn");
			TxtTurboModelStatus.Foreground = Brushes.MediumAquamarine;
			RefreshSmallModelUi();
		}
		catch (Exception ex)
		{
			TxtTurboModelStatus.Foreground = Brushes.LightSalmon;
			TxtTurboModelStatus.Text = ex.GetType().Name;
			SelectModelTierRadio(ResultSettings.LocalModelTier);
		}
		finally
		{
			SetModelDownloading(false);
		}
	}

	private async void BtnDeleteTurbo_Click(object sender, RoutedEventArgs e)
	{
		BtnDeleteTurbo.IsEnabled = false;
		try
		{
			await LocalWhisperService.DeleteModelAsync("turbo");
			if (RbModelTurbo.IsChecked == true) RbModelBase.IsChecked = true;
			RefreshSmallModelUi();
		}
		finally
		{
			BtnDeleteTurbo.IsEnabled = true;
		}
	}

	private void BtnCheckUpdates_Click(object sender, RoutedEventArgs e) => _ = CheckUpdatesAsync(true);

	private void ShowAvailableUpdate(UpdateInfo info)
	{
		_pendingUpdate = info;
		TxtUpdateMsg.Text = string.Format(Loc.Get("upd_available"), info.TagName);
		BtnUpdateNow.Content = Loc.Get("upd_btn");
		UpdateBanner.Visibility = Visibility.Visible;
	}

	private async Task CheckUpdatesAsync(bool manual)
	{
		if (!BtnCheckUpdates.IsEnabled) return;
		BtnCheckUpdates.IsEnabled = false;
		TxtCheckStatus.Text = manual ? Loc.Get("upd_checking") : "";
		try
		{
			var info = await UpdateService.CheckLatestAsync(reportErrors: true);
			if (_closed) return;
			TxtCheckStatus.Text = "";
			if (info != null) ShowAvailableUpdate(info);
			else
			{
				_pendingUpdate = null;
				UpdateBanner.Visibility = Visibility.Collapsed;
				if (manual) TxtCheckStatus.Text = Loc.Get("upd_current");
			}
		}
		catch
		{
			if (!_closed && manual) TxtCheckStatus.Text = Loc.Get("upd_error");
		}
		finally { BtnCheckUpdates.IsEnabled = true; }
	}

	private async void BtnUpdateNow_Click(object sender, RoutedEventArgs e)
	{
		if (_pendingUpdate == null) return;
		BtnUpdateNow.IsEnabled = false;
		BtnUpdateNow.Content = "0%";
		BtnCheckUpdates.IsEnabled=false;
		bool relaunch = await UpdateService.DownloadAndApplyUpdateAsync(
			_pendingUpdate,
			pct => Dispatcher.BeginInvoke(() => { if (!BtnUpdateNow.IsEnabled) BtnUpdateNow.Content = $"{pct}%"; }),
			CancellationToken.None);
		if (relaunch)
		{
			if (!_closed) DialogResult = false;
			Application.Current.Shutdown();
		}
		else
		{
			BtnUpdateNow.Content = Loc.Get("upd_btn");
			BtnUpdateNow.IsEnabled = true;
			BtnCheckUpdates.IsEnabled=true;
			TxtUpdateMsg.Text = Loc.Get("upd_failed");
		}
	}

	internal AppSettings BuildPreviewSettings()
	{
		return new AppSettings
		{
			UiLanguage = CurrentUiLang,
			SourceIso = (CmbSource.SelectedItem as LangOption)?.Iso ?? "auto",
			TargetIso = (CmbTarget.SelectedItem as LangOption)?.Iso ?? "tr",
			AllowEnglishMixing = ChkAllowEnMix.IsChecked == true,
			CustomNames = (TxtCustomNames.Text ?? "").Trim(),
			ThemePreset = CurrentThemePreset,
			DisplayMode = CurrentDisplayMode,
			CleanNoBox = ChkCleanNoBox.IsChecked == true,
			HideFromCapture = ChkHideCapture.IsChecked == true,
			TtsOutputDeviceId = (CmbTtsOutput.SelectedItem as AudioOutputOption)?.Id ?? "default",
			AutoSpeakReplies = ChkAutoSpeak.IsChecked == true,
			OriginalOnTop = ChkTrOnTop.IsChecked != true,
			LocalModelTier = SelectedModelTier,
			UseSmallWhisperModel = SelectedModelTier == "small",
			EnableGpuAcceleration = ChkEnableGpu.IsChecked == true,
			EcoMode = EcoSwitch.IsChecked == true,
			OfflineTranslation = OfflineSwitch.IsChecked == true,
			PersonalTerms = TermsBox.Text.Trim(),
			EnableSentenceStitching = ChkStitch.IsChecked == true,
			EnableGlassBlur = ChkGlassBlur.IsChecked == true,
			AutoCheckUpdates = ResultSettings.AutoCheckUpdates,
			AudioSourceId = (CmbAudio.SelectedItem as AudioSourceOption)?.Id ?? "default",
			IncludeMic = ChkDualMic.IsChecked == true,
			EngineName = SelectedEngineModeId,
			DeepgramKeyOrUrl = PwdDg.Text.Trim(),
			GroqKey = PwdGroq.Text.Trim(),
			DeepLKey = PwdDeepL.Text.Trim(),
			SonioxKey = PwdSoniox.Text.Trim(),
			GeminiKey = PwdGemini.Text.Trim(),
			OpacityPct = (int)Math.Round(SldOpacity.Value),
			FontSize = (int)Math.Round(SldFont.Value),
			NaturalColloquial = ChkSlang.IsChecked == true,
			FocusVocals = ChkFocus.IsChecked == true,
			WhisperBoost = ChkWhisper.IsChecked == true,
			ShowOriginal = ChkShowOriginal.IsChecked == true,
			ShowPreviousLine = ChkShowPrevious.IsChecked == true,
			AskOnStartup = ChkAskStartup.IsChecked == true,
			BarX = ResultSettings.BarX,
			BarY = ResultSettings.BarY,
			BarW = ResultSettings.BarW,
			BarH = ResultSettings.BarH
		};
	}

	private CancellationTokenSource? _probe;
	private async void BtnProbe_Click(object sender,RoutedEventArgs e)
	{
		if(_probe!=null) return;
		var cfg=BuildPreviewSettings();
		using var cts=new CancellationTokenSource();
		_probe=cts;
		BtnProbe.IsEnabled=false;
		ProbeResult.Visibility=Visibility.Visible;
		ProbeResult.Foreground=Brushes.LightSteelBlue;
		ProbeResult.Text=Loc.Get("testing_conn");
		try
		{
			var result=await Task.Run(()=>SpeechCheck.Run(cfg,cts.Token));
			if(cts.IsCancellationRequested || _closed) return;
			ProbeResult.Foreground=result.ok ? Brushes.MediumAquamarine : Brushes.LightSalmon;
			ProbeResult.Text=result.message;
		}
		catch(OperationCanceledException) { }
		catch(Exception ex) { if(!_closed) ProbeResult.Text=TranslationEngine.ConnectionFailure(ex); }
		finally { _probe=null; BtnProbe.IsEnabled=true; }
	}

	private async void BtnTestConn_Click(object sender, RoutedEventArgs e)
	{
		BtnTestConn.IsEnabled = false;
		TxtTestResult.Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184));
		TxtTestResult.Text = Loc.Get("testing_conn");

		AppSettings probeCfg = BuildPreviewSettings();
		string resolved = probeCfg.ResolveEffectiveEngine();
		try
		{
			if (SpeechCheck.ConfigurationIssue(probeCfg) is string issue) {
				TxtTestResult.Foreground=Brushes.LightSalmon;
				TxtTestResult.Text=issue;
				return;
			}
			using CancellationTokenSource cts = new CancellationTokenSource(probeCfg.OfflineTranslation ? 30000 : 6000);
			using TranslatorService tr = new TranslatorService();

			Task<(bool Ok, int LatencyMs, string Info)> trTask = tr.TestTranslateAsync(probeCfg, cts.Token);
			Task<(bool Ok, int LatencyMs, string Info)>? dgTask = resolved == "DeepgramNova3"
				? TranslationEngine.TestDeepgramAsync(probeCfg.DeepgramKeyOrUrl, cts.Token,probeCfg.SourceIso)
				: null;

			string errTag = Loc.Get("test_err");
			if (dgTask != null)
			{
				await Task.WhenAll(dgTask, trTask);
				var dg = await dgTask;
				var mt = await trTask;
				bool allOk = dg.Ok && mt.Ok;
				TxtTestResult.Foreground = new SolidColorBrush(allOk ? Color.FromRgb(52, 211, 153) : Color.FromRgb(248, 113, 113));
				TxtTestResult.Text = $"{(dg.Ok ? "OK" : errTag)} {dg.Info} · {(mt.Ok ? "OK" : errTag)} {mt.Info}";
			}
			else
			{
				var mt = await trTask;
				TxtTestResult.Foreground = new SolidColorBrush(mt.Ok ? Color.FromRgb(52, 211, 153) : Color.FromRgb(248, 113, 113));
				TxtTestResult.Text = $"{(mt.Ok ? "OK" : errTag)} {mt.Info}";
			}
		}
		catch (Exception ex)
		{
			TxtTestResult.Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113));
			TxtTestResult.Text = Loc.Get("test_err") + ": " + ex.GetType().Name;
		}
		finally
		{
			BtnTestConn.IsEnabled = true;
		}
	}

	private void BtnStart_Click(object sender, RoutedEventArgs e)
	{
		ResultSettings = BuildPreviewSettings();
		Loc.Current = ResultSettings.UiLanguage;
		DialogResult = true;
	}

	private bool _closingAnimated;
	private void BtnCancel_Click(object sender, RoutedEventArgs e)
	{
		if (_closingAnimated) return;
		_closingAnimated = true;
		Loc.Current = ResultSettings.UiLanguage;
		Motion.AnimateWindowExit(WindowShell, WindowScale, () =>
		{
			try { DialogResult = false; } catch { Close(); }
		});
	}
}
