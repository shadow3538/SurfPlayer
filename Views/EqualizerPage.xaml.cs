using Microsoft.Maui.Layouts;
using Microsoft.Maui.Controls.Shapes;
using SurfPlayer.Controls;
using SurfPlayer.Services;

namespace SurfPlayer.Views;

public partial class EqualizerPage : ContentPage
{
	private readonly EqualizerStore _store;
	private readonly EqCurveDrawable _curve = new() { Detailed = true };
	private readonly List<(string Name, Border Tile, EqCurveDrawable Curve)> _tiles = new();
	private readonly Color _primary = Palette.Primary;
	private bool _updating;
	private int _dragBand = -1;

	public EqualizerPage(EqualizerStore store)
	{
		InitializeComponent();
		_store = store;
		if (Application.Current?.Resources.TryGetValue("Primary", out var primary) == true && primary is Color color)
			_primary = color;
		_curve.Line = _primary;
		CurveView.Drawable = _curve;
		BuildPresetTiles();
		ShowTab(presets: true);
		Refresh();
	}

	private void OnGraphStart(object? sender, TouchEventArgs e) => Drag(e, start: true);
	private void OnGraphDrag(object? sender, TouchEventArgs e) => Drag(e, start: false);
	private void OnGraphEnd(object? sender, TouchEventArgs e) => EndDrag();
	private void OnGraphCancel(object? sender, EventArgs e) => EndDrag();

	private void Drag(TouchEventArgs e, bool start)
	{
		if (e.Touches.Length == 0 || (!start && _dragBand < 0)) return;

		var bounds = new RectF(0, 0, (float)CurveView.Width, (float)CurveView.Height);
		var (band, db) = _curve.HitTest(e.Touches[0], bounds, start ? -1 : _dragBand);
		_dragBand = _curve.Active = band;

		if (!_store.State.Enabled) _store.SetEnabled(true);
		if (Math.Abs(_store.State.Bands[band] - db) > 0.01) _store.SetBand(band, db);
		SyncControls();
	}

	private void EndDrag()
	{
		_dragBand = _curve.Active = -1;
		SyncControls();
	}

	private void Refresh() => SyncControls();

	private void SyncControls()
	{
		var st = _store.State;
		_updating = true;
		EnableSwitch.IsToggled = st.Enabled;
		PreampSlider.Value = st.Preamp;
		BassSlider.Value = st.Bands[0];
		VocalSlider.Value = st.Bands[5];
		TrebleSlider.Value = st.Bands[9];
		_updating = false;

		PresetNameLabel.Text = st.Enabled ? Loc.F("প্রিসেট: {0}", Loc.T(st.Name)) : Loc.T("বন্ধ আছে — চালু করতে সুইচ দিন");
		PreampLabel.Text = $"{st.Preamp:+0.#;-0.#;0} dB";
		BassLabel.Text = $"{st.Bands[0]:+0.#;-0.#;0} dB";
		VocalLabel.Text = $"{st.Bands[5]:+0.#;-0.#;0} dB";
		TrebleLabel.Text = $"{st.Bands[9]:+0.#;-0.#;0} dB";

		_curve.Gains = (double[])st.Bands.Clone();
		_curve.Dimmed = !st.Enabled;
		CurveView.Invalidate();

		foreach (var (name, tile, _) in _tiles)
		{
			var selected = st.Enabled && st.Name == name;
			tile.Stroke = new SolidColorBrush(selected ? _primary : Color.FromArgb("#30888888"));
			tile.BackgroundColor = selected ? _primary.WithAlpha(0.14f) : Colors.Transparent;
		}
		DeleteButton.IsVisible = _store.Custom.Any(c => c.Name == st.Name);
	}

	private void BuildPresetTiles()
	{
		PresetFlex.Children.Clear();
		_tiles.Clear();
		foreach (var c in _store.Custom)
		{
			var preset = c;
			AddTile(preset.Name, preset.Name, preset.Bands, () => _store.Apply(preset.Name, preset.Bands, preset.Preamp));
		}
		foreach (var (name, gains) in EqualizerStore.Presets)
			AddTile(name, Loc.T(name), gains, () => _store.Apply(name, gains));
	}

