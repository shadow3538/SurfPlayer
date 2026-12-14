using Android.Content;
using Android.Graphics;
using Android.Media;
using Android.Provider;
using SurfPlayer.Models;

namespace SurfPlayer.Services;

public class ThumbnailService
{
	private static readonly SemaphoreSlim Gate = new(2);
	private readonly string _dir;

	public ThumbnailService()
	{
		_dir = System.IO.Path.Combine(FileSystem.CacheDirectory, "thumbs");
		Directory.CreateDirectory(_dir);
	}

	public async Task<string?> GetAsync(MediaItem item)
	{
		var file = System.IO.Path.Combine(_dir, $"{item.Kind}_{item.MediaStoreId}.jpg");
		if (File.Exists(file))
			return file;

		await Gate.WaitAsync();
		try
		{
			return await Task.Run(() => Create(item, file));
		}
		catch
		{
			return null;
		}
		finally
		{
			Gate.Release();
		}
	}

	private static string? Create(MediaItem item, string file)
	{
		try
		{
			var ctx = Android.App.Application.Context;
			var baseUri = item.Kind == (int)MediaKind.Video
				? MediaStore.Video.Media.ExternalContentUri!
				: MediaStore.Audio.Media.ExternalContentUri!;
			var uri = ContentUris.WithAppendedId(baseUri, item.MediaStoreId)!;

			Bitmap? bmp = null;
			if (OperatingSystem.IsAndroidVersionAtLeast(29))
			{
				bmp = ctx.ContentResolver!.LoadThumbnail(uri, new Android.Util.Size(320, 320), null);
			}
			else if (item.Kind == (int)MediaKind.Video && !string.IsNullOrEmpty(item.Path))
			{
#pragma warning disable CA1422
				bmp = ThumbnailUtils.CreateVideoThumbnail(item.Path, ThumbnailKind.MiniKind);
#pragma warning restore CA1422
			}

			if (bmp is null)
				return null;

			using (var fs = File.Create(file))
			{
				bmp.Compress(Bitmap.CompressFormat.Jpeg!, 85, fs);
			}
			bmp.Dispose();
			return file;
		}
		catch
		{
			return null;
		}
	}
}
