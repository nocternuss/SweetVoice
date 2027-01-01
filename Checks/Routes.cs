using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using CanliCeviri;
partial class Checks {
 static int Route(string[] args) {
    using var en = new MMDeviceEnumerator();
    var outputs = en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
    using var main=en.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
    if (args[1]=="list") {
      int i=0;
      foreach(var dev in outputs) using(dev) Console.WriteLine($"{i++}: default={dev.ID==main.ID}, {dev.FriendlyName} {dev.AudioClient.MixFormat.SampleRate} Hz {dev.AudioClient.MixFormat.Channels} ch mute={dev.AudioEndpointVolume.Mute} volume={dev.AudioEndpointVolume.MasterVolumeLevelScalar:F3}");
      return 0;
    }
    if(args[1]=="play") {
      using var dev=outputs[int.Parse(args[2])];
      using var player=new WasapiOut(dev,AudioClientShareMode.Shared,false,60);
      using var src=new RawSourceWaveStream(File.OpenRead("voice.pcm"),WaveFormat.CreateIeeeFloatWaveFormat(48000,1));
      var sample=new VolumeSampleProvider(src.ToSampleProvider()){Volume=.10f};
      using var tap=new WasapiLoopbackCapture(dev);
      double peak=0; long active=0,all=0;
      tap.DataAvailable+=(_,evt)=>{
         for(int k=0;k<evt.BytesRecorded;k+=4){var val=Math.Abs(BitConverter.ToSingle(evt.Buffer,k));if(val>.0001)active++;all++;peak=Math.Max(peak,val);}
      };
      tap.StartRecording();
      player.Init(new MonoToStereoSampleProvider(sample).ToWaveProvider());player.Play();
      Thread.Sleep(520);
      try {
      var m=dev.AudioSessionManager;
      m.RefreshSessions();
      var sessions=m.Sessions;
      Console.WriteLine($"sessions {sessions?.Count} output {dev.AudioMeterInformation.MasterPeakValue:F5}");
      for(int i=0;i<(sessions?.Count??0);i++){
          using var ses=sessions[i];
          if(ses.GetProcessID==Environment.ProcessId)
             Console.WriteLine($"Test playback state={ses.State} volume={ses.SimpleAudioVolume?.Volume} mute={ses.SimpleAudioVolume?.Mute} peak={ses.AudioMeterInformation?.MasterPeakValue:F6}");
      }
      } catch(Exception e){Console.WriteLine(e.GetBaseException().Message);}
      Thread.Sleep(2480);player.Stop();
      tap.StopRecording();
      Console.WriteLine($"test output direct channels peak={peak:F6} {active}/{all}");
      return 0;
    }
    using var a=new AudioCapture{FocusVocals=args.Contains("focus")};
    long frames=0,n=0,clipped=0; double sum=0;
    
    a.OnAudioChunk+=(native,sr,data,rms)=>{
       if(rms>.00015f)frames++;
       for(int i=0;i<data.Length;i+=2){double v=BitConverter.ToInt16(data,i)/32768d;sum+=v*v;n++;if(Math.Abs(v)>.99)clipped++;}
    };
    a.Start(args[1]);
    Console.WriteLine("READY");Console.Out.Flush();
    Thread.Sleep(args.Length>2?int.Parse(args[2]):3500);
    Console.WriteLine("Route "+a.RouteState);a.Stop();
    Console.WriteLine($"active frames={frames} samples={n} RMS={Math.Sqrt(sum/Math.Max(1,n)):F6} clipped={clipped}");
    return frames>=5 && clipped==0 ? 0 : 1;
 }
}
