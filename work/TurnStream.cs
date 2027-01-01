using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CanliCeviri;

public sealed partial class TranslationEngine
{
    private string ResolveLanguage(string text, string hint, double confidence)
    {
        if (_cfg.SourceIso is "en+fr" or "enfr-fast")
        {
            // Legacy EN+FR strictly resolves EN vs FR
            string safeHint = hint is "en" or "fr" ? hint : "";
            if (safeHint.Length == 2 && confidence >= 0.72) return safeHint;
            return LangDetector.Detect(text, "en+fr", safeHint, _cfg.TargetIso, confidence);
        }
        string src = (_cfg.SourceIso ?? "auto").Trim().ToLowerInvariant();
        if (src is not ("auto" or "en" or "") && src.Length == 2)
        {
            // Strict single-language lock when AllowEnglishMixing is OFF (zero cross-language drift!)
            if (!_cfg.AllowEnglishMixing) return src;
            // When AllowEnglishMixing is ON, only allow selected language or English — never Arabic/random 3rd language!
            string h = (hint ?? "").Trim().ToLowerInvariant();
            if (h.Length > 2 && h[2] == '-') h = h[..2];
            if (h == "en" && confidence >= 0.76) return "en";
            string det = LangDetector.Detect(text, "auto", h is "en" ? "en" : src, _cfg.TargetIso, confidence);
            return det == "en" ? "en" : src;
        }
        return LangDetector.Detect(text, _cfg.SourceIso ?? "auto", hint, _cfg.TargetIso, confidence);
    }

    private TurnStream CreateStream(bool dual, CancellationToken ct) =>
        new(dual, _cfg.SourceIso == "auto", () => Interlocked.Increment(ref _uttCounter),
            (id, speaker, hint, text, confidence, final) =>
            {
                if (ct.IsCancellationRequested) return;
                var lang = ResolveLanguage(text, hint, confidence);
                if (final) DispatchFinalTranslation(id, speaker, lang, text, ct);
                else
                {
                    OnSubtitle?.Invoke(new SubtitleUpdate { UttId=id, SpeakerId=speaker,
                        OriginalText=text, DetectedLang=lang });
                    EnqueueInterimTranslation(id, speaker, lang, text, confidence);
                }
            }, enFrOnly: _cfg.SourceIso is "en+fr" or "enfr-fast");

