using Android.Graphics;
using Android.Media;
using SurfPlayer.Models;
using MediaItem = SurfPlayer.Models.MediaItem;

namespace SurfPlayer.Services;

public sealed class FramePreview : IDisposable
{
	private readonly MediaItem _item;
	private readonly object _gate = new();
	private MediaMetadataRetriever? _retriever;
	private long _wanted = -1;
	private bool _busy;
	private bool _disposed;

	public FramePreview(MediaItem item) => _item = item;

	public void Request(long ms, Action<ImageSource> ready)
	{
		lock (_gate)
		{
			if (_disposed) return;
			_wanted = ms;
			if (_busy) return;
			_busy = true;
		}
		Task.Run(() => Work(ready));
	}

	private void Work(Action<ImageSource> ready)
	{
		while (true)
		{
			long ms;
			lock (_gate)
			{
				if (_disposed || _wanted < 0)
				{
					_busy = false;
					if (_disposed) Release();
					return;
				}
				ms = _wanted;
				_wanted = -1;
			}

			try
			{
				_retriever ??= Open();
				using var frame = _retriever.GetFrameAtTime(ms * 1000);
				if (frame is null || frame.Width <= 0) continue;
				using var small = Bitmap.CreateScaledBitmap(frame, 320, Math.Max(1, 320 * frame.Height / frame.Width), true);
				using var buffer = new MemoryStream();
				small!.Compress(Bitmap.CompressFormat.Jpeg!, 75, buffer);
				var bytes = buffer.ToArray();
				MainThread.BeginInvokeOnMainThread(() => ready(ImageSource.FromStream(() => new MemoryStream(bytes))));
			}
			catch (Exception ex)
			{
				System.Diagnostics.Debug.WriteLine(ex);
			}
		}
	}

	private MediaMetadataRetriever Open()
	{
		var retriever = new MediaMetadataRetriever();
		if (!_item.IsExternal && File.Exists(_item.Path))
		{
			retriever.SetDataSource(_item.Path);
			return retriever;
		}

		var uri = _item.IsExternal
			? Android.Net.Uri.Parse(_item.ExternalUri)
			: Android.Content.ContentUris.WithAppendedId(Android.Provider.MediaStore.Video.Media.ExternalContentUri!, _item.MediaStoreId);
		retriever.SetDataSource(Android.App.Application.Context, uri);
		return retriever;
	}

	private void Release()
	{
		try { _retriever?.Release(); } catch { }
		_retriever = null;
	}

	public void Dispose()
	{
		lock (_gate)
		{
			_disposed = true;
			if (!_busy) Release();
		}
	}
}
