using System.Text;
using System.Text.Json;
using Android.Content;
using Android.Provider;
using SurfPlayer.Models;

namespace SurfPlayer.Services;

public class BackupService
{
	private sealed record Setting(string Type, string Value);
	private sealed record Song(string File, long Size);
	private sealed record SavedList(string Name, List<Song> Songs);
	private sealed record Backup(int Version, Dictionary<string, Setting> Settings, List<SavedList> Playlists);

	private readonly PlaylistService _playlists;
	private readonly LibraryService _library;

	public BackupService(PlaylistService playlists, LibraryService library)
	{
		_playlists = playlists;
		_library = library;
	}

	private static bool Include(string key) => !key.StartsWith("vault", StringComparison.OrdinalIgnoreCase) && !key.StartsWith("audio_");

	private static Dictionary<string, Setting> ReadSettings()
	{
		var context = Android.App.Application.Context;
		var preferences = context.GetSharedPreferences(context.PackageName + "_preferences", FileCreationMode.Private);
		var result = new Dictionary<string, Setting>();
		if (preferences?.All is not { } all) return result;

		var inv = System.Globalization.CultureInfo.InvariantCulture;
		foreach (var pair in all)
		{
			if (!Include(pair.Key)) continue;
			object? value = pair.Value;
			Setting? setting = value switch
			{
				bool b => new("bool", b ? "true" : "false"),
				Java.Lang.Boolean b => new("bool", b.BooleanValue() ? "true" : "false"),
				int i => new("int", i.ToString(inv)),
				Java.Lang.Integer i => new("int", i.IntValue().ToString(inv)),
				long l => new("long", l.ToString(inv)),
				Java.Lang.Long l => new("long", l.LongValue().ToString(inv)),
				string s => new("string", s),
				Java.Lang.String s => new("string", s.ToString()),
				_ => null
			};
			if (setting is not null) result[pair.Key] = setting;
		}
		return result;
	}

	private async Task<Dictionary<long, MediaItem>> SongsAsync()
	{
		var map = new Dictionary<long, MediaItem>();
		foreach (var item in await _library.GetAsync(MediaKind.Audio)) map[item.MediaStoreId] = item;
		return map;
	}

	public async Task<string> ExportAsync()
	{
		var songs = await SongsAsync();
		var entries = await _playlists.GetEntriesMapAsync();
		var lists = new List<SavedList>();
		foreach (var playlist in await _playlists.GetAllAsync())
		{
			var saved = new List<Song>();
			if (entries.TryGetValue(playlist.Id, out var ids))
				foreach (var id in ids)
					if (songs.TryGetValue(id, out var s))
						saved.Add(new Song(Path.GetFileName(s.Path), s.SizeBytes));
			lists.Add(new SavedList(playlist.Name, saved));
		}

		var json = JsonSerializer.Serialize(new Backup(1, ReadSettings(), lists), new JsonSerializerOptions { WriteIndented = true });
		var name = $"SurfPlayer-backup-{DateTime.Now:yyyyMMdd-HHmmss}.json";
		var bytes = Encoding.UTF8.GetBytes(json);

		if (OperatingSystem.IsAndroidVersionAtLeast(29))
		{
			var resolver = Android.App.Application.Context.ContentResolver!;
			var values = new ContentValues();
			values.Put("_display_name", name);
			values.Put("mime_type", "application/json");
			values.Put("relative_path", "Download/");
			var uri = resolver.Insert(MediaStore.Downloads.ExternalContentUri, values) ?? throw new IOException("Could not create the file");
			using var output = resolver.OpenOutputStream(uri) ?? throw new IOException("Could not write the file");
			output.Write(bytes, 0, bytes.Length);
		}
		else
		{
			File.WriteAllBytes(Path.Combine("/storage/emulated/0/Download", name), bytes);
		}
		return name;
	}

	public async Task<string> ImportAsync(Stream input)
	{
		var backup = await JsonSerializer.DeserializeAsync<Backup>(input);
		if (backup is not { Version: 1 } || backup.Settings is null || backup.Playlists is null)
			throw new InvalidDataException("This is not a Surf Player backup");

		var inv = System.Globalization.CultureInfo.InvariantCulture;
		foreach (var (key, s) in backup.Settings)
		{
			if (!Include(key)) continue;
			switch (s.Type)
			{
				case "bool": Preferences.Set(key, s.Value == "true"); break;
				case "int": Preferences.Set(key, int.Parse(s.Value, inv)); break;
				case "long": Preferences.Set(key, long.Parse(s.Value, inv)); break;
				case "string": Preferences.Set(key, s.Value); break;
			}
		}

		var byFile = new Dictionary<(string, long), long>();
		foreach (var item in (await SongsAsync()).Values) byFile[(Path.GetFileName(item.Path), item.SizeBytes)] = item.MediaStoreId;

		var existing = await _playlists.GetAllAsync();
		int added = 0, missing = 0;
		foreach (var list in backup.Playlists)
		{
			var id = existing.FirstOrDefault(p => p.Name == list.Name)?.Id ?? await _playlists.CreateAsync(list.Name);
			foreach (var song in list.Songs)
			{
				if (!byFile.TryGetValue((song.File, song.Size), out var mediaId)) missing++;
				else if (await _playlists.AddAsync(id, mediaId)) added++;
			}
		}
		return $"Restored settings and {added} playlist songs" + (missing > 0 ? $". {missing} songs were not found on this phone." : ".");
	}
}
