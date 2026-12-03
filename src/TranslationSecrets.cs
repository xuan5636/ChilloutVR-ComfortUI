using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ComfortUI;

internal sealed class TranslationSecrets
{
	private readonly string path;

	private JObject values = new JObject();

	private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ComfortUI.translation-credentials.v1");

	internal TranslationSecrets(string file)
	{
		path = file;
		if (!File.Exists(path))
		{
			return;
		}
		byte[] array = File.ReadAllBytes(path);
		if (array.Length > 16384)
		{
			throw new InvalidDataException();
		}
		byte[] array2 = ProtectedData.Unprotect(array, Entropy, DataProtectionScope.CurrentUser);
		try
		{
			values = JObject.Parse(Encoding.UTF8.GetString(array2));
		}
		finally
		{
			Array.Clear(array2, 0, array2.Length);
		}
	}

	private static string Scope(string provider, string endpoint)
	{
		if (!(provider == "microsoft"))
		{
			return endpoint.TrimEnd(new char[1] { '/' });
		}
		return "microsoft-global";
	}

	internal string Get(string provider, string endpoint)
	{
		JObject jObject = values[provider] as JObject;
		if (!((string?)jObject?["scope"] == Scope(provider, endpoint)))
		{
			return "";
		}
		return ((string?)jObject["key"]) ?? "";
	}

	internal void Save(string provider, string endpoint, string key)
	{
		if ((provider != "ai" && provider != "microsoft" && provider != "libre") || !TranslationProviders.ValidValue(key, 1024))
		{
			throw new FormatException();
		}
		if (provider != "microsoft" && !TranslationProviders.ValidEndpoint(endpoint))
		{
			throw new FormatException();
		}
		JObject jObject = (JObject)values.DeepClone();
		if (key.Length == 0)
		{
			jObject.Remove(provider);
		}
		else
		{
			jObject[provider] = new JObject
			{
				["scope"] = Scope(provider, endpoint),
				["key"] = key
			};
		}
		byte[] bytes = Encoding.UTF8.GetBytes(jObject.ToString(Formatting.None));
		byte[] bytes2;
		try
		{
			bytes2 = ProtectedData.Protect(bytes, Entropy, DataProtectionScope.CurrentUser);
		}
		finally
		{
			Array.Clear(bytes, 0, bytes.Length);
		}
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		string sourceFileName = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			File.WriteAllBytes(sourceFileName, bytes2);
			if (File.Exists(path))
			{
				File.Replace(sourceFileName, path, null);
			}
			else
			{
				File.Move(sourceFileName, path);
			}
			values = jObject;
		}
		finally
		{
			if (File.Exists(sourceFileName))
			{
				File.Delete(sourceFileName);
			}
		}
	}
}
