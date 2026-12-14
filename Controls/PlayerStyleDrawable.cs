using Microsoft.Maui.Graphics;

namespace SurfPlayer.Controls;

public class PlayerStyleDrawable : IDrawable
{
	public int Style { get; set; }
	public float Time { get; set; } = 1.3f;
	public float Progress { get; set; } = 0.4f;
	public bool Playing { get; set; } = true;

	private const float Tau = MathF.PI * 2;

	public void Draw(ICanvas c, RectF r)
	{
		float w = r.Width, h = r.Height;
		if (w <= 0 || h <= 0) return;

		c.SaveState();
		c.StrokeLineCap = LineCap.Round;
		c.StrokeLineJoin = LineJoin.Round;
		var s = Math.Min(w, h);
		switch (Style)
		{
			case 0: Sphere(c, w, h, s); break;
			case 1: Liquid(c, w, h, s); break;
			case 2: Aurora(c, w, h, s); break;
			case 3: Helix(c, w, h, s); break;
			case 4: Metronome(c, w, h, s); break;
			case 5: Flower(c, w, h, s); break;
			case 6: Transit(c, w, h, s); break;
			default: Water(c, w, h, s); break;
		}
		c.RestoreState();
	}

	private static Color Hex(string v) => Color.FromArgb(v);
	private static float Frac(float v) => v - MathF.Floor(v);

	private static void Radial(ICanvas c, float x, float y, float radius, Color inner, Color outer)
	{
		var box = new RectF(x - radius, y - radius, radius * 2, radius * 2);
		c.SaveState();
		c.SetFillPaint(new RadialGradientPaint { StartColor = inner, EndColor = outer, Center = new Point(0.5, 0.5), Radius = 0.5 }, box);
		c.FillEllipse(box);
		c.RestoreState();
	}

