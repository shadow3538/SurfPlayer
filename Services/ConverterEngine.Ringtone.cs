using System.Globalization;
using Android.Content;
using Android.Provider;

namespace SurfPlayer.Services;

public partial class ConverterEngine
{
	public async Task<Android.Net.Uri> CutRingtoneAsync(Models.MediaItem item, double startSec, double durationSec)
	{
		await RunGate.WaitAsync();
		var temp = Path.Combine(WorkDir, Guid.NewGuid().ToString("N") + ".m4a");
		try
		{
			var input = ResolveInput(item) ?? throw new IOException("Input file not found");
			var inv = CultureInfo.InvariantCulture;
			var fadeAt = Math.Max(0, durationSec - 0.6).ToString("0.###", inv);
			var safeInput = input.Replace("\"", "\\\"");
			var command = $"-hide_banner -nostdin -loglevel error -y -ss {startSec.ToString("0.###", inv)} -i \"{safeInput}\" " +
				$"-t {durationSec.ToString("0.###", inv)} -vn -map 0:a:0 -af afade=t=out:st={fadeAt}:d=0.6 -c:a aac -b:a 192k \"{temp}\"";

			var (ok, _, log) = await ExecuteCommandAsync(command, durationSec * 1000, _ => { });
			if (!ok || !File.Exists(temp)) throw new IOException(log ?? "Could not cut the song");

			var name = $"{SafeName(item.Title)}_ringtone_{DateTime.Now:HHmmss}.m4a";
			return await Task.Run(() => SaveRingtone(temp, name));
		}
		finally
		{
			try { if (File.Exists(temp)) File.Delete(temp); } catch { }
			RunGate.Release();
		}
	}

	private static Android.Net.Uri SaveRingtone(string source, string name)
	{
		var resolver = Android.App.Application.Context.ContentResolver!;
		var values = new ContentValues();
		values.Put("_display_name", name);
		values.Put("mime_type", "audio/mp4");
		values.Put("is_ringtone", 1);

		if (OperatingSystem.IsAndroidVersionAtLeast(29))
		{
			values.Put("relative_path", "Ringtones/SurfPlayer/");
			values.Put("is_pending", 1);
			var uri = resolver.Insert(MediaStore.Audio.Media.ExternalContentUri!, values) ?? throw new IOException("Could not save the ringtone");
			using (var output = resolver.OpenOutputStream(uri) ?? throw new IOException("Could not save the ringtone"))
			using (var input = File.OpenRead(source))
				input.CopyTo(output);
			var publish = new ContentValues();
			publish.Put("is_pending", 0);
			resolver.Update(uri, publish, null, null);
			return uri;
		}

		var folder = "/storage/emulated/0/Ringtones/SurfPlayer";
		Directory.CreateDirectory(folder);
		var path = Path.Combine(folder, name);
		File.Copy(source, path, true);
		values.Put("_data", path);
		return resolver.Insert(MediaStore.Audio.Media.ExternalContentUri!, values) ?? throw new IOException("Could not save the ringtone");
	}
}
