using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Linq;
using System.Text.Json;
using CanliCeviri;
partial class Checks {
 sealed class TimedMt: HttpMessageHandler {
    public int calls, aborted;
    public Func<int,int> delay=_=>45;
    public Func<int,string> value=_=>"Kapıyı kapat.";
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct) {
       int n=Interlocked.Increment(ref calls);
       try{await Task.Delay(delay(n),ct);}catch(OperationCanceledException){Interlocked.Increment(ref aborted);throw;}
       string text=JsonSerializer.Serialize(value(n));
       string json=req.RequestUri.AbsolutePath.EndsWith("single")?$"[[[{text}]],null,\"en\"]":$"[{text},\"en\"]";
       return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(json)};
    }
 }
 sealed class PremiumMt:HttpMessageHandler {
    public int calls;
    public string response="Lütfen kapıyı kapat.";
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
       Interlocked.Increment(ref calls);
       await Task.Delay(45,ct);
       var json=JsonSerializer.Serialize(new{translations=new[]{new{text=response,detected_source_language="EN"}}});
       return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(json)};
    }
 }
 static async Task Speed(){
   const string phrase="Close the door.";
   foreach(int blocked in new[]{0,1,2}) {
     var mock=new TimedMt{delay=n=>n<=blocked ? 1500:45};
     using var svc=new TranslatorService(mock);
     var watch=Stopwatch.StartNew();
     var r=await svc.TranslateAsync(phrase,"en","tr",true,CancellationToken.None);
     Console.WriteLine($"Mock stalled={blocked}, first success in {watch.ElapsedMilliseconds} ms, calls={mock.calls}");
     Check(r.Success && r.TranslatedText=="Kapıyı kapat." && mock.calls==blocked+1,"use fastest valid response "+blocked);
     if(blocked>0)Check(watch.ElapsedMilliseconds<(blocked==1?220:480),"recover quickly "+blocked);
   }
   var slowDraft=new TimedMt{delay=_=>480};
   var premium=new PremiumMt();
   using(var svc=new TranslatorService(slowDraft,premium))
   using(var engine=new TranslationEngine(svc))
   using(var stop=new CancellationTokenSource(3000)){
     svc.Configure(new AppSettings{DeepLKey="test-only-local-key"});
     const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
     var t=typeof(TranslationEngine);
     var done=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
     var worker=(Task)t.GetMethod("RunInterimCoalescingLoopAsync",flags).Invoke(engine,new object[]{stop.Token});
     engine.OnSubtitle+=u=>{if(u.IsFinal)done.TrySetResult(u.TranslatedText);};
     t.GetMethod("EnqueueInterimTranslation",flags).Invoke(engine,new object[]{1,0,"en",phrase,.97});
     while(slowDraft.calls==0)await Task.Delay(1,stop.Token);
     var watch=Stopwatch.StartNew();
     t.GetMethod("DispatchFinalTranslation",flags).Invoke(engine,new object[]{1,0,"en",phrase,stop.Token});
     var final=await done.Task.WaitAsync(stop.Token);
     Console.WriteLine($"Fast final while preview slow: {watch.ElapsedMilliseconds} ms");
     Check(watch.ElapsedMilliseconds<250 && final==premium.response && premium.calls==1,"premium not blocked by slow preview");
     stop.Cancel();await worker;
   }
   using(var svc=new TranslatorService(new TimedMt(),new PremiumMt{response=phrase})){
     svc.Configure(new AppSettings{DeepLKey="test-only-local-key"});
     var response=await svc.TranslateAsync(phrase,"en","tr",true,CancellationToken.None);
     Check(response.TranslatedText=="Kapıyı kapat.","fallback on premium echo");
   }
   var same=new TimedMt{delay=n=>55};
   using(var svc=new TranslatorService(same)){
     var tasks=Enumerable.Range(0,8).Select(i=>svc.TranslateAsync(phrase,"en","tr",i%2==0,CancellationToken.None)).ToArray();
     var results=await Task.WhenAll(tasks);
     Console.WriteLine("Repeated simultaneous translations: "+same.calls+" requests");
     Check(results.All(x=>x.Success) && same.calls==1,"merge identical in-flight requests");
   }
   var cancellable=new TimedMt{delay=_=>90};
   using(var svc=new TranslatorService(cancellable))
   using(var cts=new CancellationTokenSource()){
      var a=svc.TranslateAsync(phrase,"en","tr",false,cts.Token);
      var b=svc.TranslateAsync(phrase,"en","tr",true,CancellationToken.None);
      cts.Cancel();
      bool cancelled=false;
      try{await a;}catch(OperationCanceledException){cancelled=true;}
      var r=await b;
      Check(cancelled && r.Success && cancellable.calls==1 && cancellable.aborted==0,"cancel one listener only");
   }
   var distinct=new TimedMt();
   using(var svc=new TranslatorService(distinct)){
     await Task.WhenAll(svc.TranslateAsync(phrase,"en","fr",true,CancellationToken.None),
       svc.TranslateAsync(phrase,"en","tr",true,CancellationToken.None),
       svc.TranslateAsync(phrase,"fr","tr",true,CancellationToken.None));
     Check(distinct.calls==3,"do not mix language pairs");
   }
   var bad=new TimedMt{value=n=>n==1?phrase:"Kapıyı kapat."};
   using(var svc=new TranslatorService(bad)){
     var r=await svc.TranslateAsync(phrase,"en","tr",true,CancellationToken.None);
     Check(r.TranslatedText=="Kapıyı kapat.","source echo retry");
   }
   var stale=new TimedMt{value=n=>n==1?"Yapabilirim.":"Yapamam."};
   using(var svc=new TranslatorService(stale))
   using(var engine=new TranslationEngine(svc))
   using(var stop=new CancellationTokenSource(2200)){
      const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
      var t=typeof(TranslationEngine);
      var shown=new System.Collections.Concurrent.ConcurrentQueue<string>();
      var done=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
      var worker=(Task)t.GetMethod("RunInterimCoalescingLoopAsync",flags).Invoke(engine,new object[]{stop.Token});
      void Add(string v)=>t.GetMethod("EnqueueInterimTranslation",flags).Invoke(engine,new object[]{1,0,"en",v,.97});
      engine.OnSubtitle+=u=>{shown.Enqueue(u.TranslatedText); if(u.OriginalText=="I can't drive")done.TrySetResult(true);};
      Add("I can");
      while(stale.calls<1) await Task.Delay(1,stop.Token);
      var clock=Stopwatch.StartNew();Add("I can't drive");
      await done.Task.WaitAsync(stop.Token);
      Console.WriteLine($"Negation correction {clock.ElapsedMilliseconds} ms, stale={shown.Contains("Yapabilirim.")}");
      Check(!shown.Contains("Yapabilirim."),"never show stale positive after negation");
      Check(clock.ElapsedMilliseconds<150,"prioritize ASR correction");
      stop.Cancel();await worker;
   }
   Check(TranslationEngine.CanExtend("I can","I can go"),"allow unchanged words");
   Check(!TranslationEngine.CanExtend("I can","I can not go"),"separate not");
   Check(!TranslationEngine.CanExtend("I like","I liked"),"tense change");
   Check(!TranslationEngine.CanExtend("Je peux","Je peux pas"),"French reversal");
   Check(!TranslationEngine.CanExtend("I can","I can’t"),"curly apostrophe");
   int turn=0;
   var events=new System.Collections.Concurrent.ConcurrentQueue<(int id,string lang,string words,bool final)>();
   using(var stream=new TranslationEngine.TurnStream(true,false,()=>++turn,(i,sp,l,w,c,f)=>events.Enqueue((i,l,w,f)))){
      stream.Accept(Packet(false,(3,"Yes",0,.98)),"en");
      stream.Accept(Packet(false,(4,"hier",0,.30)),"fr");
      Check(events.Any(x=>x.words=="Yes"&&!x.final),"short reliable response");
      stream.Accept(Packet(true,(3,"Yes.",0,.98)),"en");
      stream.Accept(Packet(true,(4,"hier",0,.30)),"fr");
      Check(events.Count(x=>x.final)==1,"close punctuated final without extra timeout");
   }
   events.Clear();
   using(var stream=new TranslationEngine.TurnStream(false,false,()=>++turn,(i,sp,l,w,c,f)=>events.Enqueue((i,l,w,f)))){
      foreach(double start in new[]{0d,0d,1d}){
         var segment=JsonSerializer.SerializeToElement(new{type="Results",start,duration=.75,is_final=true,speech_final=true,channel=new{alternatives=new[]{new{transcript="Please wait.",confidence=.96}}}});
         stream.Accept(segment,"");
      }
      stream.Finish();
      Check(events.Count(x=>x.final)==2,"relay repeated packet vs actual repeated speech");
   }
   Check(SpeechPhrases.Lookup("Where are you? I can't hear you.","en","tr")=="Neredesin? Seni duyamıyorum.","two known phrases");
   Check(SpeechPhrases.Lookup("Can you hear me? The battery is broken.","en","tr")==null,"unknown clause preserved");
   Check(SpeechPhrases.Lookup("Tu m'entends ? Je ne t'entends pas.","fr","tr")=="Beni duyabiliyor musun? Seni duyamıyorum.","French pair");
   Check(SpeechPhrases.Lookup("I can't see you.","en","tr")=="Seni göremiyorum.","can't see");
   Check(SpeechPhrases.Lookup("I can see you.","en","tr")=="Seni görebiliyorum.","can see");
   Check(SpeechPhrases.Lookup("Je ne peux pas venir.","fr","tr")=="Gelemiyorum.","French negative");
   Check(SpeechPhrases.Lookup("Can you hear me? Don't leave.","en","tr")=="Beni duyabiliyor musun? Gitme.","negative second sentence");
 }
}
