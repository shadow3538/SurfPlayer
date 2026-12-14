using SurfPlayer.ViewModels;

namespace SurfPlayer.Views;

public partial class RecycleBinPage : ContentPage
{
	private readonly RecycleBinViewModel _vm;

	public RecycleBinPage(RecycleBinViewModel vm)
	{
		InitializeComponent();
		BindingContext = _vm = vm;
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		await _vm.LoadAsync();
	}
}
