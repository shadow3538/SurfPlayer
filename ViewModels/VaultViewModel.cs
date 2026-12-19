using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SurfPlayer.Models;
using SurfPlayer.Services;

namespace SurfPlayer.ViewModels;

public enum VaultState { Loading, Setup, Locked, Unlocked }

public partial class VaultViewModel : ObservableObject
{
	private const int PinLength = 6;

	private readonly VaultLockService _lock;
	private readonly VaultService _vault;
	private readonly LibraryService _library;
	private readonly ThumbnailService _thumbs;
	private readonly PlayerSession _session;

	private string _pin = "";
	private string _firstPin = "";
	private bool _confirming;
	private bool _changing;
	private bool _isSetup;
	private bool _bioPrompting;
	private bool _suppressBio;
	private CancellationTokenSource? _moveCts;
	private List<VaultItem> _items = new();
	private VaultItem? _menuItem;
	private bool _navigating;
	private bool _suppressHide;
	private MediaKind _pickKind = MediaKind.Video;

	public VaultViewModel(VaultLockService @lock, VaultService vault, LibraryService library,
		ThumbnailService thumbs, PlayerSession session)
	{
		_lock = @lock;
		_vault = vault;
		_library = library;
		_thumbs = thumbs;
		_session = session;

		Dots = Enumerable.Range(0, PinLength).Select(i => new ChipVm("", i, _ => { })).ToList();
		_biometricEnabled = _lock.BiometricEnabled;
		PickKindChips = new List<ChipVm>
		{
			new(Loc.T("ভিডিও"), 0, v => { _pickKind = MediaKind.Video; UpdatePickKindChips(); _ = LoadPickRowsAsync(); }),
			new(Loc.T("অডিও"), 1, v => { _pickKind = MediaKind.Audio; UpdatePickKindChips(); _ = LoadPickRowsAsync(); })
		};
		UpdatePickKindChips();
	}

	public IReadOnlyList<ChipVm> Dots { get; }
	public IReadOnlyList<ChipVm> PickKindChips { get; }

	private void UpdatePickKindChips()
	{
		foreach (var c in PickKindChips) c.IsSelected = c.Value == (int)_pickKind;
	}
	public bool BiometricAvailable => BiometricService.IsAvailable;

