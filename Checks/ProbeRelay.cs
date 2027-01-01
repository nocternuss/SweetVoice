using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using CanliCeviri;
partial class Checks {
 static async Task ProbeRelay(){
    var builder=WebApplication.CreateBuilder(Array.Empty<string>());
    builder.Logging.ClearProviders();
    builder.WebHost.ConfigureKestrel(o=>o.Listen(IPAddress.Loopback,0));
    await using var server=builder.Build();
    server.UseWebSockets();
    using var timeout=new CancellationTokenSource(15000);
    var ct=timeout.Token;
    int bytes=0;
    server.Run(async ctx=>{
       using var ws=await ctx.WebSockets.AcceptWebSocketAsync();
       byte[] buf=new byte[4096];
       try{
         while(ws.State==WebSocketState.Open){
            var rx=await ws.ReceiveAsync(buf,ct);
            if(rx.MessageType==WebSocketMessageType.Close)break;
            if(rx.MessageType!=WebSocketMessageType.Binary)continue;
            bytes+=rx.Count;
            if(bytes<80000 || bytes>=80640)continue;
            var payload=Encoding.UTF8.GetBytes(Packet(true,(0,"The train will arrive at the station soon.",0,.99)).GetRawText());
            await ws.SendAsync(payload,WebSocketMessageType.Text,true,ct);
         }
       }catch(OperationCanceledException){} catch(WebSocketException){}
    });
    await server.StartAsync(ct);
    try {
      var cfg=new AppSettings{SourceIso="en+fr",TargetIso="tr",DeepgramKeyOrUrl=server.Urls.First().Replace("http://","ws://")};
      var result=await SpeechCheck.Run(cfg,ct,new TranslatorService(new TestMt()));
      Console.WriteLine("Synthetic probe, local test server: "+result.message);
      Check(bytes>=80000 && result.ok && result.message.Contains("Tren yakında"),"probe voice transport");
      Check(cfg.SourceIso=="en+fr","probe does not change settings");
    }finally{await server.StopAsync();}
 }
}
