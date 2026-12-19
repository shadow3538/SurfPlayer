using LibVLCSharp.Shared;

namespace SurfPlayer.Services;

public static class VlcHost
{
	private static readonly object Gate = new();
	private static bool _core;
	private static readonly Dictionary<string, LibVLC> Instances = new();

	public static void EnsureCore()
	{
		lock (Gate)
		{
			if (_core) return;
			Core.Initialize();
			_core = true;
		}
	}

	public static bool EvenVolume => Preferences.Get(nameof(SettingsService.EvenVolume), false);

	public static string[] VolumeOptions(bool force = false) => EvenVolume || force
		? new[]
		{
			"--audio-filter=compressor",
			"--compressor-threshold=-18",
			"--compressor-ratio=4",
			"--compressor-makeup-gain=6",
			"--compressor-attack=10",
			"--compressor-release=200"
		}
		: Array.Empty<string>();

	public static string[] BuildOptions(SettingsService settings, int flip = 0, bool boost = false)
	{
		var size = settings.SubtitleSize switch { 0 => 20, 2 => 12, _ => 16 };
		var color = settings.SubtitleColor == 1 ? 0xFFFF00 : 0xFFFFFF;
		var margin = settings.SubtitlePosition switch { 1 => 90, 2 => 220, _ => 0 };
		var background = settings.SubtitleBackground switch { 1 => 140, 2 => 255, _ => 0 };
		var options = new List<string>
		{
			$"--freetype-rel-fontsize={size}",
			$"--freetype-color={color}",
			"--freetype-bold",
			$"--sub-margin={margin}",
			$"--freetype-background-opacity={background}",
			"--freetype-background-color=0"
		};
		options.AddRange(VolumeOptions(boost));
		if (flip != 0)
		{
			options.Add("--video-filter=transform");
			options.Add(flip == 1 ? "--transform-type=hflip" : "--transform-type=vflip");
		}
		return options.ToArray();
	}

	public static LibVLC Get(string[] options)
	{
		lock (Gate)
		{
			EnsureCore();
			var key = string.Join("|", options);
			if (!Instances.TryGetValue(key, out var lib))
				Instances[key] = lib = new LibVLC(options);
			return lib;
		}
	}

	public static void Prewarm(SettingsService settings)
	{
		var options = BuildOptions(settings);
		_ = Task.Run(async () =>
		{
			try
			{
				await Task.Delay(1200);
				Get(options);
			}
			catch { }
		});
	}
}
