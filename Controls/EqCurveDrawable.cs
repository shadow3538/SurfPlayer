using Microsoft.Maui.Graphics;

namespace SurfPlayer.Controls;

public class EqCurveDrawable : IDrawable
{
	public double[] Gains { get; set; } = new double[10];
	public Color Line { get; set; } = Color.FromArgb("#7C5CFF");
	public bool Detailed { get; set; }
	public bool Dimmed { get; set; }
	public int Active { get; set; } = -1;

	private const float SidePad = 16, TopPad = 30, BottomPad = 26;

	private RectF Plot(RectF r) => Detailed
		? new RectF(SidePad, TopPad, r.Width - SidePad * 2, r.Height - TopPad - BottomPad)
		: new RectF(4, 4, r.Width - 8, r.Height - 8);

	public (int Band, double Db) HitTest(PointF point, RectF r, int lockedBand = -1)
	{
		var p = Plot(r);
		var n = Gains.Length;
		var band = lockedBand >= 0
			? lockedBand
			: Math.Clamp((int)Math.Round((point.X - p.Left) / p.Width * (n - 1)), 0, n - 1);
		var db = (p.Center.Y - point.Y) / (p.Height / 2) * 12;
		return (band, Math.Clamp(Math.Round(db * 2) / 2, -12, 12));
	}

	public void Draw(ICanvas canvas, RectF r)
	{
		var p = Plot(r);
		if (p.Width <= 0 || p.Height <= 0) return;

		var n = Gains.Length;
		var pts = new PointF[n];
		for (var i = 0; i < n; i++)
			pts[i] = new PointF(p.Left + p.Width * i / (n - 1), p.Center.Y - (float)(Gains[i] / 12.0) * (p.Height / 2));

		var color = Dimmed ? Color.FromArgb("#8B94AD") : Line;

		canvas.SaveState();
		canvas.StrokeSize = 1;
		canvas.StrokeColor = Color.FromArgb("#30888888");
		canvas.DrawLine(p.Left, p.Center.Y, p.Right, p.Center.Y);
		if (Detailed)
		{
			foreach (var pt in pts) canvas.DrawLine(pt.X, p.Top, pt.X, p.Bottom);
		}

		var line = new PathF();
		line.MoveTo(pts[0]);
		for (var i = 0; i < n - 1; i++)
		{
			PointF p0 = pts[Math.Max(i - 1, 0)], p1 = pts[i], p2 = pts[i + 1], p3 = pts[Math.Min(i + 2, n - 1)];
			line.CurveTo(
				new PointF(p1.X + (p2.X - p0.X) / 6, p1.Y + (p2.Y - p0.Y) / 6),
				new PointF(p2.X - (p3.X - p1.X) / 6, p2.Y - (p3.Y - p1.Y) / 6),
				p2);
		}

		var area = new PathF(line);
		area.LineTo(pts[n - 1].X, p.Bottom);
		area.LineTo(pts[0].X, p.Bottom);
		area.Close();
		canvas.FillColor = color.WithAlpha(0.16f);
		canvas.FillPath(area);

		canvas.StrokeColor = color;
		canvas.StrokeSize = Detailed ? 3.5f : 2;
		canvas.StrokeLineCap = LineCap.Round;
		canvas.StrokeLineJoin = LineJoin.Round;
		canvas.DrawPath(line);

		if (Detailed)
		{
			for (var i = 0; i < n; i++)
			{
				var radius = i == Active ? 12f : 8f;
				canvas.FillColor = color.WithAlpha(0.3f);
				canvas.FillCircle(pts[i].X, pts[i].Y, radius + 3);
				canvas.FillColor = Colors.White;
				canvas.FillCircle(pts[i].X, pts[i].Y, radius);
				canvas.FillColor = color;
				canvas.FillCircle(pts[i].X, pts[i].Y, radius * 0.5f);

				canvas.FontColor = i == Active ? color : Color.FromArgb("#8B94AD");
				canvas.FontSize = i == Active ? 13 : 10;
				canvas.DrawString($"{Gains[i]:+0.#;-0.#;0}", pts[i].X - 18, 2, 36, 18, HorizontalAlignment.Center, VerticalAlignment.Center);
				canvas.FontSize = 10;
				canvas.DrawString(Services.EqualizerStore.BandLabels[i], pts[i].X - 18, r.Height - 18, 36, 16, HorizontalAlignment.Center, VerticalAlignment.Center);
			}
		}
		canvas.RestoreState();
	}
}
