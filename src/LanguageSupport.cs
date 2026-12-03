using System;

namespace ComfortUI;

internal static class LanguageSupport
{
	internal static readonly string[] Codes = new string[13]
	{
		"zh", "en", "ja", "ko", "es", "zh-Hant", "fr", "ru", "pt-BR", "it",
		"id", "pl", "tr"
	};

	internal static bool Supported(string code)
	{
		return Array.IndexOf(Codes, code) >= 0;
	}

	internal static string TranslationTarget(string code)
	{
		switch (code)
		{
		default:
			if (!Supported(code))
			{
				return null;
			}
			return code;
		case "pt-BR":
			return "pt";
		case "zh-Hant":
			return "zh-TW";
		case "zh":
			return "zh-CN";
		}
	}

	internal static string BingTarget(string code)
	{
		switch (code)
		{
		default:
			return code;
		case "pt-BR":
			return "pt";
		case "zh-TW":
			return "zh-Hant";
		case "zh":
		case "zh-CN":
			return "zh-Hans";
		}
	}

	internal static string TranslationName(string code)
	{
		return code switch
		{
			"zh" => "Simplified Chinese", 
			"zh-Hant" => "Traditional Chinese (Taiwan)", 
			"ja" => "Japanese", 
			"ko" => "Korean", 
			"es" => "Spanish", 
			"fr" => "French", 
			"ru" => "Russian", 
			"pt-BR" => "Portuguese (Brazil)", 
			"it" => "Italian", 
			"id" => "Indonesian", 
			"pl" => "Polish", 
			"tr" => "Turkish", 
			_ => "English", 
		};
	}

	internal static string FontFile(string code)
	{
		return code switch
		{
			"ko" => "NotoSansKR.ttf", 
			"ja" => "NotoSansJP.ttf", 
			"zh-Hant" => "NotoSansTC.ttf", 
			"zh" => "NotoSansSC.ttf", 
			_ => "NotoSans.ttf", 
		};
	}

	internal static string[] FontNames(string code)
	{
		return code switch
		{
			"ja" => new string[5] { "Noto Sans JP", "Yu Gothic", "Meiryo", "MS Gothic", "Arial Unicode MS" }, 
			"ko" => new string[4] { "Noto Sans KR", "Malgun Gothic", "Gulim", "Arial Unicode MS" }, 
			"zh-Hant" => new string[5] { "Noto Sans TC", "Microsoft JhengHei", "PMingLiU", "Noto Sans CJK TC", "Arial Unicode MS" }, 
			"zh" => new string[5] { "Noto Sans SC", "Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "Arial Unicode MS" }, 
			_ => new string[3] { "Noto Sans", "Segoe UI", "Arial" }, 
		};
	}

	internal static string FontSample(string code)
	{
		return code switch
		{
			"zh" => "相机", 
			"zh-Hant" => "相機麥克風體驗", 
			"ja" => "写真カメラ", 
			"ko" => "사진카메라", 
			"es" => "Españoláéíóúü¿¡", 
			"fr" => "Françaiséèêàçœ", 
			"ru" => "РусскийКамераЁё", 
			"pt-BR" => "Portuguêsãõáêç", 
			"it" => "Italianoàèéìòù", 
			"pl" => "Polskiąćęłńóśźż", 
			"tr" => "TürkçeİıŞşĞğÇç", 
			_ => "Camera", 
		};
	}
}
