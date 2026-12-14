using SurfPlayer.ViewModels;

namespace SurfPlayer.Views;

public class VaultPage : ContentPage
{
	private readonly VaultViewModel _vm;

	public VaultPage(VaultView view, VaultViewModel vm)
	{
		_vm = vm;
		Shell.SetNavBarIsVisible(this, false);
		Shell.SetTabBarIsVisible(this, false);
		Content = view;
		view.BackRequested += async (_, _) =>
		{
			try { await Shell.Current.GoToAsync(".."); } catch { }
		};
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		await _vm.OnShownAsync();
	}

	protected override void OnDisappearing()
	{
		base.OnDisappearing();
		_vm.OnHidden();
	}

	protected override bool OnBackButtonPressed()
	{
		if (_vm.HandleBack()) return true;
		return base.OnBackButtonPressed();
	}
}
