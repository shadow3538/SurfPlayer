using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace SurfPlayer.Services;

[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeDataSync)]
public class ConvertService : Service
{
	internal const int NotificationId = 4102;
	private const string ChannelId = "surfplayer_convert";

	private ConverterEngine? _engine;
	private PowerManager.WakeLock? _wake;
	private bool _foreground;
	private long _lastUpdate;

	public override IBinder? OnBind(Intent? intent) => null;

	public override void OnCreate()
	{
		base.OnCreate();
		if (OperatingSystem.IsAndroidVersionAtLeast(26))
		{
			var nm = GetSystemService(NotificationService) as NotificationManager;
			if (nm?.GetNotificationChannel(ChannelId) is null)
			{
				var channel = new NotificationChannel(ChannelId, Loc.T("Video conversion"), NotificationImportance.Low);
				channel.SetShowBadge(false);
				nm?.CreateNotificationChannel(channel);
			}
		}

		try
		{
			var pm = GetSystemService(PowerService) as PowerManager;
			_wake = pm?.NewWakeLock(WakeLockFlags.Partial, "SurfPlayer:convert");
			_wake?.SetReferenceCounted(false);
			_wake?.Acquire(6 * 60 * 60 * 1000L);
		}
		catch { }
	}

	public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
	{
		_engine = ConverterEngine.Instance;
		if (_engine is not null)
		{
			_engine.ProgressChanged -= OnProgress;
			_engine.ProgressChanged += OnProgress;
		}

		Update(true);

		if (_engine is null || !_engine.IsRunning)
		{
			RemoveNotification();
		}
		return StartCommandResult.NotSticky;
	}

	public override void OnDestroy()
	{
		if (_engine is not null) _engine.ProgressChanged -= OnProgress;
		try { _wake?.Release(); } catch { }
		ConvertServiceController.CancelNotification();
		base.OnDestroy();
	}

	private void RemoveNotification()
	{
		if (_engine is not null) _engine.ProgressChanged -= OnProgress;
		try { StopForeground(StopForegroundFlags.Remove); } catch { }
		ConvertServiceController.CancelNotification();
		_foreground = false;
		StopSelf();
	}

	private void OnProgress()
	{
		if (_engine?.IsRunning != true)
		{
			RemoveNotification();
			return;
		}

		var now = System.Environment.TickCount64;
		if (now - _lastUpdate < 800) return;
		_lastUpdate = now;
		Update(false);
	}

	private void Update(bool force)
	{
		var pct = (int)Math.Round((_engine?.Progress ?? 0) * 100);

#pragma warning disable CA1422
		var builder = OperatingSystem.IsAndroidVersionAtLeast(26)
			? new Notification.Builder(this, ChannelId)
			: new Notification.Builder(this);
#pragma warning restore CA1422

		builder.SetSmallIcon(Android.Resource.Drawable.StatSysDownload);
		builder.SetContentTitle(Loc.T("Converting video"));
		builder.SetContentText(string.IsNullOrEmpty(_engine?.CurrentName) ? $"{pct}%" : $"{_engine!.CurrentName} • {pct}%");
		builder.SetProgress(100, pct, false);
		builder.SetOngoing(true);
		builder.SetOnlyAlertOnce(true);

		var launch = PackageManager?.GetLaunchIntentForPackage(PackageName!);
		if (launch is not null)
		{
			builder.SetContentIntent(PendingIntent.GetActivity(
				this, 0, launch, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent));
		}

		var notification = builder.Build()!;

		if (!_foreground)
		{
			if (OperatingSystem.IsAndroidVersionAtLeast(29))
				StartForeground(NotificationId, notification, ForegroundService.TypeDataSync);
			else
				StartForeground(NotificationId, notification);
			_foreground = true;
		}
		else
		{
			(GetSystemService(NotificationService) as NotificationManager)?.Notify(NotificationId, notification);
		}
	}
}

public static class ConvertServiceController
{
	public static void Start()
	{
		try
		{
			var ctx = Android.App.Application.Context;
			var intent = new Intent(ctx, typeof(ConvertService));
			if (OperatingSystem.IsAndroidVersionAtLeast(26)) ctx.StartForegroundService(intent);
			else ctx.StartService(intent);
		}
		catch { }
	}

	public static void Stop()
	{
		try
		{
			var ctx = Android.App.Application.Context;
			ctx.StopService(new Intent(ctx, typeof(ConvertService)));
		}
		catch { }
		CancelNotification();
	}

	public static void CancelNotification()
	{
		try
		{
			var ctx = Android.App.Application.Context;
			(ctx.GetSystemService(Context.NotificationService) as NotificationManager)?.Cancel(ConvertService.NotificationId);
		}
		catch { }
	}
}
