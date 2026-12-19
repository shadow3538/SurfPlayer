using System.Security.Cryptography;
using CommunityToolkit.Mvvm.ComponentModel;
using SurfPlayer.Models;
using SurfPlayer.Services;

namespace SurfPlayer.Views;

public partial class CleanerRow : ObservableObject
{
	public CleanerRow(MediaItem item, string detail, string group)
	{
		Item = item;
		Detail = detail;
		Group = group;
	}

	public MediaItem Item { get; }
	public string Title => Item.Title;
	public string Detail { get; }
	public string Group { get; }
	public string Size => Item.SizeBytes >= 1L << 30 ? $"{Item.SizeBytes / (double)(1L << 30):0.0} GB" : $"{Item.SizeBytes / (double)(1L << 20):0.#} MB";

	[ObservableProperty] private bool _isChecked;
}

public partial class StorageCleanerPage : ContentPage
{
	private readonly LibraryService _library;
	private readonly RecycleBinService _bin;
	private List<CleanerRow> _rows = new();
	private bool _duplicates;
	private int _loadId;

	public StorageCleanerPage(LibraryService library, RecycleBinService bin)
	{
		InitializeComponent();
		_library = library;
		_bin = bin;
		_ = LoadAsync();
	}

	private void OnLarge(object? sender, EventArgs e) { _duplicates = false; _ = LoadAsync(); }
	private void OnDuplicates(object? sender, EventArgs e) { _duplicates = true; _ = LoadAsync(); }

	private async Task LoadAsync()
	{
		var id = ++_loadId;
		LargeTab.Opacity = _duplicates ? 0.45 : 1;
		DuplicateTab.Opacity = _duplicates ? 1 : 0.45;
		_rows = new List<CleanerRow>();
		Files.ItemsSource = _rows;
		Status.Text = "Looking at your files…";
		UpdateButton();

		try
		{
			var all = new List<MediaItem>();
			all.AddRange(await _library.GetAsync(MediaKind.Video));
			all.AddRange(await _library.GetAsync(MediaKind.Audio));

			var duplicates = _duplicates;
			var rows = await Task.Run(() => duplicates ? FindDuplicates(all) : FindLarge(all));
			if (id != _loadId) return;

			_rows = rows;
			Files.ItemsSource = _rows;
			Status.Text = rows.Count == 0 ? "Nothing found"
				: duplicates ? "Extra copies are already ticked. Check them before deleting."
				: "Your biggest videos and songs";
			UpdateButton();
		}
		catch (Exception ex)
		{
			if (id == _loadId) Status.Text = "Could not read the files: " + ex.Message;
		}
	}

	private static List<CleanerRow> FindLarge(List<MediaItem> all) =>
		all.OrderByDescending(i => i.SizeBytes).Take(60).Select(i => new CleanerRow(i, i.FolderName, "")).ToList();

	private static List<CleanerRow> FindDuplicates(List<MediaItem> all)
	{
		var rows = new List<CleanerRow>();
		var groups = all.Where(i => i.SizeBytes > 0).DistinctBy(i => i.Path).GroupBy(i => i.SizeBytes)
			.Where(g => g.Count() > 1).OrderByDescending(g => g.Key);
		foreach (var sameSize in groups)
		{
			var matches = sameSize.Select(i => (Item: i, Print: Fingerprint(i.Path)))
				.Where(x => x.Print is not null).GroupBy(x => x.Print!).Where(g => g.Count() > 1);
			foreach (var copies in matches)
			{
				var n = 0;
				var total = copies.Count();
				foreach (var (item, print) in copies)
				{
					n++;
					rows.Add(new CleanerRow(item, $"Copy {n} of {total} · {item.FolderName}", print!) { IsChecked = n > 1 });
				}
			}
		}
		return rows;
	}

	private static string? Fingerprint(string path)
	{
		try
		{
			using var stream = File.OpenRead(path);
			var buffer = new byte[256 * 1024];
			using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
			foreach (var at in new[] { 0L, stream.Length / 2, Math.Max(0, stream.Length - buffer.Length) })
			{
				stream.Position = at;
				var read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
				hash.AppendData(buffer, 0, read);
			}
			return Convert.ToHexString(hash.GetHashAndReset());
		}
		catch
		{
			return null;
		}
	}

	private void OnChecked(object? sender, CheckedChangedEventArgs e) => UpdateButton();

	private void UpdateButton()
	{
		var count = _rows.Count(r => r.IsChecked);
		DeleteButton.IsEnabled = count > 0;
		DeleteButton.Text = count > 0 ? $"Delete selected ({count})" : "Delete selected";
	}

	private async void OnDelete(object? sender, EventArgs e)
	{
		var chosen = _rows.Where(r => r.IsChecked).ToList();
		if (chosen.Count == 0) return;

		var losesAll = _duplicates && _rows.GroupBy(r => r.Group).Any(g => g.All(r => r.IsChecked));
		if (losesAll && !await Dialogs.ConfirmAsync("No copy will be left",
			"Every copy of at least one file is ticked. Continue?", "Continue", "Cancel", DialogTone.Danger))
			return;

		try
		{
			if (await _bin.AskAndDeleteAsync(chosen.Select(r => r.Item).ToList(), $"{chosen.Count} files") != DeleteOutcome.Done) return;
			_rows = _rows.Except(chosen).ToList();
			Files.ItemsSource = _rows;
			UpdateButton();
		}
		catch (Exception ex)
		{
			Toaster.Show("Could not delete: " + ex.Message);
		}
	}

	private async void OnBack(object? sender, EventArgs e)
	{
		try { await Shell.Current.GoToAsync(".."); } catch { }
	}
}
