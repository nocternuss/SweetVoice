using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace CanliCeviri;

public partial class App : Application
{
	private const string MutexName = "SweetVoice_SingleInstance_v1";
	private const string WakeEventName = "SweetVoice_WakeSignal_v1";

	private static Mutex? _singleInstance;
	private EventWaitHandle? _wakeEvent;
	private CancellationTokenSource? _wakeCts;
	private OverlayWindow? _overlay;

	protected override void OnStartup(StartupEventArgs e)
	{
		base.OnStartup(e);
		ShutdownMode = ShutdownMode.OnExplicitShutdown;
		RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

		_singleInstance = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
		if (!createdNew)
		{
			// Signal the already-running instance to surface its overlay window immediately!
			try
			{
				using EventWaitHandle existing = EventWaitHandle.OpenExisting(WakeEventName);
				existing.Set();
			}
			catch
			{
			}
			Shutdown();
			return;
		}

		AppDomain.CurrentDomain.UnhandledException += (_, args) =>
		{
			LogError("UnhandledException", args.ExceptionObject as Exception);
		};
		DispatcherUnhandledException += (_, args) =>
		{
			LogError("DispatcherUnhandledException", args.Exception);
			args.Handled = true;
		};

		try
		{
			// Auto-clean stale .previous executable left behind after a direct in-app update
			if (Environment.ProcessPath is string curExe && File.Exists(curExe + ".previous"))
			{
				try { File.Delete(curExe + ".previous"); } catch { }
			}
			_wakeEvent = new EventWaitHandle(initialState: false, EventResetMode.AutoReset, WakeEventName);
			_wakeCts = new CancellationTokenSource();
			StartWakeListener(_wakeCts.Token);

			TranslatorService.PrepareText();
			AppSettings cfg = AppSettings.Load();
			Loc.Current = cfg.UiLanguage;

			if (AppSettings.LoadFailed) MessageBox.Show(Loc.Get("settings_read"),Loc.Get("win_settings_title"));
			if (cfg.AskOnStartup)
			{
				SettingsWindow dlg = new SettingsWindow(cfg, isStartup: true);
				bool? started = dlg.ShowDialog();
				if (started != true)
				{
					Shutdown();
					return;
				}
				cfg = dlg.ResultSettings;
				cfg.Save();
			}

			_overlay = new OverlayWindow(cfg);
			MainWindow = _overlay;
			_overlay.Show();
			_overlay.BringToFrontClean();
		}
		catch (Exception ex)
		{
			LogError("OnStartup", ex);
			System.Windows.MessageBox.Show(
				"SweetVoice failed to start:\n\n" + ex.GetType().Name,
				"SweetVoice — Error",
				MessageBoxButton.OK,
				MessageBoxImage.Error);
			Shutdown();
		}
	}

	private void StartWakeListener(CancellationToken ct)
	{
		Task.Run(() =>
		{
			while (!ct.IsCancellationRequested && _wakeEvent != null)
			{
				try
				{
					if (_wakeEvent.WaitOne(500))
					{
						Dispatcher.BeginInvoke(() => {
						foreach (Window win in Windows)
							if (win is SettingsWindow && win.IsVisible) { win.WindowState=WindowState.Normal; win.Activate(); return; }
						_overlay?.BringToFrontClean();
					});
					}
				}
				catch
				{
					break;
				}
			}
		}, ct);
	}

	private static void LogError(string tag, Exception? ex)
	{
		if (ex == null) return;
		try
		{
			Directory.CreateDirectory(AppSettings.SettingsDir);
			string logPath = Path.Combine(AppSettings.SettingsDir, "error.log");
			// Sanitize query strings / tokens before logging so API keys are never written to disk
			string safeMsg = System.Text.RegularExpressions.Regex.Replace(
				ex.Message ?? "",
				@"(key|token|authorization)=[^&\s]+",
				"$1=[REDACTED]",
				System.Text.RegularExpressions.RegexOptions.IgnoreCase);
			string stack = ex.StackTrace != null
				? string.Join("\r\n", ex.StackTrace.Split('\n').Take(6))
				: "";
			File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {tag}: {ex.GetType().Name}: {safeMsg}\r\n{stack}\r\n\r\n");
		}
		catch
		{
		}
	}

	protected override void OnExit(ExitEventArgs e)
	{
		try { _wakeCts?.Cancel(); } catch { }
		try { _wakeCts?.Dispose(); } catch { }
		try { _wakeEvent?.Dispose(); } catch { }
		try
		{
			_singleInstance?.ReleaseMutex();
			_singleInstance?.Dispose();
		}
		catch
		{
		}
		base.OnExit(e);
		if (UpdateService.RestartPath is string exe)
		{
			try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true }); }
			catch
			{
				try
				{
					UpdateService.Swap(exe,exe+".previous",exe+"."+Guid.NewGuid().ToString("N")+".failed");
					System.Diagnostics.Process.Start(exe);
				}
				catch { MessageBox.Show(Loc.Get("upd_failed"),"SweetVoice"); }
			}
		}
	}
}
