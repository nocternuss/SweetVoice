using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Text.Json;
using System.Linq;
using CanliCeviri;
partial class Checks {
 sealed class FileResponse(string path):HttpMessageHandler {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StreamContent(File.OpenRead(path))});
 }
 sealed class OllamaTest:HttpMessageHandler {
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
        var json=JsonDocument.Parse(await req.Content.ReadAsStringAsync(ct)).RootElement;
        Check(req.RequestUri.IsLoopback && json.GetProperty("options").GetProperty("num_gpu").GetInt32()==0,"no GPU offload");
        Check(json.GetProperty("prompt").GetString().Contains("history"),"context included");
        return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("{\"response\":\"Bonjour.\"}")};
    }
 }
 static void V2(){
    var cfg=new AppSettings{OfflineTranslation=true,EngineName="DeepgramNova3",PersonalTerms="[fr>tr] salut = selamlar"};
    using var tr=new TranslatorService();
    tr.Configure(cfg);
    Check(cfg.ResolveEffectiveEngine()=="FreeBuiltIn" && cfg.EcoMode,"defaults");
    string T(string t,string src,string tgt)=>tr.TranslateAsync(t,src,tgt,true,CancellationToken.None).GetAwaiter().GetResult().TranslatedText;
    Check(T("salut","fr","tr")=="selamlar","dictionary");
    Check(T("Wesh frérot, ça dit quoi ?","fr","tr")=="Naber kanka?","oral FR");
    Check(T("Ne anlatıyon amk?","tr","fr")=="Mais tu racontes quoi, putain ?","oral TR");
    Check(T("Şaka yaptım","tr","en")=="I was joking.","tone");
    Check(Conversation.Tone("lol").Contains("playful") && Conversation.Tone("yeah right").Contains("irony"),"tone hints");
    for(int i=0;i<20;i++)tr.PushContext("item"+i,"n"+i);
    Check(tr.ContextCount==16,"bounded memory");
    tr.PushContext("Sesim geliyor mu?","Can you hear me?");
    Check(T("Geliyor","tr","fr")=="Je t'entends.","contextual");
    using var loop=new HttpClient(new OllamaTest()){BaseAddress=new Uri("http://127.0.0.1:11434/api/")};
    Check(LocalTranslation.TranslateAsync("Hello","en","fr","history","",CancellationToken.None,loop).GetAwaiter().GetResult()=="Bonjour.","loopback");
    var stitch=new SentenceStitcher();
    stitch.TryStitch(1,1,"tr","Bence.",100);
    Check(stitch.TryStitch(2,1,"tr","gitmeliyiz.",900).MergedText=="Bence gitmeliyiz.","rejoin");
    stitch.TryStitch(3,1,"tr","Eğer",2100);
    Check(!stitch.TryStitch(4,2,"tr","hayır",2500).Stitched,"speaker separation");
    var speaker=new SpeechAcousticAnalyzer.SpeakerClusterState();
    int first=speaker.AssignSpeaker(145,.11f,100);
    Check(speaker.AssignSpeaker(0,.14f,400)==first && speaker.AssignSpeaker(0,.14f,4000)==-1,"whisper continuation");
    var click=new byte[32044];
    BitConverter.GetBytes((short)27000).CopyTo(click,2044);
    SpeechAcousticAnalyzer.SuppressClicks(click);
    Check(BitConverter.ToInt16(click,2044)==2250 && !SpeechAcousticAnalyzer.AnalyzeSpeech(click,out _),"suppress impulse");
    var quiet=new byte[32044];
    Check(!SpeechAcousticAnalyzer.LiftQuietVoice(quiet) && !SpeechAcousticAnalyzer.AnalyzeSpeech(quiet,out _),"silence");
    if(File.Exists("work/tr0.wav")){
        var wave=File.ReadAllBytes("work/tr0.wav");
        var pcm=System.Runtime.InteropServices.MemoryMarshal.Cast<byte,short>(wave.AsSpan(44));
        int max=0;foreach(short sample in pcm)max=Math.Max(max,Math.Abs((int)sample));
        for(int i=0;i<pcm.Length;i++)pcm[i]=(short)(pcm[i]*280/max);
        Check(SpeechAcousticAnalyzer.LiftQuietVoice(wave) && SpeechAcousticAnalyzer.AnalyzeSpeech(wave,out _),"quiet speech");
    }
    string dir=Directory.CreateTempSubdirectory("SweetVoiceTest").FullName;
    string live=Path.Combine(dir,"test.exe"), backup=live+".previous", staged=live+".stage";
    File.WriteAllText(live,"old");
    try{UpdateService.Swap(live,staged,backup);}catch(IOException){}
    Check(File.ReadAllText(live)=="old","rollback");
    File.WriteAllText(staged,"new");
    UpdateService.Swap(live,staged,backup);
    Check(File.ReadAllText(live)=="new"&& File.ReadAllText(backup)=="old","swap");
    var path="outputs/SweetVoice-Lite.exe";
    if(File.Exists(path)){
       string tag="v"+System.Diagnostics.FileVersionInfo.GetVersionInfo(path).ProductVersion;
       using var stream=File.OpenRead(path);
       string hash="sha256:"+Convert.ToHexString(SHA256.HashData(stream));
       var meta=JsonSerializer.Serialize(new{tag_name=tag,assets=new[]{
          new{name="SweetVoice.exe",browser_download_url="https://invalid.invalid/x",digest=hash,size=stream.Length},
          new{name=UpdateService.PackageName,browser_download_url=UpdateService.DownloadUrl(tag),digest=hash,size=stream.Length}}});
       var info=UpdateService.ParseReleaseJson(meta,new Version(1,0,0));
       Check(info.AssetUrl.EndsWith("Lite.exe"),"asset selection");
       using var http=new HttpClient(new FileResponse(path));
       UpdateService.StageAsync(info,http,staged,null,CancellationToken.None).GetAwaiter().GetResult();
       Check(new FileInfo(staged).Length==stream.Length,"verified package");
       File.Delete(staged);
       foreach(var wrong in new[]{info with{Digest="sha256:"+new string('0',64)},info with{AssetUrl="https://invalid.invalid/x"},info with{AssetSize=stream.Length+1}}){
          try {UpdateService.StageAsync(wrong,http,staged,null,CancellationToken.None).GetAwaiter().GetResult();Check(false,"unsafe update");}
          catch(InvalidDataException){Check(true,"safe failure");}
          File.Delete(staged);
       }
    }
    File.Delete(live);File.Delete(backup);
    string gzTest=Path.Combine(dir,"model.bin.gz"), rawTest=Path.Combine(dir,"model.bin");
    byte[] payload=Enumerable.Range(0,4096).Select(i=>(byte)(i%17)).ToArray();
    using(var fs=File.Create(gzTest)) using(var gz=new System.IO.Compression.GZipStream(fs,System.IO.Compression.CompressionLevel.Optimal)) gz.Write(payload);
    byte[] restored=LocalWhisperService.ReadModelBytesAsync(gzTest,rawTest,CancellationToken.None).GetAwaiter().GetResult();
    Check(restored.SequenceEqual(payload),"compressed .bin.gz model roundtrip");
    File.Delete(gzTest);

    // v1.1 SpeakerProfiles 6D voice persistence + SpeechTtsService + UpdateService v1.1 checks
    string spkPath = Path.Combine(dir, "speakers.json");
    try
    {
        SpeakerProfiles.SetPathForTest(spkPath);
        var sigBaptiste = new SpeechAcousticAnalyzer.VoiceSignature(128f, 0.085f, 0.42f, 0.30f, 0.18f, 0.10f);
        var sigOther = new SpeechAcousticAnalyzer.VoiceSignature(248f, 0.16f, 0.12f, 0.22f, 0.42f, 0.24f);
        SpeakerProfiles.SaveOrUpdate("Baptiste", sigBaptiste);
        SpeakerProfiles.SetPathForTest(spkPath); // force reload from disk
        var loadedProfiles = SpeakerProfiles.LoadAll();
        Check(loadedProfiles.Count == 1 && loadedProfiles[0].Name == "Baptiste", "speaker profile disk persist");
        var freshCluster = new SpeechAcousticAnalyzer.SpeakerClusterState();
        int bId = freshCluster.AssignSpeaker(new SpeechAcousticAnalyzer.VoiceSignature(131f, 0.088f, 0.40f, 0.31f, 0.19f, 0.10f), 1000);
        int oId = freshCluster.AssignSpeaker(sigOther, 2000);
        Check(freshCluster.GetMatchedName(bId) == "Baptiste" && freshCluster.GetMatchedName(oId) == null, "speaker profile 6D auto-match");
    }
    finally
    {
        SpeakerProfiles.SetPathForTest(null);
        if (File.Exists(spkPath)) File.Delete(spkPath);
    }
    var ttsDevs = SpeechTtsService.ListOutputDevices();
    Check(ttsDevs.Count >= 1 && ttsDevs[0].Id == "default", "tts output devices");
    Check(SpeechTtsService.NormalizeTtsLang("fr-FR") == "fr" && SpeechTtsService.NormalizeTtsLang("tr") == "tr", "tts lang normalize");
    Check(SpeechTtsService.SplitIntoTtsChunks(new string('a', 120) + ". " + new string('b', 120), 150).Count == 2, "tts chunk split");
    Check(UpdateService.TryParseTagVersion("v1.1", out var v11) && v11 == new Version(1, 1, 0) && UpdateService.IsNewerVersion(v11, new Version(1, 0, 0)), "v1.1 newer than v1");
    Check(UpdateService.CurrentVersionShort == "1.1.0", "current version 1.1.0");
    Check(ThemePalette.Normalize("Glass") == "Glass" &&
          ThemePalette.Normalize("CinemaGlass") == "Glass" &&
          ThemePalette.Normalize("Dark") == "Dark" &&
          ThemePalette.Normalize("Carbon") == "Dark" &&
          ThemePalette.Normalize("HighContrast") == "Dark" &&
          ThemePalette.Normalize("White") == "White" &&
          ThemePalette.Normalize("Frost") == "White", "3-theme normalize and legacy migration");
    Check(TranslationEngine.IsHallucination("İzlediğiniz için teşekkür ederim.") &&
          TranslationEngine.IsHallucination("Musique") &&
          TranslationEngine.IsHallucination("Merci d’avoir regardé.") &&
          TranslationEngine.IsHallucination("Sous-titrage ST' 501") &&
          TranslationEngine.IsHallucination("Sous-titrage Société Radio-Canada") &&
          TranslationEngine.IsHallucination("Altyazı M.K.") &&
          TranslationEngine.IsHallucination("Vielen Dank fürs Zuschauen") &&
          TranslationEngine.IsHallucination("Natural spoken English.") &&
          TranslationEngine.IsHallucination("yeah yeah yeah") &&
          !TranslationEngine.IsHallucination("Teşekkür ederim.") &&
          !TranslationEngine.IsHallucination("Wait, I'm right behind you."), "whisper hallucination guard");

    // Token-confidence phantom gate: drops low-confidence silence/music/wrong-lang outputs while keeping clear speech
    Check(LocalWhisperService.ShouldRejectSegment("Evet.", 0f, 0.67f, 0.87f, 0.14f, 0.14f, 1, false) &&
          LocalWhisperService.ShouldRejectSegment("Bye.", 0f, 0.48f, 0.86f, 0.16f, 0.16f, 1, false) &&
          LocalWhisperService.ShouldRejectSegment("Thank you.", 0f, 0.74f, 1.0f, 0.25f, 0.62f, 2, false) &&
          LocalWhisperService.ShouldRejectSegment("Wait, je suis derrière toi", 0f, 0.52f, 0.93f, 0.06f, 0.51f, 6, false) &&
          !LocalWhisperService.ShouldRejectSegment("Thank you.", 0f, 0.77f, 1.0f, 0.91f, 0.94f, 2, false) &&
          !LocalWhisperService.ShouldRejectSegment("Yes.", 0f, 0.62f, 0.80f, 0.80f, 0.80f, 1, false) &&
          !LocalWhisperService.ShouldRejectSegment("Wait, I am right behind you.", 0f, 0.80f, 1.0f, 0.76f, 0.95f, 7, false), "token confidence phantom gate");

    // Steady unvoiced pink noise must be rejected by acoustic analyzer before reaching Whisper
    var pinkRng = new Random(42);
    byte[] pinkWav = new byte[44 + 16000 * 2 * 2];
    float pinkLp = 0f;
    for (int i = 0; i < 32000; i++)
    {
        pinkLp = pinkLp * 0.85f + ((float)pinkRng.NextDouble() * 2f - 1f) * 0.15f;
        short s = (short)Math.Clamp(pinkLp * 0.06f * 32767f, -32768f, 32767f);
        pinkWav[44 + i * 2] = (byte)(s & 0xFF);
        pinkWav[44 + i * 2 + 1] = (byte)((s >> 8) & 0xFF);
    }
    Check(!SpeechAcousticAnalyzer.AnalyzeSpeech(pinkWav, out _), "reject steady pink noise");

    Directory.Delete(dir);
 }
}