	[ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowPad), nameof(ShowVault), nameof(ShowBiometricKey))]
	private VaultState _state = VaultState.Loading;

	[ObservableProperty] private string _padTitle = "";
	[ObservableProperty] private string _padMessage = "";
	[ObservableProperty] private bool _canCancelPad;
	[ObservableProperty] private IReadOnlyList<VaultItemVm> _vaultItems = Array.Empty<VaultItemVm>();
	[ObservableProperty] private string _countText = "";
	[ObservableProperty] private bool _isEmpty;

	[ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowBack))] private bool _isSelecting;
	[ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelection))] private int _selectedCount;
	[ObservableProperty] private string _selectText = "";
	public bool ShowBack => !IsSelecting;
	public bool HasSelection => SelectedCount > 0;

	[ObservableProperty] private bool _isPickerOpen;
	[ObservableProperty] private IReadOnlyList<PickRowVm> _pickRows = Array.Empty<PickRowVm>();
	[ObservableProperty] private string _pickSummary = "";
	[ObservableProperty] private bool _canMove;
	[ObservableProperty] private bool _isBusy;
	[ObservableProperty] private string _busyText = "";
	[ObservableProperty] private double _busyProgress;
	[ObservableProperty] private bool _isMenuOpen;
	[ObservableProperty] private string _menuTitle = "";
	[ObservableProperty] private IReadOnlyList<ChipVm> _menuOptions = Array.Empty<ChipVm>();
	[ObservableProperty] private bool _isSettingsOpen;
	[ObservableProperty] private bool _biometricEnabled;

	public bool ShowPad => State is VaultState.Setup or VaultState.Locked;
	public bool ShowVault => State == VaultState.Unlocked;
	public bool ShowBiometricKey => State == VaultState.Locked && BiometricAvailable && _lock.BiometricEnabled;

	public async Task OnShownAsync()
	{
		_suppressHide = false;
		PlayerPlatform.SetSecure(true);

		_isSetup = await _lock.IsSetupAsync();
		if (!_isSetup)
		{
			StartSetup(false);
			return;
		}

		if (_lock.IsUnlocked)
		{
			if (State != VaultState.Unlocked) await EnterVaultAsync();
			else await ReloadAsync();
			return;
		}

		ShowLocked();
		if (_lock.BiometricEnabled && BiometricAvailable)
			_ = TryBiometricAsync();
	}

	public void OnHidden()
	{
		if (_suppressHide) return;
		LockNow();
		PlayerPlatform.SetSecure(false);
	}

	public void LockNow()
	{
		_lock.Lock();
		IsPickerOpen = false;
		IsMenuOpen = false;
		IsSettingsOpen = false;
		if (_isSetup && State == VaultState.Unlocked)
			ShowLocked();
	}

	private void ShowLocked()
	{
		_changing = false;
		State = VaultState.Locked;
		ResetPad(Loc.T("PIN দিন"), "");
		CanCancelPad = false;
		OnPropertyChanged(nameof(ShowBiometricKey));
	}

	private void StartSetup(bool changing)
	{
		_changing = changing;
		_confirming = false;
		State = VaultState.Setup;
		ResetPad(changing ? Loc.T("নতুন PIN দিন") : Loc.T("ভল্টের জন্য ৬ সংখ্যার PIN দিন"), Loc.T("এটি ভুলে গেলে ভল্ট খোলা যাবে না"));
		CanCancelPad = changing;
	}

	private void ResetPad(string title, string message)
	{
		_pin = "";
		PadTitle = title;
		PadMessage = message;
		UpdateDots();
	}

	private void UpdateDots()
	{
		for (var i = 0; i < Dots.Count; i++) Dots[i].IsSelected = i < _pin.Length;
	}

	[RelayCommand]
	private async Task DigitAsync(string digit)
	{
		if (IsBusy || _pin.Length >= PinLength) return;
		try { HapticFeedback.Default.Perform(HapticFeedbackType.Click); } catch { }

		_pin += digit;
		UpdateDots();
		if (_pin.Length == PinLength)
			await SubmitAsync();
	}

	[RelayCommand]
	private void Backspace()
	{
		if (_pin.Length == 0) return;
		_pin = _pin[..^1];
		UpdateDots();
	}

	[RelayCommand]
	private void CancelPad()
	{
		if (_changing) State = VaultState.Unlocked;
		_changing = false;
	}

	[RelayCommand]
	private async Task BiometricAsync() => await TryBiometricAsync();

	private async Task TryBiometricAsync()
	{
		if (_bioPrompting) return;
		_bioPrompting = true;
		try
		{
			if (await BiometricService.AuthenticateAsync(Loc.T("ভল্ট খুলুন"), Loc.T("PIN ব্যবহার করুন")))
				await EnterVaultAsync();
		}
		finally
		{
			_bioPrompting = false;
		}
	}

	private async Task SubmitAsync()
	{
		var pin = _pin;

		if (State == VaultState.Setup)
		{
			if (!_confirming)
			{
				_firstPin = pin;
				_confirming = true;
				ResetPad(Loc.T("PIN আবার দিন"), Loc.T("নিশ্চিত করার জন্য"));
				return;
			}

			if (pin == _firstPin)
			{
				await _lock.SetPinAsync(pin);
				_isSetup = true;
				_changing = false;
				_confirming = false;
				Toaster.Show(Loc.T("PIN সেট হয়েছে"));
				await EnterVaultAsync();
			}
			else
			{
				_confirming = false;
				ResetPad(_changing ? Loc.T("নতুন PIN দিন") : Loc.T("ভল্টের জন্য ৬ সংখ্যার PIN দিন"), Loc.T("PIN মেলেনি, আবার শুরু করুন"));
			}
			return;
		}

		var remaining = _lock.RemainingLock();
		if (remaining > TimeSpan.Zero)
		{
			ResetPad(Loc.T("PIN দিন"), Loc.F("অনেক ভুল হয়েছে। {0} সেকেন্ড পরে চেষ্টা করুন", (int)Math.Ceiling(remaining.TotalSeconds)));
			return;
		}

		if (await _lock.VerifyAsync(pin))
		{
			await EnterVaultAsync();
		}
		else
		{
			_lock.RegisterFail();
			var after = _lock.RemainingLock();
			ResetPad(Loc.T("PIN দিন"), after > TimeSpan.Zero
				? Loc.T("অনেক ভুল হয়েছে। ৩০ সেকেন্ড পরে চেষ্টা করুন")
				: Loc.F("ভুল PIN ({0}টি চেষ্টা বাকি)", _lock.FailsLeft));
			try { HapticFeedback.Default.Perform(HapticFeedbackType.LongPress); } catch { }
		}
	}

	private async Task EnterVaultAsync()
	{
		_lock.MarkUnlocked();
		_pin = "";
		UpdateDots();
		State = VaultState.Unlocked;
		await ReloadAsync();
	}

	private async Task ReloadAsync()
	{
		_items = await _vault.GetAllAsync();
		VaultItems = _items.Select(v => new VaultItemVm(v, PlayItem, OpenItemMenu, OnItemLongPress)).ToList();
		IsSelecting = false;
		SelectedCount = 0;
		IsEmpty = _items.Count == 0;
		var total = _items.Sum(v => v.SizeBytes);
		CountText = _items.Count == 0 ? Loc.T("ভল্ট খালি") : Loc.F("{0}টি ভিডিও • {1}", _items.Count, MediaItemVm.FormatSize(total));
	}

	private async void PlayItem(VaultItemVm item)
	{
		if (IsSelecting)
		{
			item.IsChecked = !item.IsChecked;
			UpdateSelected();
			return;
		}
		if (_navigating) return;
		_navigating = true;
		try
		{
			var queue = _items.Select(VaultService.ToMediaItem).ToList();
			var index = Math.Max(0, _items.FindIndex(v => v.Id == item.Model.Id));
			_suppressHide = true;
			_session.Start(queue, index, isVault: true);
			await Shell.Current.GoToAsync("player");
		}
		catch (Exception ex)
		{
			Toaster.Show(Loc.T("চালানো যায়নি: ") + ex.Message);
		}
		finally
		{
			_navigating = false;
		}
	}

	private void OpenItemMenu(VaultItemVm item)
	{
		_menuItem = item.Model;
		MenuTitle = item.Title;
		MenuOptions = new List<ChipVm>
		{
			new(Loc.T("ফিরিয়ে আনুন (রিস্টোর)"), 0, x => { _ = RestoreAsync(item.Model); }),
			new(Loc.T("চিরতরে মুছে ফেলুন"), 1, x => { _ = DeleteItemAsync(item.Model); })
		};
		IsMenuOpen = true;
	}

	private async Task RestoreAsync(VaultItem v)
	{
		IsMenuOpen = false;
		IsBusy = true;
		BusyText = Loc.T("ফিরিয়ে আনা হচ্ছে...");
		BusyProgress = 0;
		var ok = await _vault.RestoreAsync(v);
		IsBusy = false;
		Toaster.Show(ok ? Loc.T("ভিডিও ফিরে এসেছে") : Loc.T("ফিরিয়ে আনা যায়নি"));
		await ReloadAsync();
	}

	private async Task DeleteItemAsync(VaultItem v)
	{
		IsMenuOpen = false;
		var ok = await Dialogs.ConfirmAsync(Loc.T("চিরতরে মুছবেন?"), Loc.T("এই ভিডিও আর ফেরত পাওয়া যাবে না।"), Loc.T("মুছুন"), Loc.T("না"), DialogTone.Danger);
		if (!ok) return;
		await _vault.DeleteAsync(v);
		await ReloadAsync();
	}

	[RelayCommand] private void CloseMenu() => IsMenuOpen = false;

	private void OnItemLongPress(VaultItemVm item)
	{
		if (!IsSelecting) SetSelectMode(true);
		item.IsChecked = true;
		UpdateSelected();
	}

	private void SetSelectMode(bool on)
	{
		IsSelecting = on;
		foreach (var v in VaultItems)
		{
			v.InSelectMode = on;
			v.IsChecked = false;
		}
		UpdateSelected();
	}

	private void UpdateSelected()
	{
		var chosen = VaultItems.Where(v => v.IsChecked).ToList();
		SelectedCount = chosen.Count;
		SelectText = chosen.Count == 0
			? Loc.T("বাছাই করুন")
			: Loc.F("{0}টি বেছে নেওয়া • {1}", chosen.Count, MediaItemVm.FormatSize(chosen.Sum(v => v.Model.SizeBytes)));
	}

	[RelayCommand] private void CloseSelect() => SetSelectMode(false);

	[RelayCommand]
	private void SelectAll()
	{
		var all = VaultItems.All(v => v.IsChecked);
		foreach (var v in VaultItems) v.IsChecked = !all;
		UpdateSelected();
	}

	[RelayCommand]
	private async Task RestoreSelectedAsync()
	{
		var chosen = VaultItems.Where(v => v.IsChecked).Select(v => v.Model).ToList();
		if (chosen.Count == 0) return;

		IsBusy = true;
		BusyProgress = 0;
		_moveCts = new CancellationTokenSource();
		var done = 0;
		try
		{
			foreach (var v in chosen)
			{
				if (_moveCts.IsCancellationRequested) break;
				BusyText = Loc.F("{0}/{1} ফিরিয়ে আনা হচ্ছে", done + 1, chosen.Count);
				BusyProgress = (double)done / chosen.Count;
				if (await _vault.RestoreAsync(v)) done++;
			}
		}
		finally
		{
			IsBusy = false;
		}
		Toaster.Show(Loc.F("{0}টি ভিডিও ফিরে এসেছে", done));
		await ReloadAsync();
	}

	[RelayCommand]
	private async Task DeleteSelectedAsync()
	{
		var chosen = VaultItems.Where(v => v.IsChecked).Select(v => v.Model).ToList();
		if (chosen.Count == 0) return;

		var ok = await Dialogs.ConfirmAsync(Loc.T("চিরতরে মুছবেন?"),
			Loc.F("{0}টি ভিডিও আর ফেরত পাওয়া যাবে না।", chosen.Count), Loc.T("মুছুন"), Loc.T("না"), DialogTone.Danger);
		if (!ok) return;

		IsBusy = true;
		BusyProgress = 0;
		_moveCts = new CancellationTokenSource();
		var done = 0;
		try
		{
			foreach (var v in chosen)
			{
				if (_moveCts.IsCancellationRequested) break;
				BusyText = Loc.F("{0}/{1} মোছা হচ্ছে", done + 1, chosen.Count);
				BusyProgress = (double)done / chosen.Count;
				await _vault.DeleteAsync(v);
				done++;
			}
		}
		finally
		{
			IsBusy = false;
		}
		Toaster.Show(Loc.F("{0}টি ভিডিও মোছা হয়েছে", done));
		await ReloadAsync();
	}

	[RelayCommand]
	private async Task OpenPickerAsync()
	{
		await LoadPickRowsAsync();
		IsPickerOpen = true;
	}

	private async Task LoadPickRowsAsync()
	{
		var list = await _library.GetAsync(_pickKind);
		PickRows = list
			.OrderByDescending(v => v.DateAddedUnix)
			.Select(v => new PickRowVm(v, _thumbs, UpdatePickSummary))
			.ToList();
		UpdatePickSummary();
	}

	private void UpdatePickSummary()
	{
		var selected = PickRows.Where(r => r.IsSelected).ToList();
		CanMove = selected.Count > 0;
		PickSummary = selected.Count == 0
			? Loc.T("ভিডিও বেছে নিন")
			: Loc.F("{0}টি বেছে নেওয়া • {1}", selected.Count, MediaItemVm.FormatSize(selected.Sum(r => r.Model.SizeBytes)));
	}

	[RelayCommand] private void ClosePicker() => IsPickerOpen = false;

	[RelayCommand]
	private async Task MoveSelectedAsync()
	{
		var items = PickRows.Where(r => r.IsSelected).Select(r => r.Model).ToList();
		if (items.Count == 0) return;

		IsPickerOpen = false;
		IsBusy = true;
		BusyProgress = 0;
		BusyText = Loc.T("ভল্টে কপি হচ্ছে...");
		_moveCts = new CancellationTokenSource();

		var progress = new Progress<VaultProgress>(p =>
		{
			BusyText = $"{p.Index}/{p.Total} • {p.Name}";
			BusyProgress = ((p.Index - 1) + p.FileFraction) / p.Total;
		});

		var result = await _vault.MoveToVaultAsync(items, progress, _moveCts.Token);
		IsBusy = false;

		if (result.Error is not null)
			Toaster.Show(result.Error);
		else if (result.OriginalsDeleted == true)
			Toaster.Show(Loc.F("{0}টি ভিডিও ভল্টে সরানো হয়েছে", result.Moved));
		else
			Toaster.Show(Loc.F("{0}টি ভিডিও কপি হয়েছে, কিন্তু মূল ফাইল মোছা হয়নি — গ্যালারিতে এখনো আছে", result.Moved));

		await ReloadAsync();
	}

	[RelayCommand]
	private void CancelMove() => _moveCts?.Cancel();

	[RelayCommand] private void OpenSettings() => IsSettingsOpen = true;
	[RelayCommand] private void CloseSettings() => IsSettingsOpen = false;

	[RelayCommand]
	private void ChangePin()
	{
		IsSettingsOpen = false;
		StartSetup(true);
	}

	[RelayCommand]
	private async Task RestoreAllAsync()
	{
		IsSettingsOpen = false;
		if (_items.Count == 0) return;
		var ok = await Dialogs.ConfirmAsync(Loc.T("সব ফিরিয়ে আনবেন?"), Loc.F("{0}টি ভিডিও আগের ফোল্ডারে ফিরে যাবে।", _items.Count), Loc.T("ফিরিয়ে আনুন"), Loc.T("না"), DialogTone.Primary, "restore");
		if (!ok) return;

		IsBusy = true;
		var done = 0;
		foreach (var v in _items.ToList())
		{
			BusyText = Loc.F("{0}/{1} ফিরিয়ে আনা হচ্ছে", done + 1, _items.Count);
			BusyProgress = (double)done / _items.Count;
			if (await _vault.RestoreAsync(v)) done++;
		}
		IsBusy = false;
		Toaster.Show(Loc.F("{0}টি ভিডিও ফিরে এসেছে", done));
		await ReloadAsync();
	}

	[RelayCommand]
	private void LockButton()
	{
		LockNow();
	}

	partial void OnBiometricEnabledChanged(bool value)
	{
		if (_suppressBio) return;
		_ = ApplyBiometricAsync(value);
	}

	private async Task ApplyBiometricAsync(bool enable)
	{
		if (!enable)
		{
			_lock.BiometricEnabled = false;
			return;
		}

		var ok = BiometricAvailable && await BiometricService.AuthenticateAsync(Loc.T("বায়োমেট্রিক চালু করুন"), Loc.T("বাতিল"));
		if (ok)
		{
			_lock.BiometricEnabled = true;
		}
		else
		{
			Toaster.Show(Loc.T("বায়োমেট্রিক চালু করা যায়নি"));
			_suppressBio = true;
			BiometricEnabled = false;
			_suppressBio = false;
		}
	}

	public bool HandleBack()
	{
		if (IsBusy) return true;
		if (IsSelecting) { SetSelectMode(false); return true; }
		if (IsMenuOpen) { IsMenuOpen = false; return true; }
		if (IsSettingsOpen) { IsSettingsOpen = false; return true; }
		if (IsPickerOpen) { IsPickerOpen = false; return true; }
		if (State == VaultState.Setup && _changing) { CancelPad(); return true; }
		return false;
	}
}
