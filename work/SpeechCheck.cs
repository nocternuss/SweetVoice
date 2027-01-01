using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace CanliCeviri;
internal static class SpeechCheck
{
    internal static string? ConfigurationIssue(AppSettings cfg)
    {
        switch(cfg.ResolveEffectiveEngine()){
            case "FreeBuiltIn":
                // Built-in local Whisper AI works on every Windows 10/11 PC with zero API keys or speech packs!
                return null;
            case "DeepgramNova3" when string.IsNullOrWhiteSpace(cfg.DeepgramKeyOrUrl):
            case "SonioxRealtime" when string.IsNullOrWhiteSpace(cfg.SonioxKey):
            case "GroqWhisper" when string.IsNullOrWhiteSpace(cfg.GroqKey):
            case "GeminiAudio" when string.IsNullOrWhiteSpace(cfg.GeminiKey): return Loc.Get("missing_key");
            default:return null;
        }
    }

    // Invoked only by the explicit speech-test button. No live audio source attached.
    internal static async Task<(bool ok,string message)> Run(AppSettings settings,CancellationToken cancel,TranslatorService? testTransport=null)
    {
        var cfg=new AppSettings {
            SourceIso="en",TargetIso=settings.TargetIso,EngineName=settings.EngineName,
            SonioxKey=settings.SonioxKey,DeepgramKeyOrUrl=settings.DeepgramKeyOrUrl,
            DeepLKey=settings.DeepLKey,GroqKey=settings.GroqKey,GeminiKey=settings.GeminiKey
        };
        if(cfg.TargetIso=="en") return(false,Loc.Get("probe_en"));
        if(ConfigurationIssue(cfg) is string issue)return(false,issue);
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        bool needsModelDl = cfg.ResolveEffectiveEngine() == "FreeBuiltIn" && !LocalWhisperService.IsModelCached;
        limit.CancelAfter(needsModelDl ? 45000 : 16000);
        var ct=limit.Token;
        using var sample=typeof(SpeechCheck).Assembly.GetManifestResourceStream("CanliCeviri.Probe.pcm")!;
        using var translator=testTransport??new TranslatorService();
        using var engine=new TranslationEngine(translator);
        var reply=new TaskCompletionSource<(bool,string)>(TaskCreationOptions.RunContinuationsAsynchronously);
        string error="", original="", committed="", translated="";
        long firstSpeech=-1,firstTranslation=-1,playbackEnd=-1;
        var timer=Stopwatch.StartNew();
        object gate=new();
        engine.OnStatus+=(msg,bad)=>{
            lock(gate) {
                if(bad) error=msg;
                else if(!msg.EndsWith("…")) error="";
                if(bad && (msg.Contains(Loc.Get("invalid_key")) || msg.Contains(Loc.Get("bad_model")) || msg==Loc.Get("no_speech")))
                    reply.TrySetResult((false,msg));
            }
        };
        engine.OnSubtitle+=row=>{
            lock(gate) {
                long now=timer.ElapsedMilliseconds;
                if(!string.IsNullOrWhiteSpace(row.OriginalText)){
                    original=row.OriginalText;
                    if(firstSpeech<0) firstSpeech=now;
                }
                if(firstTranslation<0 && row.TranslatedText.Length>0) firstTranslation=now;
                if(!row.IsFinal) return;
                committed=(committed+" "+row.OriginalText).Trim();
                translated=(translated+" "+row.TranslatedText).Trim();
                if(playbackEnd<0 && !committed.Contains("station",StringComparison.OrdinalIgnoreCase)) return;
                string prefix=Loc.Get("probe_voice")+" · "+committed;
                if(translated.Length==0) { reply.TrySetResult((false,prefix+"\n"+Loc.Get("mt_error"))); return; }
                bool valid=committed.Contains("train",StringComparison.OrdinalIgnoreCase) && committed.Contains("station",StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(committed,translated,StringComparison.OrdinalIgnoreCase);
                string stats=Loc.Get("probe_duration")+" "+(sample.Length/32000.0).ToString("0.0")+" s";
                if(firstSpeech>=0 && firstTranslation>=firstSpeech && cfg.ResolveEffectiveEngine() is not ("GeminiAudio" or "SonioxRealtime"))
                    stats+=" · "+Loc.Get("probe_first")+" "+(firstTranslation-firstSpeech)+" ms";
                stats+="\n"+(playbackEnd<0 ? Loc.Get("probe_instant") : Loc.Get("probe_tail")+" "+Math.Max(0,now-playbackEnd)+" ms");
                reply.TrySetResult((valid,(valid?"":Loc.Get("probe_check")+"\n")+prefix+"\n"+Loc.Get("probe_trans")+" · "+translated+"\n"+stats));
            }
        };
        try {
            engine.Start(cfg,16000);
            // Wait for streaming handshakes before any of the reference sentence can be dropped.
            if(cfg.ResolveEffectiveEngine() is "DeepgramNova3" or "SonioxRealtime")
                while(!engine.StreamReady && !reply.Task.IsCompleted) await Task.Delay(25,ct);
            timer.Restart();
            for(long off=0;off<sample.Length+19200 && !reply.Task.IsCompleted;off+=640){
                var frame=new byte[640];
                int n=sample.Read(frame,0,frame.Length);
                if(n>0 && sample.Position==sample.Length) lock(gate) playbackEnd=timer.ElapsedMilliseconds;
                engine.PushAudio(frame,16000,frame,n>0?.05f:0);
                long delay=(off+640)/32-timer.ElapsedMilliseconds;
                if(delay>0) await Task.Delay((int)delay,ct);
            }
            return await reply.Task.WaitAsync(ct);
        }
        catch(OperationCanceledException) when(!cancel.IsCancellationRequested) {
            lock(gate) return(false,error.Length>0?error:original.Length==0?Loc.Get("probe_none"):Loc.Get("mt_error"));
        }
    }
}
