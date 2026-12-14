using Android.Content;
using Android.Views;
using Microsoft.Maui.Handlers;

namespace SurfPlayer.Controls;

public class GestureSurface : Microsoft.Maui.Controls.View
{
	public event Action? SingleTap;
	public event Action<double>? DoubleTap;
	public event Action? LongPressStart;
	public event Action? LongPressEnd;
	public event Action<bool>? PanStarted;
	public event Action<double, double>? PanDelta;
	public event Action? PanEnded;
	public event Action<double>? Pinch;

	internal void RaiseSingleTap() => SingleTap?.Invoke();
	internal void RaiseDoubleTap(double x) => DoubleTap?.Invoke(x);
	internal void RaiseLongPressStart() => LongPressStart?.Invoke();
	internal void RaiseLongPressEnd() => LongPressEnd?.Invoke();
	internal void RaisePanStarted(bool left) => PanStarted?.Invoke(left);
	internal void RaisePanDelta(double x, double y) => PanDelta?.Invoke(x, y);
	internal void RaisePanEnded() => PanEnded?.Invoke();
	internal void RaisePinch(double s) => Pinch?.Invoke(s);
}

public class GestureSurfaceView : Android.Views.View
{
	private readonly GestureSurface _virtual;
	private readonly GestureDetector _detector;
	private readonly ScaleGestureDetector _scale;
	private bool _scaling;
	private bool _longPressing;
	private bool _panning;

	public GestureSurfaceView(Context context, GestureSurface virtualView) : base(context)
	{
		_virtual = virtualView;
		_detector = new GestureDetector(context, new Listener(this));
		_scale = new ScaleGestureDetector(context, new ScaleListener(this));
	}

	public override bool OnTouchEvent(MotionEvent? e)
	{
		if (e is null) return false;

		_scale.OnTouchEvent(e);
		if (!_scale.IsInProgress)
			_detector.OnTouchEvent(e);

		if (e.ActionMasked is MotionEventActions.Up or MotionEventActions.Cancel)
		{
			if (_longPressing)
			{
				_longPressing = false;
				_virtual.RaiseLongPressEnd();
			}
			if (_panning)
			{
				_panning = false;
				_virtual.RaisePanEnded();
			}
			_scaling = false;
		}
		return true;
	}

	private float Density => Context?.Resources?.DisplayMetrics?.Density ?? 1f;

	private sealed class Listener : GestureDetector.SimpleOnGestureListener
	{
		private readonly GestureSurfaceView _v;
		public Listener(GestureSurfaceView v) => _v = v;

		public override bool OnDown(MotionEvent? e) => true;

		public override bool OnSingleTapConfirmed(MotionEvent? e)
		{
			_v._virtual.RaiseSingleTap();
			return true;
		}

		public override bool OnDoubleTap(MotionEvent? e)
		{
			if (e is not null && _v.Width > 0)
				_v._virtual.RaiseDoubleTap(e.GetX() / _v.Width);
			return true;
		}

		public override void OnLongPress(MotionEvent? e)
		{
			if (_v._scaling || _v._panning) return;
			_v._longPressing = true;
			_v._virtual.RaiseLongPressStart();
		}

		public override bool OnScroll(MotionEvent? e1, MotionEvent? e2, float distanceX, float distanceY)
		{
			if (e1 is null || e2 is null || _v._scaling || _v._longPressing) return false;

			if (!_v._panning)
			{
				_v._panning = true;
				_v._virtual.RaisePanStarted(_v.Width > 0 && e1.GetX() < _v.Width / 2f);
			}

			var d = _v.Density;
			_v._virtual.RaisePanDelta((e2.GetX() - e1.GetX()) / d, (e2.GetY() - e1.GetY()) / d);
			return true;
		}
	}

	private sealed class ScaleListener : ScaleGestureDetector.SimpleOnScaleGestureListener
	{
		private readonly GestureSurfaceView _v;
		public ScaleListener(GestureSurfaceView v) => _v = v;

		public override bool OnScaleBegin(ScaleGestureDetector? detector)
		{
			_v._scaling = true;
			return true;
		}

		public override bool OnScale(ScaleGestureDetector? detector)
		{
			if (detector is not null)
				_v._virtual.RaisePinch(detector.ScaleFactor);
			return true;
		}
	}
}

public class GestureSurfaceHandler : ViewHandler<GestureSurface, GestureSurfaceView>
{
	public static IPropertyMapper<GestureSurface, GestureSurfaceHandler> PropertyMapper =
		new PropertyMapper<GestureSurface, GestureSurfaceHandler>(ViewMapper);

	public GestureSurfaceHandler() : base(PropertyMapper)
	{
	}

	protected override GestureSurfaceView CreatePlatformView() => new GestureSurfaceView(Context, VirtualView);
}
