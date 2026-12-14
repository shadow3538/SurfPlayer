using System.Windows.Input;
using Microsoft.Maui.Controls.Shapes;

namespace SurfPlayer.Controls;

public class IconButton : Border
{
	public static readonly BindableProperty GlyphProperty = BindableProperty.Create(
		nameof(Glyph), typeof(string), typeof(IconButton), "",
		propertyChanged: (b, _, n) => ((IconButton)b)._icon.Glyph = (string)n);

	public static readonly BindableProperty CommandProperty = BindableProperty.Create(
		nameof(Command), typeof(ICommand), typeof(IconButton));

	public static readonly BindableProperty IsActiveProperty = BindableProperty.Create(
		nameof(IsActive), typeof(bool), typeof(IconButton), false,
		propertyChanged: (b, _, _) => ((IconButton)b).UpdateColors());

	public static readonly BindableProperty IsOverlayProperty = BindableProperty.Create(
		nameof(IsOverlay), typeof(bool), typeof(IconButton), false,
		propertyChanged: (b, _, _) => ((IconButton)b).UpdateColors());

	public static readonly BindableProperty IsAccentProperty = BindableProperty.Create(
		nameof(IsAccent), typeof(bool), typeof(IconButton), false,
		propertyChanged: (b, _, _) => ((IconButton)b).UpdateColors());

	public static readonly BindableProperty IconSizeProperty = BindableProperty.Create(
		nameof(IconSize), typeof(double), typeof(IconButton), 20.0,
		propertyChanged: (b, _, n) =>
		{
			var self = (IconButton)b;
			self._icon.WidthRequest = (double)n;
			self._icon.HeightRequest = (double)n;
		});

	private readonly IconView _icon = new()
	{
		WidthRequest = 20,
		HeightRequest = 20,
		HorizontalOptions = LayoutOptions.Center,
		VerticalOptions = LayoutOptions.Center
	};

	public event EventHandler? Clicked;

	public IconButton()
	{
		WidthRequest = 42;
		HeightRequest = 42;
		StrokeThickness = 0;
		StrokeShape = new RoundRectangle { CornerRadius = 100 };
		Content = _icon;

		var tap = new TapGestureRecognizer();
		tap.Tapped += (_, _) =>
		{
			var cmd = Command;
			if (cmd?.CanExecute(null) == true)
				cmd.Execute(null);
			Clicked?.Invoke(this, EventArgs.Empty);
		};
		GestureRecognizers.Add(tap);
		UpdateColors();
	}

	public string Glyph
	{
		get => (string)GetValue(GlyphProperty);
		set => SetValue(GlyphProperty, value);
	}

	public ICommand? Command
	{
		get => (ICommand?)GetValue(CommandProperty);
		set => SetValue(CommandProperty, value);
	}

	public bool IsActive
	{
		get => (bool)GetValue(IsActiveProperty);
		set => SetValue(IsActiveProperty, value);
	}

	public bool IsOverlay
	{
		get => (bool)GetValue(IsOverlayProperty);
		set => SetValue(IsOverlayProperty, value);
	}

	public bool IsAccent
	{
		get => (bool)GetValue(IsAccentProperty);
		set => SetValue(IsAccentProperty, value);
	}

	public double IconSize
	{
		get => (double)GetValue(IconSizeProperty);
		set => SetValue(IconSizeProperty, value);
	}

	private void UpdateColors()
	{
		if (IsAccent)
		{
			Background = new LinearGradientBrush(
				new GradientStopCollection
				{
					new GradientStop(Palette.Primary, 0f),
					new GradientStop(Palette.Accent, 1f)
				},
				new Point(0, 0), new Point(1, 1));
			_icon.IconColor = Colors.White;
		}
		else if (IsActive)
		{
			Background = new SolidColorBrush(Palette.Primary);
			_icon.IconColor = Colors.White;
		}
		else if (IsOverlay)
		{
			Background = new SolidColorBrush(Color.FromArgb("#40000000"));
			_icon.IconColor = Colors.White;
		}
		else
		{
			this.SetAppTheme(BackgroundProperty,
				(Brush)new SolidColorBrush(Palette.ChipLight),
				(Brush)new SolidColorBrush(Palette.ChipDark));
			_icon.IconColor = null;
		}
	}
}
