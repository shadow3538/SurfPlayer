using System.Net;
using System.Text.Json;
using SurfPlayer.Views;

namespace SurfPlayer.Services;

public static class UpdateChecker
{
	private const string Repository = "shadow3538/SurfPlayer";
	private const string LastCheckKey = "update_last_check";
	private const string EnabledKey = "update_check";

	private static readonly HttpClient Http = CreateClient();
	private static bool _running;

	public static bool Enabled
	{
		get => Preferences.Get(EnabledKey, true);
		set => Preferences.Set(EnabledKey, value);
	}

	private static HttpClient CreateClient()
	{
		var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
		client.DefaultRequestHeaders.UserAgent.ParseAdd("SurfPlayer-update-check");
		client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
		return client;
	}

	public static async Task CheckAsync(bool manual)
	{
		if (_running) return;
		if (!manual)
		{
			if (!Enabled) return;
			var since = DateTime.UtcNow.Ticks - Preferences.Get(LastCheckKey, 0L);
			if (since >= 0 && since < TimeSpan.TicksPerDay) return;
			if (Shell.Current?.CurrentPage is not MainPage) return;
		}

		_running = true;
		try
		{
			using var response = await Http.GetAsync($"https://api.github.com/repos/{Repository}/releases/latest");
			if (response.StatusCode == HttpStatusCode.NotFound)
			{
				Preferences.Set(LastCheckKey, DateTime.UtcNow.Ticks);
				if (manual) Toaster.Show("No release has been published yet");
				return;
			}
			response.EnsureSuccessStatusCode();

			using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
			Preferences.Set(LastCheckKey, DateTime.UtcNow.Ticks);

			var root = json.RootElement;
			var tag = Text(root, "tag_name");
			if (!IsNewer(tag))
			{
				if (manual) Toaster.Show("You have the latest version");
				return;
			}

			var link = Text(root, "html_url");
			if (root.TryGetProperty("assets", out var assets))
				foreach (var asset in assets.EnumerateArray())
					if (Text(asset, "name").EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
					{
						link = Text(asset, "browser_download_url");
						break;
					}

			if (Shell.Current is null || !link.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)) return;
			if (!manual && Shell.Current.CurrentPage is not MainPage) return;

			var notes = Text(root, "body").Trim();
			if (notes.Length > 500) notes = notes[..500] + "…";
			if (await Dialogs.ConfirmAsync($"Update available: {tag}",
				notes.Length > 0 ? notes : "A newer version of Surf Player is ready.", "Download", "Later", DialogTone.Primary, "refresh"))
				await Launcher.Default.OpenAsync(new Uri(link));
		}
		catch (Exception ex)
		{
			System.Diagnostics.Debug.WriteLine(ex);
			if (manual) Toaster.Show("Could not check for updates. Check your internet connection.");
		}
		finally
		{
			_running = false;
		}
	}

	private static string Text(JsonElement element, string name) =>
		element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

	private static bool IsNewer(string tag) =>
		Version.TryParse(tag.TrimStart('v', 'V'), out var latest) &&
		Version.TryParse(AppInfo.VersionString, out var current) &&
		latest > current;
}
