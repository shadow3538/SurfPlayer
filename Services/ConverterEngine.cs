using Android.Runtime;
using System.Globalization;
using Android.Content;
using Android.Provider;
using Ffmpegkit.Droid;
using SurfPlayer.Models;

namespace SurfPlayer.Services;

public enum ConvertMode { Video = 0, Audio = 1, TrimCopy = 2 }

public record ConvertJob(
	MediaItem Source,
	ConvertMode Mode,
	double StartSec,
	double DurationSec,
	int TargetShortSide,
	bool Portrait,
	int Fps,
	int VideoKbps,
	int AudioKbps,
	bool Mp3,
	string Tag);

public record ConvertOutcome(bool Success, bool Cancelled, string? Error, long OutputBytes, string? DisplayName);

public partial class ConverterEngine
{
	public static ConverterEngine? Instance { get; private set; }

	private volatile bool _cancelRequested;
	private long _lastRaise;
	private int _raisePending;

	private const int Threads = 1;
	private static readonly SemaphoreSlim RunGate = new(1, 1);

	public ConverterEngine()
	{
		Instance = this;
	}

	public bool IsRunning { get; private set; }
	public double Progress { get; private set; }
	public string CurrentName { get; private set; } = "";
	public int BatchIndex { get; private set; }
	public int BatchTotal { get; private set; } = 1;
	public bool CancelRequested => _cancelRequested;

	public event Action? ProgressChanged;

	public void BeginBatch(int total)
	{
		BatchTotal = Math.Max(1, total);
		BatchIndex = 0;
		Progress = 0;
		_cancelRequested = false;
		IsRunning = true;
		ConvertServiceController.Start();
		Raise(true);
	}

	public void EndBatch()
	{
		IsRunning = false;
		Progress = 0;
		CurrentName = "";
		ConvertServiceController.Stop();
		Raise(true);
	}

	private static string WorkDir
	{
		get
		{
			var dir = Path.Combine(FileSystem.CacheDirectory, "convert");
			Directory.CreateDirectory(dir);
			return dir;
		}
	}

	public async Task<ConvertOutcome> RunAsync(ConvertJob job, int index = 0)
	{
		await RunGate.WaitAsync();
		try
		{
		if (_cancelRequested) return new ConvertOutcome(false, true, null, 0, null);

		BatchIndex = index;
		CurrentName = BatchTotal > 1 ? $"({index + 1}/{BatchTotal}) {job.Source.Title}" : job.Source.Title;
		Progress = (double)index / BatchTotal;
		Raise(true);

		var ext = OutputExtension(job);
		var tempFile = Path.Combine(WorkDir, Guid.NewGuid().ToString("N") + ext);

		try
		{
			var input = ResolveInput(job.Source);
			if (input is null)
				return new ConvertOutcome(false, false, Loc.T("Input file not found"), 0, null);

			var totalMs = Math.Max(1000, job.DurationSec * 1000);
			var result = await ExecuteCommandAsync(BuildCommand(job, input, tempFile), totalMs,
				p => SetJobProgress(index, p));

			var (success, cancelled, error) = result;

			if (_cancelRequested || cancelled)
				return new ConvertOutcome(false, true, null, 0, null);

			if (!success || !File.Exists(tempFile) || new FileInfo(tempFile).Length <= 0)
				return new ConvertOutcome(false, false, error ?? Loc.T("Conversion failed or produced an empty file"), 0, null);

			var displayName = SafeName(job.Source.Title) + "_" + job.Tag + ext;
			var length = new FileInfo(tempFile).Length;
			var exported = await ExportAsync(tempFile, displayName, job.Mode == ConvertMode.Audio);
			if (!exported)
				return new ConvertOutcome(false, false, Loc.T("Could not save the file on the device"), 0, null);

			SetJobProgress(index, 1);
			return new ConvertOutcome(true, false, null, length, displayName);
		}
		catch (Exception ex)
		{
			return new ConvertOutcome(false, false, ex.Message, 0, null);
		}
		finally
		{
			try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
		}
		}
		finally
		{
			RunGate.Release();
		}
	}


