using System.Net.Http;
using System.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Reflection;
using CanliCeviri;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

partial class Checks {
 static int count,fail;
 static void Check(bool ok,string label) {count++; if(!ok){fail++;Console.WriteLine("FAIL "+label);}}
 static JsonElement Packet(bool final, params (int speaker,string text,double start,double conf)[] parts) {
    var words=parts.SelectMany(x=>x.text.Split(' ').Select((word,i)=>new {word,speaker=x.speaker,start=x.start+.15*i,end=x.start+.15*(i+1),confidence=x.conf})).ToArray();
    return JsonSerializer.SerializeToElement(new {type="Results",is_final=final,speech_final=final,channel=new {alternatives=new[]{new {transcript=string.Join(" ",words.Select(x=>x.word)),confidence=words.Average(x=>x.confidence),words}}}});
 }
 static void Turns() {
    var rows=new List<(int id,int speaker,string lang,string text,bool final)>();
    int id=0;
    TranslationEngine.TurnStream Stream(bool dual=false) {rows.Clear();return new(dual,!dual,()=>++id,(i,s,l,t,c,f)=>rows.Add((i,s,l,t,f)));}
    using(var s=Stream()){
      s.Accept(Packet(true,(0,"Can you",0,.95)),""); Thread.Sleep(400);
      s.Accept(Packet(false,(0,"hear me",.7,.95)),"");Thread.Sleep(450);
      Check(rows.All(x=>!x.final),"old timer");
      s.Accept(Packet(true,(0,"hear me",.7,.95)),"");s.Finish();
      Check(rows.Select(x=>x.id).Distinct().Count()==1 && rows.Last().text=="Can you hear me","breath");
    }
    using(var s=Stream()){
      s.Accept(Packet(true,(0,"Follow me",0,.95)),"");Thread.Sleep(200);
      s.Accept(Packet(false,(1,"I cannot",.5,.95)),"");
      Check(rows.Any(x=>x.final && x.speaker==0 && x.text=="Follow me") && rows.Last().speaker==1,"interrupt");
      s.Accept(Packet(true,(1,"I cannot",.5,.95),(0,"Try again",.75,.95)),"");s.Finish();
      Check(rows.Where(x=>x.final).Select(x=>x.text).SequenceEqual(new[]{"Follow me","I cannot","Try again"}),"overlap");
    }
    using(var s=Stream()){
      var p=new[]{(0,"I can help",0d,.95),(1,"Thank you",.45,.94)};
      s.Accept(Packet(false,p),"");Check(rows.Last().speaker==1,"interim speaker");
      s.Accept(Packet(true,p),"");s.Finish();Check(rows.Count(x=>x.final)==2,"interim replay");
    }
    using(var s=Stream(true)){
      s.Accept(Packet(false,(2,"Figure",0,.96)),"en");Thread.Sleep(125);Check(rows.Count==0,"glitch");
      var fr=Packet(true,(4,"je suis ici",0,.98),(5,"aïe canne oui",.55,.47),(4,"viens avec moi",1.1,.99));
      var en=Packet(true,(8,"jessie see",0,.48),(7,"I can help",.55,.98),(8,"van a wake",1.1,.45));
      s.Accept(fr,"fr");s.Accept(en,"en");s.Accept(fr,"fr");s.Finish();
      var finals=rows.Where(x=>x.final).ToList();
      Check(finals.Select(x=>x.lang).SequenceEqual(new[]{"fr","en","fr"}),"bilingual");
      Check(finals[0].speaker==finals[^1].speaker && finals[0].speaker!=finals[1].speaker,"mapping");
      Check(finals.Select(x=>x.text).SequenceEqual(new[]{"je suis ici","I can help","viens avec moi"}),"dual transcript");
    }
    var longText=string.Join(" ",Enumerable.Repeat("Please follow me, this way.",20));
    var all=new List<string>();
    while(TranslationEngine.TrySplitLongUtterance(longText,0,out var a,out var b)){all.Add(a);longText=b;}
    all.Add(longText);Check(string.Join(" ",all).Trim()==string.Join(" ",Enumerable.Repeat("Please follow me, this way.",20)),"segmentation");
 }
 static void Languages(){
    string[] samples={"en I don't know what you are doing here","fr Je ne sais pas ce que tu fais ici","de Ich weiß nicht was du hier machst","es No sé lo que estás haciendo aquí","tr Bugün bizimle oyun oynamak ister misin","ru Привет как у тебя дела","it Non so cosa stai facendo qui","pt Eu não sei o que você está fazendo aqui","nl Ik weet niet wat je hier doet","pl Nie wiem co tutaj robisz","sv Jag vet inte vad du gör här","ro Nu știu ce faci aici","ja 今日は元気ですか","ko 안녕하세요 여러분","ar كيف حالك اليوم","hi आप कैसे हैं"};
    foreach(string s in samples){
      string code=s[..2], sentence=s[3..];
      string actual=LangDetector.Detect(sentence,"auto","","tr");
      Check(actual==code,code+" got "+actual);
      Check(LangDetector.Detect(sentence,code,"fr","tr")==code,"lock "+code);
    }
    Check(LangDetector.Detect("Bonjour","auto","ar","tr")!="ar","script");
    Check(LangDetector.IsLikelyScriptHallucination("مرحبا",.42,.4),"noise");
    Check(SlangNaturalizer.PostPolish("Tek atış yapın.","tr",true)=="Tek atış yapın.","no HP");
    Check(SlangNaturalizer.PreProcess("He's super low","en")=="He's super low","no invented health");
    foreach(var s in new[]{"Hey. Wait.","Attends. Regarde.","Warte. Schau.","Espera. Mira."}) Check(SlangNaturalizer.PreProcess(s).Contains(','),s);

    // Deep FR street/verlan/banlieue/Québécois/Belgian/elision tests
    Check(LangDetector.Detect("Wesh frérot, chuis vénère, j'ai le seum de ouf.","auto","","tr")=="fr","detect fr street");
    Check(LangDetector.Detect("Faque icitte il fait frette pantoute.","auto","","tr")=="fr","detect fr quebecois");
    Check(SlangNaturalizer.PreProcess("Wesh frérot, chuis vénère et j'ai le seum.","fr").Contains("je suis") && SlangNaturalizer.PreProcess("Wesh frérot, chuis vénère et j'ai le seum.","fr").Contains("très énervé"),"fr verlan normalize");
    Check(SlangNaturalizer.PreProcess("Chais pas, y'a un truc chelou, je m'en balek.","fr").Contains("je ne sais pas") && SlangNaturalizer.PreProcess("Chais pas, y'a un truc chelou, je m'en balek.","fr").Contains("bizarre"),"fr elision+argot");
    Check(SlangNaturalizer.PreProcess("Faque icitte ça coûte nonante euros.","fr").Contains("alors") && SlangNaturalizer.PreProcess("Faque icitte ça coûte nonante euros.","fr").Contains("quatre-vingt-dix"),"fr regional");

    // Deep EN UK/MLE/Roadman/AAVE/Scottish/Australian/contraction tests
    Check(LangDetector.Detect("Yo bruv, wagwan, innit? I'm knackered.","auto","","tr")=="en","detect en uk mle");
    Check(LangDetector.Detect("Y'all finna go? Deadass no cap, I ain't got time.","auto","","tr")=="en","detect en aave");
    Check(SlangNaturalizer.PreProcess("Y'all finna go? I ain't got time, deadass.","en").Contains("you all") && SlangNaturalizer.PreProcess("Y'all finna go? I ain't got time, deadass.","en").Contains("about to") && SlangNaturalizer.PreProcess("Y'all finna go? I ain't got time, deadass.","en").Contains("seriously"),"en aave normalize");
    Check(SlangNaturalizer.PreProcess("Wagwan bruv, I'm knackered, innit.","en").Contains("what is going on") && SlangNaturalizer.PreProcess("Wagwan bruv, I'm knackered, innit.","en").Contains("exhausted"),"en uk mle normalize");
    Check(SlangNaturalizer.PreProcess("I dinnae know, see you this arvo.","en").Contains("don't") && SlangNaturalizer.PreProcess("I dinnae know, see you this arvo.","en").Contains("afternoon"),"en scottish+aussie");
    Check(SpeechPhrases.Lookup("C'est chelou","fr","tr")!=null && SpeechPhrases.Lookup("J'ai la flemme","fr","tr")!=null,"fr street phrases");
    Check(SpeechPhrases.Lookup("No cap","en","tr")!=null && SpeechPhrases.Lookup("Fair enough","en","tr")!=null,"en street phrases");
    Check(TranslationEngine.ListenOptions("fr",16000,includeKeyterms:true,universalEn:false).Contains("keyterm=wesh"),"dg fr keyterms");
    Check(TranslationEngine.ListenOptions("fr",16000,includeKeyterms:true,universalEn:false).Contains("profanity_filter=false"),"dg no profanity censor");
    Check(TranslationEngine.ListenOptions("fr",16000,includeKeyterms:true,universalEn:false).Contains("ta%20gueule"),"dg fr ta gueule keyterm");
    Check(TranslationEngine.ListenOptions("fr",16000,includeKeyterms:true,customNames:"Lucas, Enzo").Contains("keyterm=Lucas"),"dg custom names");
    Check(SpeechPhrases.Lookup("Ta gueule","fr","tr")=="Kapa çeneni.","ta gueule instant");
    Check(TranslationEngine.ListenOptions("en",16000,includeKeyterms:true).Contains("keyterm=innit"),"dg en keyterms");
    Check(SlangNaturalizer.PreProcess("C'est chelou, lowkey innit.","fr").Contains("bizarre") && SlangNaturalizer.PreProcess("C'est chelou, lowkey innit.","fr").Contains("honestly"),"universal EN slang inside FR");
    Check(SlangNaturalizer.RestoreCustomNames("Ask lucas today.","Bugün lucas'a sor.",new[]{"Lucas"}).Contains("Lucas"),"custom name restore");
    var fakeRel=UpdateService.ParseReleaseJson("{\"tag_name\":\"v4.1.2\",\"html_url\":\"https://github.com/nocternuss/SweetVoice/releases/tag/v4.1.2\",\"assets\":[{\"name\":\"SweetVoice-v4.1.2-win-x64.zip\",\"browser_download_url\":\"https://github.com/nocternuss/SweetVoice/releases/download/v4.1.2/SweetVoice-v4.1.2-win-x64.zip\",\"size\":110000000}]}",new Version(1,0,0));
    Check(fakeRel!=null && UpdateService.IsNewerVersion(fakeRel.LatestVersion,new Version(1,0,0)) && fakeRel.AssetUrl==null,"update service parse");
    Check(UpdateService.TryParseTagVersion("v1", out var v1Parsed) && v1Parsed==new Version(1,0,0) && !UpdateService.IsNewerVersion(v1Parsed,new Version(1,0,0)),"update service v1 tag");
    Check(!UpdateService.IsNewerVersion(new Version(4,0,0),new Version(4,0,0)),"update service same version");
    Check(new AppSettings().ResolveEffectiveEngine()=="FreeBuiltIn","zero-api default Whisper");
    // v5.0 VocabService + SummaryService + Dual-Channel You speaker tests
    var sampleRows=new[]{new HistoryRow{UttId=1,SpeakerId=0,TimeStr="15:00:01",MetaTag="S1 · FR",OriginalText="On passe par la gauche ?",TranslatedText="Soldan mı gidelim?"},new HistoryRow{UttId=2,SpeakerId=HistoryRow.YouSpeakerId,TimeStr="15:00:04",MetaTag="You · TR",OriginalText="Evet, geliyorum.",TranslatedText="Yes, I'm coming."}};
    Check(SummaryService.BuildLocalBrief(sampleRows,"en").Contains("2 lines") && SummaryService.BuildLocalBrief(sampleRows,"en").Contains("Soldan mı gidelim?"),"local brief builder");
    Check(VocabService.BuildAnkiCsv(new[]{new VocabEntry("chelou","weird","fr","en","C'est chelou",DateTime.UtcNow)}).Contains("\"chelou\",\"weird\""),"anki csv export");
    Check(sampleRows[1].SpeakerBrush!=sampleRows[0].SpeakerBrush,"you speaker distinct color");
    // v5.1 Acoustic speech/noise VAD, local F0 speaker clustering, overlap dedup, case-insensitive MT cache
    byte[] MakeTonePcm(double hz, double amp, int ms){
      int n=16*ms; byte[] b=new byte[n*2];
      for(int i=0;i<n;i++){short s=(short)(Math.Clamp(amp*Math.Sin(2*Math.PI*hz*i/16000.0),-1,1)*32767); b[i*2]=(byte)(s&0xFF); b[i*2+1]=(byte)((s>>8)&0xFF);}
      return b;
    }
    Check(SpeechAcousticAnalyzer.IsLikelyHumanSpeech(MakeTonePcm(220,0.2,300),out float f0Low,out float zLow) && f0Low>180 && f0Low<260,"speech F0 voice detected");
    Check(!SpeechAcousticAnalyzer.IsLikelyHumanSpeech(MakeTonePcm(35,0.3,300),out _,out _),"reject sub-bass explosion");
    Check(!SpeechAcousticAnalyzer.IsLikelyHumanSpeech(MakeTonePcm(7600,0.2,300),out _,out _),"reject ultrasonic hiss");
    var spkCluster=new SpeechAcousticAnalyzer.SpeakerClusterState();
    int sA1=spkCluster.AssignSpeaker(115f,0.06f,1000);
    int sA2=spkCluster.AssignSpeaker(122f,0.07f,2000);
    int sB1=spkCluster.AssignSpeaker(245f,0.14f,3000);
    Check(sA1==0 && sA2==0 && sB1==1,"local speaker F0 clustering separates voices");
    Check(SpeechAcousticAnalyzer.DeduplicateOverlap("Wait behind the door right now","right now I see them")=="I see them","overlap dedup");
    using(var ciSvc=new TranslatorService(new Mock{Delay=false})){
      ciSvc.Configure(new AppSettings{NaturalColloquial=false});
      var m1=ciSvc.TranslateAsync("Hold the line.","en","tr",true,CancellationToken.None).GetAwaiter().GetResult();
      var m2=ciSvc.TranslateAsync("hold the line","en","tr",true,CancellationToken.None).GetAwaiter().GetResult();
      Check(m1.Success && m2.Success && m2.ElapsedMs==0,"case-insensitive MT cache");
    }

    // SweetVoice GPU/Streaming/Stitching/EchoGate/6D Speaker checks
    var stab=new SpeechAcousticAnalyzer.LocalAgreementStabilizer();
    Check(stab.Stabilize(1,"I think we should go")=="I think we should go","local agreement tick 1");
    Check(stab.Stabilize(1,"I think we should leave now")=="I think we should leave now","local agreement tick 2 locks prefix");
    Check(stab.Stabilize(1,"Eye think we should stay")=="I think we should stay","local agreement preserves locked prefix");
    Check(stab.Stabilize(2,"Fresh line")=="Fresh line","local agreement resets on new utt");

    var stitcher=new SentenceStitcher();
    var st1=stitcher.TryStitch(10,0,"en","I really think that",1000);
    var st2=stitcher.TryStitch(11,0,"en","he is coming soon.",2100);
    var st3=stitcher.TryStitch(12,0,"en","Next sentence.",2600);
    Check(!st1.Stitched && st2.Stitched && st2.UttId==10 && st2.MergedText=="I really think that he is coming soon.","sentence stitcher merges dangling clause");
    Check(!st3.Stitched && st3.UttId==12,"sentence stitcher stops after terminal punctuation");

    var echoGate=new DualMicEchoGate();
    echoGate.RecordSystemRms(0.18f,5000);
    Check(echoGate.IsLikelyAcousticBleed(0.04f,5080),"echo gate suppresses weak speaker bleed");
    Check(!echoGate.IsLikelyAcousticBleed(0.15f,5080),"echo gate passes strong near-field user voice");
    echoGate.RecordSystemTranscript("We should rotate to site B right now",5100);
    Check(echoGate.IsLikelyEchoTranscript("should rotate to site B right now",5800),"echo gate drops delayed lexical echo");
    Check(!echoGate.IsLikelyEchoTranscript("Okay I am coming with flash",5900),"echo gate keeps real user reply");

    var spk6d=new SpeechAcousticAnalyzer.SpeakerClusterState();
    int f1=spk6d.AssignSpeaker(new SpeechAcousticAnalyzer.VoiceSignature(135f,0.08f,0.60f,0.25f,0.10f,0.05f),1000);
    int f2=spk6d.AssignSpeaker(new SpeechAcousticAnalyzer.VoiceSignature(138f,0.15f,0.10f,0.20f,0.45f,0.25f),2000);
    Check(f1==0 && f2==1,"6D vocal formant clustering separates same-pitch speakers");
    Check(LocalWhisperService.ContainsNonLatinScript("مرحبا كيف حالك"),"detects Arabic hallucination script");
    Check(!LocalWhisperService.ContainsNonLatinScript("C'est vraiment carré, on y va"),"allows clean French Latin text");
    Check(!new AppSettings().AllowEnglishMixing,"allow English mixing defaults off for strict language lock");
    Check(SpeechPhrases.Lookup("Siktir git","tr","fr")=="Va te faire foutre." && SpeechPhrases.Lookup("Siktir git","tr","en")=="Fuck off.","Turkish profanity instant TR->FR/EN");
    Check(SpeechPhrases.Lookup("Boş yapma","tr","fr")=="Arrête de dire de la merde.","Turkish slang instant TR->FR");
    Check(SlangNaturalizer.PreProcess("napıyosun amk boş yapma","tr").Contains("ne yapıyorsun") && SlangNaturalizer.PreProcess("napıyosun amk boş yapma","tr").Contains("sikeyim"),"Turkish slang & profanity pre-process");

    // Speaker overlap / interruption test: Speaker 1 jumps in mid-draft over Speaker 0 at lower confidence!
    var ovRows=new List<(int id,int spk,string lang,string text,bool final)>();
    int oid=0;
    using(var os=new TranslationEngine.TurnStream(false,false,()=>++oid,(i,s,l,t,c,f)=>ovRows.Add((i,s,l,t,f)),enFrOnly:true)){
      os.Accept(Packet(false,(0,"Je voulais te dire un truc",0.0,.92)),"");
      os.Accept(Packet(false,(1,"Ta gueule",0.5,.58)),"");
      os.Accept(Packet(true,(0,"Je voulais te dire un truc",0.0,.92),(1,"Ta gueule",0.5,.62)),"");
      os.Finish();
      Check(ovRows.Any(x=>x.final && x.spk==1 && x.text.Contains("Ta gueule")),"overlap speaker B preserved");
      Check(ovRows.Where(x=>x.final).All(x=>x.lang is "fr" or "en"),"enFrOnly zero random langs");
    }

    // enFrOnly must reject foreign Deepgram multi tags (e.g. "es"/"nl") and classify strictly FR/EN
    var lockRows=new List<string>();
    int lid=0;
    using(var ls=new TranslationEngine.TurnStream(false,false,()=>++lid,(i,s,l,t,c,f)=>{if(f)lockRows.Add(l);},enFrOnly:true)){
      var fakeEs=JsonSerializer.SerializeToElement(new {type="Results",is_final=true,speech_final=true,channel=new {alternatives=new[]{new {transcript="Ta gueule frérot",confidence=.88,languages=new[]{"es"},words=new[]{new{word="Ta",speaker=0,start=0.0,end=0.15,confidence=.88,language="es"},new{word="gueule",speaker=0,start=0.15,end=0.35,confidence=.88,language="es"},new{word="frérot",speaker=0,start=0.35,end=0.55,confidence=.88,language="es"}}}}}});
      ls.Accept(fakeEs,""); ls.Finish();
      Check(lockRows.Count==1 && lockRows[0]=="fr","enFrOnly blocks Spanish mislabel");
    }

    // Whisper-sensitive DSP tests (soft speech lift + recovery after loud burst + zero silence pumping)
    var wdsp=new VoiceDspChain{WhisperBoost=true}; wdsp.Reset(16000);
    double wOut=0;
    for(int k=0;k<8000;k++){float s=0.004f*MathF.Sin(2*MathF.PI*500*k/16000); float y=wdsp.ProcessSample(s,out _); if(k>=3200) wOut+=y*y;}
    double wRms=Math.Sqrt(wOut/4800.0);
    Check(wRms>0.035,"whisper boost lifts -48 dBFS speech cleanly (rms="+wRms.ToString("F4")+")");
    // Loud shout -> 220ms silence -> soft whisper recovery
    for(int k=0;k<3200;k++) wdsp.ProcessSample(0.85f*MathF.Sin(2*MathF.PI*400*k/16000),out _);
    for(int k=0;k<3520;k++) wdsp.ProcessSample(0f,out _);
    double recOut=0;
    for(int k=0;k<6400;k++){float y=wdsp.ProcessSample(0.004f*MathF.Sin(2*MathF.PI*500*k/16000),out _); if(k>=2400) recOut+=y*y;}
    Check(Math.Sqrt(recOut/4000.0)>0.03,"whisper recovers fast after loud burst");

    // Quiet finalized 1-word slang in TurnStream must not be silently dropped
    var qRows=new List<(int id,string text,bool final)>();
    int qid=0;
    using(var qs=new TranslationEngine.TurnStream(true,false,()=>++qid,(i,s,l,t,c,f)=>qRows.Add((i,t,f)))){
      qs.Accept(Packet(true,(0,"Wesh",0,.38)),"fr"); qs.Finish();
      Check(qRows.Any(x=>x.final && x.text=="Wesh"),"quiet final 1-word slang preserved");
    }

    // All-providers-cooldown resilience (must not throw IndexOutOfRangeException)
    using(var cooldownSvc=new TranslatorService(new Mock{Delay=false})){
      var provField=typeof(TranslatorService).GetField("_providers",BindingFlags.NonPublic|BindingFlags.Instance)!;
      var provs=(Array)provField.GetValue(cooldownSvc)!;
      long future=DateTime.UtcNow.AddMinutes(5).Ticks;
      foreach(object ep in provs) ep.GetType().GetField("CooldownUntilTicks")!.SetValue(ep,future);
      var res=cooldownSvc.TranslateAsync("This is a cooldown resilience test sentence.","en","tr",true,CancellationToken.None).GetAwaiter().GetResult();
      Check(res!=null,"all-cooldown no crash");
    }
    var sw=Stopwatch.StartNew();
    for(int i=0;i<10000;i++) LangDetector.Detect(samples[i%samples.Length][3..],"auto","","tr");
    Console.WriteLine("Detection mean ms "+sw.Elapsed.TotalMilliseconds/10000);
 }
 static void Audio(){
    using var a=new AudioCapture();using var b=new AudioCapture();
    float[] signal=Enumerable.Range(0,48000).Select(i=>(float)(.65*Math.Sin(2*Math.PI*880*i/48000))).ToArray();
    var whole=a.DownsampleTo16kPcm(signal,48000);
    var split=signal.Chunk(113).SelectMany(chunk=>b.DownsampleTo16kPcm(chunk,48000)).ToArray();
    Check(whole.Length==32000 && whole.SequenceEqual(split),"FIR continuity");
    var fir=VoiceDspChain.BuildFir48To16();
    Check(fir.SequenceEqual(fir.Reverse()) && Math.Abs(fir.Sum()-1)<.00001,"linear phase");
    var stop=Enumerable.Range(80,160).Max(i=>System.Numerics.Complex.Abs(fir.Select((c,k)=>c*System.Numerics.Complex.FromPolarCoordinates(1,2*Math.PI*i*100*k/48000)).Aggregate((x,y)=>x+y)));
    Console.WriteLine("Stop band peak dB "+20*Math.Log10(stop));Check(stop<.001,"alias rejection");
    var dsp=new VoiceDspChain();dsp.Reset(48000);
    Check(signal.All(v=>Math.Abs(dsp.ProcessSample(v*10,out _))<.97),"limiter");
    var sources=AudioCapture.ListSources();
    Check(sources.Select(x=>x.Id).Distinct().Count()==sources.Count,"sources");
    Console.WriteLine("Sources "+sources.Count);
 }
 static void Live(){
    try{
      using var a=new AudioCapture();using var p=new ProcessLoopbackCapture((uint)Environment.ProcessId);
      long n=0,clips=0;double sum=0;int processFrames=0;
      a.OnAudioChunk+=(native,sr,data,rms)=>{for(int i=0;i<data.Length;i+=2){double v=BitConverter.ToInt16(data,i)/32768d;sum+=v*v;n++;if(Math.Abs(v)>.99)clips++;}};
      a.Start("primary");
      try {p.OnPcm16k+=(data,rms)=>{if(rms>0)processFrames++;};p.Start();}catch(Exception ex){Console.WriteLine("Process unavailable "+ex.GetType().Name);}
      using var player=new WasapiOut();
      player.Init(new SignalGenerator(48000,2){Frequency=540,Gain=.018,Type=SignalGeneratorType.Sin}.Take(TimeSpan.FromMilliseconds(440)).ToWaveProvider());
      player.Play();Thread.Sleep(900);player.Stop();a.Stop();
      Console.WriteLine($"Loopback samples {n}, RMS {Math.Sqrt(sum/Math.Max(n,1))}, nearClip {clips}, process frames {processFrames}");
      Check(n>0&&sum>0&&clips==0,"loopback");Check(processFrames>0,"process audio");
    }catch(Exception e){Console.WriteLine("Audio unavailable "+e.GetType().Name);Check(false,"loopback unavailable");}
 }
 static void Render(Window w,string file,double width,double height) {
    var root=(FrameworkElement)w.Content;
    root.Measure(new Size(width,height));
    var size=new Size(width,Math.Min(height,Math.Ceiling(root.DesiredSize.Height)));
    if(w is OverlayWindow) size=new Size(width,height);
    root.Arrange(new Rect(size));root.UpdateLayout();
    var bmp=new RenderTargetBitmap((int)size.Width,(int)size.Height,96,96,PixelFormats.Pbgra32);
    bmp.Render(root);
    var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
    using var fs=File.Create(file+".png");encoder.Save(fs);
 }
 sealed class Mock:HttpMessageHandler {
    public List<string> Hosts=new();
    public bool Delay;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct) {
       Hosts.Add(req.RequestUri.Host);
       if(Delay && Hosts.Count==1) await Task.Delay(700,ct);
       string json=req.RequestUri.AbsolutePath.EndsWith("single") ? "[[[\"Bekle\"]],null,\"en\"]" : "[\"Bekle\",\"en\"]";
       return new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(json)};
    }
 }
 static void Network(){
    foreach(bool slow in new[]{false,true}){
      var mock=new Mock{Delay=slow};
      using var svc=new TranslatorService(mock);
      var quick=svc.TranslateAsync("Wait","en","tr",false,CancellationToken.None).GetAwaiter().GetResult();
      Check(quick.Success && quick.TranslatedText=="Bekle." && mock.Hosts.Count==0,"wait local without network");
      svc.Configure(new AppSettings{NaturalColloquial=false});
      var r=svc.TranslateAsync("Wait","en","tr",false,CancellationToken.None).GetAwaiter().GetResult();
      var cached=svc.TranslateAsync("Wait","en","tr",true,CancellationToken.None).GetAwaiter().GetResult();
      Check(r.Success && r.TranslatedText=="Bekle","mock MT");
      Check(cached.Success && cached.ElapsedMs==0,"cache");
      Check(mock.Hosts.Count==(slow?2:1)&&mock.Hosts.Distinct().Count()==mock.Hosts.Count,"hedge host");
    }
    var cfg=new AppSettings{GroqKey=Guid.NewGuid().ToString()};
    var transform=typeof(AppSettings).GetMethod("TransformKeys",BindingFlags.NonPublic|BindingFlags.Instance);
    var encrypted=(AppSettings)transform.Invoke(cfg,new object[]{true});
    var restored=(AppSettings)transform.Invoke(encrypted,new object[]{false});
    Check(encrypted.GroqKey!=cfg.GroqKey && restored.GroqKey==cfg.GroqKey,"settings protection");
 }
 static void Speech(){
    using var tts=new System.Speech.Synthesis.SpeechSynthesizer();
    Console.WriteLine("Voices: "+string.Join(",",tts.GetInstalledVoices().Select(x=>x.VoiceInfo.Culture.Name)));
    using var wav=new MemoryStream();
    tts.SetOutputToWaveStream(wav);tts.Speak("Hello my friend. How are you today?");tts.SetOutputToNull();
    wav.Position=0;
    using var recognizer=new System.Speech.Recognition.SpeechRecognitionEngine(new System.Globalization.CultureInfo("en-US"));
    recognizer.LoadGrammar(new System.Speech.Recognition.DictationGrammar());
    recognizer.SetInputToWaveStream(wav);
    var result=recognizer.Recognize();
    Console.WriteLine("English synthetic recognition: "+result?.Text);
    Check(result!=null && result.Text.Length>0,"English speech");
 }
 
 static void Pump(int ms) {
    var frame=new System.Windows.Threading.DispatcherFrame();
    var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};
    timer.Tick+=(_,_)=>{timer.Stop();frame.Continue=false;};
    timer.Start();
    System.Windows.Threading.Dispatcher.PushFrame(frame);
 }
 static void TestFocus(){
    foreach(int rate in new[]{16000,48000}){
       var focus=new VocalFocus(rate);
       int delay=rate==16000?256:512;
       double orig=0,side=0,pureError=0;
       var pure=new VocalFocus(rate);
       var speech=File.Exists("voice.pcm")? File.ReadAllBytes("voice.pcm"):Array.Empty<byte>();
       float Voice(int i)=>speech.Length>i*(48000/rate)*4 ? BitConverter.ToSingle(speech,i*(48000/rate)*4): (float)Math.Sin(2*Math.PI*i*315/rate)*.05f;
       for(int i=0;i<rate*2;i++){
          float v=Voice(i);
          float noise=(float)Math.Sin(i*2*Math.PI*1710/rate)*.08f;
          float y=focus.Mix(v+noise,v);
          float c=pure.Mix(v,v);
          if(i<delay) continue;
          double truth=Voice(i-delay);
          orig+=Math.Pow(.04*Math.Sin((i-delay)*2*Math.PI*1710/rate),2);
          side+=Math.Pow(y-truth,2);
          pureError+=Math.Pow(c-truth,2);
       }
       Console.WriteLine($"Focus {rate} Hz, error reduction {10*Math.Log10(orig/side):F2} dB, centered RMS error {Math.Sqrt(pureError/(rate*2)):E2}");
       Check(side<orig*.4 && pureError<1e-5,"stereo focus "+rate);
    }
 }
 static void Ui(bool testAudio){
    var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
    app.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/SweetVoice;component/Theme.xaml",UriKind.Relative)});
    var cfg=new AppSettings{SourceIso="fr"};
    foreach(var lang in new[]{"en","tr","fr"}){
      cfg.UiLanguage=lang; Loc.Current=lang;
      var settings=new SettingsWindow(cfg,true);
      Check(settings.Title.Contains("v"+UpdateService.CurrentVersionShort) && settings.BtnProbe.Content.ToString().Length>0,"visible version "+lang);
      Render(settings,"Settings-"+lang,settings.Width,settings.Height);
      settings.SelectTab(2);
      settings.ApiDrawer.Visibility=Visibility.Visible;
      Render(settings,"Expanded-"+lang,settings.Width,settings.Height);
      if(lang=="en"){
        settings.SelectTab(1);
        Render(settings,"Appearance-en",settings.Width,settings.Height);
        var sDark=new SettingsWindow(new AppSettings{UiLanguage="en",ThemePreset="Dark",AutoCheckUpdates=false},true);
        sDark.SelectTab(1);
        Render(sDark,"Appearance-dark",sDark.Width,sDark.Height);
        var sWhite=new SettingsWindow(new AppSettings{UiLanguage="en",ThemePreset="White",AutoCheckUpdates=false},true);
        sWhite.SelectTab(1);
        Render(sWhite,"Appearance-white",sWhite.Width,sWhite.Height);
      }
    }
    cfg.UiLanguage="tr";
    Loc.Current="tr";
    if(testAudio){
       var dlg=new SettingsWindow(new AppSettings{UiLanguage="tr",AudioSourceId="primary"},true){ShowInTaskbar=false,ShowActivated=false,Opacity=0};
       dlg.Show();Pump(680);
       using var player=new WasapiOut();
       player.Init(new SignalGenerator(48000,2){Frequency=520,Gain=.016,Type=SignalGeneratorType.Sin}.Take(TimeSpan.FromMilliseconds(620)).ToWaveProvider());
       player.Play();Pump(400);
       Console.WriteLine($"Meter {dlg.SignalLabel.Text}, {dlg.SignalFill.Width:F1}");
       Check(dlg.SignalLabel.Text==Loc.Get("audio_ok") && dlg.SignalFill.Width>1,"on-screen meter");
       player.Stop();
       Pump(1450);
       if(dlg.SignalLabel.Text!=Loc.Get("audio_ok")) Check(dlg.SignalFill.Width<1,"meter decay");
       dlg.CmbAudio.SelectedItem=dlg.CmbAudio.Items.OfType<AudioSourceOption>().First(a=>a.Id.Equals("proc:Spotify",StringComparison.OrdinalIgnoreCase));
       Pump(700);
       if(Process.GetProcessesByName("Spotify").Length==0)
          Check(dlg.SignalLabel.Text==Loc.Get("audio_waiting") && dlg.SignalFill.Width==0,"wait for Spotify");
       dlg.Close();Pump(140);
    }
    var w=new OverlayWindow(cfg);
    var flags=BindingFlags.Instance|BindingFlags.NonPublic;
    var status=typeof(OverlayWindow).GetMethod("SetStatus",flags);
    string error=TranslationEngine.ConnectionFailure(new Exception("test",new System.Net.Sockets.SocketException(11001)));
    Check(error==Loc.Get("dns_error"),"dns detail");
    status.Invoke(w,new object[]{error,true});
    status.Invoke(w,new object[]{"Nova-3…",false});
    typeof(OverlayWindow).GetMethod("UpdateHint",flags).Invoke(w,null);
    Check(w.TxtStatus.Text==error,"reconnect error persists");
    Render(w,"NoInput",480,160);
    status.Invoke(w,new object[]{"Nova-3",false});
    void Send(int id,int speaker,string lang,string orig,string tr,bool final){
      typeof(OverlayWindow).GetMethod("HandleSubtitleUpdate",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(w,new object[]{new SubtitleUpdate{UttId=id,SpeakerId=speaker,DetectedLang=lang,OriginalText=orig,TranslatedText=tr,IsFinal=final}});
    }
    Send(1,0,"fr","Attends, je suis derrière toi.","Bekle, arkandayım.",true);
    Send(2,1,"en","I see them by the bridge.","Onları köprünün yanında görüyorum.",true);
    Send(3,0,"fr","On passe par la gauche ?","Soldan mı gidelim?",false);
    Render(w,"Feed",700,320);
    Render(w,"Compact",460,275);
    var enCfg=new AppSettings{UiLanguage="en",SourceIso="auto",TargetIso="en",OpacityPct=88};
    Loc.Current="en";
    var wEn=new OverlayWindow(enCfg);
    status.Invoke(wEn,new object[]{"Whisper AI (Built-in)",false});
    void SendEn(int id,int speaker,string lang,string orig,string tr,bool final){
      typeof(OverlayWindow).GetMethod("HandleSubtitleUpdate",flags)!.Invoke(wEn,new object[]{new SubtitleUpdate{UttId=id,SpeakerId=speaker,DetectedLang=lang,OriginalText=orig,TranslatedText=tr,IsFinal=final}});
    }
    SendEn(1,0,"fr","Attends, je suis juste derrière toi.","Wait, I'm right behind you.",true);
    SendEn(2,HistoryRow.YouSpeakerId,"tr","Tamam, iki dakikaya oradayım.","Okay, I'll be there in two minutes.",true);
    SendEn(3,0,"fr","On passe par la gauche ?","Should we go left?",false);
    Render(wEn,"Feed-en",680,296);

    // v1.1 Clean Mode & Compact Mode visual renders
    var cleanCfg=new AppSettings{UiLanguage="en",SourceIso="fr",TargetIso="en",DisplayMode="Clean",OpacityPct=84};
    var wClean=new OverlayWindow(cleanCfg);
    status.Invoke(wClean,new object[]{"Whisper AI (Built-in)",false});
    typeof(OverlayWindow).GetMethod("HandleSubtitleUpdate",flags)!.Invoke(wClean,new object[]{new SubtitleUpdate{UttId=1,SpeakerId=0,SpeakerName="Baptiste",DetectedLang="fr",OriginalText="Attends, je suis juste derrière toi.",TranslatedText="Wait, I'm right behind you.",IsFinal=true}});
    typeof(OverlayWindow).GetMethod("HandleSubtitleUpdate",flags)!.Invoke(wClean,new object[]{new SubtitleUpdate{UttId=2,SpeakerId=1,DetectedLang="fr",OriginalText="On passe par la gauche ?",TranslatedText="Should we go left?",IsFinal=false}});
    Render(wClean,"Clean-en",680,220);

    var compactCfg=new AppSettings{UiLanguage="en",SourceIso="fr",TargetIso="en",DisplayMode="Compact",OpacityPct=88};
    var wComp=new OverlayWindow(compactCfg);
    status.Invoke(wComp,new object[]{"Whisper AI (Built-in)",false});
    typeof(OverlayWindow).GetMethod("SetCompactCollapsed",flags)!.Invoke(wComp,new object[]{true,false});
    Render(wComp,"Compact-en",680,48);

    // Narrow 529px Turkish Overlay states (Feed + HistoryDrawer + ReplyBar + White Theme + 480px min width)
    Loc.Current="tr";
    var tr529Cfg=new AppSettings{UiLanguage="tr",SourceIso="ru",TargetIso="tr",ThemePreset="Dark",DisplayMode="Compact",OpacityPct=91,FontSize=14,BarW=529,BarH=232};
    var wTr=new OverlayWindow(tr529Cfg);
    status.Invoke(wTr,new object[]{"Whisper AI · Dahili · Ultra (Vulkan GPU)",false});
    typeof(OverlayWindow).GetMethod("HandleSubtitleUpdate",flags)!.Invoke(wTr,new object[]{new SubtitleUpdate{UttId=1,SpeakerId=0,DetectedLang="ru",OriginalText="Подожди, я прямо за тобой.",TranslatedText="Bekle, hemen arkandayım.",IsFinal=true}});
    typeof(OverlayWindow).GetMethod("HandleSubtitleUpdate",flags)!.Invoke(wTr,new object[]{new SubtitleUpdate{UttId=2,SpeakerId=1,DetectedLang="ru",OriginalText="Пошли налево?",TranslatedText="Soldan mı gidelim?",IsFinal=false}});
    Render(wTr,"Overlay-tr-529",529,232);
    wTr.BtnToggleHistory.IsChecked=true;
    typeof(OverlayWindow).GetMethod("BtnToggleHistory_Click",flags)!.Invoke(wTr,new object[]{wTr.BtnToggleHistory,new RoutedEventArgs()});
    Render(wTr,"Overlay-tr-history-529",529,276);
    wTr.BtnReplyToggle.IsChecked=true;
    typeof(OverlayWindow).GetMethod("BtnReplyToggle_Click",flags)!.Invoke(wTr,new object[]{wTr.BtnReplyToggle,new RoutedEventArgs()});
    Render(wTr,"Overlay-tr-reply-529",529,332);
    Render(wTr,"Overlay-tr-480",480,290);

    var whiteOvCfg=new AppSettings{UiLanguage="tr",SourceIso="ru",TargetIso="tr",ThemePreset="White",DisplayMode="Feed",OpacityPct=92,FontSize=15};
    var wWhite=new OverlayWindow(whiteOvCfg);
    status.Invoke(wWhite,new object[]{"Whisper AI · Dahili",false});
    typeof(OverlayWindow).GetMethod("HandleSubtitleUpdate",flags)!.Invoke(wWhite,new object[]{new SubtitleUpdate{UttId=1,SpeakerId=0,DetectedLang="ru",OriginalText="Подожди, я прямо за тобой.",TranslatedText="Bekle, hemen arkandayım.",IsFinal=true}});
    typeof(OverlayWindow).GetMethod("HandleSubtitleUpdate",flags)!.Invoke(wWhite,new object[]{new SubtitleUpdate{UttId=2,SpeakerId=HistoryRow.YouSpeakerId,DetectedLang="tr",OriginalText="Tamam, geliyorum.",TranslatedText="Хорошо, я иду.",IsFinal=true}});
    Render(wWhite,"Overlay-white-tr",660,240);

    Loc.Current="tr";
    var history=(System.Collections.Generic.IList<HistoryRow>)((System.ComponentModel.ICollectionView)w.FeedList.ItemsSource).SourceCollection;
    Send(4,1,"en","I can stay.","Kalabilirim.",false);
    Send(4,1,"en","I cannot stay.","",false);
    Check(history.Last().TranslatedText=="","negation clears stale draft");
    Send(4,1,"en","I cannot stay.","Kalamam.",true);
    Send(4,1,"en","I can stay.","Kalabilirim.",false);
    Check(history.Last().TranslatedText=="Kalamam.","late partial blocked");
    cfg.EngineName="SonioxRealtime";
    Send(5,1,"en","I can","Yapabilirim",false);
    Send(5,1,"en","I can't come","Gelemem",false);
    Check(history.Last().TranslatedText=="Gelemem","joint subtitle update");
    Send(7,1,"en","Yes","Evet",true);
    Send(6,1,"en","No","Hayır",true);
    Check(history.Last().UttId==7 && history[^2].UttId==6,"out of order translation");
    for(int id=8;id<310;id++) Send(id,id%2,"en","Stay here","Burada kal",true);
    Check(history.Count==200 && history.Last().UttId==309,"history bounded");
    cfg.EngineName="DeepgramNova3";
    Send(310,1,"en","I can","Yapabilirim",false);
    Send(310,1,"en","I can't drive","",false);
    Send(310,1,"en","I can","Yapabilirim",false);
    Check(history.Last().TranslatedText.Length==0,"corrected source rejects delayed response");
    Send(310,1,"en","I can't drive","Araba kullanamıyorum.",true);
    Check(history.Last().TranslatedText=="Araba kullanamıyorum.","negative final visible");
    Render(w,"Corrected",630,270);
 }
 [STAThread] static int Main(string[] args){
    if(args.Contains("--v2")){ Languages(); Turns(); Audio(); SignalTests(); ReplayTests(); V2(); Ultra(); Console.WriteLine($"Checks {count}, failures {fail}");return fail; }
    if(args.Contains("--ultra")){Ultra();Console.WriteLine($"Checks {count}, failures {fail}");return fail;}
    if(args.Contains("--speed")){Speed().GetAwaiter().GetResult();Console.WriteLine($"Speed {count} failures {fail}");return fail;}
    if(args.Contains("--mix")){MixedLoopback();return fail;}
    if(args.Contains("--recognize")){RecognizeFile();return 0;}
    if(args.Contains("--audit")){Audit(); ProbeRelay().GetAwaiter().GetResult(); Console.WriteLine($"Audit {count}, failures {fail}");return fail;}
    if(!args.Contains("--route")){Audit();ProbeRelay().GetAwaiter().GetResult();}
    if(args.FirstOrDefault()=="--route") return Route(args);
    Speed().GetAwaiter().GetResult();SignalTests();ReplayTests();Details().GetAwaiter().GetResult();Timing().GetAwaiter().GetResult();Languages();Turns();Audio();Network();Transport().GetAwaiter().GetResult();if(args.Contains("--audio"))RecognizeFile();if(args.Contains("--audio")){Live();MixedLoopback();AudioTransport().GetAwaiter().GetResult();}TestFocus();Ui(args.Contains("--audio"));
    Console.WriteLine($"Checks {count}, failures {fail}");return fail;
 }
}
