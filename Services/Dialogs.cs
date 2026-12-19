using System.Globalization;
using SurfPlayer.Controls;
using AG = Android.Graphics;
using AGD = Android.Graphics.Drawables;
using AV = Android.Views;
using AW = Android.Widget;

namespace SurfPlayer.Services;

public enum DialogTone { Neutral, Primary, Danger }

/// <summary>One choice in a dialog. <paramref name="Button"/> makes it a compact filled button instead of a card row.</summary>
public sealed record DialogOption(string Label, string? Hint = null, string? Glyph = null,
	DialogTone Tone = DialogTone.Neutral, bool Button = false);

/// <summary>
/// Themed replacement for DisplayAlert / DisplayActionSheet. A floating bottom sheet that follows the
/// app's light/dark theme, uses the app's own icons, and shows a hint under every option.
/// </summary>
public static class Dialogs
{
	private const int Match = -1;
	private const int Wrap = -2;

	private static readonly Dictionary<string, AG.Typeface?> Fonts = new();

	public static async Task<bool> ConfirmAsync(string title, string? message, string confirmText, string cancelText,
		DialogTone tone = DialogTone.Primary, string? glyph = null)
	{
		var options = new[] { new DialogOption(confirmText, null, null, tone, Button: true) };
		return await ChoiceAsync(title, message, options, cancelText, glyph, tone) == 0;
	}

	public static Task InfoAsync(string title, string message, string okText, string? glyph = "info")
	{
		var options = new[] { new DialogOption(okText, null, null, DialogTone.Primary, Button: true) };
		return ChoiceAsync(title, message, options, null, glyph, DialogTone.Primary);
	}

	/// <summary>Returns the index of the chosen option, or -1 when the sheet is cancelled or dismissed.</summary>
	public static async Task<int> ChoiceAsync(string title, string? message, IReadOnlyList<DialogOption> options,
		string? cancelText, string? glyph = null, DialogTone tone = DialogTone.Primary)
	{
		var activity = Platform.CurrentActivity;
		if (activity is null || activity.IsFinishing) return -1;

		var tcs = new TaskCompletionSource<int>();
		MainThread.BeginInvokeOnMainThread(() =>
		{
			try
			{
				Show(activity, title, message, options, cancelText, glyph ?? (tone == DialogTone.Danger ? "delete" : "info"), tone, tcs);
			}
			catch
			{
				tcs.TrySetResult(-1);
			}
		});
		return await tcs.Task;
	}

