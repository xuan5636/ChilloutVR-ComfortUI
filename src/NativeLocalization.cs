using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using ABI_RC.Core.InteractionSystem;
using ABI_RC.Core.UI;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace ComfortUI;

internal static class NativeLocalization
{
	private static JObject packs;

	private static Func<string> language;

	private static readonly List<KeyValuePair<string, Regex>> patterns = new List<KeyValuePair<string, Regex>>();

	internal static void Install(HarmonyLib.Harmony harmony, string json, Func<string> currentLanguage)
	{
		packs = JObject.Parse(json);
		language = currentLanguage;
		foreach (JProperty item in ((JObject)packs["zh"]["system"]).Properties())
		{
			if (item.Name.Contains("{value}"))
			{
				patterns.Add(new KeyValuePair<string, Regex>(item.Name, new Regex("^" + Regex.Escape(item.Name).Replace("\\{value}", "(.+?)") + "$")));
			}
		}
		Type[] array = new Type[2]
		{
			typeof(CohtmlHud),
			typeof(ViewManager)
		};
		foreach (Type type in array)
		{
			MethodInfo[] methods = type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			foreach (MethodInfo methodInfo in methods)
			{
				bool num;
				if (!(type == typeof(CohtmlHud)))
				{
					if (methodInfo.Name == "TriggerAlert")
					{
						goto IL_0143;
					}
					num = methodInfo.Name == "TriggerPushNotification";
				}
				else
				{
					num = methodInfo.Name.StartsWith("ViewDropText", StringComparison.Ordinal);
				}
				if (!num)
				{
					continue;
				}
				goto IL_0143;
				IL_0143:
				if (methodInfo.GetParameters().Length != 0)
				{
					harmony.Patch(methodInfo, new HarmonyMethod(typeof(NativeLocalization), "BeforeMessage"));
				}
			}
		}
	}

	internal static string Text(string input, string code)
	{
		if (input == null || code == "en" || packs == null)
		{
			return input;
		}
		JToken jToken = packs[code]?["system"];
		JToken jToken2 = jToken?[input];
		if (jToken2 != null)
		{
			return (string?)jToken2;
		}
		foreach (KeyValuePair<string, Regex> pattern in patterns)
		{
			Match match = pattern.Value.Match(input);
			JToken jToken3 = jToken?[pattern.Key];
			if (match.Success && jToken3 != null)
			{
				return ((string?)jToken3).Replace("{value}", match.Groups[1].Value);
			}
		}
		return input;
	}

	internal static string Label(string key, string code)
	{
		return ((string?)packs?[code]?["labels"]?[key]) ?? key;
	}

	private static void BeforeMessage(object[] __args)
	{
		string code = language();
		for (int i = 0; i < Math.Min(3, __args.Length); i++)
		{
			if (__args[i] is string)
			{
				__args[i] = Text((string)__args[i], code);
			}
		}
	}
}
