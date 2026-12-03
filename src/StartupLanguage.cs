using System;
using System.Globalization;
using System.Runtime.InteropServices;

namespace ComfortUI;

internal static class StartupLanguage
{
	[DllImport("kernel32.dll")]
	private static extern ushort GetUserDefaultUILanguage();

	internal static string FromLocale(string locale)
	{
		string[] array = (locale ?? "").Trim().Replace('_', '-').ToLowerInvariant()
			.Split(new char[1] { '-' });
		string text = array[0];
		if (text == "zh")
		{
			if (Array.IndexOf(array, "hant") >= 0)
			{
				return "zh-Hant";
			}
			if (Array.IndexOf(array, "hans") >= 0)
			{
				return "zh";
			}
			if (Array.IndexOf(array, "tw") < 0 && Array.IndexOf(array, "hk") < 0 && Array.IndexOf(array, "mo") < 0)
			{
				return "zh";
			}
			return "zh-Hant";
		}
		if (text == "pt")
		{
			return "pt-BR";
		}
		if (!LanguageSupport.Supported(text))
		{
			return "en";
		}
		return text;
	}

	internal static string Choose(bool hasSavedPreferences, string savedLanguage, Func<string> systemLocale)
	{
		if (hasSavedPreferences)
		{
			return savedLanguage;
		}
		try
		{
			return FromLocale(systemLocale());
		}
		catch
		{
			return "en";
		}
	}

	internal static string SystemLocale()
	{
		if (Environment.OSVersion.Platform == PlatformID.Win32NT)
		{
			try
			{
				return CultureInfo.GetCultureInfo(GetUserDefaultUILanguage()).Name;
			}
			catch (DllNotFoundException)
			{
			}
			catch (EntryPointNotFoundException)
			{
			}
			catch (CultureNotFoundException)
			{
			}
		}
		return CultureInfo.CurrentUICulture.Name;
	}
}
