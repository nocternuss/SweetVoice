using System;
using NAudio.Dsp;

namespace CanliCeviri;

// A short-time stereo mask. Where left and right agree, preserve the
// centre signal. Keep a floor so off-centre talkers remain audible.
// Two overlapping sine windows sum to unity after analysis/synthesis.
internal sealed class VocalFocus
{
	private readonly int n, half, power;
	private readonly float[] mid, side, window, tail, ready;
	private readonly Complex[] m, s;
	private int pos;

	internal VocalFocus(int rate)
	{
		power = rate<=24000 ? 8 : rate<=48000 ? 9 : 10;
		n=1<<power;
		half=n/2;
		mid=new float[n]; side=new float[n]; window=new float[n];
		tail=new float[half]; ready=new float[half];
		m=new Complex[n]; s=new Complex[n];
		for(int i=0;i<n;i++) window[i]=MathF.Sin(MathF.PI*(i+.5f)/n);
	}

	internal float Mix(float left,float right)
	{
		float result=ready[pos];
		mid[pos+half]=(left+right)*.5f;
		side[pos+half]=(left-right)*.5f;
		if(++pos==half) { Process(); pos=0; }
		return result;
	}

	private void Process()
	{
		for(int i=0;i<n;i++)
		{
			m[i]=new Complex{ X=window[i]*mid[i] };
			s[i]=new Complex{ X=window[i]*side[i] };
		}
		FastFourierTransform.FFT(true,power,m);
		FastFourierTransform.FFT(true,power,s);
		for(int i=0;i<n;i++)
		{
			float center=m[i].X*m[i].X+m[i].Y*m[i].Y;
			float spread=s[i].X*s[i].X+s[i].Y*s[i].Y;
			float gain=.24f+.76f*center/(center+4*spread+1e-18f);
			m[i].X*=gain;
			m[i].Y*=gain;
		}
		FastFourierTransform.FFT(false,power,m);
		for(int i=0;i<half;i++)
		{
			ready[i]=tail[i]+window[i]*m[i].X;
			tail[i]=window[i+half]*m[i+half].X;
			mid[i]=mid[i+half];
			side[i]=side[i+half];
		}
	}
}