	private void AddTile(string name, string title, double[] gains, Action apply)
	{
		var curve = new EqCurveDrawable { Gains = gains, Line = _primary };
		var content = new VerticalStackLayout { Spacing = 4 };
		content.Children.Add(new GraphicsView { Drawable = curve, HeightRequest = 34, InputTransparent = true });
		content.Children.Add(new Label
		{
			Text = title,
			FontFamily = "InterSemiBold",
			FontSize = 12,
			MaxLines = 1,
			LineBreakMode = LineBreakMode.TailTruncation,
			HorizontalTextAlignment = TextAlignment.Center
		});

		var tile = new Border
		{
			StrokeThickness = 1.5,
			Padding = new Thickness(8),
			StrokeShape = new RoundRectangle { CornerRadius = 16 },
			Content = content
		};
		var tap = new TapGestureRecognizer();
		tap.Tapped += (_, _) => { apply(); SyncControls(); };
		tile.GestureRecognizers.Add(tap);

		var cell = new ContentView { Padding = 4, Content = tile };
		FlexLayout.SetBasis(cell, new FlexBasis(1f / 3, true));
		PresetFlex.Children.Add(cell);
		_tiles.Add((name, tile, curve));
	}

	private void OnPresetsTab(object? sender, EventArgs e) => ShowTab(presets: true);
	private void OnToneTab(object? sender, EventArgs e) => ShowTab(presets: false);

	private void ShowTab(bool presets)
	{
		PresetsPanel.IsVisible = presets;
		TonePanel.IsVisible = !presets;
		PresetsTab.Opacity = presets ? 1 : 0.45;
		ToneTab.Opacity = presets ? 0.45 : 1;
	}

	private void OnEnableToggled(object? sender, ToggledEventArgs e)
	{
		if (_updating) return;
		_store.SetEnabled(e.Value);
		SyncControls();
	}

	private void OnPreampChanged(object? sender, ValueChangedEventArgs e)
	{
		if (_updating) return;
		var value = Math.Round(e.NewValue * 2) / 2;
		if (Math.Abs(value - _store.State.Preamp) < 0.01) return;
		_store.SetPreamp(value);
		SyncControls();
	}

	private void ApplyTone(int[] bands, double[] shape, double value)
	{
		if (_updating) return;
		value = Math.Round(value * 2) / 2;
		var st = _store.State;
		if (Math.Abs(value - st.Bands[bands[0]]) < 0.01) return;
		var gains = (double[])st.Bands.Clone();
		for (var k = 0; k < bands.Length; k++) gains[bands[k]] = Math.Round(value * shape[k] * 2) / 2;
		_store.Apply("কাস্টম", gains, st.Preamp);
		SyncControls();
	}

	private void OnBassChanged(object? sender, ValueChangedEventArgs e) => ApplyTone(new[] { 0, 1, 2, 3 }, new[] { 1, 0.85, 0.6, 0.3 }, e.NewValue);
	private void OnVocalChanged(object? sender, ValueChangedEventArgs e) => ApplyTone(new[] { 5, 4 }, new[] { 1, 0.7 }, e.NewValue);
	private void OnTrebleChanged(object? sender, ValueChangedEventArgs e) => ApplyTone(new[] { 9, 8, 7, 6 }, new[] { 1, 0.85, 0.6, 0.3 }, e.NewValue);

	private void OnResetClicked(object? sender, EventArgs e)
	{
		_store.Apply("ফ্ল্যাট", new double[10], 0);
		SyncControls();
	}

	private void OnSaveClicked(object? sender, EventArgs e)
	{
		var name = NameEntry.Text?.Trim() ?? "";
		if (name.Length == 0)
		{
			Toaster.Show(Loc.T("প্রিসেটের নাম লিখুন"));
			return;
		}
		_store.SaveCustom(name);
		NameEntry.Text = "";
		NameEntry.Unfocus();
		Toaster.Show(Loc.F("“{0}” সেভ হয়েছে", name));
		BuildPresetTiles();
		SyncControls();
	}

	private void OnDeleteClicked(object? sender, EventArgs e)
	{
		_store.DeleteCustom(_store.State.Name);
		BuildPresetTiles();
		SyncControls();
	}

	private async void OnBack(object? sender, EventArgs e)
	{
		try { await Shell.Current.GoToAsync(".."); } catch { }
	}
}
