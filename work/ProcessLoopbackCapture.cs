using System;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.Wave;

namespace CanliCeviri;

internal sealed class ProcessLoopbackCapture : IDisposable
{
	private struct AUDIOCLIENT_PROCESS_LOOPBACK_PARAMS
	{
		public uint TargetProcessId;
		public uint ProcessLoopbackMode;
	}

	private struct AUDIOCLIENT_ACTIVATION_PARAMS
	{
		public uint ActivationType;
		public AUDIOCLIENT_PROCESS_LOOPBACK_PARAMS ProcessLoopbackParams;
	}

	private struct PropVariantBlob
	{
		public ushort vt;
		public ushort wReserved1;
		public ushort wReserved2;
		public ushort wReserved3;
		public uint cbSize;
		public uint pad;
		public nint pBlobData;
	}

	[ComImport]
	[Guid("41D949AB-9862-444A-80F6-C261334DA5EB")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IActivateAudioInterfaceCompletionHandler
	{
		void ActivateCompleted(IActivateAudioInterfaceAsyncOperation activateOperation);
	}

	[ComImport]
	[Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IActivateAudioInterfaceAsyncOperation
	{
		void GetActivateResult(out int activateResult, [MarshalAs(UnmanagedType.IUnknown)] out object activatedInterface);
	}

	[ComImport]
	[Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IAudioClientRaw
	{
		[PreserveSig] int Initialize(uint shareMode, uint streamFlags, long hnsBufferDuration, long hnsPeriodicity, nint pFormat, nint audioSessionGuid);
		[PreserveSig] int GetBufferSize(out uint numBufferFrames);
		[PreserveSig] int GetStreamLatency(out long latency);
		[PreserveSig] int GetCurrentPadding(out uint numPaddingFrames);
		[PreserveSig] int IsFormatSupported(uint shareMode, nint pFormat, out nint pClosestMatch);
		[PreserveSig] int GetMixFormat(out nint ppDeviceFormat);
		[PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minPeriod);
		[PreserveSig] int Start();
		[PreserveSig] int Stop();
		[PreserveSig] int Reset();
		[PreserveSig] int SetEventHandle(nint eventHandle);
		[PreserveSig] int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
	}

	[ComImport]
	[Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IAudioCaptureClientRaw
	{
		[PreserveSig] int GetBuffer(out nint data, out uint numFramesToRead, out uint flags, out ulong devicePosition, out ulong qpcPosition);
		[PreserveSig] int ReleaseBuffer(uint numFramesRead);
		[PreserveSig] int GetNextPacketSize(out uint numFramesInNextPacket);
	}

	[ComImport]
	[Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IAgileObject
	{
	}

	private sealed class CompletionHandler : IActivateAudioInterfaceCompletionHandler, IAgileObject, IDisposable
	{
		public readonly ManualResetEventSlim Done = new ManualResetEventSlim(initialState: false);
		public int HResult = -1;
		public object? Result;

		public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation op)
		{
			try
			{
				op.GetActivateResult(out HResult, out Result);
			}
			catch (Exception ex)
			{
				HResult = ex.HResult;
			}
			finally
			{
				try { Done.Set(); } catch (ObjectDisposedException) { }
			}
		}

		public void Dispose()
		{
			try { Done.Dispose(); } catch { }
		}
	}

	private readonly uint _pid;
	private readonly bool _exclude, _focusVocals, _whisperBoost;
	public bool IsRunning => _running && _thread?.IsAlive == true;
	private Thread? _thread;
	private volatile bool _running;

	// Shared broadcast voice-clarity DSP (90 Hz 2nd-order Butterworth HPF + 2.8 kHz presence + gated AGC + soft-knee limiter)
	private readonly VoiceDspChain _dsp = new VoiceDspChain();

	private const string VIRTUAL_AUDIO_DEVICE_PROCESS_LOOPBACK = "VAD\\Process_Loopback";
	private const uint AUDCLNT_SHAREMODE_SHARED = 0u;
	private const uint AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000u;
	private const uint AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM = 0x80000000u;
	private const uint AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY = 0x08000000u;

	public event Action<byte[], float>? OnPcm16k;

	[DllImport("Mmdevapi.dll", ExactSpelling = true, PreserveSig = false)]
	private static extern void ActivateAudioInterfaceAsync(
		[MarshalAs(UnmanagedType.LPWStr)] string deviceInterfacePath,
		[MarshalAs(UnmanagedType.LPStruct)] Guid riid,
		ref PropVariantBlob activationParams,
		IActivateAudioInterfaceCompletionHandler completionHandler,
		out IActivateAudioInterfaceAsyncOperation activationOperation);

	public ProcessLoopbackCapture(uint pid, bool exclude = false, bool focusVocals = false, bool whisperBoost = true)
	{
		_pid = pid;
		_exclude = exclude;
		_focusVocals = focusVocals;
		_whisperBoost = whisperBoost;
	}

	public void Start()
	{
		_running = true;
		_dsp.WhisperBoost = _whisperBoost;
		_dsp.Reset(16000);

		var initTcs = new System.Threading.Tasks.TaskCompletionSource<int>(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);

		// CRITICAL: Run ActivateAudioInterfaceAsync + WASAPI capture on a dedicated MTA thread!
		// Calling ActivateAudioInterfaceAsync from WPF's STA UI thread deadlocks COM completion marshaling.
		_thread = new Thread(() => RunLoop(initTcs))
		{
			IsBackground = true,
			Priority = ThreadPriority.AboveNormal,
			Name = $"ProcLoopback_{_pid}"
		};
		_thread.SetApartmentState(ApartmentState.MTA);
		_thread.Start();

		bool completed = initTcs.Task.Wait(3000);
		int initHr = completed ? initTcs.Task.Result : -1;
		if (!completed || initHr < 0)
		{
			_running = false;
			try { _thread.Join(500); } catch { }
			throw new InvalidOperationException($"Process loopback initialize failed (HR=0x{initHr:X8})");
		}
	}

	private IAudioClientRaw ActivateClient(uint pid)
	{
		AUDIOCLIENT_ACTIVATION_PARAMS actParams = new AUDIOCLIENT_ACTIVATION_PARAMS
		{
			ActivationType = 1u, // AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK
			ProcessLoopbackParams = new AUDIOCLIENT_PROCESS_LOOPBACK_PARAMS
			{
				TargetProcessId = pid,
				ProcessLoopbackMode = _exclude ? 1u : 0u
			}
		};

		int sz = Marshal.SizeOf(actParams);
		nint ptr = Marshal.AllocHGlobal(sz);
		IActivateAudioInterfaceAsyncOperation? asyncOp = null;
		using CompletionHandler handler = new CompletionHandler();
		try
		{
			Marshal.StructureToPtr(actParams, ptr, fDeleteOld: false);
			PropVariantBlob blob = new PropVariantBlob
			{
				vt = 65, // VT_BLOB
				cbSize = (uint)sz,
				pBlobData = ptr
			};
			Guid riid = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
			ActivateAudioInterfaceAsync(VIRTUAL_AUDIO_DEVICE_PROCESS_LOOPBACK, riid, ref blob, handler, out asyncOp);
			if (!handler.Done.Wait(2500) || handler.HResult < 0 || handler.Result is not IAudioClientRaw client)
			{
				throw new InvalidOperationException($"Process loopback failed (HR=0x{handler.HResult:X8})");
			}
			return client;
		}
		finally
		{
			if (asyncOp != null)
			{
				try { Marshal.ReleaseComObject(asyncOp); } catch { }
			}
			Marshal.FreeHGlobal(ptr);
		}
	}

	private void RunLoop(System.Threading.Tasks.TaskCompletionSource<int> initTcs)
	{
		nint fmtPtr = IntPtr.Zero;
		IAudioClientRaw? client = null;
		IAudioCaptureClientRaw? capture = null;

		try
		{
			client = ActivateClient(_pid);
			WaveFormat fmt = WaveFormat.CreateIeeeFloatWaveFormat(16000,2);
			float[] stereo=new float[4096];
			AudioCapture.PairMixer pair=new();
			VocalFocus? focus=_focusVocals ? new VocalFocus(16000) : null;
			fmtPtr = Marshal.AllocHGlobal(Marshal.SizeOf(fmt));
			Marshal.StructureToPtr(fmt, fmtPtr, fDeleteOld: false);

			uint flags = AUDCLNT_STREAMFLAGS_LOOPBACK | AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
			// 60ms buffer (600,000 * 100ns) prevents drops while waking every 10ms
			int hr = client.Initialize(AUDCLNT_SHAREMODE_SHARED, flags, 600000L, 0L, fmtPtr, IntPtr.Zero);
			if (hr < 0)
			{
				initTcs.TrySetResult(hr);
				return;
			}

			Guid riid = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
			hr = client.GetService(ref riid, out object ppv);
			if (hr < 0 || ppv is not IAudioCaptureClientRaw cap)
			{
				initTcs.TrySetResult(hr < 0 ? hr : -1);
				return;
			}
			capture = cap;
			hr = client.Start();
			initTcs.TrySetResult(hr);
			if (hr < 0)
			{
				return;
			}

			while (_running)
			{
				Thread.Sleep(8);
				while (_running)
				{
					Marshal.ThrowExceptionForHR(capture.GetNextPacketSize(out uint nextFrames));
					if (nextFrames==0) break;
					hr = capture.GetBuffer(out nint data, out uint framesToRead, out uint bufFlags, out _, out _);
					Marshal.ThrowExceptionForHR(hr);
					if (hr==0x08890001) break; // AUDCLNT_S_BUFFER_EMPTY
					try
					{
						int byteCount = (int)(framesToRead * 2);
						if (byteCount <= 0) continue;

						byte[] pcm = new byte[byteCount];
						float rms = 0f;

						// Fast-path for WASAPI SILENT frames: advance AGC idle-decay cleanly without per-sample math!
						if ((bufFlags & 2u) != 0 || data == IntPtr.Zero)
						{
							_dsp.ProcessSilence((int)framesToRead);
						}
						else
						{
							if (stereo.Length<byteCount) Array.Resize(ref stereo,byteCount);
							// Two float samples per output mono Int16.
							Marshal.Copy(data,stereo,0,byteCount);
							double rawSumSq = 0.0;
							double boostedSumSq = 0.0;
							for (int i = 0; i < byteCount; i += 2)
							{
								float left=stereo[i],right=stereo[i+1];
								float raw=focus?.Mix(left,right) ?? pair.Mix(left,right,.00692f);
								float boosted = _dsp.ProcessSample(_dsp.Level(raw), out float preAgc);
								rawSumSq += (double)(preAgc * preAgc);
								boostedSumSq += (double)(boosted * boosted);
								short s = (short)Math.Clamp(boosted * 32767f, -32768f, 32767f);
								pcm[i] = (byte)(s & 0xFF);
								pcm[i + 1] = (byte)((s >> 8) & 0xFF);
							}
							float rawRms = (float)Math.Sqrt(rawSumSq / Math.Max(1u, framesToRead));
							float boostedRms = (float)Math.Sqrt(boostedSumSq / Math.Max(1u, framesToRead));
							rms = rawRms > 0.000008f ? boostedRms : 0f;
						}

						OnPcm16k?.Invoke(pcm, rms);
					}
					finally
					{
						Marshal.ThrowExceptionForHR(capture.ReleaseBuffer(framesToRead));
					}
				}
			}
			client.Stop();
		}
		catch
		{
			initTcs.TrySetResult(-1);
		}
		finally
		{
			_running=false;
			if (fmtPtr != IntPtr.Zero) Marshal.FreeHGlobal(fmtPtr);
			if (capture != null) Marshal.ReleaseComObject(capture);
			if (client != null) Marshal.ReleaseComObject(client);
		}
	}

	public void Dispose()
	{
		_running = false;
		try { _thread?.Join(600); } catch { }
	}
}
