using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace CanliCeviri;

public sealed class AudioCapture : IDisposable
{
	private readonly object _lifecycleLock = new object();
	private volatile float _currentLevel;
	private long _sampleTick, _signalTick;
	private volatile string _state="off";
	internal string? DeviceName {get; private set;}
	internal string RouteState => _state;
	internal bool HasSignal => Recent(_signalTick,850);
	internal bool HasFrames => Recent(_sampleTick,850);
	private static bool Recent(long tick,int timeout) => tick!=0 && Environment.TickCount64-tick<=timeout;

	private void Forward(byte[] pcm,float rms)
	{
		long now=Environment.TickCount64;
		System.Threading.Volatile.Write(ref _sampleTick,now);
		if (rms>=.00006f) System.Threading.Volatile.Write(ref _signalTick,now);
		_currentLevel=rms>=.000015f ? Math.Clamp((20f*MathF.Log10(rms)+84f)/76f,0f,1f) : 0f;
		OnAudioChunk?.Invoke(pcm,16000,pcm,rms);
	}
	private WasapiCapture? _loopback;
	private MMDevice? _activeDevice;
	private ProcessLoopbackCapture? _procLoopback;
	private string _activeSourceId = "default";
	private string _activeDeviceId = "";
	private System.Threading.CancellationTokenSource? _deviceWatchCts;
	private volatile bool _disposed;
	private volatile bool _stopping;
	private bool _highResTimerActive;

	private readonly VoiceDspChain _dsp = new VoiceDspChain();
	private int _dspSampleRate;

	private static readonly Guid IeeeFloatSubFormat = new Guid("00000003-0000-0010-8000-00aa00389b71");
	private static readonly float[] Fir48To16 = VoiceDspChain.BuildFir48To16();
	private readonly float[] _firHist = new float[Fir48To16.Length - 1];
	private int _decimPhase;

	private VoiceResampler? _resampler;
	private readonly PairMixer[] _pairs=new PairMixer[16];

	// Keep the normal mono sum unless sustained cancellation makes the
	// difference channel much stronger. Blend smoothly to avoid clicks.
	internal struct PairMixer
	{
		private float midLevel,sideLevel,blend;
		internal float Mix(float l,float r,float alpha)
		{
			float mid=(l+r)*.5f,side=(l-r)*.5f;
			midLevel+=alpha*(Math.Abs(mid)-midLevel);
			sideLevel+=alpha*(Math.Abs(side)-sideLevel);
			float target=Math.Clamp((sideLevel-2*midLevel)/(sideLevel+1e-8f),0,1);
			blend+=alpha*(target-blend);
			return mid+blend*side;
		}
	}

	public float CurrentLevel => Recent(_sampleTick,180) ? _currentLevel : 0;
	public int ActiveSampleRate { get; private set; } = 16000;
	public bool Using20msBuffer { get; private set; }

	public event Action<byte[], int, byte[], float>? OnAudioChunk;
	

