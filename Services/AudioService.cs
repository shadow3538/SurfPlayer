using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Media;
using Android.Media.Session;
using Android.OS;

namespace SurfPlayer.Services;

[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeMediaPlayback)]
public class AudioService : Service
{
	public const string ActionToggle = "surfplayer.action.TOGGLE";
	public const string ActionNext = "surfplayer.action.NEXT";
	public const string ActionPrev = "surfplayer.action.PREV";
	public const string ActionClose = "surfplayer.action.CLOSE";

	private const int NotificationId = 4101;
	private const string ChannelId = "surfplayer_playback";

	private MediaSession? _session;
	private AudioEngine? _engine;
	private PowerManager.WakeLock? _wake;
	private string? _artPath;
	private Bitmap? _artBitmap;
	private bool _foreground;
	private string? _metaKey;

	public override IBinder? OnBind(Intent? intent) => null;

	public override void OnCreate()
	{
		base.OnCreate();
		EnsureChannel();

		_session = new MediaSession(this, "SurfPlayer");
		_session.SetCallback(new SessionCallback());
		_session.Active = true;

		try
		{
			var pm = GetSystemService(PowerService) as PowerManager;
			_wake = pm?.NewWakeLock(WakeLockFlags.Partial, "SurfPlayer:audio");
			_wake?.SetReferenceCounted(false);
			_wake?.Acquire();
		}
		catch { }
	}

	public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
	{
		var engine = AudioEngine.Instance;
		if (_engine is null && engine is not null)
		{
			_engine = engine;
			_engine.StateChanged += OnEngineChanged;
		}

		Refresh();

		switch (intent?.Action)
		{
			case ActionToggle: _engine?.Toggle(); break;
			case ActionNext: _engine?.Next(); break;
			case ActionPrev: _engine?.Previous(); break;
			case ActionClose:
				_engine?.StopAndClear();
				return StartCommandResult.NotSticky;
		}

		if (_engine is null || !_engine.HasMedia)
			ShutDown();

		return StartCommandResult.NotSticky;
	}

	public override void OnDestroy()
	{
		if (_engine is not null) _engine.StateChanged -= OnEngineChanged;
		try { _wake?.Release(); } catch { }
		_session?.Release();
		_artBitmap?.Dispose();
		base.OnDestroy();
	}

	private void OnEngineChanged()
	{
		if (_engine is null || !_engine.HasMedia)
		{
			ShutDown();
			return;
		}
		Refresh();
	}

	private void ShutDown()
	{
		try { StopForeground(StopForegroundFlags.Remove); } catch { }
		_foreground = false;
		StopSelf();
	}