	private static void Show(Android.App.Activity activity, string title, string? message,
		IReadOnlyList<DialogOption> options, string? cancelText, string glyph, DialogTone headerTone,
		TaskCompletionSource<int> tcs)
	{
		var dark = Microsoft.Maui.Controls.Application.Current?.RequestedTheme == AppTheme.Dark;
		var density = activity.Resources?.DisplayMetrics?.Density ?? 3f;
		int Dp(float v) => (int)Math.Round(v * density);

		var surface = dark ? "#121829" : "#FFFFFF";
		var surface2 = dark ? "#1A2136" : "#EEF0F8";
		var stroke = dark ? "#2A3354" : "#DDE1EE";
		var text = dark ? "#F2F4FA" : "#0E1220";
		var muted = dark ? "#9AA3BC" : "#5F6985";

		string ToneHex(DialogTone t) => t switch
		{
			DialogTone.Danger => "#FF5C7A",
			DialogTone.Primary => dark ? "#9B83FF" : "#6A48F5",
			_ => text
		};

		AG.Color Hex(string hex, int alpha = 255)
		{
			var c = AG.Color.ParseColor(hex);
			return AG.Color.Argb(alpha, c.R, c.G, c.B);
		}

		AGD.GradientDrawable Round(string fill, int fillAlpha, float radiusDp, string? line = null, int lineAlpha = 255)
		{
			var g = new AGD.GradientDrawable();
			g.SetColor(Hex(fill, fillAlpha));
			g.SetCornerRadius(Dp(radiusDp));
			if (line is not null) g.SetStroke(Math.Max(1, Dp(1)), Hex(line, lineAlpha));
			return g;
		}

		AGD.Drawable Ripple(AGD.Drawable content, float radiusDp)
		{
			var mask = Round("#FFFFFF", 255, radiusDp);
			var tint = AG.Color.Argb(dark ? 40 : 28, dark ? 255 : 0, dark ? 255 : 0, dark ? 255 : 0);
			return new AGD.RippleDrawable(Android.Content.Res.ColorStateList.ValueOf(tint), content, mask);
		}

		AW.TextView Txt(string value, float sp, string colorHex, string font, AV.GravityFlags gravity)
		{
			var tv = new AW.TextView(activity) { Text = value };
			tv.SetTextSize(Android.Util.ComplexUnitType.Sp, sp);
			tv.SetTextColor(Hex(colorHex));
			var face = Font(activity, font);
			if (face is not null) tv.SetTypeface(face, AG.TypefaceStyle.Normal);
			tv.Gravity = gravity;
			tv.SetIncludeFontPadding(false);
			return tv;
		}

		AW.FrameLayout Badge(string? name, int sizeDp, int glyphDp, string colorHex, int bgAlpha)
		{
			var frame = new AW.FrameLayout(activity);
			var bg = new AGD.GradientDrawable();
			bg.SetShape(AGD.ShapeType.Oval);
			bg.SetColor(Hex(colorHex, bgAlpha));
			frame.Background = bg;
			frame.LayoutParameters = new AW.LinearLayout.LayoutParams(Dp(sizeDp), Dp(sizeDp));
			if (!string.IsNullOrEmpty(name))
			{
				var icon = new GlyphView(activity, name, Hex(colorHex));
				frame.AddView(icon, new AW.FrameLayout.LayoutParams(Dp(glyphDp), Dp(glyphDp), AV.GravityFlags.Center));
			}
			return frame;
		}

		AW.LinearLayout.LayoutParams Lp(int w, int h, int top = 0, int bottom = 0, float weight = 0f)
		{
			var lp = new AW.LinearLayout.LayoutParams(w, h, weight);
			lp.SetMargins(0, top, 0, bottom);
			return lp;
		}

		var dialog = new Android.App.Dialog(activity);
		dialog.RequestWindowFeature((int)AV.WindowFeatures.NoTitle);
		var result = -1;
		dialog.DismissEvent += (_, _) => tcs.TrySetResult(result);

		void Finish(int index)
		{
			result = index;
			dialog.Dismiss();
		}

		// ---- header -------------------------------------------------------------------------------------------
		var column = new AW.LinearLayout(activity) { Orientation = AW.Orientation.Vertical };
		column.SetPadding(Dp(20), Dp(24), Dp(20), Dp(12));

		var header = new AW.LinearLayout(activity) { Orientation = AW.Orientation.Vertical };
		header.SetGravity(AV.GravityFlags.CenterHorizontal);

		var headBadge = Badge(glyph, 58, 28, ToneHex(headerTone), 34);
		header.AddView(headBadge);

		var titleView = Txt(title, 20f, text, "Inter-Bold.otf", AV.GravityFlags.Center);
		titleView.SetLineSpacing(0f, 1.1f);
		header.AddView(titleView, Lp(Match, Wrap, Dp(14)));

		if (!string.IsNullOrWhiteSpace(message))
		{
			var multiline = message.Contains('\n');
			var body = Txt(message, 14.5f, muted, "Inter-Regular.otf",
				multiline ? AV.GravityFlags.Start : AV.GravityFlags.Center);
			body.SetLineSpacing(0f, 1.2f);
			header.AddView(body, Lp(Match, Wrap, Dp(8)));
		}
		column.AddView(header, Lp(Match, Wrap, 0, Dp(18)));

		// ---- options ------------------------------------------------------------------------------------------
		for (var i = 0; i < options.Count; i++)
		{
			var index = i;
			var option = options[i];
			var accent = ToneHex(option.Tone);
			AV.View row;

			if (option.Button)
			{
				var filled = option.Tone != DialogTone.Neutral;
				var label = Txt(option.Label, 15.5f, filled ? "#FFFFFF" : text, "Inter-Bold.otf", AV.GravityFlags.Center);
				label.SetMinHeight(Dp(54));
				var fill = filled
					? Round(option.Tone == DialogTone.Danger ? "#FF5C7A" : "#7C5CFF", 255, 18)
					: Round(surface2, 255, 18, stroke);
				label.Background = Ripple(fill, 18);
				row = label;
			}
			else
			{
				var line = new AW.LinearLayout(activity) { Orientation = AW.Orientation.Horizontal };
				line.SetGravity(AV.GravityFlags.CenterVertical);
				line.SetPadding(Dp(14), Dp(12), Dp(14), Dp(12));
				line.SetMinimumHeight(Dp(70));

				var tinted = option.Tone != DialogTone.Neutral;
				var fill = tinted
					? Round(accent, dark ? 30 : 22, 18, accent, 120)
					: Round(surface2, 255, 18, stroke);
				line.Background = Ripple(fill, 18);

				var badge = Badge(option.Glyph, 44, 22, accent, tinted ? 40 : 28);
				line.AddView(badge, Lp(Dp(44), Dp(44)));

				var texts = new AW.LinearLayout(activity) { Orientation = AW.Orientation.Vertical };
				var name = Txt(option.Label, 15.5f, tinted ? accent : text, "Inter-SemiBold.otf", AV.GravityFlags.Start);
				texts.AddView(name, Lp(Match, Wrap));
				if (!string.IsNullOrEmpty(option.Hint))
				{
					var hint = Txt(option.Hint, 12.5f, muted, "Inter-Regular.otf", AV.GravityFlags.Start);
					hint.SetLineSpacing(0f, 1.15f);
					texts.AddView(hint, Lp(Match, Wrap, Dp(3)));
				}
				var textLp = Lp(0, Wrap, 0, 0, 1f);
				textLp.SetMargins(Dp(14), 0, Dp(8), 0);
				line.AddView(texts, textLp);

				var chevron = new GlyphView(activity, "chevron", Hex(muted));
				line.AddView(chevron, Lp(Dp(18), Dp(18)));
				row = line;
			}

			row.Clickable = true;
			row.Click += (_, _) => Finish(index);
			column.AddView(row, Lp(Match, Wrap, 0, Dp(10)));
		}

		// ---- cancel -------------------------------------------------------------------------------------------
		if (!string.IsNullOrEmpty(cancelText))
		{
			var cancel = Txt(cancelText, 15f, muted, "Inter-SemiBold.otf", AV.GravityFlags.Center);
			cancel.SetMinHeight(Dp(48));
			cancel.Background = Ripple(Round("#FFFFFF", 0, 16), 16);
			cancel.Clickable = true;
			cancel.Click += (_, _) => Finish(-1);
			column.AddView(cancel, Lp(Match, Wrap, Dp(2), 0));
		}

		// ---- sheet --------------------------------------------------------------------------------------------
		var scroll = new AW.ScrollView(activity) { VerticalScrollBarEnabled = false };
		scroll.Background = Round(surface, 255, 28, stroke);
		scroll.ClipToOutline = true;
		scroll.AddView(column, new AW.FrameLayout.LayoutParams(Match, Wrap));

		var root = new AW.FrameLayout(activity);
		root.SetPadding(Dp(12), Dp(12), Dp(12), Dp(12));
		root.AddView(scroll, new AW.FrameLayout.LayoutParams(Match, Wrap));

		dialog.SetContentView(root);
		dialog.SetCanceledOnTouchOutside(true);
		dialog.SetCancelable(true);

		var window = dialog.Window;
		if (window is not null)
		{
			window.SetBackgroundDrawable(new AGD.ColorDrawable(AG.Color.Transparent));
			window.SetGravity(AV.GravityFlags.Bottom);
			var widthPx = activity.Resources?.DisplayMetrics?.WidthPixels ?? Dp(360);
			window.SetLayout(Math.Min(widthPx, Dp(560)), Wrap);
			window.SetDimAmount(0.62f);
			window.AddFlags(AV.WindowManagerFlags.DimBehind);
		}

		dialog.Show();

		scroll.TranslationY = Dp(40);
		scroll.Alpha = 0f;
		scroll.Animate()?.TranslationY(0f)?.Alpha(1f)?.SetDuration(220)?.Start();
	}

