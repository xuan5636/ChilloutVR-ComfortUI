using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ComfortUI;

internal sealed class KeyboardVocabulary
{
	internal const int WordLimit = 512;

	internal const int WordLengthLimit = 40;

	private const int FileLimit = 131072;

	private const int TextLimit = 16000;

	private readonly string path;

	private readonly Dictionary<string, List<string>> words = new Dictionary<string, List<string>>(StringComparer.Ordinal);

	private bool dirty;

	private DateTime saveAfter;

	private static readonly string[] LanguageSupportCodes = new string[13]
	{
		"zh", "en", "ja", "ko", "es", "zh-Hant", "fr", "ru", "pt-BR", "it",
		"id", "pl", "tr"
	};

	internal int Revision { get; private set; } = 1;

	internal int Count
	{
		get
		{
			int num = 0;
			foreach (List<string> value in words.Values)
			{
				num += value.Count;
			}
			return num;
		}
	}

	internal KeyboardVocabulary(string filePath)
	{
		if (string.IsNullOrWhiteSpace(filePath))
		{
			throw new ArgumentException("Vocabulary path");
		}
		path = Path.GetFullPath(filePath);
		Load();
	}

	internal bool Learn(string language, string text, bool sensitive)
	{
		if (sensitive || !LanguageSupport.Supported(language) || string.IsNullOrEmpty(text) || text.Length > 16000)
		{
			return false;
		}
		bool flag = false;
		int num = 0;
		int num2 = 0;
		for (int i = 0; i <= text.Length; i++)
		{
			if (num2 >= 64)
			{
				break;
			}
			if (i < text.Length && !char.IsWhiteSpace(text[i]))
			{
				continue;
			}
			if (i > num)
			{
				num2++;
				string token = text.Substring(num, i - num).Trim('.', ',', '!', '?', ';', ':', '"', '\'', '(', ')', '[', ']', '{', '}', '。', '，', '！', '？', '；', '：', '“', '”', '「', '」', '、');
				if (ValidWord(token))
				{
					token = token.Normalize(NormalizationForm.FormC);
					if (!words.TryGetValue(language, out var value))
					{
						words.Add(language, value = new List<string>());
					}
					int num3 = value.FindIndex((string w) => string.Equals(w, token, StringComparison.OrdinalIgnoreCase));
					if (num3 != 0)
					{
						if (num3 >= 0)
						{
							value.RemoveAt(num3);
						}
						while (Count >= 512 && num3 < 0)
						{
							Evict(language);
						}
						value.Insert(0, token);
						flag = true;
					}
				}
			}
			num = i + 1;
		}
		if (flag)
		{
			Changed();
		}
		return flag;
	}

	internal JObject Snapshot()
	{
		JObject jObject = new JObject();
		string[] languageSupportCodes = LanguageSupportCodes;
		foreach (string text in languageSupportCodes)
		{
			if (words.TryGetValue(text, out var value) && value.Count > 0)
			{
				jObject[text] = new JArray(value);
			}
		}
		return jObject;
	}

	internal bool Tick()
	{
		if (dirty && !(DateTime.UtcNow < saveAfter))
		{
			return Flush();
		}
		return true;
	}