	private void EnsureChannel()
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;
		var nm = GetSystemService(NotificationService) as NotificationManager;
		if (nm?.GetNotificationChannel(ChannelId) is not null) return;
		var channel = new NotificationChannel(ChannelId, Loc.T("অডিও প্লেব্যাক"), NotificationImportance.Low);
		channel.SetShowBadge(false);
		nm?.CreateNotificationChannel(channel);
	}

	private PendingIntent ActionIntent(string action, int code)
	{
		var intent = new Intent(this, typeof(AudioService));
		intent.SetAction(action);
		return PendingIntent.GetService(this, code, intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;
	}

	private Notification.Action MakeAction(int icon, string title, string action, int code)
	{
		var builder = new Notification.Action.Builder(
			Android.Graphics.Drawables.Icon.CreateWithResource(this, icon), title, ActionIntent(action, code));
		return builder.Build()!;
	}

	private void Refresh()
	{
		var e = _engine;
		var notification = BuildNotification(e);
		var nm = GetSystemService(NotificationService) as NotificationManager;

		if (!_foreground)
		{
			if (OperatingSystem.IsAndroidVersionAtLeast(29))
				StartForeground(NotificationId, notification, ForegroundService.TypeMediaPlayback);
			else
				StartForeground(NotificationId, notification);
			_foreground = true;
		}
		else
		{
			nm?.Notify(NotificationId, notification);
		}

		UpdateSession(e);
	}

	private Notification BuildNotification(AudioEngine? e)
	{
#pragma warning disable CA1422
		var builder = OperatingSystem.IsAndroidVersionAtLeast(26)
			? new Notification.Builder(this, ChannelId)
			: new Notification.Builder(this);
#pragma warning restore CA1422

		builder.SetSmallIcon(Android.Resource.Drawable.IcMediaPlay);
		builder.SetContentTitle(string.IsNullOrEmpty(e?.Title) ? "Surf Player" : e!.Title);
		builder.SetContentText(e?.Subtitle ?? "");
		builder.SetOngoing(e?.IsPlaying == true);
		builder.SetShowWhen(false);
		builder.SetVisibility(NotificationVisibility.Public);

		var launch = PackageManager?.GetLaunchIntentForPackage(PackageName!);
		if (launch is not null)
		{
			builder.SetContentIntent(PendingIntent.GetActivity(
				this, 0, launch, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent));
		}

		var art = LoadArt(e?.ArtPath);
		if (art is not null) builder.SetLargeIcon(art);

		var playing = e?.IsPlaying == true;
		builder.AddAction(MakeAction(Android.Resource.Drawable.IcMediaPrevious, Loc.T("আগের"), ActionPrev, 1));
		builder.AddAction(MakeAction(
			playing ? Android.Resource.Drawable.IcMediaPause : Android.Resource.Drawable.IcMediaPlay,
			playing ? Loc.T("বিরতি") : Loc.T("চালু"), ActionToggle, 2));
		builder.AddAction(MakeAction(Android.Resource.Drawable.IcMediaNext, Loc.T("পরের"), ActionNext, 3));
		builder.AddAction(MakeAction(Android.Resource.Drawable.IcMenuCloseClearCancel, Loc.T("বন্ধ করুন"), ActionClose, 4));

		var style = new Notification.MediaStyle();
		if (_session is not null) style.SetMediaSession(_session.SessionToken);
		style.SetShowActionsInCompactView(0, 1, 2);
		builder.SetStyle(style);

		return builder.Build()!;
	}

	private Bitmap? LoadArt(string? path)
	{
		if (path == _artPath) return _artBitmap;
		_artPath = path;
		_artBitmap?.Dispose();
		_artBitmap = null;
		try
		{
			if (!string.IsNullOrEmpty(path) && File.Exists(path))
				_artBitmap = BitmapFactory.DecodeFile(path);
		}
		catch { }
		return _artBitmap;
	}

	private void UpdateSession(AudioEngine? e)
	{
		if (_session is null || e is null) return;

		var key = $"{e.Title}|{e.Subtitle}|{e.LengthMs}|{_artPath}";
		if (key != _metaKey)
		{
			_metaKey = key;
			var meta = new MediaMetadata.Builder();
			meta.PutString(MediaMetadata.MetadataKeyTitle, e.Title);
			meta.PutString(MediaMetadata.MetadataKeyArtist, e.Subtitle);
			meta.PutLong(MediaMetadata.MetadataKeyDuration, e.LengthMs);
			if (_artBitmap is not null) meta.PutBitmap(MediaMetadata.MetadataKeyAlbumArt, _artBitmap);
			_session.SetMetadata(meta.Build());
		}

		var state = new PlaybackState.Builder();
		state.SetActions(
			PlaybackState.ActionPlay | PlaybackState.ActionPause | PlaybackState.ActionPlayPause |
			PlaybackState.ActionSkipToNext | PlaybackState.ActionSkipToPrevious |
			PlaybackState.ActionSeekTo | PlaybackState.ActionStop);
		state.SetState(
			e.IsPlaying ? PlaybackStateCode.Playing : PlaybackStateCode.Paused,
			e.PositionMs,
			e.IsPlaying ? e.Speed : 0f);
		_session.SetPlaybackState(state.Build());
	}

	private sealed class SessionCallback : MediaSession.Callback
	{
		public override void OnPlay() => AudioEngine.Instance?.Play();
		public override void OnPause() => AudioEngine.Instance?.Pause();
		public override void OnSkipToNext() => AudioEngine.Instance?.Next();
		public override void OnSkipToPrevious() => AudioEngine.Instance?.Previous();
		public override void OnStop() => AudioEngine.Instance?.StopAndClear();
		public override void OnSeekTo(long pos) => AudioEngine.Instance?.SeekMs(pos);
	}
}

public static class AudioServiceController
{
	public static void Start()
	{
		try
		{
			var ctx = Android.App.Application.Context;
			var intent = new Intent(ctx, typeof(AudioService));
			if (OperatingSystem.IsAndroidVersionAtLeast(26))
				ctx.StartForegroundService(intent);
			else
				ctx.StartService(intent);
		}
		catch { }
	}

	public static void Stop()
	{
		try
		{
			var ctx = Android.App.Application.Context;
			ctx.StopService(new Intent(ctx, typeof(AudioService)));
		}
		catch { }
	}
}
