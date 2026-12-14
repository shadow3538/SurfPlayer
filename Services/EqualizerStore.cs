using System.Text.Json;

namespace SurfPlayer.Services;

public class EqState
{
	public bool Enabled { get; set; }
	public double Preamp { get; set; }
	public double[] Bands { get; set; } = new double[10];
	public string Name { get; set; } = "ফ্ল্যাট";
}

public record CustomPreset(string Name, double Preamp, double[] Bands);

public class EqualizerStore
{
	public static readonly string[] BandLabels = { "31", "62", "125", "250", "500", "1k", "2k", "4k", "8k", "16k" };

	public static readonly (string Name, double[] Gains)[] Presets =
	{
		("ফ্ল্যাট", new double[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }),
		("বাস বুস্ট", new double[] { 6, 5, 4, 2, 0, 0, 0, 0, 0, 0 }),
		("বাস কমান", new double[] { -6, -5, -4, -2, 0, 0, 0, 0, 0, 0 }),
		("ট্রেবল বুস্ট", new double[] { 0, 0, 0, 0, 0, 1, 2, 4, 5, 6 }),
		("ভোকাল", new double[] { -2, -2, -1, 1, 3, 4, 3, 1, -1, -2 }),
		("রক", new double[] { 5, 4, 3, 1, -1, -1, 1, 3, 4, 5 }),
		("পপ", new double[] { -1, 2, 4, 5, 3, 0, -1, -1, -1, -1 }),
		("জ্যাজ", new double[] { 3, 2, 1, 2, -2, -2, 0, 1, 2, 3 }),
		("ক্লাসিক্যাল", new double[] { 4, 3, 2, 2, -1, -1, 0, 2, 3, 4 }),
		("ইলেকট্রনিক", new double[] { 5, 4, 1, 0, -2, 2, 1, 2, 4, 5 }),
		("হিপ-হপ", new double[] { 5, 4, 1, 3, -1, -1, 1, -1, 2, 3 }),
		("ডান্স", new double[] { 6, 4, 2, 0, 0, -2, -3, -3, 0, 0 }),
		("অ্যাকোস্টিক", new double[] { 4, 3, 2, 1, 2, 2, 3, 3, 2, 1 }),
		("লাউডনেস", new double[] { 6, 4, 0, 0, -2, 0, -1, -4, 5, 1 }),
		("ছোট স্পিকার", new double[] { 0, 0, 4, 5, 4, 2, 1, 0, 0, 0 }),
		("লেট নাইট", new double[] { 3, 2, 0, 0, -1, 0, 1, 0, -2, -3 })
	};

	private const string StateKey = "eq_state";
	private const string CustomKey = "eq_custom";

	public EqualizerStore()
	{
		try
		{
			var json = Preferences.Get(StateKey, "");
			if (!string.IsNullOrEmpty(json))
				State = JsonSerializer.Deserialize<EqState>(json) ?? new EqState();
		}
		catch { }
		if (State.Bands.Length != 10) State.Bands = new double[10];

		try
		{
			var json = Preferences.Get(CustomKey, "");
			if (!string.IsNullOrEmpty(json))
				Custom = JsonSerializer.Deserialize<List<CustomPreset>>(json) ?? new List<CustomPreset>();
		}
		catch { }
	}

	public EqState State { get; private set; } = new();
	public List<CustomPreset> Custom { get; private set; } = new();

	public event Action? Changed;

	private void Persist()
	{
		try
		{
			Preferences.Set(StateKey, JsonSerializer.Serialize(State));
			Preferences.Set(CustomKey, JsonSerializer.Serialize(Custom));
		}
		catch { }
		Changed?.Invoke();
	}

	public void SetEnabled(bool on) { State.Enabled = on; Persist(); }
	public void SetPreamp(double db) { State.Preamp = Math.Clamp(db, -20, 20); State.Name = "কাস্টম"; Persist(); }

	public void SetBand(int index, double db)
	{
		if (index < 0 || index >= 10) return;
		State.Bands[index] = Math.Clamp(db, -12, 12);
		State.Name = "কাস্টম";
		Persist();
	}

	public void Apply(string name, double[] gains, double preamp = 0)
	{
		State.Bands = (double[])gains.Clone();
		State.Preamp = preamp;
		State.Name = name;
		State.Enabled = true;
		Persist();
	}

	public void SaveCustom(string name)
	{
		name = name.Trim();
		if (name.Length == 0) return;
		Custom.RemoveAll(c => c.Name == name);
		Custom.Add(new CustomPreset(name, State.Preamp, (double[])State.Bands.Clone()));
		State.Name = name;
		Persist();
	}

	public void DeleteCustom(string name)
	{
		Custom.RemoveAll(c => c.Name == name);
		if (State.Name == name) State.Name = "কাস্টম";
		Persist();
	}
}