	internal bool Flush()
	{
		if (!dirty)
		{
			return true;
		}
		string text = null;
		try
		{
			string directoryName = Path.GetDirectoryName(path);
			Directory.CreateDirectory(directoryName);
			text = Path.Combine(directoryName, ".keyboard-words-" + Guid.NewGuid().ToString("N") + ".tmp");
			string text2 = UiDataJson.Serialize(new JObject
			{
				["version"] = 1,
				["words"] = Snapshot()
			});
			if (Encoding.UTF8.GetByteCount(text2) > 131072)
			{
				return false;
			}
			using (FileStream fileStream = new FileStream(text, FileMode.CreateNew, FileAccess.Write, FileShare.None))
			{
				using StreamWriter streamWriter = new StreamWriter(fileStream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				streamWriter.Write(text2);
				streamWriter.Flush();
				fileStream.Flush(flushToDisk: true);
			}
			if (File.Exists(path))
			{
				File.Replace(text, path, null);
			}
			else
			{
				File.Move(text, path);
			}
			dirty = false;
			return true;
		}
		catch (IOException)
		{
			saveAfter = DateTime.UtcNow.AddSeconds(5.0);
			return false;
		}
		catch (UnauthorizedAccessException)
		{
			saveAfter = DateTime.UtcNow.AddSeconds(5.0);
			return false;
		}
		finally
		{
			if (text != null)
			{
				try
				{
					if (File.Exists(text))
					{
						File.Delete(text);
					}
				}
				catch (IOException)
				{
				}
				catch (UnauthorizedAccessException)
				{
				}
			}
		}
	}

	internal bool Clear()
	{
		words.Clear();
		Changed();
		return Flush();
	}

	private void Changed()
	{
		if (!dirty)
		{
			saveAfter = DateTime.UtcNow.AddSeconds(2.0);
		}
		dirty = true;
		Revision = ((Revision == int.MaxValue) ? 1 : (Revision + 1));
	}

	private void Evict(string incomingLanguage)
	{
		List<string> list = null;
		foreach (List<string> value in words.Values)
		{
			if (list == null || value.Count > list.Count)
			{
				list = value;
			}
		}
		if (list != null && list.Count > 0)
		{
			list.RemoveAt(list.Count - 1);
		}
	}

	internal static bool ValidWord(string value)
	{
		if (string.IsNullOrEmpty(value) || value.Length > 80)
		{
			return false;
		}
		int num = 0;
		int num2 = 0;
		bool flag = false;
		for (int i = 0; i < value.Length; i++)
		{
			char c = value[i];
			if (char.IsLowSurrogate(c) || (char.IsHighSurrogate(c) && (i + 1 == value.Length || !char.IsLowSurrogate(value[i + 1]))))
			{
				return false;
			}
			UnicodeCategory unicodeCategory = CharUnicodeInfo.GetUnicodeCategory(value, i);
			bool num3 = unicodeCategory == UnicodeCategory.UppercaseLetter || unicodeCategory == UnicodeCategory.LowercaseLetter || unicodeCategory == UnicodeCategory.TitlecaseLetter || unicodeCategory == UnicodeCategory.ModifierLetter || unicodeCategory == UnicodeCategory.OtherLetter;
			bool flag2 = unicodeCategory == UnicodeCategory.NonSpacingMark || unicodeCategory == UnicodeCategory.SpacingCombiningMark;
			if (num3)
			{
				num2++;
				flag = true;
				num++;
			}
			else if (!(flag2 && flag))
			{
				if (!((c == '\'' || c == '’' || c == '-') && flag) || i + 1 >= value.Length)
				{
					return false;
				}
				flag = false;
				num++;
			}
			if (char.IsHighSurrogate(c))
			{
				i++;
			}
		}
		if (flag && num2 >= 2)
		{
			return num <= 40;
		}
		return false;
	}

	private void Load()
	{
		try
		{
			if (!File.Exists(path))
			{
				return;
			}
			string s;
			using (FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				if (fileStream.Length < 2 || fileStream.Length > 131072)
				{
					return;
				}
				byte[] array = new byte[131073];
				int i;
				int num;
				for (i = 0; i < array.Length; i += num)
				{
					if ((num = fileStream.Read(array, i, array.Length - i)) <= 0)
					{
						break;
					}
				}
				if (i > 131072)
				{
					return;
				}
				s = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(array, 0, i).TrimStart(new char[1] { '\ufeff' });
			}
			Dictionary<string, List<string>> dictionary = new Dictionary<string, List<string>>(StringComparer.Ordinal);
			using (JsonTextReader jsonTextReader = new JsonTextReader(new StringReader(s))
			{
				DateParseHandling = DateParseHandling.None,
				MaxDepth = 4
			})
			{
				Expect(jsonTextReader, JsonToken.StartObject);
				Expect(jsonTextReader, JsonToken.PropertyName, "version");
				Expect(jsonTextReader, JsonToken.Integer);
				if (Convert.ToInt64(jsonTextReader.Value, CultureInfo.InvariantCulture) != 1)
				{
					throw new FormatException();
				}
				Expect(jsonTextReader, JsonToken.PropertyName, "words");
				Expect(jsonTextReader, JsonToken.StartObject);
				int num2 = 0;
				while (jsonTextReader.Read() && jsonTextReader.TokenType == JsonToken.PropertyName)
				{
					string text = jsonTextReader.Value as string;
					if (!LanguageSupport.Supported(text) || dictionary.ContainsKey(text))
					{
						throw new FormatException();
					}
					List<string> list = new List<string>();
					HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
					Expect(jsonTextReader, JsonToken.StartArray);
					while (jsonTextReader.Read() && jsonTextReader.TokenType == JsonToken.String)
					{
						string text2 = jsonTextReader.Value as string;
						if (!ValidWord(text2) || !hashSet.Add(text2) || ++num2 > 512)
						{
							throw new FormatException();
						}
						list.Add(text2);
					}
					if (jsonTextReader.TokenType != JsonToken.EndArray)
					{
						throw new FormatException();
					}
					dictionary.Add(text, list);
				}
				if (jsonTextReader.TokenType != JsonToken.EndObject)
				{
					throw new FormatException();
				}
				Expect(jsonTextReader, JsonToken.EndObject);
				if (jsonTextReader.Read())
				{
					throw new FormatException();
				}
			}
			foreach (KeyValuePair<string, List<string>> item in dictionary)
			{
				words.Add(item.Key, item.Value);
			}
		}
		catch (IOException)
		{
			words.Clear();
		}
		catch (UnauthorizedAccessException)
		{
			words.Clear();
		}
		catch (JsonException)
		{
			words.Clear();
		}
		catch (FormatException)
		{
			words.Clear();
		}
		catch (DecoderFallbackException)
		{
			words.Clear();
		}
		catch (OverflowException)
		{
			words.Clear();
		}
	}

	private static void Expect(JsonTextReader reader, JsonToken token, string value = null)
	{
		if (!reader.Read() || reader.TokenType != token || (value != null && !string.Equals(value, reader.Value as string, StringComparison.Ordinal)))
		{
			throw new FormatException();
		}
	}
}
