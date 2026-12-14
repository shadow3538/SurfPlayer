using System.Text.RegularExpressions;

namespace SurfPlayer.Services;

public static partial class Loc
{
	public static bool IsEnglish => true;

	public static string T(string bn) => IsEnglish && En.TryGetValue(bn, out var en) ? en : bn;

	public static string F(string bn, params object?[] args)
	{
		var format = T(bn);
		if (IsEnglish)
			format = Plural().Replace(format, m =>
			{
				var i = int.Parse(m.Groups[1].Value);
				var one = Convert.ToString(args[i]) == "1";
				return "{" + i + "} " + m.Groups[one ? 2 : 3].Value;
			});
		return string.Format(format, args);
	}

	[GeneratedRegex(@"\{(\d+)\|([^|{}]*)\|([^|{}]*)\}")]
	private static partial Regex Plural();
}
