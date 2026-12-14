using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace SurfPlayer.Controls;

public class LongPressGrid : Grid
{
	public static readonly BindableProperty LongPressCommandProperty = BindableProperty.Create(
		nameof(LongPressCommand), typeof(ICommand), typeof(LongPressGrid));

	public static readonly BindableProperty TapCommandProperty = BindableProperty.Create(
		nameof(TapCommand), typeof(ICommand), typeof(LongPressGrid));

	public ICommand? LongPressCommand
	{
		get => (ICommand?)GetValue(LongPressCommandProperty);
		set => SetValue(LongPressCommandProperty, value);
	}

	public ICommand? TapCommand
	{
		get => (ICommand?)GetValue(TapCommandProperty);
		set => SetValue(TapCommandProperty, value);
	}

	internal void RaiseLongPressed()
	{
		if (LongPressCommand?.CanExecute(null) == true)
			LongPressCommand.Execute(null);
	}

	internal void RaiseTapped()
	{
		if (TapCommand?.CanExecute(null) == true)
			TapCommand.Execute(null);
	}

	private static readonly ConditionalWeakTable<Android.Views.View, object> Hooked = new();

	public static void RegisterHandler()
	{
		Microsoft.Maui.Handlers.LayoutHandler.Mapper.AppendToMapping("SurfLongPress", (handler, view) =>
		{
			if (view is not LongPressGrid grid || handler.PlatformView is not Android.Views.View native)
				return;
			if (Hooked.TryGetValue(native, out _))
				return;

			Hooked.Add(native, new object());
			native.Clickable = true;

			var slop = (native.Context is null ? null : Android.Views.ViewConfiguration.Get(native.Context))?.ScaledTouchSlop ?? 16;
			var handlerLooper = new Android.OS.Handler(Android.OS.Looper.MainLooper!);
			var downX = 0f;
			var downY = 0f;
			var active = false;
			var longFired = false;
			Java.Lang.Runnable? pending = null;

			void Cancel()
			{
				if (pending is not null) handlerLooper.RemoveCallbacks(pending);
				pending = null;
				active = false;
				native.Pressed = false;
			}

			native.Touch += (_, e) =>
			{
				var ev = e.Event;
				if (ev is null) { e.Handled = false; return; }

				switch (ev.ActionMasked)
				{
					case Android.Views.MotionEventActions.Down:
						downX = ev.GetX();
						downY = ev.GetY();
						active = true;
						longFired = false;
						native.Pressed = true;
						pending = new Java.Lang.Runnable(() =>
						{
							if (!active) return;
							longFired = true;
							native.Pressed = false;
							try { native.PerformHapticFeedback(Android.Views.FeedbackConstants.LongPress); } catch { }
							grid.RaiseLongPressed();
						});
						handlerLooper.PostDelayed(pending, 450);
						e.Handled = true;
						break;

					case Android.Views.MotionEventActions.Move:
						if (active && (Math.Abs(ev.GetX() - downX) > slop || Math.Abs(ev.GetY() - downY) > slop))
							Cancel();
						e.Handled = true;
						break;

					case Android.Views.MotionEventActions.Up:
						{
							var wasActive = active;
							var wasLong = longFired;
							Cancel();
							if (wasActive && !wasLong)
								grid.RaiseTapped();
							e.Handled = true;
							break;
						}

					case Android.Views.MotionEventActions.Cancel:
						Cancel();
						e.Handled = true;
						break;

					default:
						e.Handled = false;
						break;
				}
			};
		});
	}
}
