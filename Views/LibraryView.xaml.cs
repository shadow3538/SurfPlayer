using System.ComponentModel;
using Microsoft.Maui.Controls.Shapes;
using SurfPlayer.ViewModels;

namespace SurfPlayer.Views;

public partial class LibraryView : ContentView
{
	private LibraryViewModel? _vm;

	public LibraryView()
	{
		InitializeComponent();
	}

	protected override void OnBindingContextChanged()
	{
		base.OnBindingContextChanged();

		if (_vm is not null)
			_vm.PropertyChanged -= OnVmPropertyChanged;

		_vm = BindingContext as LibraryViewModel;

		if (_vm is not null)
		{
			_vm.PropertyChanged += OnVmPropertyChanged;
			ApplyLayout();
		}
	}

	private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (_vm is null) return;

		switch (e.PropertyName)
		{
			case nameof(LibraryViewModel.IsGrid):
				ApplyLayout();
				break;

			case nameof(LibraryViewModel.IsSearchOpen):
				if (_vm.IsSearchOpen) SearchEntry.Focus();
				else SearchEntry.Unfocus();
				break;

			case nameof(LibraryViewModel.IsMenuOpen):
				if (_vm.IsMenuOpen) ShowSheetInstant(MenuSheet, MenuBackdrop);
				break;
		}
	}

	private void ApplyLayout()
	{
		if (_vm is null) return;

		ItemsView.ItemSizingStrategy = _vm.IsGrid ? ItemSizingStrategy.MeasureAllItems : ItemSizingStrategy.MeasureFirstItem;

		if (_vm.IsGrid)
		{
			ItemsView.ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical)
			{
				HorizontalItemSpacing = 12,
				VerticalItemSpacing = 12
			};
			ItemsView.ItemTemplate = (DataTemplate)Resources["GridTemplate"];
			GroupsView.ItemsLayout = new GridItemsLayout(3, ItemsLayoutOrientation.Vertical);
			GroupsView.ItemTemplate = (DataTemplate)Resources["GroupGridTemplate"];
		}
		else
		{
			ItemsView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 0 };
			ItemsView.ItemTemplate = (DataTemplate)Resources["ListTemplate"];
			GroupsView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 0 };
			GroupsView.ItemTemplate = (DataTemplate)Resources["GroupTemplate"];
		}
	}

	private static void ShowSheetInstant(VisualElement sheet, VisualElement backdrop)
	{
		sheet.TranslationY = 0;
		sheet.Opacity = 1;
		backdrop.Opacity = 1;
	}
}
