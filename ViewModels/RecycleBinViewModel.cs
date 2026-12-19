using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SurfPlayer.Models;
using SurfPlayer.Services;

namespace SurfPlayer.ViewModels;

public class BinRowVm
{
	private readonly Func<BinRowVm, Task> _restore;
	private readonly Func<BinRowVm, Task> _delete;

	public BinRowVm(IReadOnlyList<BinEntry> entries, Func<BinRowVm, Task> restore, Func<BinRowVm, Task> delete)
	{
		Entries = entries;
		_restore = restore;
		_delete = delete;

		var first = entries[0];
		var isFolder = first.BatchId.Length > 0;
		Title = isFolder ? first.FolderName : first.Title;
		Glyph = isFolder ? "folder" : first.Kind == (int)MediaKind.Audio ? "audio" : "movie";

		var passed = (DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeSeconds(first.DeletedUnix)).TotalDays;
		var left = Math.Clamp((int)Math.Ceiling(RecycleBinService.KeepDays - passed), 0, RecycleBinService.KeepDays);
		var count = isFolder ? Loc.F("{0}টি ফাইল • ", entries.Count) : "";
		Subtitle = Loc.F("{0}{1} • {2} দিন বাকি", count, MediaItemVm.FormatSize(entries.Sum(e => e.SizeBytes)), left);

		RestoreCommand = new AsyncRelayCommand(() => _restore(this));
		DeleteCommand = new AsyncRelayCommand(() => _delete(this));
	}

	public IReadOnlyList<BinEntry> Entries { get; }
	public string Title { get; }
	public string Subtitle { get; }
	public string Glyph { get; }
	public IAsyncRelayCommand RestoreCommand { get; }
	public IAsyncRelayCommand DeleteCommand { get; }
}

public partial class RecycleBinViewModel : ObservableObject
{
	private readonly RecycleBinService _bin;
	private bool _working;

	[ObservableProperty] private IReadOnlyList<BinRowVm> _rows = Array.Empty<BinRowVm>();
	[ObservableProperty] private bool _hasItems;
	[ObservableProperty] private bool _isEmpty;
	[ObservableProperty] private bool _needsAccess;

	public RecycleBinViewModel(RecycleBinService bin) => _bin = bin;

	public async Task LoadAsync()
	{
		try
		{
			var entries = await _bin.GetAllAsync();
			Rows = entries
				.GroupBy(e => e.BatchId.Length > 0 ? e.BatchId : "f" + e.Id)
				.Select(g => new BinRowVm(g.ToList(), RestoreAsync, DeleteAsync))
				.ToList();
			HasItems = Rows.Count > 0;
			IsEmpty = !HasItems;
			NeedsAccess = HasItems && !await _bin.HasAccessAsync();
		}
		catch (Exception ex)
		{
			Toaster.Show(Loc.T("বিন লোড করা যায়নি: ") + ex.Message);
		}
	}

	private async Task RunAsync(Func<Task> work)
	{
		if (_working) return;
		_working = true;
		try { await work(); }
		catch (Exception ex) { Toaster.Show(Loc.T("কাজটি করা যায়নি: ") + ex.Message); }
		finally
		{
			_working = false;
			await LoadAsync();
		}
	}

	private Task RestoreAsync(BinRowVm row) => RunAsync(async () =>
	{
		var n = await _bin.RestoreAsync(row.Entries);
		Toaster.Show(n == row.Entries.Count ? Loc.T("ফেরত আনা হয়েছে") : n > 0 ? Loc.F("{0}টি ফেরত এসেছে", n) : Loc.T("ফেরত আনা যায়নি"));
	});

	private Task DeleteAsync(BinRowVm row) => RunAsync(async () =>
	{
		var ok = await Dialogs.ConfirmAsync(Loc.T("চিরতরে মুছবেন?"), Loc.F("“{0}” আর ফেরত পাওয়া যাবে না।", row.Title), Loc.T("মুছুন"), Loc.T("না"), DialogTone.Danger);
		if (!ok) return;
		var n = await _bin.DeleteForeverAsync(row.Entries);
		Toaster.Show(n > 0 ? Loc.T("মোছা হয়েছে") : Loc.T("মোছা যায়নি"));
	});

	[RelayCommand]
	private Task EmptyAsync() => RunAsync(async () =>
	{
		var all = Rows.SelectMany(r => r.Entries).ToList();
		if (all.Count == 0) return;
		var ok = await Dialogs.ConfirmAsync(Loc.T("বিন খালি করবেন?"),
			Loc.F("{0}টি ফাইল চিরতরে মুছে যাবে।", all.Count), Loc.T("খালি করুন"), Loc.T("না"), DialogTone.Danger);
		if (!ok) return;
		var n = await _bin.DeleteForeverAsync(all);
		Toaster.Show(Loc.F("{0}টি ফাইল মোছা হয়েছে", n));
	});

	[RelayCommand]
	private Task GrantAccessAsync() => RunAsync(async () => await _bin.EnsureAccessAsync());

	[RelayCommand]
	private async Task BackAsync()
	{
		try { await Shell.Current.GoToAsync(".."); } catch { }
	}
}
