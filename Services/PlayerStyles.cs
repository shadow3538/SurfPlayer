namespace SurfPlayer.Services;

public record PlayerStyle(int Id, string Name, string Top, string Bottom, string Accent);

public class PlayerStyles
{
	private const string Key = "Audio.PlayerStyle";

	public static readonly PlayerStyle[] All =
	{
		new(0, "Waveform Sphere", "#1D1B36", "#0B0C14", "#A996FF"),
		new(1, "Liquid Morph", "#2E1B24", "#100B0E", "#FF9DAE"),
		new(2, "Aurora Glass", "#0F2A2E", "#08101A", "#6FE3C4"),
		new(3, "DNA Helix", "#0E2230", "#080D14", "#5ED8E0"),
		new(4, "Metronome", "#2A261E", "#100F0C", "#D9B56A"),
		new(5, "Blooming Flower", "#2C1C22", "#0F0B0E", "#FF9C95"),
		new(6, "Transit Map", "#161B24", "#0A0D12", "#A77BFF"),
		new(7, "Water Surface", "#1E5A70", "#082230", "#A6E3F0")
	};

	private readonly SettingsService _settings;

	public PlayerStyles(SettingsService settings) => _settings = settings;

	public int CurrentId
	{
		get => Math.Clamp(_settings.GetInt(Key, 0), 0, All.Length - 1);
		set => _settings.SetInt(Key, value);
	}

	public PlayerStyle Current => All[CurrentId];
}
