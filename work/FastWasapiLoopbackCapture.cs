using NAudio.CoreAudioApi;

namespace CanliCeviri;

internal sealed class FastWasapiLoopbackCapture : WasapiCapture
{
	// 60ms ring buffer prevents dropped frames under Windows scheduling jitter
	// while still delivering chunks every ~10-20ms when paired with high-res timer.
	public FastWasapiLoopbackCapture(MMDevice device, int bufferMs = 60)
		: base(device, useEventSync: false, bufferMs)
	{
	}

	protected override AudioClientStreamFlags GetAudioClientStreamFlags()
	{
		return AudioClientStreamFlags.Loopback;
	}
}
