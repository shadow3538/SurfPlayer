using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Widget;

namespace SurfPlayer.Services;

[BroadcastReceiver(Label = "Surf Player", Exported = true)]
[IntentFilter(new[] { AppWidgetManager.ActionAppwidgetUpdate })]
[MetaData("android.appwidget.provider", Resource = "@xml/surf_widget_info")]
public class PlayerWidget : AppWidgetProvider
{
	private const string ActionToggle = "surfplayer.widget.TOGGLE";
	private const string ActionNext = "surfplayer.widget.NEXT";
	private const string ActionPrevious = "surfplayer.widget.PREVIOUS";

	private static string _lastLook = "";

	public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
	{
		if (context is null || appWidgetManager is null || appWidgetIds is null) return;
		Push(context, appWidgetManager, appWidgetIds, AudioEngine.Instance);
	}

	public override void OnReceive(Context? context, Intent? intent)
	{
		base.OnReceive(context, intent);
		var action = intent?.Action;
		if (context is null || action is not (ActionToggle or ActionNext or ActionPrevious)) return;

		var engine = AudioEngine.Instance;
		if (engine is null || !engine.HasMedia)
		{
			Toast.MakeText(context, "Open Surf Player and play a song first", ToastLength.Short)?.Show();
			return;
		}

		MainThread.BeginInvokeOnMainThread(() =>
		{
			try
			{
				if (action == ActionToggle) engine.Toggle();
				else if (action == ActionNext) engine.Next();
				else engine.Previous();
			}
			catch (Exception ex)
			{
				System.Diagnostics.Debug.WriteLine(ex);
			}
		});
	}

	public static void Refresh(AudioEngine engine)
	{
		var look = $"{engine.HasMedia}|{engine.IsPlaying}|{engine.Title}|{engine.Subtitle}";
		if (look == _lastLook) return;

		try
		{
			var context = Android.App.Application.Context;
			var manager = AppWidgetManager.GetInstance(context);
			var ids = manager?.GetAppWidgetIds(new ComponentName(context, Java.Lang.Class.FromType(typeof(PlayerWidget))));
			if (manager is null || ids is null || ids.Length == 0) return;
			_lastLook = look;
			Push(context, manager, ids, engine);
		}
		catch (Exception ex)
		{
			System.Diagnostics.Debug.WriteLine(ex);
		}
	}

	private static int Find(Context context, string name, string type) =>
		context.Resources?.GetIdentifier(name, type, context.PackageName) ?? 0;

	private static PendingIntent? Click(Context context, string action, int code)
	{
		var intent = new Intent(context, typeof(PlayerWidget)).SetAction(action);
		return PendingIntent.GetBroadcast(context, code, intent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
	}

	private static void Push(Context context, AppWidgetManager manager, int[] ids, AudioEngine? engine)
	{
		var views = new RemoteViews(context.PackageName, Find(context, "surf_widget", "layout"));
		var hasMedia = engine?.HasMedia == true;

		views.SetTextViewText(Find(context, "widget_title", "id"), hasMedia ? engine!.Title : "Surf Player");
		views.SetTextViewText(Find(context, "widget_subtitle", "id"), hasMedia ? engine!.Subtitle : "Tap to open");
		views.SetImageViewResource(Find(context, "widget_play", "id"),
			hasMedia && engine!.IsPlaying ? Android.Resource.Drawable.IcMediaPause : Android.Resource.Drawable.IcMediaPlay);

		views.SetOnClickPendingIntent(Find(context, "widget_prev", "id"), Click(context, ActionPrevious, 1));
		views.SetOnClickPendingIntent(Find(context, "widget_play", "id"), Click(context, ActionToggle, 2));
		views.SetOnClickPendingIntent(Find(context, "widget_next", "id"), Click(context, ActionNext, 3));

		var launch = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName!);
		if (launch is not null)
			views.SetOnClickPendingIntent(Find(context, "widget_root", "id"),
				PendingIntent.GetActivity(context, 4, launch, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable));

		manager.UpdateAppWidget(ids, views);
	}
}
