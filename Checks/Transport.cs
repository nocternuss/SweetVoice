using System;
using System.Linq;
using System.Text;
using System.Net;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using CanliCeviri;
partial class Checks {
 static async Task Transport(){
    var builder=WebApplication.CreateBuilder(Array.Empty<string>());
    builder.Logging.ClearProviders();
    builder.WebHost.ConfigureKestrel(o=>o.Listen(IPAddress.Loopback,0));
    await using var app=builder.Build();
    app.UseWebSockets();
    using var timeout=new CancellationTokenSource(7000);
    var ct=timeout.Token;
    var ready=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var first=new TaskCompletionSource<SubtitleUpdate>(TaskCreationOptions.RunContinuationsAsynchronously);
    var final=new TaskCompletionSource<SubtitleUpdate>(TaskCreationOptions.RunContinuationsAsynchronously);
    var silence=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    byte[] data=Enumerable.Range(0,640).Select(x=>(byte)(x%219)).ToArray();
    app.Run(async context=>{
       using var ws=await context.WebSockets.AcceptWebSocketAsync();
       ready.TrySetResult(true);
       try{
          byte[] chunk=new byte[4096];
          var incoming=await ws.ReceiveAsync(chunk,ct);
          if(incoming.Count!=data.Length || !chunk.AsSpan(0,data.Length).SequenceEqual(data))return;
          foreach(bool done in new[]{false,true}){
              var json=Packet(done,(0,"Can you hear me",0,.98));
              var raw=Encoding.UTF8.GetBytes(json.GetRawText());
              await ws.SendAsync(raw.AsMemory(0,15),WebSocketMessageType.Text,false,ct);
              await ws.SendAsync(raw.AsMemory(15),WebSocketMessageType.Text,true,ct);
              await Task.Delay(45,ct);
          }
          while(ws.State==WebSocketState.Open) {
              var frame=await ws.ReceiveAsync(chunk,ct);
              if(frame.MessageType==WebSocketMessageType.Close)break;
              if(frame.Count==640 && chunk.Take(640).All(v=>v==0))silence.TrySetResult(true);
          }
       }catch(WebSocketException){}catch(OperationCanceledException){}
    });
    try{await app.StartAsync(ct);}catch(System.IO.IOException e){Console.WriteLine("SKIP loopback listener "+e.InnerException?.GetType().Name);return;}
    using var translator=new TranslatorService(new Delayed());
    using var engine=new TranslationEngine(translator);
    engine.OnSubtitle+=u=>{if(u.TranslatedText.Length>0)(u.IsFinal?final:first).TrySetResult(u);};
    engine.OnStatus+=(msg,error)=>{if(error)Console.WriteLine("Local transport status: "+msg);};
    try {
       engine.Start(new AppSettings {DeepgramKeyOrUrl=app.Urls.First().Replace("http://","ws://"),SourceIso="en",TargetIso="tr"},16000);
       await ready.Task.WaitAsync(ct);
       var sw=Stopwatch.StartNew();
       engine.PushAudio(data,16000,data,.1f);
       var preview=await first.Task.WaitAsync(ct);
       Console.WriteLine("Local simulated WebSocket, first translation ms "+sw.ElapsedMilliseconds);
       var last=await final.Task.WaitAsync(ct);
       Check(preview.UttId==last.UttId && preview.TranslatedText==last.TranslatedText,"transport same turn");
       Check(last.TranslatedText=="Beni duyabiliyor musun?" && last.SpeakerId==0,"fragmented WebSocket");
       Check(await silence.Task.WaitAsync(ct),"silence pump");
    }catch(OperationCanceledException){Check(false,"loopback relay timed out");}
    finally{engine.Stop();await app.StopAsync();}
 }
}