	private static AG.Typeface? Font(Android.Content.Context context, string file)
	{
		if (Fonts.TryGetValue(file, out var cached)) return cached;
		AG.Typeface? face = null;
		try
		{
			face = AG.Typeface.CreateFromAsset(context.Assets, file);
		}
		catch
		{
			// font missing: fall back to the system font
		}
		Fonts[file] = face;
		return face;
	}

	/// <summary>Draws one of the app's own stroke icons (24x24 path data) as a native view.</summary>
	private sealed class GlyphView : AV.View
	{
		private readonly AG.Path? _path;
		private readonly AG.Paint _paint = new(AG.PaintFlags.AntiAlias);

		public GlyphView(Android.Content.Context context, string glyph, AG.Color color) : base(context)
		{
			_paint.Color = color;
			_paint.StrokeWidth = 1.8f;
			_paint.StrokeCap = AG.Paint.Cap.Round;
			_paint.StrokeJoin = AG.Paint.Join.Round;
			_paint.SetStyle(Icons.IsSolid(glyph) ? AG.Paint.Style.FillAndStroke : AG.Paint.Style.Stroke);

			if (Icons.TryGet(glyph, out var data)) _path = Parse(data);
		}

		protected override void OnDraw(AG.Canvas? canvas)
		{
			base.OnDraw(canvas);
			if (canvas is null || _path is null) return;

			var scale = Math.Min(Width, Height) / 24f;
			canvas.Save();
			canvas.Scale(scale, scale);
			canvas.DrawPath(_path, _paint);
			canvas.Restore();
		}

		private static AG.Path? Parse(string data)
		{
			try
			{
				var t = data.Split(' ', StringSplitOptions.RemoveEmptyEntries);
				var path = new AG.Path();
				var i = 0;

				float Next() => float.Parse(t[i++], CultureInfo.InvariantCulture);

				while (i < t.Length)
				{
					switch (t[i++])
					{
						case "M":
						{
							var x = Next(); var y = Next();
							path.MoveTo(x, y);
							break;
						}
						case "L":
						{
							var x = Next(); var y = Next();
							path.LineTo(x, y);
							break;
						}
						case "C":
						{
							var x1 = Next(); var y1 = Next();
							var x2 = Next(); var y2 = Next();
							var x3 = Next(); var y3 = Next();
							path.CubicTo(x1, y1, x2, y2, x3, y3);
							break;
						}
						case "Z":
							path.Close();
							break;
					}
				}
				return path;
			}
			catch
			{
				return null;
			}
		}
	}
}
