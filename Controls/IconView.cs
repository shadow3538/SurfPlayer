using Microsoft.Maui.Controls.Shapes;
using Shapes = Microsoft.Maui.Controls.Shapes;

namespace SurfPlayer.Controls;

public class IconView : ContentView
{
	public static readonly BindableProperty GlyphProperty = BindableProperty.Create(
		nameof(Glyph), typeof(string), typeof(IconView), "",
		propertyChanged: (b, _, _) => ((IconView)b).Draw());

	public static readonly BindableProperty IconColorProperty = BindableProperty.Create(
		nameof(IconColor), typeof(Color), typeof(IconView), null,
		propertyChanged: (b, _, _) => ((IconView)b).Draw());

	private readonly Shapes.Path _path = new()
	{
		Aspect = Stretch.None,
		StrokeLineCap = PenLineCap.Round,
		StrokeLineJoin = PenLineJoin.Round,
		HorizontalOptions = LayoutOptions.Center,
		VerticalOptions = LayoutOptions.Center
	};

	private double _size;

	public IconView()
	{
		WidthRequest = 24;
		HeightRequest = 24;
		Content = _path;
		Draw();
	}

	public string Glyph
	{
		get => (string)GetValue(GlyphProperty);
		set => SetValue(GlyphProperty, value);
	}

	public Color? IconColor
	{
		get => (Color?)GetValue(IconColorProperty);
		set => SetValue(IconColorProperty, value);
	}

	protected override void OnPropertyChanged(string? propertyName = null)
	{
		base.OnPropertyChanged(propertyName);
		if ((propertyName == nameof(WidthRequest) || propertyName == nameof(HeightRequest)) && _path is not null)
			Draw();
	}

	private void Draw()
	{
		var size = Math.Min(WidthRequest, HeightRequest);
		if (size <= 0) size = 24;
		_size = size;
		var scale = _size / 24.0;

		_path.WidthRequest = size;
		_path.HeightRequest = size;
		_path.StrokeThickness = 1.8 * scale;

		if (Icons.TryGet(Glyph, out var data))
		{
			try
			{
				_path.Data = new PathGeometryConverter().ConvertFromInvariantString(Icons.Scale(data, scale)) as Geometry;
			}
			catch
			{
				_path.Data = null;
			}
		}

		var solid = Icons.IsSolid(Glyph);
		if (IconColor is not null)
		{
			var brush = new SolidColorBrush(IconColor);
			_path.Stroke = brush;
			_path.Fill = solid ? brush : null;
		}
		else
		{
			var light = new SolidColorBrush(Palette.TextLight);
			var dark = new SolidColorBrush(Palette.TextDark);
			_path.SetAppTheme(Shapes.Shape.StrokeProperty, (Brush)light, (Brush)dark);
			if (solid)
				_path.SetAppTheme(Shapes.Shape.FillProperty, (Brush)light, (Brush)dark);
			else
				_path.Fill = null;
		}
	}
}
