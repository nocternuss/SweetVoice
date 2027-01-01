using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using CanliCeviri;
using NAudio.Wave;
partial class Checks {
 static async Task Details(){
    var mock=new Delayed();
    using var tr=new TranslatorService(mock);
    foreach(var (src,tgt,input,expected) in new (string,string,string,string)[]{
      ("en","tr","Can you hear me?","Beni duyabiliyor musun?"),("fr","tr","T’es où ?","Neredesin?"),
      ("en","tr","Don't shoot!","Ateş etme!"),("fr","tr","Je ne t’entends pas.","Seni duyamıyorum."),
      ("tr","en","Beni bekle!","Wait for me!"),("de","tr","Ich brauche Hilfe.","Yardıma ihtiyacım var."),
      ("ru","tr","Где ты?","Neredesin?"),("es","tr","¿Qué pasó?","Ne oldu?"),
      ("en","fr","Where are you?","Où es-tu ?"),("fr","tr","Suis-moi !","Beni takip et!"),
      ("fr","tr","Y a quelqu’un derrière toi.","Arkanda biri var."),("en","tr","I can't hear you.","Seni duyamıyorum.")
    }){
      var r=await tr.TranslateAsync(input,src,tgt,true,CancellationToken.None);
      Check(r.TranslatedText==expected && r.ElapsedMs==0,"phrase: "+input);
    }
    Check(mock.calls==0,"whole phrase local");
    Check(SpeechPhrases.Lookup("He didn't say don't shoot.","en","tr")==null,"don't overwrite a clause");
    Check(SpeechPhrases.Lookup("Wait for me at the gate.","en","tr")==null,"preserve extra words");
    Check(SpeechPhrases.Lookup("Wait for me.","fr","tr")==null,"phrase source lock");
    Check(SpeechPhrases.Lookup("Wait for me.","en","ja")==null,"unsupported target fallback");
    Check(TranslationEngine.ListenOptions("fr",16000).Contains("language=multi&language_hint=fr&language_hint=en"),"universal EN hint on FR");
    Check(TranslationEngine.ListenOptions("en",16000,includeKeyterms:true).Contains("&language=en&") && TranslationEngine.ListenOptions("en",16000,includeKeyterms:true).Contains("keyterm=innit"),"dedicated EN mode");
    Check(!TranslationEngine.ListenOptions("auto",16000).Contains("hint"),"automatic params");
    Check(TranslationEngine.ListenOptions("fr",16000,universalEn:false).Contains("&language=fr&"),"French strict params");
    foreach(string ui in new[]{"tr","fr","en"}){
        Loc.Current=ui;Check(!LangOption.SourceLanguages.Any(l=>l.Iso is "en+fr" or "enfr-fast"),"clean source list "+ui);
    }
    Loc.Current="en";
    using var engine=new TranslationEngine(tr);
    var type=typeof(TranslationEngine);
    const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
    var pipe=System.Threading.Channels.Channel.CreateUnbounded<byte[]>();
    type.GetField("_pcmChannel",flags).SetValue(engine,pipe);
    type.GetField("_running",flags).SetValue(engine,true);
    type.GetField("_activeEngine",flags).SetValue(engine,"GroqWhisper");
    var buf=new byte[640];
    for(int k=0;k<8;k++) engine.PushAudio(buf,16000,buf,.02f);
    await Task.Delay(380);
    type.GetMethod("FlushIfIdle",flags).Invoke(engine,new object[]{CancellationToken.None});
    Check(pipe.Reader.TryRead(out var wav) && wav.Length==5164,"WASAPI stops on silence");
    for(int k=0;k<8;k++) engine.PushAudio(buf,16000,buf,.02f);
    for(int k=0;k<16;k++) engine.PushAudio(buf,16000,buf,0);
    Check(pipe.Reader.TryRead(out var ended) && ended.Length==15404 && !pipe.Reader.TryRead(out _),"quiet end samples");
    for(int k=0;k<8;k++) engine.PushAudio(buf,16000,buf,.02f);
    engine.IsPaused=true;
    for(int k=0;k<180;k++)engine.PushAudio(buf,16000,buf,.3f);
    engine.IsPaused=false;
    for(int k=0;k<18;k++) engine.PushAudio(buf,16000,buf,0f);
    Check(!pipe.Reader.TryRead(out _),"paused audio not mixed on resume");
    type.GetField("_activeEngine",flags).SetValue(engine,"DeepgramNova3");
    engine.IsPaused=true; engine.IsPaused=false;
    for(int k=0;k<50;k++)engine.PushAudio(buf,16000,buf,.4f);
    engine.IsPaused=true;
    Check(!pipe.Reader.TryRead(out _),"clear streaming queue on pause");
    engine.IsPaused=false;
    engine.PushAudio(buf,16000,buf,.4f);
    Check(pipe.Reader.TryRead(out _) && !pipe.Reader.TryRead(out _),"first frame after resume");
    engine.IsPaused=true;engine.IsPaused=false;
    type.GetField("_activeEngine",flags).SetValue(engine,"GroqWhisper");
    for(int k=0;k<25;k++)engine.PushAudio(buf,16000,buf,.032f);
    for(int k=0;k<11;k++)engine.PushAudio(buf,16000,buf,0f);
    Check(!pipe.Reader.TryRead(out _),"don't split at a brief hesitation");
    engine.PushAudio(buf,16000,buf,0f);
    Check(pipe.Reader.TryRead(out var phrase) && phrase.Length==44+37*640,"regular phrase ends at 240ms");
    var rows=new List<(int id,string lang,string words)>();
    int counter=0;
    using(var s=new TranslationEngine.TurnStream(true,false,()=>++counter,(id,sp,l,t,c,final)=>{if(final)rows.Add((sp,l,t));})){
       s.Accept(Packet(true,(1,"I see you",0,.99),(2,"a van dam",.45,.42)),"en");
       s.Accept(Packet(true,(4,"assez vieux oui",0,.49),(4,"viens avec moi",.45,.97)),"fr"); s.Finish();
       Check(rows.Count==2 && rows[0].id!=rows[1].id && rows[0].words=="I see you" && rows[1].words=="viens avec moi","one side missing speaker tags");
    }
    rows.Clear();
    using(var s=new TranslationEngine.TurnStream(true,false,()=>++counter,(id,sp,l,t,c,final)=>{if(final)rows.Add((sp,l,t));})){
       s.Accept(Packet(true,(1,"follow me",0,.99)),"en");
       s.Accept(Packet(true,(3,"il le dit",0,.42)),"fr");
       s.Accept(Packet(true,(2,"we",.6,.41)),"en");
       s.Accept(Packet(true,(5,"oui",.6,.98)),"fr");s.Finish();
       Check(rows.Count==2 && rows[1].lang=="fr","short speaker interrupt language");
    }
    rows.Clear();
    using(var s=new TranslationEngine.TurnStream(false,true,()=>++counter,(id,sp,l,t,c,final)=>{if(final)rows.Add((sp,l,t));})){
       s.Accept(Packet(true,(1,"one two three",0,.97),(1,"four five",1.6,.97)),"");s.Finish();
       Check(rows.Count==2,"long internal gap");
    }
 }
 static void MixedLoopback(){
    if(!File.Exists("voice.pcm") || !File.Exists("second.pcm")){Console.WriteLine("SKIP two-voice loopback: fixtures missing");return;}
    byte[] a=File.ReadAllBytes("voice.pcm"), b=File.ReadAllBytes("second.pcm");
    const int rate=48000;
    var mix=new float[rate*4];
    var left=new float[mix.Length];var right=new float[mix.Length];
    for(int i=0;i<mix.Length;i++){
       int j=i-12000,k=i-55200;
       if(j>=0 && j<Math.Min(a.Length/4,120000))left[i]=.075f*BitConverter.ToSingle(a,4*j);
       if(k>=0 && k<b.Length/4)right[i]=.075f*BitConverter.ToSingle(b,4*k);
       mix[i]=left[i]+right[i];
    }
    using var p=new ProcessLoopbackCapture((uint)Environment.ProcessId);
    using var capture=new MemoryStream();
    var levels=new List<float>();
    p.OnPcm16k+=(data,rms)=>{lock(capture){capture.Write(data); levels.Add(rms);}};
    p.Start();
    var pcm=new byte[mix.Length*2];
    for(int i=0;i<mix.Length;i++)BitConverter.TryWriteBytes(pcm.AsSpan(2*i),(short)(Math.Clamp(mix[i],-1,1)*32767));
    using var source=new RawSourceWaveStream(new MemoryStream(pcm),new WaveFormat(rate,16,1));
    using var player=new WasapiOut();
    player.Init(source);player.Play();
    var watch=Stopwatch.StartNew();
    while(player.PlaybackState==PlaybackState.Playing && watch.ElapsedMilliseconds<5800)Thread.Sleep(30);
    Thread.Sleep(210);player.Stop();
    byte[] got; lock(capture){
       got=capture.ToArray();
       Console.WriteLine("RMS in 0.5s windows "+string.Join(" ",levels.Chunk(50).Select(x=>x.Max().ToString("G3"))));
    }
    float[] y=Enumerable.Range(0,got.Length/2).Select(i=>BitConverter.ToInt16(got,i*2)/32768f).ToArray();
    double Score(float[] x,int lag,int begin,int end,int step){
       double xy=0,xx=0,yy=0;
       for(int i=begin;i<end;i+=step){if(i+lag>=y.Length || i+lag<0)continue;
          double v=x[i*3], w=y[i+lag];xy+=v*w;xx+=v*v;yy+=w*w;
       }
       return xy/Math.Sqrt(xx*yy+1e-20);
    }
    int offset=Enumerable.Range(-6400,17600).MaxBy(k=>Score(mix,k,4300,50000,43));
    Console.WriteLine($"Captured RMS {Math.Sqrt(y.Select(z=>z*z).Average()):F7}, peak {y.Max(z=>Math.Abs(z)):F7}, lag {offset}, nonzero {y.Count(z=>Math.Abs(z)>.00015)}");
      double combined=Score(mix,offset,4300,52000,1);
    double c1=Score(left,offset,18400,40000,1),c2=Score(right,offset,18400,40000,1);
    int near=y.Count(v=>Math.Abs(v)>.99);
    Console.WriteLine($"Two voice loopback samples={y.Length}, nearClip={near}, corr={combined:F3}, overlapping A={c1:F3} B={c2:F3}");
    Check(y.Length>50000 && near==0,"speech loopback frames");
    Check(combined>.45 && c1>.18 && c2>.18,"both voices in overlapping audio");
 }
 static double Rms(byte[] bytes) {
    double sum=0;
    for(int i=0;i<bytes.Length;i+=2){double v=BitConverter.ToInt16(bytes,i)/32768d;sum+=v*v;}
    return Math.Sqrt(sum/Math.Max(1,bytes.Length/2));
 }
 static void SignalTests(){
    var speech=File.Exists("voice.pcm")? File.ReadAllBytes("voice.pcm"):Array.Empty<byte>();
    var frame=typeof(AudioCapture).GetMethod("ProcessWasapiFrame",BindingFlags.NonPublic|BindingFlags.Instance);
    double Run(int rate,int ch,Func<int,int,float> sample,int len) {
      using var a=new AudioCapture();
      var fmt=WaveFormat.CreateIeeeFloatWaveFormat(rate,ch);
      using var pcm=new MemoryStream();
      a.OnAudioChunk+=(raw,sr,d,rms)=>pcm.Write(d);
      for(int start=0;start<len;start+=479){
         int n=Math.Min(479,len-start);
         byte[] b=new byte[n*4*ch];
         for(int i=0;i<n;i++)for(int k=0;k<ch;k++)BitConverter.TryWriteBytes(b.AsSpan((i*ch+k)*4),sample(i+start,k));
         frame.Invoke(a,new object[]{b,b.Length,fmt});
      }
      var data=pcm.ToArray();
      return Rms(data[1600..]);
    }
    if(speech.Length>20000){
      int len=speech.Length/4;
      float Voice(int i)=>BitConverter.ToSingle(speech,i*4);
      double normal=Run(48000,2,(i,k)=>Voice(i),len);
      double anti=Run(48000,2,(i,k)=>Voice(i)*(k==0?1:-1),len);
      double rear=Run(48000,8,(i,k)=>k==6?Voice(i):k==7?-Voice(i):0,len);
      double low=Run(48000,8,(i,k)=>k==2?.005f*Voice(i):0,len);
      double lfe=Run(48000,8,(i,k)=>k==3?Voice(i):0,len);
      Console.WriteLine($"Speech RMS normal={normal:F6} anti={anti:F6} rear={rear:F6} quietCenter={low:F6} lfe={lfe:F6}");
      Check(normal>.01 && anti>normal*.4,"stereo phase");Check(rear>normal*.25,"surround phase");Check(low>.00015,"quiet center");Check(lfe==0,"exclude bass");
    }
    foreach(int rate in new[]{44100,48000,96000}){
       using var a=new AudioCapture(); using var b=new AudioCapture();
       float[] wave=Enumerable.Range(0,rate).Select(i=>(float)(.6*Math.Sin(2*Math.PI*11400*i/rate))).ToArray();
       byte[] x=a.DownsampleTo16kPcm(wave,rate);
       byte[] y=wave.Chunk(217).SelectMany(q=>b.DownsampleTo16kPcm(q,rate)).ToArray();
       double r=Rms(x[1600..]);
       Console.WriteLine($"Rate {rate}, alias RMS {r:F7}, samples {x.Length/2}");
       Check(r<.001,"alias "+rate); Check(x.SequenceEqual(y) && x.Length==32000,"chunks "+rate);
    }
 }
 sealed class Delayed:HttpMessageHandler {
    public int calls;
    public int delay=95;
    public TaskCompletionSource<bool> sent=new(TaskCreationOptions.RunContinuationsAsynchronously);
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
       Interlocked.Increment(ref calls); sent.TrySetResult(true);
       await Task.Delay(delay,ct);
       string json=req.RequestUri.AbsolutePath.EndsWith("single") ? "[[[\"Kapıda bekle.\"]],null,\"en\"]" : "[\"Kapıda bekle.\",\"en\"]";
       return new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(json,Encoding.UTF8,"application/json")};
    }
 }
 static void ReplayTests(){
    int id=0;
    var lines=new List<(string text,string lang,bool final)>();
    TranslationEngine.TurnStream Stream(){lines.Clear();return new(true,false,()=>++id,(n,s,l,t,c,f)=>lines.Add((t,l,f)));}
    using(var s=Stream()){
       s.Accept(Packet(true,(1,"I can",0,.45)),"en");
       s.Accept(Packet(true,(5,"je ne sais pas du tout",0,.98)),"fr");s.Finish();
       Console.WriteLine("unequal timing: "+string.Join("|",lines.Where(x=>x.final).Select(x=>x.text)));
       Check(lines.Last().text=="je ne sais pas du tout","unequal durations");
    }
    using(var s=Stream()){
       s.Accept(Packet(true,(1,"we have to go",0,.99)),"en");
       s.Accept(Packet(true,(5,"elle est à côté",0,.48)),"fr");s.Finish();
       Console.WriteLine("confidence: "+lines.Last().text);
       Check(lines.Last().lang=="en","confidence dominates");
    }
    using(var s=Stream()){
       s.Accept(Packet(true,(0,"I'm on my way",0,.99)),"en");
       s.Accept(Packet(true,(3,"on est parti",0,.51)),"fr");
       s.Accept(Packet(true,(0,"fish sit",.75,.43)),"en");
       s.Accept(Packet(true,(3,"je suis ici",.75,.99)),"fr");s.Finish();
       Check(lines.Where(x=>x.final).Select(x=>x.lang).SequenceEqual(new[]{"en","fr"}),"same speaker language switch");
    }
    using(var s=Stream()){
       s.Accept(Packet(true,(1,"OK I understand",0,.98)),"en");
       s.Accept(Packet(true,(2,"au cas",0,.35)),"fr");
       s.Accept(Packet(true,(2,"au cas tu",0,.35)),"fr");
       s.Finish();Check(lines.Last().text=="OK I understand","late alternate");
    }
    using(var s=Stream()){
       s.Accept(Packet(true,(1,"what child",0,.40)),"en");s.Finish();
       Check(lines.Count==0,"reject unreliable phonetics");
    }
    var watch=Stopwatch.StartNew();
    using(var s=Stream()){
       var ev=new ManualResetEventSlim();
       using var onetime=new TranslationEngine.TurnStream(true,false,()=>++id,(n,sp,l,t,c,f)=>{if(!f)ev.Set();});
       watch.Restart();onetime.Accept(Packet(true,(0,"we are going to the house",0,.97)),"en");
       ev.Wait(1000);watch.Stop();
       Console.WriteLine($"Unpaired confident packet preview {watch.ElapsedMilliseconds} ms");
       Check(watch.ElapsedMilliseconds<100,"preview latency");
    }
 }
 static async Task Timing(){
    var t=typeof(TranslationEngine); const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
    var times=new List<long>();
    int total=0;
    for(int i=0;i<12;i++){
      var mock=new Delayed();
      using var tr=new TranslatorService(mock);
      using var eng=new TranslationEngine(tr);
      using var stop=new CancellationTokenSource(3000);
      var evt=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
      eng.OnSubtitle+=u=>{if(u.IsFinal && u.TranslatedText.Length!=0)evt.TrySetResult(true);};
      var worker=(Task)t.GetMethod("RunInterimCoalescingLoopAsync",flags).Invoke(eng,new object[]{stop.Token});
      var sw=Stopwatch.StartNew();
      t.GetMethod("EnqueueInterimTranslation",flags).Invoke(eng,new object[]{1,0,"en","Wait by the gate",.97});
      await mock.sent.Task.WaitAsync(stop.Token);
      await Task.Delay(55);
      t.GetMethod("DispatchFinalTranslation",flags).Invoke(eng,new object[]{1,0,"en","Wait by the gate",stop.Token});
      await evt.Task.WaitAsync(stop.Token);
      times.Add(sw.ElapsedMilliseconds);total+=mock.calls;stop.Cancel();await worker;
    }
    times.Sort();Console.WriteLine($"12 identical preview/final pairs, requests {total}, p50 {times[5]} ms p95 {times[11]} ms (95 ms synthetic server)");
    Check(total==12,"no duplicate final");
 }
}
