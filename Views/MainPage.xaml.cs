using Microsoft.Extensions.DependencyInjection;
using SurfPlayer.Controls;
using SurfPlayer.Services;
using SurfPlayer.ViewModels;

namespace SurfPlayer.Views;

public partial class MainPage : ContentPage
{
	private readonly View?[] _tabs;
	private readonly IServiceProvider _sp;
	private readonly NavItem[] _navs;
	private int _current = -1;
	private int _toastToken;
	private readonly VaultViewModel _vaultVm;
	private readonly BusyService _busy;
	private readonly ConverterViewModel _converterVm;
	private Window? _hookedWindow;
	private bool _binPurged;

	private readonly AudioEngine _audioEngine;
	private bool _restoreTried;

	public MainPage(VideoLibraryViewModel videoVm, AudioLibraryViewModel audioVm,
		IServiceProvider sp, AudioEngine audioEngine,
		VaultViewModel vaultVm, ConverterViewModel converterVm, BusyService busy)
	{
		_busy = busy;
		_audioEngine = audioEngine;
		_sp = sp;
		_converterVm = converterVm;
		InitializeComponent();
		_vaultVm = vaultVm;
		Mini.BindingContext = audioEngine;

		var video = new LibraryView { BindingContext = videoVm };
		var audio = new LibraryView { BindingContext = audioVm };

		_tabs = new View?[] { video, audio, null, null };
		_navs = new[] { NavVideo, NavAudio, NavConverter, NavSettings };

		foreach (var tab in _tabs)
		{
			if (tab is null) continue;
			tab.IsVisible = false;
			Host.Children.Add(tab);
		}

		for (var i = 0; i < _navs.Length; i++)
		{
			var index = i;
			_navs[i].Tapped += (_, _) => Select(index);
		}

		Toaster.Requested += ShowToast;
		AppNav.TabRequested += i => { if (i >= 0 && i < _tabs.Length) Select(i); };
		BusyCancel.Clicked += (_, _) => _busy.CancelCommand.Execute(null);
		_busy.PropertyChanged += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
		{
			BusyOverlay.IsVisible = _busy.IsBusy;
			BusyText.Text = _busy.Text;
			BusyBar.Progress = _busy.Progress;
		});
		Application.Current!.RequestedThemeChanged += (_, _) => SystemBars.Apply();

		Select(0, animate: false, haptic: false);
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		SystemBars.Apply();
		if (IPlatformApplication.Current?.Services.GetService<SettingsService>() is { } st)
			VlcHost.Prewarm(st);
		PlayerPlatform.SetSecure(false);
		if (!_binPurged)
		{
			_binPurged = true;
			_ = _sp.GetRequiredService<RecycleBinService>().PurgeExpiredAsync();
		}
		if (Window is not null && !ReferenceEquals(Window, _hookedWindow))
		{
			_hookedWindow = Window;
			Window.Stopped += (_, _) => _vaultVm.LockNow();
			Window.Resumed += (_, _) => _ = UpdateChecker.CheckAsync(manual: false);
		}
		ActivateCurrent(force: true);
		_ = PrebuildTabsAsync();
		_ = RestoreAudioAsync();
		_ = CheckForUpdateAsync();
	}

	private async Task RestoreAudioAsync()
	{
		if (_restoreTried) return;
		await Task.Delay(800);
		if (_sp.GetService<PermissionService>() is not { } permissions || _sp.GetService<LibraryService>() is not { } library) return;
		if (!await permissions.IsGrantedAsync(SurfPlayer.Models.MediaKind.Audio)) return;
		_restoreTried = true;
		await _audioEngine.RestoreAsync(library);
	}

	private static async Task CheckForUpdateAsync()
	{
		await Task.Delay(4000);
		await UpdateChecker.CheckAsync(manual: false);
	}

	private bool _prebuilt;

	private async Task PrebuildTabsAsync()
	{
		if (_prebuilt) return;
		_prebuilt = true;
		foreach (var index in new[] { 2, 3 })
		{
			await Task.Delay(index == 2 ? 1500 : 700);
			try
			{
				if (_tabs[index] is null) CreateTab(index);
			}
			catch (Exception ex)
			{
				System.Diagnostics.Debug.WriteLine(ex);
			}
		}
	}

	protected override bool OnBackButtonPressed()
	{
		if (CurrentLibrary()?.HandleBack() == true)
			return true;

		if (_current == 2 && _converterVm.HandleBack())
			return true;

		if (_current == 3 && _tabs[3]?.BindingContext is SurfPlayer.ViewModels.SettingsViewModel sv && sv.HandleBack())
			return true;

		if (_current != 0)
		{
			Select(0);
			return true;
		}
		return base.OnBackButtonPressed();
	}

	private View CreateTab(int index)
	{
		View view = index == 2
			? _sp.GetRequiredService<ConverterView>()
			: _sp.GetRequiredService<SettingsView>();
		view.IsVisible = false;
		Host.Children.Add(view);
		_tabs[index] = view;
		return view;
	}

	private LibraryViewModel? CurrentLibrary() =>
		_current >= 0 ? _tabs[_current]?.BindingContext as LibraryViewModel : null;

	private void ActivateCurrent(bool force = false)
	{
		if (CurrentLibrary() is { } vm)
			_ = vm.ActivateAsync(force);
	}

	private async void Select(int index, bool animate = true, bool haptic = true)
	{
		if (index == _current) return;

		var previous = _current;
		_current = index;



		for (var i = 0; i < _navs.Length; i++)
			_navs[i].IsSelected = i == index;

		if (haptic)
		{
			try { HapticFeedback.Default.Perform(HapticFeedbackType.Click); } catch { }
		}

		var next = _tabs[index] ?? CreateTab(index);
		next.Opacity = 1;
		next.TranslationY = 0;
		next.IsVisible = true;

		if (previous >= 0)
			if (_tabs[previous] is { } prevTab) prevTab.IsVisible = false;

		ActivateCurrent();

	}

	private async void ShowToast(string message)
	{
		var token = ++_toastToken;
		ToastLabel.Text = message;
		ToastBorder.Opacity = 1;
		ToastBorder.TranslationY = 0;
		ToastBorder.IsVisible = true;

		await Task.Delay(2300);
		if (token != _toastToken) return;

		if (token == _toastToken)
			ToastBorder.IsVisible = false;
	}
}
