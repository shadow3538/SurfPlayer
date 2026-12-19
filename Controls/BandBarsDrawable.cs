using Microsoft.Maui.Graphics;

namespace SurfPlayer.Controls;

public class BandBarsDrawable : IDrawable
{
	public static readonly string[] Labels = { "60 Hz", "230 Hz", "910 Hz", "3600 Hz", "14000 Hz" };

	public double[] Gains { get; set; } = new double[5];
	public bool Dimmed { get; set; }
	public int Active { get; set; } = -1;

	private const float TopPad = 34, BottomPad = 34;

	private static float X(RectF r, int i) => r.Width * (i + 0.5f) / Labels.Length;

	public (int Bar, double Db) HitTest(PointF point, RectF r, int lockedBar = -1)
	{
		var bar = lockedBar >= 0 ? lockedBar : Math.Clamp((int)(point.X / r.Width * Labels.Length), 0, Labels.Length - 1);
		var track = r.Height - TopPad - BottomPad;
		var db = (TopPad + track / 2 - point.Y) / (track / 2) * 12;
		return (bar, Math.Clamp(Math.Round(db * 2) / 2, -12, 12));
	}

	public void Draw(ICanvas canvas, RectF r)
	{
		var track = r.Height - TopPad - BottomPad;
		if (track <= 0) return;
		var mid = TopPad + track / 2;
		var color = Dimmed ? Color.FromArgb("#5C6B7A") : Color.FromArgb("#4F9BE8");

		canvas.SaveState();
		canvas.StrokeLineCap = LineCap.Round;
		for (var i = 0; i < Labels.Length; i++)
		{
			var x = X(r, i);
			var y = mid - (float)(Gains[i] / 12.0) * (track / 2);

			canvas.StrokeSize = 3;
			canvas.StrokeColor = Color.FromArgb("#40FFFFFF");
			canvas.DrawLine(x, TopPad, x, TopPad + track);
			canvas.StrokeColor = color.WithAlpha(0.85f);
			canvas.DrawLine(x, mid, x, y);

			canvas.FillColor = color;
			canvas.FillCircle(x, y, i == Active ? 17 : 14);

			canvas.FontColor = Color.FromArgb("#BFFFFFFF");
			canvas.FontSize = 13;
			canvas.DrawString($"{Gains[i]:0.#} dB", x - 40, 2, 80, 24, HorizontalAlignment.Center, VerticalAlignment.Center);
			canvas.FontSize = 12;
			canvas.DrawString(Labels[i], x - 44, r.Height - 28, 88, 24, HorizontalAlignment.Center, VerticalAlignment.Center);
		}
		canvas.RestoreState();
	}
}
