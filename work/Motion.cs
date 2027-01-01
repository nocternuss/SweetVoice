using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace CanliCeviri;

/// <summary>
/// Frame-rate-independent critically damped spring and unified easing helpers
/// for SweetVoice Liquid Glass motion choreography.
/// </summary>
internal static class Motion
{
	public static readonly IEasingFunction EaseOut = FreezeEase(new CubicEase { EasingMode = EasingMode.EaseOut });
	public static readonly IEasingFunction EaseInOut = FreezeEase(new CubicEase { EasingMode = EasingMode.EaseInOut });
	public static readonly IEasingFunction EaseIn = FreezeEase(new CubicEase { EasingMode = EasingMode.EaseIn });
	public static readonly IEasingFunction SpringSettle = FreezeEase(new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.22 });

	public static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(140);
	public static readonly TimeSpan Standard = TimeSpan.FromMilliseconds(210);
	public static readonly TimeSpan Panel = TimeSpan.FromMilliseconds(200);
	public static readonly TimeSpan Morph = TimeSpan.FromMilliseconds(230);

	private static IEasingFunction FreezeEase(Freezable ease)
	{
		ease.Freeze();
		return (IEasingFunction)ease;
	}

	/// <summary>
	/// Exact analytical critically damped spring (no overshoot, stable across any dt).
	/// Transitions settle in approximately 6 / omega seconds.
	/// </summary>
	public struct Spring
	{
		public double Value;
		public double Velocity;
		public double Target;
		public double Omega;

		private const double RestDistance = 0.001;
		private const double RestVelocity = 0.01;

		public static Spring At(double value, double omega = 28.0) => new()
		{
			Value = value,
			Velocity = 0.0,
			Target = value,
			Omega = omega
		};

		public readonly bool IsSettled => Value == Target && Velocity == 0.0;

		public double Step(double dt)
		{
			if (dt <= 0.0) return Value;
			if (dt > 0.25) dt = 0.25;
			double distance = Value - Target;
			double c = Velocity + Omega * distance;
			double decay = Math.Exp(-Omega * dt);
			double next = (distance + c * dt) * decay;
			Velocity = (c - Omega * (distance + c * dt)) * decay;
			Value = Target + next;
			if (Math.Abs(next) < RestDistance && Math.Abs(Velocity) < RestVelocity)
			{
				Value = Target;
				Velocity = 0.0;
			}
			return Value;
		}
	}

	public static void AnimateWindowEnter(UIElement shell, ScaleTransform? scale, TranslateTransform? translate = null)
	{
		try
		{
			shell.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, Standard) { EasingFunction = EaseOut });
			if (scale != null)
			{
				scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.962, 1.0, Morph) { EasingFunction = EaseOut });
				scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.962, 1.0, Morph) { EasingFunction = EaseOut });
			}
			if (translate != null)
			{
				translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8.0, 0.0, Morph) { EasingFunction = EaseOut });
			}
		}
		catch
		{
		}
	}

	public static void AnimateWindowExit(UIElement shell, ScaleTransform? scale, Action? onComplete = null)
	{
		try
		{
			var dur = TimeSpan.FromMilliseconds(135);
			var fade = new DoubleAnimation(0.0, dur) { EasingFunction = EaseIn };
			if (onComplete != null) fade.Completed += (_, _) => onComplete();
			shell.BeginAnimation(UIElement.OpacityProperty, fade);
			if (scale != null)
			{
				scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.968, dur) { EasingFunction = EaseIn });
				scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.968, dur) { EasingFunction = EaseIn });
			}
		}
		catch
		{
			onComplete?.Invoke();
		}
	}

	public static void AnimatePanelIn(UIElement panel)
	{
		try
		{
			panel.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, Panel) { EasingFunction = EaseOut });
			if (panel.RenderTransform is TranslateTransform tt)
			{
				tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12.0, 0.0, Panel) { EasingFunction = EaseOut });
			}
		}
		catch
		{
		}
	}

	public static void AnimateScaleTo(ScaleTransform scale, double target, TimeSpan? duration = null, bool springy = false)
	{
		try
		{
			var d = duration ?? Quick;
			var ease = springy ? SpringSettle : EaseOut;
			scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(target, d) { EasingFunction = ease });
			scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(target, d) { EasingFunction = ease });
		}
		catch
		{
		}
	}
}
