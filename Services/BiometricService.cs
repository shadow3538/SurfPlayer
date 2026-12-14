using Android.Hardware.Biometrics;
using Android.OS;

namespace SurfPlayer.Services;

public static class BiometricService
{
	public static bool IsAvailable
	{
		get
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(28)) return false;
			try
			{
				var pm = Android.App.Application.Context.PackageManager;
				return pm is not null &&
					(pm.HasSystemFeature("android.hardware.fingerprint") ||
					 pm.HasSystemFeature("android.hardware.biometrics.face"));
			}
			catch
			{
				return false;
			}
		}
	}

	public static Task<bool> AuthenticateAsync(string title, string negativeText)
	{
		var tcs = new TaskCompletionSource<bool>();
		if (!OperatingSystem.IsAndroidVersionAtLeast(28))
		{
			tcs.SetResult(false);
			return tcs.Task;
		}

		try
		{
			var ctx = (Android.Content.Context?)Platform.CurrentActivity ?? Android.App.Application.Context;
			var executor = ctx.MainExecutor!;

			var builder = new BiometricPrompt.Builder(ctx);
			builder.SetTitle(title);
			builder.SetNegativeButton(negativeText, executor, new NegativeListener(() => tcs.TrySetResult(false)));
			var prompt = builder.Build();

			prompt.Authenticate(new CancellationSignal(), executor, new Callback(tcs));
		}
		catch
		{
			tcs.TrySetResult(false);
		}
		return tcs.Task;
	}

	private sealed class NegativeListener : Java.Lang.Object, Android.Content.IDialogInterfaceOnClickListener
	{
		private readonly Action _onClick;
		public NegativeListener(Action onClick) => _onClick = onClick;
		public void OnClick(Android.Content.IDialogInterface? dialog, int which) => _onClick();
	}

	private sealed class Callback : BiometricPrompt.AuthenticationCallback
	{
		private readonly TaskCompletionSource<bool> _tcs;
		public Callback(TaskCompletionSource<bool> tcs) => _tcs = tcs;

		public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult? result) =>
			_tcs.TrySetResult(true);

		public override void OnAuthenticationError(BiometricErrorCode errorCode, Java.Lang.ICharSequence? errString) =>
			_tcs.TrySetResult(false);
	}
}