    private static async Task ReadResults(ClientWebSocket socket, TurnStream stream, string side, CancellationToken ct)
    {
        byte[] buffer = new byte[16384];
        using var data = new MemoryStream();
        while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            data.SetLength(0);
            WebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close) return;
                if (data.Length + result.Count > 2048 * 1024) throw new InvalidDataException();
                data.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);
            if (result.MessageType != WebSocketMessageType.Text) continue;
            try
            {
                using var doc = JsonDocument.Parse(data.GetBuffer().AsMemory(0, (int)data.Length));
                stream.Accept(doc.RootElement, side);
            }
            catch (JsonException) { }
        }
    }

    // One serialization point for both sockets, replay protection and all deadlines.
    internal sealed class TurnStream : IDisposable
    {
        private record Packet(JsonElement Alt, string Side, bool Final, bool Endpoint, long Arrival, double Start, double End);
        private readonly object gate = new();
        private readonly Func<int> next;
        private readonly Action<int,int,string,string,double,bool> publish;
        private readonly bool dual, auto, enFrOnly;
        private readonly Timer timer;
        private readonly List<Packet> pending = new();
        private readonly Dictionary<(string,int),int> speakers = new();
        private readonly Dictionary<int,string> preference = new();
        private int serial, speaker = -1, id;
        private string committed = "", draft = "", rendered = "", language = "", fixedLang = "", renderedLang = "";
        private long began, due;
        private sealed record Held(int Id,int Who,string Language,string Prefix,string Draft,double Start,double End,double Confidence,long Deadline);
        private readonly List<Held> held=new();
        private readonly List<(int Who, double Start, double End)> finishedHeld = new();
        private double draftStart;
        private double lastConsumedEnd;
        private int lastConsumedSpeaker = -1;
        
        private static bool Valid(JsonElement alt)
        {
            if(alt.ValueKind!=JsonValueKind.Object || !alt.TryGetProperty("transcript",out var tr) || tr.ValueKind!=JsonValueKind.String) return false;
            if(alt.TryGetProperty("words",out var words) && words.ValueKind==JsonValueKind.Array)
                foreach(var word in words.EnumerateArray()) if(word.ValueKind!=JsonValueKind.Object) return false;
            return true;
        }

        // A speaker boundary in a draft isn't a commitment. Leave the first
        // row editable until the recognition server confirms that same audio.
        private void FinishHeld(Packet? packet=null,bool force=false)
        {
            foreach(var h in held.ToArray())
            {
                string words=h.Draft;
                double conf=h.Confidence;
                double matchStart = h.Start, matchEnd = h.End;
                if(packet!=null)
                {
                    if(dual && h.Language!=packet.Side) continue;
                    var parts=ParseWordsMetadata(packet.Alt,"",-1,Number(packet.Alt,"confidence",.5),0,
                        h.Start-.025,h.End+.025).Turns;
                    // When multiple speakers overlap in the same window, match ONLY the held speaker's words!
                    if (h.Who >= 0 && parts.Count > 1)
                    {
                        var sameSpk = parts.Where(x => x.SpeakerId == h.Who).ToList();
                        if (sameSpk.Count > 0) parts = sameSpk;
                    }
                    if(parts.Count==0 || parts[^1].EndSec<h.End-.18) continue;
                    words=string.Join(" ",parts.Select(x=>x.Text));
                    conf=parts.Average(x=>x.MeanConf);
                    matchStart = parts[0].StartSec;
                    matchEnd = parts[^1].EndSec;
                }
                else if(!force && Environment.TickCount64<h.Deadline) continue;
                held.Remove(h);
                finishedHeld.Add((h.Who, matchStart, matchEnd));
                if (finishedHeld.Count > 12) finishedHeld.RemoveAt(0);
                publish(h.Id,h.Who,h.Language,Join(h.Prefix,words),conf,true);
            }
        }
        private double consumed, lastEnd, draftEnd, confidence;
        private bool disposed;

        internal TurnStream(bool dual, bool auto, Func<int> next, Action<int,int,string,string,double,bool> publish, bool enFrOnly = false)
        {
            this.dual = dual;
            this.auto = auto;
            this.enFrOnly = enFrOnly;
            this.next = next;
            this.publish = publish;
            timer = new Timer(Tick);
        }

        static double Number(JsonElement e, string key, double fallback = 0) =>
            e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var n) ? n : fallback;

        internal void Accept(JsonElement root, string side)
        {
            lock (gate)
            {
                if (disposed || root.ValueKind!=JsonValueKind.Object || !root.TryGetProperty("type", out var type) || type.ValueKind!=JsonValueKind.String) return;
                if (type.ValueEquals("UtteranceEnd"))
                {
                    double end = Number(root,"last_word_end");
                    if (end > 0 && end >= consumed - .005 && end >= Math.Max(lastEnd,draftEnd) - .01 && pending.Count == 0 && draft.Length == 0)
                        Flush();
                    return;
                }
                if (!type.ValueEquals("Results") || !root.TryGetProperty("channel", out var channel)
                    || channel.ValueKind!=JsonValueKind.Object || !channel.TryGetProperty("alternatives", out var arr) || arr.ValueKind!=JsonValueKind.Array || arr.GetArrayLength() == 0) return;
                var alt = arr[0];
                if (!Valid(alt)) return;
                bool final = root.TryGetProperty("is_final",out var f) && f.ValueKind == JsonValueKind.True;
                bool endpoint = root.TryGetProperty("speech_final",out var ep) && ep.ValueKind == JsonValueKind.True;
                if (string.IsNullOrWhiteSpace(alt.GetProperty("transcript").GetString()))
                {
                    if(final && endpoint && draft.Length==0 && pending.Count==0 && committed.Length>0) Flush();
                    return;
                }
                double start=Number(root,"start");
                var p = new Packet(alt.Clone(),side,final,endpoint,Environment.TickCount64,start,start+Math.Max(0,Number(root,"duration")));
                if(final && held.Count>0) FinishHeld(p);
                if (dual && Parse(p).Turns.Count == 0) return;
                if (!dual) Apply(p,null);
                else
                {
                    // Finals are queued. A new draft only replaces its own uncommitted side.
                    int replaced=pending.FindIndex(q=>!q.Final && q.Side==side);
                    if(!final && replaced>=0)
                    {
                        // Do not restart the pairing deadline on every partial packet.
                        pending[replaced]=p with { Arrival=pending[replaced].Arrival };
                    }
                    else
                    {
                        if(replaced>=0) pending.RemoveAt(replaced);
                        pending.Add(p);
                    }
                    Drain(false);
                }
                Arm();
            }
        }

        private ParsedWordsMeta Parse(Packet p)
        {
            var a = p.Alt;
            var meta=ParseWordsMetadata(a,a.GetProperty("transcript").GetString()!,dual ? -1 : speaker,
                Number(a,"confidence",.5),consumed);
            // Some relay packets provide only segment times, with no word timing.
            if(meta.Turns.Count==1 && meta.Turns[0].EndSec==0 && p.End>p.Start)
            {
                if(p.End<=consumed+.005) meta.Turns.Clear();
                else meta.Turns[0]=meta.Turns[0] with {StartSec=p.Start,EndSec=p.End};
            }
            return meta;
        }

        private void Drain(bool force)
        {
            while (pending.Count != 0)
            {
                var a = pending[0];
                var ta = Parse(a).Turns;
                if (ta.Count == 0) { pending.RemoveAt(0); continue; }
                var b = pending.Find(q => q.Side != a.Side && q.Final == a.Final &&
                    Parse(q).Turns is {Count: >0} tb &&
                    (ta[0].EndSec == 0 || tb[0].EndSec == 0 ||
                     (ta[0].StartSec < tb[^1].EndSec && tb[0].StartSec < ta[^1].EndSec)));
                if (b == null && !force && Environment.TickCount64 - a.Arrival < Wait(a)) return;
                pending.RemoveAt(0);
                if (b != null) pending.Remove(b);
                double previousEnd=consumed;
                Apply(a,b);
                // Revisit a longer final to retain its unaligned trailing words.
                if (a.Final && b != null && ta[^1].EndSec > 0 && consumed > previousEnd)
                {
                    foreach (var q in new[]{a,b})
                        if (consumed > 0 && Parse(q).Turns is {Count: >0} rest && rest[^1].EndSec > consumed + .08)
                            pending.Insert(0,q with {Arrival=Environment.TickCount64});
                }
            }
        }

        private int Wait(Packet p)
        {
            // Ultra-snappy pairing: confident speech passes immediately, weak side gets brief pairing window.
            var t=Parse(p).Turns.FirstOrDefault();
            if(t is null) return 0;
            if(t.MeanConf>=.88 && t.MedianConf>=.86 && t.WordCount>=2) return p.Final?18:10;
            return p.Final?70:38;
        }
        private int Map(string side, int raw, string other, int peer)
        {
            if (!dual) return raw;
            if (raw < 0 && peer < 0) return speaker;
            if (raw < 0) return Map(other,peer,side,-1);
            if (!speakers.TryGetValue((side,raw),out int canonical))
            {
                if (peer < 0 || !speakers.TryGetValue((other,peer),out canonical)
                    || speakers.Any(k => k.Key.Item1 == side && k.Value == canonical)) canonical = serial++;
                speakers[(side,raw)] = canonical;
            }
            if (peer >= 0 && !speakers.Any(k => k.Key.Item1 == other && k.Value == canonical))
                speakers.TryAdd((other,peer),canonical);
            return canonical;
        }

        private void Apply(Packet a, Packet? b)
        {
            var left = Parse(a).Turns;
            var right = b == null ? new List<SpeakerTurn>() : Parse(b).Turns;
            // Prefer the finer turn partition. Never score a cross-speaker span as one candidate.
            if (b != null && (right.Count > left.Count ||
                (left.Count==right.Count && right.Count>0 && right[0].StartSec < left[0].StartSec-.12))) { (left,right)=(right,left); (a,b)=(b,a); }
            // If just one side diarized a speaker change, partition the peer by
            // acoustic time as well. A word belongs to one interval by its midpoint.
            if (b != null && left.Count>1 && right.Count==1 && right[0].EndSec>0 &&
                left.All(x=>x.EndSec>0) && b.Alt.TryGetProperty("words",out var raw) && raw.ValueKind==JsonValueKind.Array)
            {
                var bounded = new List<SpeakerTurn>();
                double lo=0;
                for(int i=0;i<left.Count;i++){
                    double hi=i==left.Count-1 ? double.PositiveInfinity : (left[i].EndSec+left[i+1].StartSec)*.5;
                    var piece=ParseWordsMetadata(b.Alt,"",-1,Number(b.Alt,"confidence",.5),consumed,lo,hi).Turns;
                    bounded.AddRange(piece);
                    lo=hi;
                }
                right=bounded;
            }
            foreach (var t in left)
            {
                var peer = right.FirstOrDefault(r => r.EndSec == 0 || t.EndSec == 0 ||
                    (r.StartSec < t.EndSec && t.StartSec < r.EndSec &&
                     (Math.Abs(r.StartSec-t.StartSec) <= .24 || Math.Abs(r.EndSec-t.EndSec) <= .24)));
                if (peer != null && peer.EndSec>0 && left.Any(x => x!=t && x.StartSec<(peer.StartSec+peer.EndSec)/2 &&
                    x.EndSec>(peer.StartSec+peer.EndSec)/2 && x.StartSec >= t.EndSec)) peer=null;
                if (peer != null) right.Remove(peer);
                var w = t;
                string lang = dual ? a.Side : t.MajorityLang;
                if ((auto || enFrOnly) && lang.Length == 0 && a.Alt.TryGetProperty("languages", out var langs)
                    && langs.ValueKind == JsonValueKind.Array && langs.GetArrayLength() > 0 && langs[0].ValueKind==JsonValueKind.String)
                    lang = langs[0].GetString() ?? "";
                if (lang.Length>2 && lang[2]=='-') lang=lang[..2];
                // In EN+FR / ENFR-Fast mode, NEVER accept random third languages (es/de/it/nl/ru/ar)!
                if (enFrOnly && lang is not ("en" or "fr"))
                {
                    lang = LangDetector.Detect(w.Text, "en+fr", "", "tr", w.MeanConf);
                }
                int who = Map(a.Side,t.SpeakerId,b?.Side ?? "",peer?.SpeakerId ?? -1);
                // Skip ONLY the exact speaker+time span that FinishHeld already published — never drop an overlapping 2nd speaker!
                if (a.Final && t.EndSec > 0 && finishedHeld.Any(fh =>
                    (fh.Who < 0 || who < 0 || fh.Who == who) &&
                    t.StartSec >= fh.Start - 0.08 && t.EndSec <= fh.End + 0.08))
                {
                    continue;
                }
                if (peer != null && b != null)
                {
                    preference.TryGetValue(who,out var pref);
                    double Score(SpeakerTurn x,Packet p) => LangDetector.ScoreDualCandidate(x.Text,
                        Number(p.Alt,"confidence",x.MeanConf),x.MeanConf,x.MedianConf,p.Side,pref)
                        + (speaker == who && language == p.Side ? 1.15 : 0);
                    double delta=(peer.MeanConf-t.MeanConf)*.55+(peer.MedianConf-t.MedianConf)*.45;
                    // Lexical evidence breaks close ties, never overrides a large acoustic lead.
                    if (delta>.18 || (delta>=-.18 && Score(peer,b)>Score(t,a)))
                    { w=peer; lang=b.Side; }
                }
                bool isProperName = w.WordCount == 1 && w.Text.Length >= 3 && char.IsUpper(w.Text[0]);
                bool knownShort = w.WordCount == 1 && (LangDetector.IsKnownNativeShort(w.Text, lang) || SpeechPhrases.IsKnownShort(w.Text, lang) || isProperName);
                // Reject noisy/wrong-language phonetic gibberish, while preserving proper names, fast French, and quiet finalized words!
                if (!a.Final)
                {
                    if (dual && w.WordCount<=2 && w.MeanConf<.46 && w.MedianConf<.50) continue;
                    if (dual && peer==null && w.MeanConf<.40) continue;
                }
                else
                {
                    if (dual && !knownShort && w.WordCount<=2 && w.MeanConf<.44 && w.MedianConf<.48) continue;
                    if (dual && !knownShort && peer==null && w.MeanConf<.38) continue;
                    if (dual && knownShort && w.MeanConf<.30) continue;
                }
                if (!a.Final && w.EndSec > 0 && w.EndSec <= consumed + .005) continue;
                if ((auto || enFrOnly) && LangDetector.IsLikelyScriptHallucination(w.Text,w.MeanConf,w.MedianConf)) continue;
                // In monolingual mode (!dual), never drop proper names or fast French words down to 0.22 confidence!
                double singleMinConf = !dual ? (a.Final ? .22 : .30) : (a.Final && knownShort ? .30 : .42);
                if (w.WordCount == 1 && w.MeanConf < singleMinConf) continue;
                bool familiar = dual && w.WordCount == 1 && w.MeanConf >= .76 && (SpeechPhrases.IsKnownShort(w.Text, lang) || LangDetector.IsKnownNativeShort(w.Text, lang));
                double draftMedFloor = !dual ? .30 : .44;
                if (!a.Final && (w.MedianConf < draftMedFloor || (dual && ((w.WordCount < 2 && !familiar) ||
                    (w.WordCount == 2 && w.MeanConf < (peer==null ? .80 : .64)) ||
                    LangDetector.IsLikelyNoisyGlitch(w.Text,w.MeanConf,w.MedianConf,lang))))) continue;
                if(draftEnd>0 && w.StartSec-draftEnd>.8) Flush(!a.Final);
                if (a.Final)
                {
                    double segEnd = Math.Max(t.EndSec, peer?.EndSec ?? 0);
                    // Only advance consumed watermark when same speaker or moving forward cleanly so overlapping speakers aren't erased!
                    if (who < 0 || lastConsumedSpeaker < 0 || who == lastConsumedSpeaker || segEnd > lastConsumedEnd)
                    {
                        consumed = Math.Max(consumed, segEnd);
                        lastConsumedEnd = Math.Max(lastConsumedEnd, segEnd);
                        lastConsumedSpeaker = who;
                    }
                }
                bool changed = who >= 0 && speaker >= 0 && who != speaker;
                if (changed)
                {
                    // Overlapping speakers naturally have slightly lower confidence — never freeze when Speaker B interrupts!
                    if (!a.Final && w.MedianConf < .46) continue;
                    // If the final changed the speaker tag on a draft of this same audio,
                    // correct the existing row instead of publishing both versions.
                    if (draftEnd>0 && w.StartSec < draftEnd-.06 && a.Final)
                    {
                        draft=""; draftEnd=0;
                        if(committed.Length>0) Flush();
                        else { speaker=who; rendered=""; }
                    }
                    else Flush(!a.Final);
                }
                if (fixedLang.Length!=0 && lang.Length!=0 && lang!=fixedLang && (dual || auto || enFrOnly) && committed.Length>0)
                {
                    if (familiar || (w.WordCount >= 2 && w.MeanConf >= .60 && w.MedianConf >= .58) || (a.Final && w.MeanConf >= .55))
                    {
                        // A draft of this very segment must not be appended to the old language.
                        draft=""; draftEnd=0;
                        Flush();
                    }
                    else if (!a.Final) continue;
                    else lang=fixedLang;
                }
                if (lastEnd > 0 && w.StartSec - lastEnd > .8 && draft.Length == 0) Flush();
                if (id == 0) { id=next(); began=Environment.TickCount64; }
                if (who >= 0) speaker=who;
                if (lang.Length > 0) language=lang;
                confidence=w.MeanConf;
                if (a.Final)
                {
                    fixedLang=language;
                    committed=Join(committed,w.Text);
                    lastEnd=Math.Max(lastEnd,w.EndSec);
                    draft="";
                    draftEnd=0;
                    while (TrySplitLongUtterance(committed,Environment.TickCount64-began,out var first,out var rest))
                    {
                        committed=first;
                        int oldSpeaker=speaker;
                        string oldLang=language;
                        Flush();
                        if (rest.Length == 0) break;
                        speaker=oldSpeaker; language=fixedLang=oldLang; id=next(); began=Environment.TickCount64;
                        committed=rest; lastEnd=w.EndSec;
                    }
                    if (id == 0) continue;
                }
                else { draft=w.Text; draftStart=w.StartSec; draftEnd=w.EndSec; }
                if(a.Final && a.Endpoint && committed.Length > 0 && committed[^1] is '.' or '!' or '?' or '。' or '！' or '？') { Flush(); continue; }
                due=Environment.TickCount64 + (a.Final && a.Endpoint ? 450 : 950);
                string text=Join(committed,draft);
                if (renderedLang==language && rendered==text) continue;
                renderedLang=language;
                rendered=text;
                publish(id,speaker,language,text,confidence,false);
            }
        }

        private static string Join(string a,string b) => a.Length == 0 ? b : b.Length == 0 ? a : a+" "+b;
        private void Flush(bool deferDraft=false)
        {
            if (id == 0) return;
            var text=Join(committed,draft);
            if (dual && speaker >= 0) preference[speaker]=language;
            // CRITICAL: When deferring an unfinalized draft (e.g. Speaker B interrupted Speaker A!),
            // NEVER bump 'consumed' to draftEnd — otherwise Speaker B's overlapping final words get erased!
            consumed = deferDraft ? Math.Max(consumed, lastEnd) : Math.Max(consumed, Math.Max(lastEnd, draftEnd));
            if(deferDraft && draft.Length>0 && draftEnd>draftStart)
                held.Add(new Held(id,speaker,language,committed,draft,draftStart,draftEnd,confidence,Environment.TickCount64+900));
            else publish(id,speaker,language,text,confidence,true);
            draftStart=0;
            committed=draft=language=rendered=fixedLang=renderedLang="";
            id=0; due=0; speaker=-1; lastEnd=draftEnd=0;
        }
        private void Arm()
        {
            long deadline=pending.Count != 0 ? pending[0].Arrival+Wait(pending[0]) : due;
            if(held.Count>0) deadline=deadline==0?held[0].Deadline:Math.Min(deadline,held[0].Deadline);
            timer.Change(deadline == 0 ? -1 : (int)Math.Max(1,deadline-Environment.TickCount64),Timeout.Infinite);
        }
        private void Tick(object? state)
        {
            lock(gate)
            {
                if (disposed) return;
                Drain(false);
                FinishHeld();
                if (pending.Count == 0 && due > 0 && Environment.TickCount64 >= due) Flush();
                Arm();
            }
        }
        internal void Finish() { lock(gate) { Drain(true); FinishHeld(force:true); Flush(); } }
        public void Dispose() { lock(gate) { disposed=true; timer.Dispose(); } }
    }
}
