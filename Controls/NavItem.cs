using Microsoft.Maui.Controls.Shapes;

namespace SurfPlayer.Controls;

public class NavItem : ContentView
{
	public static readonly BindableProperty GlyphProperty = BindableProperty.Create(
		nameof(Glyph), typeof(string), typeof(NavItem), "",
		propertyChanged: (b, _, n) => ((NavItem)b)._icon.Glyph = (string)n);

	public static readonly BindableProperty TitleProperty = BindableProperty.Create(
		nameof(Title), typeof(string), typeof(NavItem), "",
		propertyChanged: (b, _, n) => ((NavItem)b)._label.Text = (string)n);

	public static readonly BindableProperty IsSelectedProperty = BindableProperty.Create(
		nameof(IsSelected), typeof(bool), typeof(NavItem), false,
		propertyChanged: (b, _, _) => ((NavItem)b).UpdateState(true));

	private readonly Border _pill;
	private readonly IconView _icon = new()
	{
		WidthRequest = 22,
		HeightRequest = 22,
		HorizontalOptions = LayoutOptions.Center
	};
	private readonly Label _label = new()
	{
		FontSize = 10.5,
		FontFamily = "InterSemiBold",
		HorizontalOptions = LayoutOptions.Center,
		LineBreakMode = LineBreakMode.NoWrap
	};

	public event EventHandler? Tapped;

	public NavItem()
	{
		var stack = new VerticalStackLayout
		{
			Spacing = 3,
			HorizontalOptions = LayoutOptions.Center,
			VerticalOptions = LayoutOptions.Center
		};
		stack.Children.Add(_icon);
		stack.Children.Add(_label);

		_pill = new Border
		{
			StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = 20 },
			Padding = new Thickness(2, 9),
			Content = stack
		};
		Content = _pill;

		var tap = new TapGestureRecognizer();
		tap.Tapped += (_, _) => Tapped?.Invoke(this, EventArgs.Empty);
		GestureRecognizers.Add(tap);
		UpdateState(false);
	}

	public string Glyph
	{
		get => (string)GetValue(GlyphProperty);
		set => SetValue(GlyphProperty, value);
	}

	public string Title
	{
		get => (string)GetValue(TitleProperty);
		set => SetValue(TitleProperty, value);
	}

	public bool IsSelected
	{
		get => (bool)GetValue(IsSelectedProperty);
		set => SetValue(IsSelectedProperty, value);
	}

	private void UpdateState(bool animate)
	{
		if (IsSelected)
		{
			_pill.Background = new SolidColorBrush(Palette.Primary.WithAlpha(0.18f));
			_icon.IconColor = Palette.Primary;
			_label.TextColor = Palette.Primary;
		}
		else
		{
			_pill.Background = Brush.Transparent;
			_icon.IconColor = null;
			_icon.SetAppThemeColor(IconView.IconColorProperty, Palette.MutedLight, Palette.MutedDark);
			_label.SetAppThemeColor(Label.TextColorProperty, Palette.MutedLight, Palette.MutedDark);
		}
	}
}
