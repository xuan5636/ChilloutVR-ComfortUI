using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ComfortUI;

internal static class UiDataJson
{
	internal const int TranslationTextLimit = 48000;

	internal static string Serialize(JToken value)
	{
		if (value == null)
		{
			throw new ArgumentNullException("value");
		}
		using StringWriter stringWriter = new StringWriter(CultureInfo.InvariantCulture);
		using JsonTextWriter jsonTextWriter = new JsonTextWriter(stringWriter)
		{
			Formatting = Formatting.None,
			StringEscapeHandling = StringEscapeHandling.EscapeHtml
		};
		value.WriteTo(jsonTextWriter);
		jsonTextWriter.Flush();
		return stringWriter.ToString();
	}

	internal static JToken FromObject(object value)
	{
		return JToken.FromObject(value, JsonSerializer.Create(new JsonSerializerSettings
		{
			TypeNameHandling = TypeNameHandling.None,
			MaxDepth = 64,
			StringEscapeHandling = StringEscapeHandling.EscapeHtml
		}));
	}

	internal static bool RequestId(string id)
	{
		if (id != null && id.Length <= 64)
		{
			return Regex.IsMatch(id, "\\Acu-[0-9]+-[0-9]+\\z");
		}
		return false;
	}

	internal static string Translation(string id, string language, string[] texts, string error = null)
	{
		if (!RequestId(id) || !LanguageSupport.Supported(language))
		{
			throw new FormatException("Translation identity");
		}
		JObject jObject = new JObject
		{
			["id"] = id,
			["language"] = language
		};
		if (error == null)
		{
			if (texts == null || texts.Length < 1 || texts.Length > 2)
			{
				error = "response";
			}
			else
			{
				foreach (string text in texts)
				{
					if (text == null || text.Length > 48000)
					{
						error = "response";
						break;
					}
				}
			}
		}
		if (error == null)
		{
			jObject["texts"] = new JArray(texts);
		}
		else
		{
			jObject["error"] = Status(error);
		}
		return Serialize(jObject);
	}

	internal static string Status(string code)
	{
		switch (code)
		{
		case "network":
		case "invalid":
		case "timeout":
		case "blocked":
		case "testing":
		case "proxy":
		case "quota":
		case "auth":
		case "busy":
		case "redirect":
		case "response":
		case "restored":
		case "keySaved":
		case "disabled":
		case "serviceConfig":
		case "keySaveFailed":
		case "localPlatform":
		case "localStarting":
		case "missingKey":
		case "keyCleared":
		case "localReady":
		case "localDownloadFailed":
		case "sourceLanguageError":
		case "pendingChat":
		case "testSuccess":
		case "chatEnabled":
		case "localLength":
		case "cacheCleared":
		case "localMissing":
		case "localCancelled":
		case "localIntegrity":
		case "localVerifying":
		case "localCpuFallback":
		case "localGpuDownload":
		case "localStartFailed":
		case "localRunningCpu":
		case "localRunningGpu":
		case "length":
		case "localIdle":
		case "localRuntimeDownload":
		case "localModelDownload":
			return code;
		default:
			return "network";
		}
	}
}
