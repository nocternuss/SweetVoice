using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using CanliCeviri;

partial class Checks {
 sealed class ReleaseHandler(string tag):HttpMessageHandler {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct) =>
       Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent("{\"tag_name\":\""+tag+"\"}")});
 }
 static void Ultra(){
    var release=new ReleaseHandler("v1.2.0");
    Check(UpdateService.CheckLatestAsync(handler:release,currentOverride:new Version(1,0,0,0)).GetAwaiter().GetResult()?.TagName=="v1.2.0","v1 upgrade");
    Check(UpdateService.CheckLatestAsync(handler:new ReleaseHandler("v"+UpdateService.CurrentVersionShort)).GetAwaiter().GetResult()==null,"same release");
    try {UpdateService.CheckLatestAsync(handler:new ReleaseHandler("invalid"),reportErrors:true).GetAwaiter().GetResult();Check(false,"invalid");}
    catch(System.Text.Json.JsonException){Check(true,"invalid");}
    var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
    app.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/SweetVoice;component/Theme.xaml",UriKind.Relative)});
    var cfg=new AppSettings{AutoCheckUpdates=false,AllowEnglishMixing=true,EnableSentenceStitching=false,EngineName="DeepgramNova3"};
    Check(LocalWhisperService.IsTurboModelDownloaded,"Ultra downloaded");
    foreach(var lang in new[]{"tr","en","fr"}){
       Loc.Current=cfg.UiLanguage=lang;
       var win=new SettingsWindow(cfg,false);
       Check(win.EcoSwitch.IsChecked==true && win.OfflineSwitch.IsChecked==false && win.EcoLabel.Text.Length>0,"eco UI");
       Check(win.BtnCheckUpdates.Content.ToString()==Loc.Get("upd_check"),"button "+lang);
       if(lang=="tr"){
          Check(win.BuildPreviewSettings().EngineName=="DeepgramNova3","initial cloud");
          win.RbModelTurbo.IsChecked=true;
          win.RbModelTurbo.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
       }
       Check(win.BuildPreviewSettings().ResolveEffectiveEngine()=="FreeBuiltIn","Ultra activates Whisper");
       Check(win.RbModelTurbo.IsChecked==true,"radio "+lang);
       cfg=win.BuildPreviewSettings();
       Check(cfg.LocalModelTier=="turbo" && !cfg.UseSmallWhisperModel && cfg.AllowEnglishMixing && !cfg.EnableSentenceStitching,"save "+lang);
       win.Close();
    }
    using var tr=new TranslatorService();
    using var engine=new TranslationEngine(tr);
    engine.Start(cfg,16000,paused:true);
    Check(LocalWhisperService.PreferredTier=="turbo","engine tier");
    Check(LocalWhisperService.EnsureReadyAsync(Console.WriteLine,CancellationToken.None).GetAwaiter().GetResult() && LocalWhisperService.LoadedTier=="turbo","loaded");
    engine.SetReplyTarget("fr");
    Check(cfg.TargetIso=="fr","reply language");
    Check(SpeechPhrases.Lookup("Sesin gelmiyo!","tr","fr")=="Je ne t'entends pas!","negative");
    Check(SpeechPhrases.Lookup("Beni bekleme","tr","en")=="Don't wait for me.","negation");
    Check(SpeechPhrases.Lookup("Siktir git","tr","fr")=="Va te faire foutre.","tone");
    Check(SpeechPhrases.Lookup("Beni bekleme, eve git","tr","en")==null,"unknown suffix");
    foreach(bool eco in new[]{false,true,false,true}){
    int i=0;
    var watch=System.Diagnostics.Stopwatch.StartNew();
    foreach(var expected in new[]{"Can you hear me?","You're cutting out.","Wait a second.","I can't hear you.","I'm coming now.","Don't wait for me."}){
       string wav=$"work/tr{i++}.wav";
       if(!System.IO.File.Exists(wav))continue;
       var (text,lang)=LocalWhisperService.TranscribeWavAsync(System.IO.File.ReadAllBytes(wav),"tr",null,CancellationToken.None,eco:eco).GetAwaiter().GetResult();
       string translated=SpeechPhrases.Lookup(text,lang,"en");
       Console.WriteLine($"{text} -> {translated}");
       Check(lang=="tr" && translated==expected,wav);
    }
    Console.WriteLine($"Eco {eco}: {watch.ElapsedMilliseconds}ms"); }
    Console.WriteLine(LocalWhisperService.FormatReadyStatus());
 }
}
