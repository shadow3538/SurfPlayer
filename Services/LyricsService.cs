using System.Globalization;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using SurfPlayer.Models;

namespace SurfPlayer.Services;

public partial class LyricLine : ObservableObject
{
	public LyricLine(long timeMs, string text) { TimeMs = timeMs; Text = text; }

	public long TimeMs { get; }
	public string Text { get; }

	[ObservableProperty] private bool _isCurrent;
}

public static class LyricsService
{
	private static readonly Regex Stamp = new(@"\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]", RegexOptions.Compiled);

	private static string? OwnCopy(MediaItem item)
	{
		if (item.MediaStoreId <= 0) return null;
		var dir = Path.Combine(FileSystem.AppDataDirectory, "lyrics");
		Directory.CreateDirectory(dir);
		return Path.Combine(dir, $"{item.Kind}_{item.MediaStoreId}.lrc");
	}

	public static Task<List<LyricLine>> LoadAsync(MediaItem item) => Task.Run(() =>
	{
		try
		{
			var file = OwnCopy(item);
			if (file is null || !File.Exists(file))
				file = string.IsNullOrEmpty(item.Path) ? null : Path.ChangeExtension(item.Path, ".lrc");
			return file is not null && File.Exists(file) ? Parse(File.ReadAllLines(file)) : new List<LyricLine>();
		}
		catch
		{
			return new List<LyricLine>();
		}
	});

	public static async Task<bool> ImportAsync(MediaItem item, FileResult picked)
	{
		var target = OwnCopy(item);
		if (target is null) return false;
		using var input = await picked.OpenReadAsync();
		using var output = File.Create(target);
		await input.CopyToAsync(output);
		return true;
	}

	private static List<LyricLine> Parse(string[] lines)
	{
		var timed = new List<LyricLine>();
		var plain = new List<LyricLine>();
		long offset = 0;
		foreach (var raw in lines)
		{
			var line = raw.Trim();
			if (line.StartsWith("[offset:", StringComparison.OrdinalIgnoreCase))
			{
				long.TryParse(line[8..].TrimEnd(']').Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out offset);
				continue;
			}

			var stamps = Stamp.Matches(line);
			if (stamps.Count == 0)
			{
				if (line.Length > 0 && !line.StartsWith('[')) plain.Add(new LyricLine(-1, line));
				continue;
			}

			var text = Stamp.Replace(line, "").Trim();
			if (text.Length == 0) text = "♪";
			foreach (Match m in stamps)
			{
				var ms = long.Parse(m.Groups[1].Value) * 60000 + long.Parse(m.Groups[2].Value) * 1000;
				var fraction = m.Groups[3].Value;
				if (fraction.Length > 0) ms += long.Parse(fraction.PadRight(3, '0'));
				timed.Add(new LyricLine(Math.Max(0, ms - offset), text));
			}
		}
		return timed.Count > 0 ? timed.OrderBy(l => l.TimeMs).ToList() : plain;
	}
}
