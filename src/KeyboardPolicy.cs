using System;
using System.Collections.Generic;
using System.Text;

namespace ComfortUI;

internal static class KeyboardPolicy
{
	internal const int MaxText = 16000;

	internal static string[] Languages(IEnumerable<string> enabled, string uiLanguage)
	{
		List<string> list = new List<string>();
		if (enabled != null)
		{
			foreach (string item in enabled)
			{
				if (LanguageSupport.Supported(item) && !list.Contains(item))
				{
					list.Add(item);
				}
				if (list.Count == 13)
				{
					break;
				}
			}
		}
		if (list.Count == 0)
		{
			list.Add(LanguageSupport.Supported(uiLanguage) ? uiLanguage : "en");
			if (list[0] != "en")
			{
				list.Add("en");
			}
		}
		return list.ToArray();
	}

	internal static string Initial(string initial, string[] enabled)
	{
		if (Array.IndexOf(enabled, initial) < 0)
		{
			return enabled[0];
		}
		return initial;
	}

	internal static string Clean(string text, int limit, bool multiline)
	{
		limit = ((limit <= 0) ? 16000 : Math.Min(16000, limit));
		StringBuilder stringBuilder = new StringBuilder();
		text = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
		for (int i = 0; i < text.Length; i++)
		{
			if (stringBuilder.Length >= limit)
			{
				break;
			}
			char c = text[i];
			if (char.IsHighSurrogate(c))
			{
				if (i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
				{
					if (stringBuilder.Length + 2 > limit)
					{
						break;
					}
					stringBuilder.Append(c).Append(text[++i]);
				}
			}
			else if (!char.IsLowSurrogate(c) && (c >= ' ' || c == '\n' || c == '\t') && c != '\u007f')
			{
				stringBuilder.Append((!multiline && (c == '\n' || c == '\t')) ? ' ' : c);
			}
		}
		return stringBuilder.ToString();
	}

	internal static bool ValidSession(string session)
	{
		Guid result;
		if (session != null && session.Length == 32)
		{
			return Guid.TryParseExact(session, "N", out result);
		}
		return false;
	}

	internal static bool ValidRectangle(double x, double y, double width, double height)
	{
		if (Finite(x) && Finite(y) && Finite(width) && Finite(height) && x >= 0.0 && y >= 0.0 && width >= 30.0 && height >= 16.0 && x + width <= 16384.0)
		{
			return y + height <= 16384.0;
		}
		return false;
	}

	private static bool Finite(double value)
	{
		if (!double.IsNaN(value))
		{
			return !double.IsInfinity(value);
		}
		return false;
	}
}
