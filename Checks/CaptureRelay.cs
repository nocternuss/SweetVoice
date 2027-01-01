using System;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CanliCeviri;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

partial class Checks {
 // Capture only the test process. Send to a local stand-in that checks the
 // incoming audio energy and returns a fixed transcript, never to the cloud.
 static async Task AudioTransport(){
    if(!File.Exists("voice.pcm")){Console.WriteLine("SKIP speech replay (fixture missing)");return;}
    var builder=WebApplication.CreateBuilder(Array.Empty<string>());
    builder.Logging.ClearProviders();
    builder.WebHost.ConfigureKestrel(o=>o.Listen(IPAddress.Loopback,0));
    await using var server=builder.Build();
    server.UseWebSockets();
    using var timeout=new CancellationTokenSource(7500);
    var ct=timeout.Token;
    var ready=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var last=new TaskCompletionSource<SubtitleUpdate>(TaskCreationOptions.RunContinuationsAsynchronously);
    server.Run(async ctx=>{
       using var ws=await ctx.WebSockets.AcceptWebSocketAsync();
       ready.TrySetResult(true);
       byte[] buf=new byte[4096];
       int samples=0;
       try{
         while(ws.State==WebSocketState.Open){
            var rx=await ws.ReceiveAsync(buf,ct);
            if(rx.MessageType==WebSocketMessageType.Close)break;
            if(rx.MessageType!=WebSocketMessageType.Binary)continue;
            for(int i=0;i+1<rx.Count;i+=2)
              if(Math.Abs((int)BitConverter.ToInt16(buf,i))>160) samples++;
            if(samples<2600)continue;
            var payload=Encoding.UTF8.GetBytes(Packet(true,(0,"Can you hear me",0,.98)).GetRawText());
            await ws.SendAsync(payload,WebSocketMessageType.Text,true,ct);
            await last.Task.WaitAsync(ct);
            break;
         }
       }catch(OperationCanceledException){} catch(WebSocketException){}
    });
    await server.StartAsync(ct);
    using var translator=new TranslatorService(new Delayed());
    using var engine=new TranslationEngine(translator);
    using var capture=new ProcessLoopbackCapture((uint)Environment.ProcessId,false,true);
    using var source=new RawSourceWaveStream(File.OpenRead("voice.pcm"),WaveFormat.CreateIeeeFloatWaveFormat(48000,1));
    using var player=new WasapiOut();
    player.Init(new VolumeSampleProvider(source.ToSampleProvider()){Volume=.08f}.ToWaveProvider());
    capture.OnPcm16k+=(pcm,rms)=>engine.PushAudio(pcm,16000,pcm,rms);
    engine.OnSubtitle+=u=>{if(u.IsFinal)last.TrySetResult(u);};
    try {
       engine.Start(new AppSettings {DeepgramKeyOrUrl=System.Linq.Enumerable.First(server.Urls).Replace("http://","ws://"),SourceIso="en",TargetIso="tr"},16000);
       await ready.Task.WaitAsync(ct);
       capture.Start();
       player.Play();
       var u=await last.Task.WaitAsync(ct);
       Check(u.TranslatedText=="Beni duyabiliyor musun?","voice to local relay");
       Console.WriteLine("Captured synthetic speech, received fixed local transcript, translated: "+u.TranslatedText);
    }catch(OperationCanceledException){Check(false,"audio relay timeout");}
    finally{player.Stop();capture.Dispose();engine.Stop();await server.StopAsync();}
 }
}