	private static readonly HashSet<string> IgnoredProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"CanliCeviri", "SweetVoice", "TextInputHost", "ApplicationFrameHost", "nvcontainer", "LEDKeeper2",
		"audiodg", "svchost", "ShellExperienceHost", "StartMenuExperienceHost",
		"SystemSettings", "NVIDIA Overlay", "NVDisplay.Container", "explorer", "SearchHost",
		"Antigravity", "msedgewebview2", "DiscordSystemHelper", "BraveCrashHandler", "BraveCrashHandler64"
	};

	private static Dictionary<string, (uint Pid, bool Active)> GetActiveAudioSessionProcesses()
	{
		Dictionary<string, (uint Pid, bool Active)> map = new Dictionary<string, (uint, bool)>(StringComparer.OrdinalIgnoreCase);
		var audible=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> scannedDeviceIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			using MMDeviceEnumerator en = new MMDeviceEnumerator();
			// Scan ALL active render endpoints (Multimedia + Communications + headsets) with clean COM disposal
			foreach (MMDevice dev in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
			{
				using (dev)
				{
					if (!scannedDeviceIds.Add(dev.ID)) continue;
					try
					{
						var manager=dev.AudioSessionManager;
						if(manager.Sessions==null) manager.RefreshSessions();
						SessionCollection? sessions=manager.Sessions;
						if(sessions==null) continue;
						for (int i = 0; i < sessions.Count; i++)
						{
							try
							{
								using AudioSessionControl s = sessions[i];
								uint pid = s.GetProcessID;
								if (pid <= 4 || pid == Environment.ProcessId) continue;
								using Process p = Process.GetProcessById((int)pid);
								string name = p.ProcessName;
								if (IgnoredProcesses.Contains(name)) continue;
								bool isActive = s.State == AudioSessionState.AudioSessionStateActive;
								bool playing=false;
								if (isActive) try { playing=s.AudioMeterInformation.MasterPeakValue>.0001f; } catch { }
								bool firstAudible=playing && audible.Add(name);
								if (firstAudible || !map.TryGetValue(name, out var existing) || (isActive && !existing.Active))
								{
									map[name] = (pid, isActive);
								}
							}
							catch
							{
							}
						}
					}
					catch
					{
					}
				}
			}
		}
		catch
		{
		}
		return map;
	}

	private static uint ResolveBestPidForProcessName(string procName)
	{
		// 1. Prefer the exact PID currently owning an active Windows Audio Session!
		Dictionary<string, (uint Pid, bool Active)> audioSessions = GetActiveAudioSessionProcesses();
		if (procName.Equals("Discord", StringComparison.OrdinalIgnoreCase) &&
		    audioSessions.TryGetValue("discord_media", out var dmInfo) && dmInfo.Pid > 4)
		{
			return dmInfo.Pid;
		}
		if (audioSessions.TryGetValue(procName, out var sessionInfo) && sessionInfo.Pid > 4)
		{
			return sessionInfo.Pid;
		}

		// 2. Fallback for multi-process apps (Discord, Chrome, Edge, Brave):
		// pick the process with a MainWindowHandle (or oldest start time / lowest PID in group)
		// because ProcessLoopbackMode=0 captures the target PID AND its child tree!
		Process[] procs = Process.GetProcessesByName(procName);
		if (procs.Length == 0) return 0;

		try
		{
			Process? withWindow = procs.FirstOrDefault(p =>
			{
				try { return p.Id != Environment.ProcessId && p.MainWindowHandle != IntPtr.Zero; } catch { return false; }
			});
			if (withWindow != null) return (uint)withWindow.Id;

			Process? oldest = procs.Where(p=>p.Id!=Environment.ProcessId)
				.OrderBy(p =>
				{
					try { return p.StartTime; } catch { return DateTime.MaxValue; }
				})
				.FirstOrDefault();

			return oldest != null ? (uint)oldest.Id : 0;
		}
		finally
		{
			foreach (Process p in procs)
			{
				try { p.Dispose(); } catch { }
			}
		}
	}

	public static List<AudioSourceOption> ListSources()
	{
		List<AudioSourceOption> list = new List<AudioSourceOption>
		{
			new AudioSourceOption("default", Loc.Get("src_all_system"), Loc.Get("src_system")),
			new AudioSourceOption("primary", Loc.Get("primary"), Loc.Get("primary"))
		};

		try
		{
			using MMDeviceEnumerator micEn = new MMDeviceEnumerator();
			if (micEn.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Communications) ||
			    micEn.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia))
			{
				string micLabel = Loc.Get("src_mic");
				list.Add(new AudioSourceOption("mic:default", micLabel, micLabel));
			}
		}
		catch
		{
		}

		Dictionary<string, (uint Pid, bool Active)> audioMap = GetActiveAudioSessionProcesses();
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		static string PrettyAppName(string name) => name switch
		{
			"RobloxPlayerBeta" => "Roblox",
			"discord_media" => "Discord Voice",
			"msedge" => "Microsoft Edge",
			"brave" => "Brave Browser",
			"chrome" => "Google Chrome",
			"firefox" => "Firefox",
			"obs64" => "OBS Studio",
			_ => name
		};

		string appPrefix = Loc.Get("src_app_prefix");
		string activeTag = Loc.Get("src_active_tag");
		string outPrefix = Loc.Get("src_output_prefix");

		// First: apps with real Windows Audio Sessions (actively playing shown first!)
		bool hasDiscordMedia = audioMap.ContainsKey("discord_media");
		foreach (var kv in audioMap.OrderByDescending(x => x.Value.Active).ThenBy(x => x.Key))
		{
			if (hasDiscordMedia && kv.Key.Equals("Discord", StringComparison.OrdinalIgnoreCase)) continue;
			if (seen.Add(kv.Key))
			{
				string nice = PrettyAppName(kv.Key);
				string tag = kv.Value.Active ? (" " + activeTag) : "";
				list.Add(new AudioSourceOption("proc:" + kv.Key, $"{appPrefix} {nice}{tag}", nice));
			}
		}

		// Second: well-known voice/media/game apps even if idle right now (no junk system UI apps!)
		try
		{
			string[] knownAudioApps = new string[]
			{
				"Discord", "RobloxPlayerBeta", "Spotify", "chrome", "msedge", "brave", "firefox",
				"vlc", "obs64", "Telegram", "Zoom", "Teams", "VALORANT-Win64-Shipping", "cs2"
			};
			foreach (string appName in knownAudioApps)
			{
				if (hasDiscordMedia && appName.Equals("Discord", StringComparison.OrdinalIgnoreCase)) continue;
				if (seen.Contains(appName)) continue;
				Process[] found = Process.GetProcessesByName(appName);
				bool hasAny = found.Length > 0;
				foreach (Process p in found) { try { p.Dispose(); } catch { } }
				if ((hasAny || appName=="Spotify") && seen.Add(appName))
				{
					string nice = PrettyAppName(appName);
					list.Add(new AudioSourceOption("proc:" + appName, $"{appPrefix} {nice}", nice));
				}
			}
		}
		catch
		{
		}

		// Third: physical/virtual audio output devices (deduplicated across Multimedia + Communications)
		try
		{
			HashSet<string> seenDevIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			using MMDeviceEnumerator en = new MMDeviceEnumerator();
			foreach (MMDevice dev in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
			{
				using (dev)
				{
					if (!seenDevIds.Add(dev.ID)) continue;
					string friendly = dev.FriendlyName;
					string shortBadge = friendly.Length > 26
						? friendly.Substring(0, 26) + "…"
						: friendly;
					list.Add(new AudioSourceOption("device:" + dev.ID, outPrefix + " " + friendly, shortBadge));
				}
			}
		}
		catch
		{
		}

		return list;
	}

	internal bool FocusVocals {get; set;}
	internal bool WhisperBoost {get; set;} = true;
	private VocalFocus? _focus;

	public int Start(string sourceId)
	{
		lock (_lifecycleLock)
		{
			try { return StartLocked(sourceId); }
			catch { StopLocked(); throw; }
		}
	}

	private int StartLocked(string sourceId)
	{
		StopLocked();
		if (_disposed) return 16000;

		DeviceName=null;
		_activeSourceId = sourceId;
		_stopping = false;
		ResetDspState();
		Win32Helper.BeginHighResTimer();
		_highResTimerActive = true;

		ActiveSampleRate=16000;
		if (sourceId=="default" && OperatingSystem.IsWindowsVersionAtLeast(10,0,20348))
		{
			// A virtual render mix independent of the current default device.
			// Exclude only this program and its own children.
			if (TryTree((uint)Environment.ProcessId,true))
			{
				_state="all";
				WatchTree("",(uint)Environment.ProcessId);
				return ActiveSampleRate;
			}
		}

		if (sourceId.StartsWith("proc:",StringComparison.OrdinalIgnoreCase))
		{
			string name=sourceId[5..];
			uint pid=ResolveBestPidForProcessName(name);
			bool attached=pid>4 && TryTree(pid,false);
			_state=attached ? "app" : pid<=4 ? "waiting" : "unavailable";
			// App-only must not leak other applications into a cloud stream.
			WatchTree(name,attached?pid:0);
			return ActiveSampleRate;
		}

		if (sourceId.Equals("mic:default", StringComparison.OrdinalIgnoreCase))
		{
			MMDevice? micDev = null;
			try
			{
				using MMDeviceEnumerator micEn = new MMDeviceEnumerator();
				try { micDev = micEn.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications); } catch { }
				if (micDev == null) try { micDev = micEn.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia); } catch { }
			}
			catch { }
			if (micDev == null) throw new InvalidOperationException(Loc.Get("missing_output"));
			_loopback = new WasapiCapture(micDev) { ShareMode = AudioClientShareMode.Shared };
			WaveFormat micFmt = _loopback.WaveFormat;
			var micCap = _loopback;
			_loopback.DataAvailable += (_, e) =>
			{
				if (micCap == _loopback && !_disposed && !_stopping && e.BytesRecorded > 0)
					ProcessWasapiFrame(e.Buffer, e.BytesRecorded, micFmt);
			};
			_loopback.RecordingStopped += (_, e) =>
			{
				if (!_disposed && !_stopping && e.Exception != null)
				{
					_ = Task.Run(async () =>
					{
						await Task.Delay(1000);
						lock (_lifecycleLock) if (micCap == _loopback && !_disposed && !_stopping)
						{
							try { Start(_activeSourceId); } catch { _state = "unavailable"; }
						}
					});
				}
			};
			_activeDevice = micDev;
			try { DeviceName = Loc.Get("src_mic"); } catch { }
			_activeDeviceId = micDev.ID ?? "";
			_loopback.StartRecording();
			Using20msBuffer = false;
			_state = "device";
			StartDefaultDeviceWatcher(_activeDeviceId, DataFlow.Capture);
			return ActiveSampleRate;
		}

		MMDevice? device = null;
		try
		{
			using MMDeviceEnumerator en = new MMDeviceEnumerator();
			if (!string.IsNullOrWhiteSpace(sourceId) && sourceId.StartsWith("device:", StringComparison.OrdinalIgnoreCase))
			{
				string id = sourceId.Substring("device:".Length);
				try { device = en.GetDevice(id); } catch { device = null; }
			}
			if (device == null && !sourceId.StartsWith("device:",StringComparison.OrdinalIgnoreCase))
			{
				device = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
			}
		}
		catch
		{
		}

		if (device == null && sourceId.StartsWith("device:",StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException(Loc.Get("missing_output"));
		try
		{
			if (device != null)
			{
				_loopback = new FastWasapiLoopbackCapture(device, bufferMs: 40);
				Using20msBuffer = true;
			}
			else
			{
				_loopback = new WasapiLoopbackCapture();
				Using20msBuffer = false;
			}
		}
		catch
		{
			_loopback = device != null ? new WasapiLoopbackCapture(device) : new WasapiLoopbackCapture();
			Using20msBuffer = false;
		}

		WaveFormat fmt = _loopback.WaveFormat;
		ActiveSampleRate = 16000;

		var capture = _loopback;
		_loopback.DataAvailable += (_, e) =>
		{
			if (capture == _loopback && !_disposed && !_stopping && e.BytesRecorded > 0)
			{
				ProcessWasapiFrame(e.Buffer, e.BytesRecorded, fmt);
			}
		};

		_loopback.RecordingStopped += (_, e) =>
		{
			if (!_disposed && !_stopping && e.Exception != null)
			{
				_ = Task.Run(async () =>
				{
					await Task.Delay(1000);
					lock(_lifecycleLock) if (capture == _loopback && !_disposed && !_stopping)
					{
						try { Start(_activeSourceId); } catch { _state="unavailable"; }
					}
				});
			}
		};

		_activeDevice = device;
		try { DeviceName=device?.FriendlyName; } catch { }
		_activeDeviceId = device?.ID ?? "";
		_loopback.StartRecording();

		_state = sourceId=="default" ? "fallback" : "device";
		if (sourceId is "default" or "primary") StartDefaultDeviceWatcher(_activeDeviceId);
		return ActiveSampleRate;
	}

	private bool TryTree(uint pid,bool exclude)
	{
		var tree=new ProcessLoopbackCapture(pid,exclude,FocusVocals,WhisperBoost);
		_procLoopback=tree;
		tree.OnPcm16k+=(data,rms)=>{
			if(!_disposed && !_stopping && ReferenceEquals(tree,_procLoopback)) Forward(data,rms);
		};
		try { tree.Start(); Using20msBuffer=true; return true; }
		catch { _procLoopback=null; tree.Dispose(); return false; }
	}

	private void WatchTree(string name,uint tracked)
	{
		_deviceWatchCts=new();
		var token=_deviceWatchCts.Token;
		_ = Task.Run(async () =>
		{
			while(!token.IsCancellationRequested)
			{
				try
				{
					await Task.Delay(1100,token);
					bool system=name.Length==0;
					uint next=system ? tracked : ResolveBestPidForProcessName(name);
					if(next==tracked && next==0) { _state="waiting"; continue; }
					if(_procLoopback?.IsRunning==true && (next==tracked || (!system && next>4 && HasSignal))) continue;
					lock(_lifecycleLock)
					{
						if(token.IsCancellationRequested || _disposed || _stopping) break;
						if(system) { Start("default"); break; }
						// Spotify and browsers can move playback to another still-live PID.
						var previous=_procLoopback;
						_procLoopback=null;
						previous?.Dispose();
						_sampleTick=_signalTick=0;
						tracked=next>4 && TryTree(next,false) ? next : 0;
						_state=tracked>4 ? "app" : next==0 ? "waiting" : "unavailable";
					}
				}
				catch (OperationCanceledException) { break; }
				catch { if(!token.IsCancellationRequested) _state="unavailable"; }
			}
		},token);
	}

	private void StartDefaultDeviceWatcher(string initialDeviceId, DataFlow flow = DataFlow.Render)
	{
		if (string.IsNullOrEmpty(initialDeviceId)) return;
		var cts = new System.Threading.CancellationTokenSource();
		_deviceWatchCts = cts;
		var ct = cts.Token;
		_ = Task.Run(async () =>
		{
			while (!ct.IsCancellationRequested && !_disposed && !_stopping)
			{
				try
				{
					await Task.Delay(2000, ct);
					using MMDeviceEnumerator en = new MMDeviceEnumerator();
					using MMDevice curDev = en.GetDefaultAudioEndpoint(flow, flow == DataFlow.Capture ? Role.Communications : Role.Multimedia);
					string curId = curDev.ID;
					if (!string.IsNullOrEmpty(curId) && curId != initialDeviceId && !_disposed && !_stopping)
					{
						lock (_lifecycleLock) if (!ct.IsCancellationRequested && !_disposed && !_stopping) Start(_activeSourceId);
						break;
					}
				}
				catch (OperationCanceledException)
				{
					break;
				}
				catch
				{
				}
			}
		}, ct);
	}

	private void ResetDspState()
	{
		_dspSampleRate = 0;
		_dsp.WhisperBoost = WhisperBoost;
		_dsp.Reset(48000);
		Array.Clear(_firHist, 0, _firHist.Length);
		_decimPhase = 0;
		_resampler=null;
		Array.Clear(_pairs);
	}

	private void ProcessWasapiFrame(byte[] buffer, int bytesRecorded, WaveFormat fmt)
	{
		int ch = Math.Max(1, fmt.Channels);
		int sr = Math.Max(8000, fmt.SampleRate);
		int bytesPerSample = fmt.BitsPerSample / 8;
		if (bytesPerSample <= 0) return;

		int frameBytes = bytesPerSample * ch;
		int frameCount = bytesRecorded / frameBytes;
		if (frameCount <= 0) return;

		if (_dspSampleRate != sr)
		{
			ResetDspState();
			_dspSampleRate = sr;
			_dsp.WhisperBoost = WhisperBoost;
			_dsp.Reset(sr);
			_focus=FocusVocals ? new VocalFocus(sr) : null;
		}

		bool isFloat = fmt is WaveFormatExtensible ext
			? ext.SubFormat == IeeeFloatSubFormat
			: fmt.Encoding == WaveFormatEncoding.IeeeFloat;

		float mixRate=1f-MathF.Exp(-1f/(.009f*sr));
		float[] mono = new float[frameCount];
		double rawSumSq = 0.0;
		double boostedSumSq = 0.0;

		for (int i = 0; i < frameCount; i++)
		{
			int baseOff = i * frameBytes;
			float sample;

			if (ch == 1)
			{
				sample = ReadCh(0);
			}
			else if (ch == 2)
			{
				sample = _focus?.Mix(ReadCh(0),ReadCh(1)) ?? _pairs[0].Mix(ReadCh(0),ReadCh(1),mixRate);
			}
			else if (ch >= 6)
			{
				// Fixed matrix for standard 5.1 and 7.1. No abrupt channel
				// muting when a quiet talker crosses a level threshold.
				float front=_pairs[0].Mix(ReadCh(0),ReadCh(1),mixRate);
				float rear=0;
				for(int j=4;j<ch;j+=2)
					rear+=j+1<ch ? _pairs[Math.Min(j/2,15)].Mix(ReadCh(j),ReadCh(j+1),mixRate) : ReadCh(j);
				sample=_focus!=null ? .80f*_focus.Mix(ReadCh(0),ReadCh(1))+.90f*ReadCh(2)+.20f*rear
					: .80f*front+.90f*ReadCh(2)+.62f*rear;
			}
			else
			{
				float acc = 0f;
				for (int k = 0; k < ch; k++) acc += ReadCh(k);
				sample = acc / ch;
			}

			bool canPreLevel = isFloat || fmt.BitsPerSample >= 24;
			float boosted = _dsp.ProcessSample(canPreLevel ? _dsp.Level(sample) : sample, out float preAgc);
			rawSumSq += (double)(preAgc * preAgc);
			boostedSumSq += (double)(boosted * boosted);
			mono[i] = boosted;

			float ReadCh(int idx)
			{
				int startIndex = baseOff + idx * bytesPerSample;
				if (isFloat) {
					float v=BitConverter.ToSingle(buffer,startIndex);
					return float.IsFinite(v) ? Math.Clamp(v,-2f,2f) : 0f;
				}
				if (fmt.BitsPerSample == 16) return BitConverter.ToInt16(buffer, startIndex) / 32768f;
				if (fmt.BitsPerSample == 24)
					return ((buffer[startIndex] << 8) | (buffer[startIndex+1] << 16) | (buffer[startIndex+2] << 24)) / 2147483648f;
				if (fmt.BitsPerSample == 32) return BitConverter.ToInt32(buffer, startIndex) / 2147483648f;
				return 0f;
			}
		}

		float rawRms = (float)Math.Sqrt(rawSumSq / frameCount);
		float boostedRms = (float)Math.Sqrt(boostedSumSq / frameCount);
		

		byte[] pcm16k = DownsampleTo16kPcm(mono, sr);
		if (pcm16k.Length > 0)
		{
			Forward(pcm16k,rawRms > 0.000008f ? boostedRms : 0f);
		}
	}

	internal byte[] DownsampleTo16kPcm(float[] mono, int sr)
	{
		int n = mono.Length;
		if (n == 0) return Array.Empty<byte>();
		if (sr == 16000)
		{
			byte[] direct = new byte[n * 2];
			for (int i = 0; i < n; i++)
			{
				short s = (short)Math.Clamp(mono[i] * 32767f, -32768f, 32767f);
				direct[i * 2] = (byte)(s & 0xFF);
				direct[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
			}
			return direct;
		}

		if (sr == 48000)
		{
			int taps = Fir48To16.Length;
			int histLen = taps - 1;
			int maxOut = (n + 2) / 3 + 1;
			byte[] outBuf = new byte[maxOut * 2];
			int outCount = 0;

			for (int i = 0; i < n; i++)
			{
				if (_decimPhase == 0)
				{
					float acc = 0f;
					for (int t = 0; t < taps; t++)
					{
						int idx = i - (histLen - t);
						float v = idx < 0 ? _firHist[histLen + idx] : mono[idx];
						acc += v * Fir48To16[t];
					}
					short s = VoiceResampler.Encode(acc);
					outBuf[outCount * 2] = (byte)(s & 0xFF);
					outBuf[outCount * 2 + 1] = (byte)((s >> 8) & 0xFF);
					outCount++;
				}
				_decimPhase++;
				if (_decimPhase >= 3) _decimPhase = 0;
			}

			if (n >= histLen)
			{
				Array.Copy(mono, n - histLen, _firHist, 0, histLen);
			}
			else
			{
				int keep = histLen - n;
				Array.Copy(_firHist, n, _firHist, 0, keep);
				Array.Copy(mono, 0, _firHist, keep, n);
			}

			if (outCount * 2 == outBuf.Length) return outBuf;
			byte[] trimmed = new byte[outCount * 2];
			Buffer.BlockCopy(outBuf, 0, trimmed, 0, outCount * 2);
			return trimmed;
		}

		if (_resampler?.Rate != sr) _resampler=new VoiceResampler(sr);
		return _resampler.Convert(mono);
	}

	public void Stop()
	{
		lock (_lifecycleLock)
		{
			StopLocked();
		}
	}

	private void StopLocked()
	{
		_stopping = true;
		_state="off";
		_sampleTick=_signalTick=0;
		_currentLevel = 0f;
		try { _deviceWatchCts?.Cancel(); } catch { }
		try { _deviceWatchCts?.Dispose(); } catch { }
		_deviceWatchCts = null;
		try { _loopback?.StopRecording(); } catch { }
		try { _loopback?.Dispose(); } catch { }
		_loopback = null;
		try { _activeDevice?.Dispose(); } catch { }
		_activeDevice = null;
		try { _procLoopback?.Dispose(); } catch { }
		_procLoopback = null;
		if (_highResTimerActive)
		{
			Win32Helper.EndHighResTimer();
			_highResTimerActive = false;
		}
	}

	public void Dispose()
	{
		_disposed = true;
		Stop();
	}
}
