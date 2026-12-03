using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ComfortUI;

internal sealed class CameraLabels
{
	private readonly Dictionary<string, Dictionary<string, string>> languages;

	private readonly Dictionary<string, string> sources = new Dictionary<string, string>(StringComparer.Ordinal);

	internal CameraLabels(Dictionary<string, string> values)
		: this(new Dictionary<string, Dictionary<string, string>> { ["zh"] = values })
	{
	}

	internal CameraLabels(Dictionary<string, Dictionary<string, string>> values)
	{
		languages = values;
		foreach (Dictionary<string, string> value in languages.Values)
		{
			foreach (KeyValuePair<string, string> item in value)
			{
				sources[Normalize(item.Key)] = item.Key;
			}
		}
		foreach (Dictionary<string, string> value2 in languages.Values)
		{
			foreach (KeyValuePair<string, string> item2 in value2)
			{
				if (!sources.ContainsKey(Normalize(item2.Value)))
				{
					sources[Normalize(item2.Value)] = item2.Key;
				}
			}
		}
	}

	private static string Normalize(string value)
	{
		return Regex.Replace(value ?? "", "\\s+", " ").Trim();
	}

	internal string Source(string text)
	{
		if (!sources.TryGetValue(Normalize(text), out var value))
		{
			return null;
		}
		return value;
	}

	internal string Text(string source, bool chinese)
	{
		return Text(source, chinese ? "zh" : "en");
	}

	internal string Text(string source, string language)
	{
		if (!languages.TryGetValue(language, out var value) || !value.TryGetValue(source, out var value2))
		{
			return source;
		}
		return value2;
	}

	internal string Characters(string language)
	{
		if (!languages.TryGetValue(language, out var value))
		{
			return "";
		}
		return string.Join("", value.Values);
	}
}