	private static void GradientPath(ICanvas c, PathF path, RectF box, Color from, Color to)
	{
		c.SaveState();
		c.SetFillPaint(new LinearGradientPaint { StartColor = from, EndColor = to, StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) }, box);
		c.FillPath(path);
		c.RestoreState();
	}

	private void Waves(ICanvas c, float w, float cy, float amp, Color color, int lines)
	{
		c.StrokeSize = 1.2f;
		for (var i = 0; i < lines; i++)
		{
			var path = new PathF();
			for (var k = 0; k <= 90; k++)
			{
				var u = k / 90f;
				var env = MathF.Exp(-MathF.Pow((u - 0.5f) / 0.27f, 2));
				var y = cy + MathF.Sin(u * (26 + i * 3) + Time * (2.2f + i * 0.35f) + i) * amp * env * (1 - i * 0.11f);
				if (k == 0) path.MoveTo(u * w, y); else path.LineTo(u * w, y);
			}
			c.StrokeColor = color.WithAlpha(0.7f - i * 0.09f);
			c.DrawPath(path);
		}
	}

	private void Sphere(ICanvas c, float w, float h, float s)
	{
		float cx = w / 2, cy = h / 2, rad = s * 0.27f * (1 + 0.035f * MathF.Sin(Time * 3));
		Radial(c, cx, cy, rad * 1.8f, Hex("#557C6BFF"), Hex("#007C6BFF"));
		Radial(c, cx, cy, rad, Hex("#40FFFFFF"), Hex("#B36F5CE0"));
		Waves(c, w, cy, s * 0.14f, Hex("#C9BCFF"), 6);

		c.StrokeColor = Hex("#66FFFFFF");
		c.StrokeSize = 2;
		c.DrawCircle(cx, cy, rad);
		c.FillColor = Hex("#80FFFFFF");
		c.FillEllipse(cx - rad * 0.55f, cy - rad * 0.68f, rad * 0.5f, rad * 0.26f);

		var ring = rad * 1.3f;
		c.StrokeSize = 4;
		c.StrokeColor = Hex("#26FFFFFF");
		c.DrawCircle(cx, cy, ring);
		c.StrokeColor = Hex("#B9A8FF");
		if (Progress > 0.002f)
			c.DrawArc(cx - ring, cy - ring, ring * 2, ring * 2, 90, 90 - 360 * Math.Min(Progress, 0.999f), true, false);
	}

	private void Liquid(ICanvas c, float w, float h, float s)
	{
		float cx = w / 2, cy = h / 2, rad = s * 0.29f;
		Waves(c, w, cy, s * 0.11f, Hex("#FF9DAE"), 5);
		Radial(c, cx, cy, rad * 1.9f, Hex("#55FF7E95"), Hex("#00FF7E95"));

		var path = new PathF();
		for (var k = 0; k < 72; k++)
		{
			var a = Tau * k / 72;
			var rr = rad * (1 + 0.15f * MathF.Sin(3 * a + Time * 1.6f) + 0.09f * MathF.Sin(5 * a - Time * 1.1f) + 0.06f * MathF.Sin(2 * a + Time * 2.3f));
			float x = cx + rr * MathF.Cos(a), y = cy + rr * MathF.Sin(a);
			if (k == 0) path.MoveTo(x, y); else path.LineTo(x, y);
		}
		path.Close();
		GradientPath(c, path, new RectF(cx - rad, cy - rad, rad * 2, rad * 2), Hex("#FFFFD7DC"), Hex("#FFE0607E"));
		c.StrokeColor = Hex("#99FFFFFF");
		c.StrokeSize = 2;
		c.DrawPath(path);
		c.FillColor = Hex("#99FFFFFF");
		c.FillEllipse(cx - rad * 0.5f, cy - rad * 0.55f, rad * 0.42f, rad * 0.2f);

		for (var i = 0; i < 4; i++)
		{
			var a = i * 1.7f + Time * (0.35f + i * 0.08f);
			var dist = rad * (1.42f + 0.1f * MathF.Sin(Time * 2 + i));
			Radial(c, cx + dist * MathF.Cos(a), cy + dist * MathF.Sin(a) * 0.8f, s * (0.022f + i * 0.007f), Hex("#FFFFD0D8"), Hex("#CCE0607E"));
		}
	}

	private void Aurora(ICanvas c, float w, float h, float s)
	{
		string[] colors = { "#6FE3C4", "#9F7BFF", "#5AC8FA", "#C78BFF" };
		for (var i = 0; i < 4; i++)
		{
			var top = new PathF();
			var bottom = new List<PointF>();
			for (var k = 0; k <= 50; k++)
			{
				var u = k / 50f;
				var y = h * (0.36f + i * 0.09f) + MathF.Sin(u * 5.5f + Time * (0.7f + i * 0.17f) + i * 1.9f) * h * 0.11f;
				var thick = h * (0.07f + 0.06f * (1 + MathF.Sin(u * 7 - Time * 0.9f + i)));
				if (k == 0) top.MoveTo(0, y); else top.LineTo(u * w, y);
				bottom.Add(new PointF(u * w, y + thick));
			}
			c.StrokeColor = Hex(colors[i]).WithAlpha(0.75f);
			c.StrokeSize = 1.5f;
			c.DrawPath(top);
			for (var k = bottom.Count - 1; k >= 0; k--) top.LineTo(bottom[k]);
			top.Close();
			GradientPath(c, top, new RectF(0, 0, w, h), Hex(colors[i]).WithAlpha(0.42f), Hex(colors[(i + 1) % 4]).WithAlpha(0.14f));
		}

		for (var i = 0; i < 28; i++)
		{
			c.FillColor = Colors.White.WithAlpha(0.2f + 0.6f * MathF.Abs(MathF.Sin(Time * 1.3f + i)));
			c.FillCircle(Frac(i * 0.618f) * w, Frac(i * 0.377f + 0.1f) * h * 0.9f, s * (0.004f + 0.003f * (i % 3)));
		}
	}

	private void Helix(ICanvas c, float w, float h, float s)
	{
		Waves(c, w, h / 2, s * 0.13f, Hex("#5ED8E0"), 3);

		PointF from = new(w / 2 - s * 0.34f, h / 2 + s * 0.40f), to = new(w / 2 + s * 0.34f, h / 2 - s * 0.40f);
		float dx = to.X - from.X, dy = to.Y - from.Y, len = MathF.Sqrt(dx * dx + dy * dy);
		float nx = -dy / len, ny = dx / len;
		var a = new PathF();
		var b = new PathF();
		const int n = 34;
		for (var i = 0; i <= n; i++)
		{
			var u = i / (float)n;
			var phase = u * Tau * 1.8f + Time * 1.5f;
			var off = MathF.Sin(phase) * s * 0.15f;
			float x = from.X + dx * u, y = from.Y + dy * u;
			PointF p = new(x + nx * off, y + ny * off), q = new(x - nx * off, y - ny * off);
			if (i == 0) { a.MoveTo(p); b.MoveTo(q); } else { a.LineTo(p); b.LineTo(q); }
			if (i % 2 != 0) continue;
			c.StrokeSize = 3;
			c.StrokeColor = Hex("#807FA8FF");
			c.DrawLine(p, q);
			var depth = MathF.Cos(phase);
			c.FillColor = Hex("#9AF4F4");
			c.FillCircle(p.X, p.Y, s * (0.016f + 0.007f * depth));
			c.FillColor = Hex("#B59CFF");
			c.FillCircle(q.X, q.Y, s * (0.016f - 0.007f * depth));
		}
		c.StrokeSize = 4;
		c.StrokeColor = Hex("#5ED8E0");
		c.DrawPath(a);
		c.StrokeColor = Hex("#9C86FF");
		c.DrawPath(b);
	}

	private void Metronome(ICanvas c, float w, float h, float s)
	{
		float pw = Math.Min(w * 0.96f, s * 1.25f), ph = pw * 0.76f;
		if (ph > h * 0.96f) { ph = h * 0.96f; pw = ph / 0.76f; }
		float x = (w - pw) / 2, y = (h - ph) / 2, cx = w / 2;

		c.FillColor = Hex("#B89A5C");
		c.FillRoundedRectangle(x, y, pw, ph, pw * 0.06f);
		c.FillColor = Hex("#F3ECD9");
		c.FillRoundedRectangle(x + 4, y + 4, pw - 8, ph - 8, pw * 0.05f);

		float px = cx, py = y + ph * 0.72f, arm = ph * 0.6f;
		c.StrokeColor = Hex("#8A7A57");
		for (var i = -10; i <= 10; i++)
		{
			var a = i * 4.2f * MathF.PI / 180;
			var inner = arm * (i % 5 == 0 ? 0.9f : 0.96f);
			c.StrokeSize = i % 5 == 0 ? 2 : 1;
			c.DrawLine(px + MathF.Sin(a) * inner, py - MathF.Cos(a) * inner, px + MathF.Sin(a) * arm * 1.04f, py - MathF.Cos(a) * arm * 1.04f);
		}

		var swing = MathF.Sin(Time * 3.2f) * 34 * MathF.PI / 180;
		float tx = px + MathF.Sin(swing) * arm, ty = py - MathF.Cos(swing) * arm;
		c.StrokeColor = Hex("#9C7B36");
		c.StrokeSize = s * 0.02f;
		c.DrawLine(px, py, tx, ty);
		float bx = px + MathF.Sin(swing) * arm * 0.72f, by = py - MathF.Cos(swing) * arm * 0.72f;
		Radial(c, bx, by, s * 0.05f, Hex("#FFF1CE"), Hex("#A98236"));
		Radial(c, px, py, s * 0.035f, Hex("#FFF1CE"), Hex("#8E6B28"));

		for (var i = 0; i < 2; i++)
		{
			float kx = x + pw * (i == 0 ? 0.14f : 0.86f), ky = y + ph * 0.85f, kr = s * 0.055f;
			Radial(c, kx, ky, kr, Hex("#FFF1CE"), Hex("#A98236"));
			var ka = (i == 0 ? 0.25f : Progress) * 4.7f - 2.35f;
			c.StrokeColor = Hex("#5A451B");
			c.StrokeSize = 2.5f;
			c.DrawLine(kx, ky, kx + MathF.Sin(ka) * kr * 0.8f, ky - MathF.Cos(ka) * kr * 0.8f);
		}
	}

	private void Flower(ICanvas c, float w, float h, float s)
	{
		float cx = w / 2, cy = h / 2, breathe = 1 + 0.045f * MathF.Sin(Time * 2.4f);
		Radial(c, cx, cy, s * 0.5f, Hex("#66FF8F8A"), Hex("#00FF8F8A"));
		Petals(c, cx, cy, s * 0.46f * breathe, Time * 0.12f, Hex("#99FFD3CC"), Hex("#66E86C73"));
		Petals(c, cx, cy, s * 0.34f * (2 - breathe), MathF.PI / 8 - Time * 0.08f, Hex("#E6FFE1DA"), Hex("#CCF07C82"));
		Radial(c, cx, cy, s * 0.12f, Hex("#FFFFD9D2"), Hex("#FFE8737B"));

		var g = s * 0.04f;
		c.FillColor = Colors.White;
		if (Playing)
		{
			c.FillRoundedRectangle(cx - g, cy - g, g * 0.65f, g * 2, 2);
			c.FillRoundedRectangle(cx + g * 0.35f, cy - g, g * 0.65f, g * 2, 2);
		}
		else
		{
			var tri = new PathF();
			tri.MoveTo(cx - g * 0.6f, cy - g); tri.LineTo(cx + g, cy); tri.LineTo(cx - g * 0.6f, cy + g); tri.Close();
			c.FillPath(tri);
		}
	}

	private static void Petals(ICanvas c, float cx, float cy, float len, float turn, Color tip, Color root)
	{
		for (var i = 0; i < 8; i++)
		{
			var a = turn + Tau * i / 8;
			PointF At(float angle, float d) => new(cx + MathF.Cos(angle) * d, cy + MathF.Sin(angle) * d);
			var p = new PathF();
			p.MoveTo(cx, cy);
			p.CurveTo(At(a - 0.62f, len * 0.75f), At(a - 0.28f, len * 0.98f), At(a, len));
			p.CurveTo(At(a + 0.28f, len * 0.98f), At(a + 0.62f, len * 0.75f), new PointF(cx, cy));
			p.Close();
			GradientPath(c, p, new RectF(cx - len, cy - len, len * 2, len * 2), tip, root);
			c.StrokeColor = tip;
			c.StrokeSize = 1;
			c.DrawPath(p);
		}
	}

	private void Transit(ICanvas c, float w, float h, float s)
	{
		PointF P(float x, float y) => new(x * w, y * h);

		var cyan = new[] { P(0.04f, 0.22f), P(0.30f, 0.22f), P(0.50f, 0.45f), P(0.62f, 0.60f), P(0.96f, 0.60f) };
		var orange = new[] { P(0.04f, 0.68f), P(0.14f, 0.68f), P(0.32f, 0.45f), P(0.74f, 0.45f), P(0.96f, 0.18f) };
		var purple = new[] { P(0.73f, 0.04f), P(0.73f, 0.22f), P(0.50f, 0.45f), P(0.30f, 0.68f), P(0.30f, 0.86f) };
		Route(c, cyan, Hex("#3FB8D8"), 0.00f, s);
		Route(c, orange, Hex("#F0954A"), 0.33f, s);
		Route(c, purple, Hex("#9B6CF0"), 0.66f, s);

		c.FillColor = Colors.White;
		c.FillRoundedRectangle(w * 0.5f - s * 0.022f, h * 0.45f - s * 0.04f, s * 0.044f, s * 0.08f, s * 0.022f);

		float y = h * 0.86f, start = w * 0.08f, end = w * 0.92f, at = start + (end - start) * Progress;
		c.StrokeSize = 5;
		c.StrokeColor = Hex("#33FFFFFF");
		c.DrawLine(start, y, end, y);
		c.StrokeColor = Hex("#3FB8D8");
		c.DrawLine(start, y, at, y);

		float tw = s * 0.17f, th = s * 0.07f, bob = Playing ? MathF.Sin(Time * 14) * 0.8f : 0;
		c.FillColor = Hex("#F0954A");
		c.FillRoundedRectangle(at - tw / 2, y - th - 3 + bob, tw * 0.48f, th, th * 0.3f);
		c.FillColor = Hex("#EAF2FF");
		c.FillRoundedRectangle(at + tw * 0.02f, y - th - 3 + bob, tw * 0.48f, th, th * 0.45f);
		c.FillColor = Hex("#223047");
		for (var i = 0; i < 4; i++)
			c.FillRectangle(at - tw * 0.43f + i * tw * 0.24f, y - th * 0.8f - 3 + bob, tw * 0.13f, th * 0.32f);
	}

	private void Route(ICanvas c, PointF[] pts, Color color, float offset, float s)
	{
		var path = new PathF();
		path.MoveTo(pts[0]);
		for (var i = 1; i < pts.Length; i++) path.LineTo(pts[i]);
		c.StrokeColor = color;
		c.StrokeSize = s * 0.018f;
		c.DrawPath(path);

		foreach (var p in pts)
		{
			c.FillColor = Colors.White;
			c.FillCircle(p.X, p.Y, s * 0.022f);
			c.FillColor = color;
			c.FillCircle(p.X, p.Y, s * 0.011f);
		}

		var pos = Frac(Time * 0.22f + offset) * (pts.Length - 1);
		var seg = Math.Min((int)pos, pts.Length - 2);
		var u = pos - seg;
		float x = pts[seg].X + (pts[seg + 1].X - pts[seg].X) * u, y = pts[seg].Y + (pts[seg + 1].Y - pts[seg].Y) * u;
		Radial(c, x, y, s * 0.05f, color.WithAlpha(0.95f), color.WithAlpha(0));
	}

	private void Water(ICanvas c, float w, float h, float s)
	{
		float cx = w / 2, cy = h * 0.52f;
		Radial(c, cx, cy, s * 0.55f, Hex("#66A6E3F0"), Hex("#00A6E3F0"));

		for (var i = 0; i < 6; i++)
		{
			var phase = Frac(Time * 0.28f + i / 6f);
			var rx = s * 0.04f + phase * w * 0.46f;
			var ry = rx * 0.32f;
			c.StrokeSize = 3.5f * (1 - phase) + 0.5f;
			c.StrokeColor = Hex("#052532").WithAlpha(0.5f * (1 - phase));
			c.DrawEllipse(cx - rx, cy - ry + 3, rx * 2, ry * 2);
			c.StrokeColor = Hex("#E4FBFF").WithAlpha(0.85f * (1 - phase));
			c.DrawEllipse(cx - rx, cy - ry, rx * 2, ry * 2);
		}

		var fall = Frac(Time * 0.75f);
		var dy = h * 0.06f + (cy - h * 0.06f) * fall * fall;
		Radial(c, cx, dy, s * 0.028f, Hex("#FFFFFFFF"), Hex("#CC7CC4D8"));
		c.FillColor = Hex("#B3E4FBFF");
		c.FillEllipse(cx - s * 0.02f, cy - s * 0.035f * (1 - fall), s * 0.04f, s * 0.07f * (1 - fall));

		c.StrokeSize = 2;
		c.StrokeColor = Hex("#80CDEFF7");
		for (var i = 0; i < 48; i++)
		{
			var x = w * 0.06f + w * 0.88f * i / 47;
			var amp = s * 0.035f * (0.25f + MathF.Abs(MathF.Sin(i * 0.7f + Time * 3) * MathF.Sin(i * 0.23f - Time)));
			c.DrawLine(x, h * 0.92f - amp, x, h * 0.92f + amp);
		}
	}
}
