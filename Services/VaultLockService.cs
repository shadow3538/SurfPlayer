using System.Security.Cryptography;

namespace SurfPlayer.Services;

public class VaultLockService
{
	private const string PinKey = "vault_pin_hash";
	private const string SaltKey = "vault_pin_salt";
	private const int MaxFails = 5;

	private int _fails;

	public bool IsUnlocked { get; private set; }

	public bool BiometricEnabled
	{
		get => Preferences.Get("vault_bio", false);
		set => Preferences.Set("vault_bio", value);
	}

	public async Task<bool> IsSetupAsync()
	{
		try
		{
			return !string.IsNullOrEmpty(await SecureStorage.Default.GetAsync(PinKey));
		}
		catch
		{
			return false;
		}
	}

	public async Task SetPinAsync(string pin)
	{
		var salt = RandomNumberGenerator.GetBytes(16);
		var hash = Hash(pin, salt);
		await SecureStorage.Default.SetAsync(SaltKey, Convert.ToBase64String(salt));
		await SecureStorage.Default.SetAsync(PinKey, Convert.ToBase64String(hash));
		IsUnlocked = true;
		_fails = 0;
	}

	public async Task<bool> VerifyAsync(string pin)
	{
		try
		{
			var saltText = await SecureStorage.Default.GetAsync(SaltKey);
			var hashText = await SecureStorage.Default.GetAsync(PinKey);
			if (string.IsNullOrEmpty(saltText) || string.IsNullOrEmpty(hashText)) return false;

			var expected = Convert.FromBase64String(hashText);
			var actual = Hash(pin, Convert.FromBase64String(saltText));
			return CryptographicOperations.FixedTimeEquals(expected, actual);
		}
		catch
		{
			return false;
		}
	}

	public void MarkUnlocked()
	{
		IsUnlocked = true;
		_fails = 0;
	}

	public void Lock() => IsUnlocked = false;

	public void RegisterFail()
	{
		_fails++;
		if (_fails >= MaxFails)
		{
			_fails = 0;
			Preferences.Set("vault_lock_until", DateTime.UtcNow.AddSeconds(30).Ticks);
		}
	}

	public int FailsLeft => MaxFails - _fails;

	public TimeSpan RemainingLock()
	{
		var ticks = Preferences.Get("vault_lock_until", 0L);
		var until = new DateTime(ticks, DateTimeKind.Utc);
		var left = until - DateTime.UtcNow;
		return left > TimeSpan.Zero ? left : TimeSpan.Zero;
	}

	private static byte[] Hash(string pin, byte[] salt) =>
		Rfc2898DeriveBytes.Pbkdf2(pin, salt, 120_000, HashAlgorithmName.SHA256, 32);
}
