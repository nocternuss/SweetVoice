using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Linq;
using System.Threading;
using System.Text.Json;
using System.Collections.Generic;
using System.Speech.Recognition;
using CanliCeviri;
partial class Checks {
 static void RecognizeFile(){
  try{
    var packs=SpeechRecognitionEngine.InstalledRecognizers();
    Console.WriteLine("Recognition packs "+string.Join(",",packs.Select(p=>p.Id)));
    if(packs.Count==0){Console.WriteLine("SKIP Windows Speech: no installed recognizer visible to this process");return;}
    var bytes=File.ReadAllBytes("voice.pcm");
    float[] input=new float[bytes.Length/4+48000];
    Buffer.BlockCopy(bytes,0,input,0,bytes.Length);
    using var cap=new AudioCapture();
    using var stream=new MemoryStream(cap.DownsampleTo16kPcm(input,48000));
    using var sr=new SpeechRecognitionEngine(packs.First());
    sr.LoadGrammar(new DictationGrammar());
    sr.SetInputToAudioStream(stream,new System.Speech.AudioFormat.SpeechAudioFormatInfo(16000,System.Speech.AudioFormat.AudioBitsPerSample.Sixteen,System.Speech.AudioFormat.AudioChannel.Mono));
    var result=sr.Recognize();
    Console.WriteLine($"Synthetic speech recognized: {result?.Text}, confidence {result?.Confidence}");
  }catch(Exception e){Console.WriteLine("Windows Speech: "+e.GetType().Name);Check(false,"recognizer exception");}
 }
 sealed class TestMt:HttpMessageHandler {
   public int calls;
   public bool fail;
   protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
     var n=Interlocked.Increment(ref calls);
     string json=fail?"{\"responseStatus\":429,\"responseData\":{\"translatedText\":\"Quota reached\"}}":
      n==1?"{":
      req.RequestUri.AbsolutePath.EndsWith("single")?"  [[[\"Tren yakında istasyona gelecek.\"]],null,\"en\"]":"  [\"Tren yakında istasyona gelecek.\",\"en\"]";
     return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(json)});
   }
 }
 static void Audit(){
   var chain=new VoiceDspChain();chain.Reset(16000);
   double energy=0;
   for(int k=0;k<16000;k++){var x=chain.ProcessSample(chain.Level(0.000002f*MathF.Sin(2*MathF.PI*300*k/16000)),out _);energy+=x*x;}
   Check(Math.Sqrt(energy/16000)>.002,"preserve soft float audio");
   Check(chain.Level(float.NaN)==0 && chain.Level(float.PositiveInfinity)==0 && chain.Level(.95f)==.95f,"loud input recovery");
   chain.Reset(16000);
   Check(Enumerable.Range(0,32000).All(k=>chain.Level(k%2==0?1e-9f:-1e-9f)==0),"ignore near-zero float noise");
   foreach(string eng in new[]{"GroqWhisper","DeepgramNova3","GeminiAudio","SonioxRealtime"})
     Check(SpeechCheck.ConfigurationIssue(new AppSettings{EngineName=eng})!=null,"missing "+eng);
   Check(TranslationEngine.ConnectionFailure(new HttpRequestException("HTTP 429"))==Loc.Get("rate_limit"),"quota");
   Check(TranslationEngine.ConnectionFailure(new HttpRequestException("HTTP 401"))==Loc.Get("invalid_key"),"key");
   var client=new TestMt();
   using(var t=new TranslatorService(client)){
      var result=t.TranslateAsync("The train will arrive at the station soon.","en","tr",true,CancellationToken.None).GetAwaiter().GetResult();
      Check(result.Success && result.TranslatedText.StartsWith("Tren") && client.calls==2,"fallback after invalid JSON and whitespace");
      client.fail=true;
      result=t.TranslateAsync("Keep the window open until the morning.","en","tr",true,CancellationToken.None).GetAwaiter().GetResult();
      Check(!result.Success,"don't display provider quota as speech");
   }
   Check(SpeechCheck.Run(new AppSettings{EngineName="DeepgramNova3"},CancellationToken.None).GetAwaiter().GetResult().ok==false,"no test with missing key");
   var lines=new List<(int id,string lang,string words,bool final)>();
   int id=0;
   TranslationEngine.TurnStream Open(bool dual=false) {lines.Clear();return new(dual,!dual,()=>++id,(i,s,l,t,c,f)=>lines.Add((i,l,t,f)));}
   using(var t=Open()){
     t.Accept(Packet(true,(1,"I have a meeting",0,.98),(1,"Call me later",2,.97)),""); t.Finish();
     Check(lines.Count(x=>x.final)==2,"gap inside final");
   }
   using(var t=Open()){
     t.Accept(Packet(false,(1,"I need help right now",0,.96)),"");
     t.Accept(Packet(true,(1,"I need help",0,.98)),"");
     Check(lines.Last().words=="I need help","shorter final corrects long draft immediately");
   }
   using(var t=Open()){
     t.Accept(Packet(false,(0,"Are you there",0,.97),(1,"Yes",.62,.99)),"");
     t.Accept(Packet(true,(0,"Can you hear",0,.97),(1,"Yes",.62,.99)),""); t.Finish();
     Check(lines.Where(x=>x.final).Select(x=>x.words).SequenceEqual(new[]{"Can you hear","Yes"}),"correct first draft after speaker switch");
   }
   using(var t=Open()){
     t.Accept(Packet(false,(0,"Are you there",0,.97)),"");
     t.Accept(Packet(false,(0,"Yes I am",1.8,.99)),""); t.Finish();
     Check(lines.Count(x=>x.final)==2,"separate drafts across a silence");
   }
   using(var t=Open()){
     t.Accept(Packet(true,(1,"Do not do that.",0,.99)),"");
     t.Accept(Packet(true,(1,"What happened?",.73,.99)),"");t.Finish();
     Check(lines.Count(x=>x.final)==2,"completed sentences stay separate");
   }
   using(var t=Open()){
     foreach(string json in new[]{"null","[]","{\"type\":null}","{\"type\":\"Results\",\"channel\":null}","{\"type\":\"Results\",\"channel\":{\"alternatives\":{}}}","{\"type\":\"Results\",\"channel\":{\"alternatives\":[{\"transcript\":\"Hey\",\"words\":[null]}]}}"}){
       try{using var doc=JsonDocument.Parse(json);t.Accept(doc.RootElement,"");Check(true,"safe");}
       catch{Check(false,"invalid packet "+json);}
     }
   }
   foreach(bool dual in new[]{false,true}){
     using var t=Open(dual);
     var expected=new List<string>();
     for(int k=0;k<1000;k++){
       string msg="The message number is "+k+".";
       expected.Add(msg);
       var good=Packet(true,(k%4,msg,k*1.1,.98));
       var poor=Packet(true,(k%4,"les mots sont assez faibles",k*1.1,.31));
       if(dual && k%2==0)t.Accept(poor,"fr");
       t.Accept(good,dual?"en":"");
       if(dual && k%2!=0)t.Accept(poor,"fr");
       if(k%3==0)t.Accept(good,dual?"en":"");
     }
     t.Finish();
     var actual=lines.Where(x=>x.final).ToList();
     Check(actual.Select(x=>x.words).SequenceEqual(expected),"1000 sentences no reordered or missing words dual="+dual);
     Check(actual.Select(x=>x.id).Distinct().Count()==1000,"1000 unique ids dual="+dual);
   }
   Check(SlangNaturalizer.PreProcess("I left my bad shoes here.","en")=="I left my bad shoes here.","don't change the meaning of my bad");
   Check(LangDetector.Detect("Привіт як справи","auto","uk","tr",.98)=="uk","Ukrainian hint");
   Check(LangDetector.Detect("مرحبا","auto","fa","tr",.97)=="fa","Persian hint");
 }
}
