using System;

namespace CanliCeviri;

// Rational, input-clocked resampling. Integer phase keeps the exact same
// output for a sequence of frames regardless of WASAPI packet sizes.
internal sealed class VoiceResampler
{
    internal readonly int Rate;
    private readonly float[][] kernels;
    private readonly float[] history;
    private readonly int step, phases;
    private int head, phase;
    internal VoiceResampler(int rate)
    {
        Rate=rate;
        int a=rate,b=16000;
        while(b>0) (a,b)=(b,a%b);
        step=rate/a;
        phases=16000/a;
        int half=Math.Clamp((int)Math.Ceiling(rate*.001),24,384);
        int taps=2*half+1;
        history=new float[taps];
        double cutoff=Math.Min(6400,rate*.41)/rate;
        kernels=new float[Math.Min(phases,512)][];
        for(int p=0;p<kernels.Length;p++){
            var h=kernels[p]=new float[taps];
            double sum=0;
            for(int i=0;i<taps;i++){
                double x=i-half+p/(double)kernels.Length;
                double u=2*Math.PI*i/(taps-1);
                double sinc=x==0 ? 2*cutoff : Math.Sin(2*Math.PI*cutoff*x)/(Math.PI*x);
                h[i]=(float)(sinc*(.42-.5*Math.Cos(u)+.08*Math.Cos(2*u)));
                sum+=h[i];
            }
            for(int i=0;i<taps;i++) h[i]/=(float)sum;
        }
    }

    internal static short Encode(float v)
    {
        float peak=Math.Abs(v);
        if(peak>.94f) v=MathF.CopySign(.94f+.04f*MathF.Tanh((peak-.94f)/.04f),v);
        return (short)(v*32767);
    }

    internal byte[] Convert(float[] input)
    {
        int count=(int)Math.Max(0,((long)input.Length*phases-phase+step-1)/step);
        byte[] output=new byte[2*count];
        int pos=0;
        foreach(float sample in input){
            if(--head<0)head=history.Length-1;
            history[head]=sample;
            while(phase<phases){
                var h=kernels[phase*kernels.Length/phases];
                float sum=0;
                int j=head;
                for(int k=0;k<h.Length;k++){
                    sum+=history[j]*h[k];
                    if(++j==history.Length) j=0;
                }
                short pcm=Encode(sum);
                output[pos++]=(byte)pcm;
                output[pos++]=(byte)(pcm>>8);
                phase+=step;
            }
            phase-=phases;
        }
        return output;
    }
}
