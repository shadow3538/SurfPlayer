using SurfPlayer.Controls;

namespace SurfPlayer.Services;

public static class Appearance
{
	public static readonly (string Name, Color Primary, Color Accent)[] Accents =
	{
		("ভায়োলেট", Color.FromArgb("#7C5CFF"), Color.FromArgb("#22D3EE")),
		("ওশান", Color.FromArgb("#2D8CFF"), Color.FromArgb("#06B6D4")),
		("এমারেল্ড", Color.FromArgb("#10B981"), Color.FromArgb("#84CC16")),
		("সানসেট", Color.FromArgb("#FF7A45"), Color.FromArgb("#F43F5E")),
		("রোজ", Color.FromArgb("#F43F5E"), Color.FromArgb("#A855F7")),
		("গোল্ড", Color.FromArgb("#F5B301"), Color.FromArgb("#FF7A45"))
	};

	public static void Apply(SettingsService settings)
	{
		var app = Application.Current;
		if (app is null) return;

		var (_, primary, accent) = Accents[Math.Clamp(settings.AccentIndex, 0, Accents.Length - 1)];
		Palette.Primary = primary;
		Palette.Accent = accent;

		var res = app.Resources;
		res["Primary"] = primary;
		res["Accent"] = accent;
		res["AccentGradient"] = new LinearGradientBrush(
			new GradientStopCollection
			{
				new GradientStop(primary, 0f),
				new GradientStop(accent, 1f)
			},
			new Point(0, 0), new Point(1, 1));

		ApplyPageBackground(settings);
	}

	public static void ApplyPageBackground(SettingsService settings)
	{
		var app = Application.Current;
		if (app is null) return;

		var dark = app.RequestedTheme == AppTheme.Dark;
		Brush brush;
		if (dark)
		{
			brush = settings.Amoled
				? new SolidColorBrush(Colors.Black)
				: new LinearGradientBrush(
					new GradientStopCollection
					{
						new GradientStop(Color.FromArgb("#0E1326"), 0f),
						new GradientStop(Color.FromArgb("#07090F"), 1f)
					}, new Point(0, 0), new Point(0, 1));
		}
		else
		{
			brush = new LinearGradientBrush(
				new GradientStopCollection
				{
					new GradientStop(Color.FromArgb("#F8F9FD"), 0f),
					new GradientStop(Color.FromArgb("#ECEFF8"), 1f)
				}, new Point(0, 0), new Point(0, 1));
		}
		app.Resources["PageBg"] = brush;
	}
}
