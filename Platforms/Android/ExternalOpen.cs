using Android.Content;
using Android.Provider;
using SurfPlayer.Models;
using SurfPlayer.Services;

namespace SurfPlayer;

public static class ExternalOpen
{
	private static Intent? _pending;

	public static void Handle(Intent? intent)
	{
		if (intent?.Action != Intent.ActionView || intent.Data is null) return;
		_pending = intent;
		_ = Task.Run(TryOpenAsync);
	}

	private static async Task TryOpenAsync()
	{
		for (var i = 0; i < 60; i++)
		{
			if (Shell.Current?.CurrentPage is not null) break;
			await Task.Delay(250);
		}

		var intent = _pending;
		_pending = null;
		if (intent?.Data is null) return;

		await MainThread.InvokeOnMainThreadAsync(async () =>
		{
			try
			{
				var session = IPlatformApplication.Current?.Services.GetService<PlayerSession>();
				if (session is null || Shell.Current is null) return;

				if (Shell.Current.CurrentPage is Views.PlayerPage)
				{
					await Shell.Current.GoToAsync("..");
					await Task.Delay(400);
				}

				var uri = intent.Data!;
				var item = new MediaItem
				{
					MediaStoreId = -1_000_000_000L,
					Kind = (int)MediaKind.Video,
					Title = ResolveName(uri),
					FolderName = Loc.T("বাইরে থেকে খোলা"),
					ExternalUri = uri.ToString() ?? ""
				};

				session.Start(new List<MediaItem> { item }, 0);
				await Shell.Current.GoToAsync("player");
			}
			catch
			{
				Toaster.Show(Loc.T("ফাইলটি খোলা যায়নি"));
			}
		});
	}

	private static string ResolveName(Android.Net.Uri uri)
	{
		try
		{
			if (uri.Scheme == "content")
			{
				using var c = Android.App.Application.Context.ContentResolver!
					.Query(uri, new[] { IOpenableColumns.DisplayName }, null, null, null);
				if (c is not null && c.MoveToFirst())
				{
					var n = c.GetString(0);
					if (!string.IsNullOrWhiteSpace(n)) return System.IO.Path.GetFileNameWithoutExtension(n);
				}
			}
			var last = uri.LastPathSegment;
			if (!string.IsNullOrWhiteSpace(last)) return System.IO.Path.GetFileNameWithoutExtension(last);
		}
		catch { }
		return Loc.T("ভিডিও");
	}
}