	private void SetJobProgress(int index, double fraction)
	{
		Progress = Math.Clamp((index + Math.Clamp(fraction, 0, 1)) / BatchTotal, 0, 1);
		Raise(fraction >= 1);
	}

	private async Task<(bool ok, bool cancelled, string? log)> ExecuteCommandAsync(
		string command, double totalMs, Action<double> onProgress)
	{
		var progressFile = Path.Combine(WorkDir, Guid.NewGuid().ToString("N") + ".progress");
		try
		{
			ProtectGcSignal();

			var fullCommand = $"-progress \"{progressFile}\" -stats_period 0.5 " + command;
			var run = Task.Factory.StartNew(() => Execute(fullCommand),
				CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

			while (await Task.WhenAny(run, Task.Delay(500)) != run)
			{
				if (_cancelRequested)
				{
					try { FFmpegKit.Cancel(); } catch { }
					continue;
				}

				var timeMs = ReadProgressMs(progressFile);
				if (timeMs > 0)
					onProgress(Math.Clamp(timeMs / totalMs, 0, 0.99));
			}

			return await run;
		}
		catch (Exception ex)
		{
			return (false, false, ex.Message);
		}
		finally
		{
			try { File.Delete(progressFile); } catch { }
		}
	}

	private static bool _signalProtected;

	private static void ProtectGcSignal()
	{
		if (_signalProtected) return;

		var signalClass = IntPtr.Zero;
		var configClass = IntPtr.Zero;
		var sigxcpu = IntPtr.Zero;
		try
		{
			signalClass = JNIEnv.FindClass("com/arthenica/ffmpegkit/Signal");
			var field = JNIEnv.GetStaticFieldID(signalClass, "SIGXCPU", "Lcom/arthenica/ffmpegkit/Signal;");
			sigxcpu = JNIEnv.GetStaticObjectField(signalClass, field);

			configClass = JNIEnv.FindClass("com/arthenica/ffmpegkit/FFmpegKitConfig");
			var method = JNIEnv.GetStaticMethodID(configClass, "ignoreSignal", "(Lcom/arthenica/ffmpegkit/Signal;)V");
			JNIEnv.CallStaticVoidMethod(configClass, method, new Android.Runtime.JValue(sigxcpu));
			_signalProtected = true;
		}
		finally
		{
			if (sigxcpu != IntPtr.Zero) JNIEnv.DeleteLocalRef(sigxcpu);
			if (signalClass != IntPtr.Zero) JNIEnv.DeleteGlobalRef(signalClass);
			if (configClass != IntPtr.Zero) JNIEnv.DeleteGlobalRef(configClass);
		}
	}

	private static (bool ok, bool cancelled, string? log) Execute(string command)
	{
		using var session = FFmpegKit.Execute(command);
		var rc = session?.ReturnCode;
		var ok = rc is not null && ReturnCode.IsSuccess(rc);
		var cancelled = rc is not null && ReturnCode.IsCancel(rc);
		string? log = null;
		if (!ok && !cancelled)
		{
			try
			{
				var all = session?.AllLogsAsString;
				if (!string.IsNullOrEmpty(all)) log = all.Length > 600 ? all[^600..] : all;
			}
			catch { }
		}
		return (ok, cancelled, log);
	}

	private static double ReadProgressMs(string path)
	{
		try
		{
			using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			stream.Seek(-Math.Min(stream.Length, 1024), SeekOrigin.End);
			using var reader = new StreamReader(stream);
			var lines = reader.ReadToEnd().Split('\n');

			const string key = "out_time_us=";
			for (var i = lines.Length - 2; i >= 0; i--)
			{
				if (lines[i].StartsWith(key, StringComparison.Ordinal) &&
					long.TryParse(lines[i].AsSpan(key.Length).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var us))
					return us / 1000.0;
			}
		}
		catch (IOException) { }
		catch (UnauthorizedAccessException) { }
		return 0;
	}

	public void Cancel()
	{
		_cancelRequested = true;
		try { FFmpegKit.Cancel(); } catch { }
	}

	private void Raise(bool force = false)
	{
		var now = System.Environment.TickCount64;
		if (!force && now - _lastRaise < 350) return;
		_lastRaise = now;
		if (Interlocked.Exchange(ref _raisePending, 1) == 1) return;
		MainThread.BeginInvokeOnMainThread(() =>
		{
			Interlocked.Exchange(ref _raisePending, 0);
			ProgressChanged?.Invoke();
		});
	}

	private static string? ResolveInput(MediaItem item)
	{
		if (!string.IsNullOrEmpty(item.Path) && File.Exists(item.Path))
			return item.Path;

		try
		{
			var collection = (MediaKind)item.Kind == MediaKind.Audio
				? MediaStore.Audio.Media.ExternalContentUri!
				: MediaStore.Video.Media.ExternalContentUri!;
			var uri = ContentUris.WithAppendedId(collection, item.MediaStoreId);
			return FFmpegKitConfig.GetSafParameterForRead(Android.App.Application.Context, uri);
		}
		catch
		{
			return null;
		}
	}

	private static string OutputExtension(ConvertJob job)
	{
		if (job.Mode == ConvertMode.Audio) return job.Mp3 ? ".mp3" : ".m4a";
		if (job.Mode == ConvertMode.TrimCopy)
			return ResolveSourceExtension(job.Source);
		return ".mp4";
	}

	private static string ResolveSourceExtension(MediaItem item)
	{
		var extension = Path.GetExtension(item.Path);
		if (!string.IsNullOrWhiteSpace(extension)) return extension.ToLowerInvariant();

		try
		{
			var uri = ContentUris.WithAppendedId(MediaStore.Video.Media.ExternalContentUri!, item.MediaStoreId);
			using var cursor = Android.App.Application.Context.ContentResolver?.Query(
				uri, new[] { "_display_name" }, null, null, null);
			if (cursor is not null && cursor.MoveToFirst())
			{
				var index = cursor.GetColumnIndex("_display_name");
				if (index >= 0)
				{
					var name = cursor.GetString(index) ?? "";
					extension = Path.GetExtension(name);
					if (!string.IsNullOrWhiteSpace(extension)) return extension.ToLowerInvariant();
				}
			}
		}
		catch { }
		return ".mp4";
	}

	private static string BuildCommand(ConvertJob j, string input, string output)
	{
		var inv = CultureInfo.InvariantCulture;
		var start = Math.Max(0, j.StartSec).ToString("0.###", inv);
		var dur = Math.Max(0.1, j.DurationSec).ToString("0.###", inv);
		var safeInput = input.Replace("\"", "\\\"");
		var safeOutput = output.Replace("\"", "\\\"");
		var head = $"-hide_banner -nostdin -loglevel error -y -threads 1 -filter_threads 1 -ss {start} -i \"{safeInput}\" -t {dur} ";

		if (j.Mode == ConvertMode.TrimCopy)
			return head + $"-map 0:v:0? -map 0:a:0? -c copy -avoid_negative_ts make_zero \"{safeOutput}\"";

		if (j.Mode == ConvertMode.Audio)
		{
			var codec = j.Mp3 ? "-c:a libmp3lame" : "-c:a aac";
			return head + $"-vn -map 0:a:0? {codec} -b:a {j.AudioKbps}k \"{safeOutput}\"";
		}

		var filters = new List<string>();
		if (j.TargetShortSide > 0)
			filters.Add(j.Portrait ? $"scale={j.TargetShortSide}:-2" : $"scale=-2:{j.TargetShortSide}");
		if (j.Fps > 0)
			filters.Add($"fps={j.Fps}");

		var cmd = head + $"-map 0:v:0 -map 0:a:0? -sn -dn -threads {Threads} -filter_threads 1 -filter_complex_threads 1 ";
		if (filters.Count > 0)
			cmd += $"-vf \"{string.Join(",", filters)}\" ";

		var v = Math.Max(64, j.VideoKbps);
		cmd += $"-c:v libx264 -preset superfast -threads {Threads} -b:v {v}k -pix_fmt yuv420p ";

		cmd += j.AudioKbps switch
		{
			-1 => "-an ",
			0 => "-c:a copy ",
			var a => $"-c:a aac -b:a {a}k -ac 2 "
		};

		return cmd + $"-movflags +faststart \"{safeOutput}\"";
	}

	private static Task<bool> ExportAsync(string tempFile, string displayName, bool isAudio)
	{
		return Task.Run(() =>
		{
			Android.Net.Uri? insertedUri = null;
			string? legacyDestination = null;
			try
			{
				var resolver = Android.App.Application.Context.ContentResolver!;
				var mime = MimeFor(displayName);

				if (OperatingSystem.IsAndroidVersionAtLeast(29))
				{
					var values = new ContentValues();
					values.Put("_display_name", displayName);
					values.Put("mime_type", mime);
					values.Put("relative_path", isAudio ? "Music/SurfPlayer/" : "Movies/SurfPlayer/");
					values.Put("is_pending", 1);

					var collection = isAudio
						? MediaStore.Audio.Media.ExternalContentUri!
						: MediaStore.Video.Media.ExternalContentUri!;
					insertedUri = resolver.Insert(collection, values);
					if (insertedUri is null) return false;

					using (var output = resolver.OpenOutputStream(insertedUri) ?? throw new IOException("Unable to open output stream."))
					using (var input = new FileStream(tempFile, FileMode.Open, FileAccess.Read, FileShare.Read, 256 * 1024, FileOptions.SequentialScan))
					{
						input.CopyTo(output, 256 * 1024);
						output.Flush();
					}

					var publish = new ContentValues();
					publish.Put("is_pending", 0);
					if (resolver.Update(insertedUri, publish, null, null) <= 0)
						throw new IOException("Unable to publish converted file.");
				}
				else
				{
					var dir = isAudio ? "/storage/emulated/0/Music/SurfPlayer" : "/storage/emulated/0/Movies/SurfPlayer";
					Directory.CreateDirectory(dir);
					legacyDestination = Path.Combine(dir, displayName);
					File.Copy(tempFile, legacyDestination, true);
					Android.Media.MediaScannerConnection.ScanFile(Android.App.Application.Context, new[] { legacyDestination }, new[] { mime }, null);
				}
				return true;
			}
			catch
			{
				if (insertedUri is not null)
				{
					try { Android.App.Application.Context.ContentResolver?.Delete(insertedUri, null, null); } catch { }
				}
				if (legacyDestination is not null)
				{
					try { if (File.Exists(legacyDestination)) File.Delete(legacyDestination); } catch { }
				}
				return false;
			}
		});
	}

	private static string MimeFor(string name) => Path.GetExtension(name).ToLowerInvariant() switch
	{
		".mp3" => "audio/mpeg",
		".m4a" => "audio/mp4",
		".mkv" => "video/x-matroska",
		".avi" => "video/x-msvideo",
		".webm" => "video/webm",
		".mov" => "video/quicktime",
		".3gp" => "video/3gpp",
		".m4v" => "video/x-m4v",
		".mpeg" or ".mpg" => "video/mpeg",
		".ts" => "video/mp2t",
		".flv" => "video/x-flv",
		".wmv" => "video/x-ms-wmv",
		_ => "video/mp4"
	};

	private static string SafeName(string name)
	{
		foreach (var c in Path.GetInvalidFileNameChars())
			name = name.Replace(c, '_');
		name = name.Trim();
		return name.Length == 0 ? "video" : name;
	}
}
