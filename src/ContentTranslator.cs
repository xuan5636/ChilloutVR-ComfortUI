using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace ComfortUI;

internal sealed class ContentTranslator : IDisposable
{
	private sealed class Transport
	{
		internal HttpClient Client;

		internal int Users;
	}

	internal sealed class Failure : Exception
	{
		internal readonly string Code;

		internal Failure(string code)
			: base(code)
		{
			Code = code;
		}
	}

	internal sealed class Options
	{
		internal string Provider = "mymemory";

		internal string ProxyMode = "system";

		internal string ProxyAddress = "";

		internal string SourceLanguage = "auto";

		internal string AiEndpoint = "https://api.openai.com/v1";

		internal string AiModel = "";

		internal string AiKey = "";

		internal string MicrosoftKey = "";

		internal string MicrosoftRegion = "";

		internal string LibreEndpoint = "http://127.0.0.1:5000";

		internal string LibreKey = "";

		internal string LocalAcceleration = "cpu";

		internal Func<CancellationToken, Task<LocalModelService.Connection>> LocalConnect;

		internal bool BypassCache;

		internal Options Snapshot()
		{
			return (Options)MemberwiseClone();
		}

		internal string Identity()
		{
			using SHA256 sHA = SHA256.Create();
			return Provider + "\n" + SourceLanguage + "\n" + AiEndpoint + "\n" + AiModel + "\n" + LocalAcceleration + "\n" + Convert.ToBase64String(sHA.ComputeHash(Encoding.UTF8.GetBytes(AiKey)));
		}
	}

	private readonly HttpClient client;

	private readonly Func<Options, HttpClient> factory;

	private readonly SemaphoreSlim requests = new SemaphoreSlim(2, 2);

	private readonly SemaphoreSlim wire = new SemaphoreSlim(1, 1);

	private readonly Dictionary<string, string> cache = new Dictionary<string, string>();

	private readonly Dictionary<string, long> cooldowns = new Dictionary<string, long>();

	private readonly Dictionary<string, Transport> clients = new Dictionary<string, Transport>();

	private readonly object cacheLock = new object();

	private readonly object clientsLock = new object();

	private readonly int interval;

	private long nextPublicRequest;

	private bool disposed;

	internal Action<string> Diagnostic;

	internal ContentTranslator(HttpMessageHandler handler = null, int minimumIntervalMs = -1, Func<Options, HttpClient> clientFactory = null)
	{
		interval = ((minimumIntervalMs >= 0) ? minimumIntervalMs : ((handler == null && clientFactory == null) ? 900 : 0));
		factory = ((clientFactory == null) ? new Func<Options, HttpClient>(CreateClient) : ((Func<Options, HttpClient>)((Options o) => Configure(clientFactory(o)))));
		if (handler != null)
		{
			client = Configure(new HttpClient(handler));
		}
	}

	private static HttpClient Configure(HttpClient value)
	{
		value.Timeout = Timeout.InfiniteTimeSpan;
		value.MaxResponseContentBufferSize = 2097152L;
		value.DefaultRequestHeaders.UserAgent.ParseAdd("ComfortUI/0.5.1");
		return value;
	}

	internal static bool ValidProxy(string address)
	{
		if (address != null && address.Length <= 256 && Uri.TryCreate(address, UriKind.Absolute, out var result) && (result.Scheme == "http" || result.Scheme == "https") && string.IsNullOrEmpty(result.UserInfo) && result.AbsolutePath == "/" && string.IsNullOrEmpty(result.Query))
		{
			return string.IsNullOrEmpty(result.Fragment);
		}
		return false;
	}

	internal static string SystemProxyAddress()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Internet Settings");
			if (Convert.ToInt32(registryKey?.GetValue("ProxyEnable", 0)) != 1)
			{
				return "";
			}
			string text = registryKey.GetValue("ProxyServer", "") as string;
			if (string.IsNullOrWhiteSpace(text))
			{
				return "";
			}
			if (text.Contains("="))
			{
				string text2 = text.Split(new char[1] { ';' }).FirstOrDefault((string p) => p.StartsWith("https=", StringComparison.OrdinalIgnoreCase)) ?? text.Split(new char[1] { ';' }).FirstOrDefault((string p) => p.StartsWith("http=", StringComparison.OrdinalIgnoreCase));
				text = ((text2 == null) ? "" : text2.Substring(text2.IndexOf('=') + 1));
			}
			if (!text.Contains("://"))
			{
				text = "http://" + text;
			}
			return ValidProxy(text) ? text : "";
		}
		catch
		{
			return "";
		}
	}

	private static HttpClient CreateClient(Options options)
	{
		HttpClientHandler httpClientHandler = new HttpClientHandler
		{
			AllowAutoRedirect = false,
			UseProxy = (options.ProxyMode != "direct")
		};
		if (options.ProxyMode == "manual")
		{
			httpClientHandler.Proxy = new WebProxy(options.ProxyAddress);
		}
		else if (options.ProxyMode == "system")
		{
			httpClientHandler.Proxy = WebRequest.GetSystemWebProxy();
		}
		return Configure(new HttpClient(httpClientHandler));
	}

	private Transport Acquire(Options options, string route)
	{
		if (client != null)
		{
			return new Transport
			{
				Client = client
			};
		}
		lock (clientsLock)
		{
			if (disposed)
			{
				throw new OperationCanceledException();
			}
			if (!clients.TryGetValue(route, out var value))
			{
				string[] array = (from p in clients
					where p.Value.Users == 0
					select p.Key).ToArray();
				foreach (string key in array)
				{
					if (clients.Count < 4)
					{
						break;
					}
					clients[key].Client.Dispose();
					clients.Remove(key);
				}
				value = new Transport
				{
					Client = factory(options)
				};
				clients.Add(route, value);
			}
			value.Users++;
			return value;
		}
	}

	private void Release(Transport value)
	{
		if (client == null && value != null)
		{
			lock (clientsLock)
			{
				value.Users--;
			}
		}
	}

	internal void ClearCache()
	{
		lock (cacheLock)
		{
			cache.Clear();
		}
	}

	internal static List<string> Split(string text, int maxBytes = 450)
	{
		List<string> list = new List<string>();
		int num = 0;
		while (num < text.Length)
		{
			int num2 = num;
			int num3 = 0;
			int num4 = -1;
			while (num2 < text.Length)
			{
				int num5 = ((!char.IsHighSurrogate(text[num2]) || num2 + 1 >= text.Length || !char.IsLowSurrogate(text[num2 + 1])) ? 1 : 2);
				int byteCount = Encoding.UTF8.GetByteCount(text.Substring(num2, num5));
				if (num3 + byteCount > maxBytes)
				{
					break;
				}
				num3 += byteCount;
				num2 += num5;
				if (char.IsWhiteSpace(text[num2 - 1]) || ".!?。！？".IndexOf(text[num2 - 1]) >= 0)
				{
					num4 = num2;
				}
			}
			if (num2 < text.Length && num4 > num + (num2 - num) / 2)
			{
				num2 = num4;
			}
			list.Add(text.Substring(num, num2 - num));
			num = num2;
		}
		return list;
	}

	internal async Task<string[]> Translate(string[] texts, string language, CancellationToken token, Options options = null)
	{
		options = options ?? new Options();
		TranslationProviders.Validate(options);
		if (options.ProxyMode != "system" && options.ProxyMode != "direct" && options.ProxyMode != "manual")
		{
			throw new Failure("invalid");
		}
		if (options.ProxyMode == "manual" && !ValidProxy(options.ProxyAddress))
		{
			throw new Failure("proxy");
		}
		if (!LanguageSupport.Supported(language))
		{
			throw new Failure("invalid");
		}
		if (texts == null || texts.Length < 1 || texts.Length > 2)
		{
			throw new Failure("invalid");
		}
		foreach (string text in texts)
		{
			if (text == null || text.Length > 6000)
			{
				throw new Failure("length");
			}
		}
		if (!(await requests.WaitAsync(0, token).ConfigureAwait(continueOnCapturedContext: false)))
		{
			throw new Failure("busy");
		}
		Transport transport = null;
		try
		{
			Options settings = options.Snapshot();
			if (settings.Provider == "local")
			{
				settings.ProxyMode = "direct";
				settings.ProxyAddress = "";
			}
			else if (settings.ProxyMode == "system")
			{
				string text2 = SystemProxyAddress();
				if (text2.Length > 0)
				{
					settings.ProxyMode = "manual";
					settings.ProxyAddress = text2;
				}
			}
			string route = settings.ProxyMode + "\n" + ((settings.ProxyMode == "manual") ? settings.ProxyAddress : "");
			string identity = options.Identity();
			string cooldownKey = identity + "\n" + route;
			string[] result = new string[texts.Length];
			for (int j = 0; j < texts.Length; j++)
			{
				StringBuilder translated = new StringBuilder();
				List<string> list = ((options.Provider == "mymemory") ? Split(texts[j]) : ((options.Provider == "google") ? Split(texts[j], 1800) : new List<string> { texts[j] }));
				foreach (string part in list)
				{
					token.ThrowIfCancellationRequested();
					string key = identity + "\n" + language + "\n" + part;
					string value = null;
					if (!options.BypassCache)
					{
						lock (cacheLock)
						{
							cache.TryGetValue(key, out value);
						}
					}
					if (value == null && part.Trim().Length == 0)
					{
						value = part;
					}
					if (value == null)
					{
						await wire.WaitAsync(token).ConfigureAwait(continueOnCapturedContext: false);
						try
						{
							if (!options.BypassCache)
							{
								lock (cacheLock)
								{
									cache.TryGetValue(key, out value);
								}
							}
							if (value == null)
							{
								lock (cacheLock)
								{
									if (cooldowns.TryGetValue(cooldownKey, out var value2) && Stopwatch.GetTimestamp() < value2)
									{
										throw new Failure("quota");
									}
								}
								bool paced = options.Provider == "google" || options.Provider == "mymemory" || options.Provider == "microsoft";
								long num = (nextPublicRequest - Stopwatch.GetTimestamp()) * 1000 / Stopwatch.Frequency;
								if (paced && num > 0)
								{
									await Task.Delay((int)Math.Min(num, interval), token).ConfigureAwait(continueOnCapturedContext: false);
								}
								if (transport == null)
								{
									transport = Acquire(settings, route);
								}
								string text3;
								try
								{
									text3 = await TranslationProviders.Translate(transport.Client, part.Trim(), language, settings, token, Diagnostic).ConfigureAwait(continueOnCapturedContext: false);
								}
								catch (Failure failure)
								{
									if (failure.Code == "quota")
									{
										lock (cacheLock)
										{
											if (cooldowns.Count >= 16)
											{
												cooldowns.Clear();
											}
											cooldowns[cooldownKey] = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 60;
										}
									}
									throw;
								}
								finally
								{
									if (paced)
									{
										nextPublicRequest = Stopwatch.GetTimestamp() + Stopwatch.Frequency * interval / 1000;
									}
								}
								int k = 0;
								int num2 = part.Length;
								for (; k < part.Length && char.IsWhiteSpace(part[k]); k++)
								{
								}
								while (num2 > k && char.IsWhiteSpace(part[num2 - 1]))
								{
									num2--;
								}
								value = part.Substring(0, k) + text3.Trim() + part.Substring(num2);
								lock (cacheLock)
								{
									if (cache.Count >= 256)
									{
										cache.Clear();
									}
									cache[key] = value;
								}
							}
						}
						finally
						{
							wire.Release();
						}
					}
					translated.Append(value);
				}
				result[j] = translated.ToString();
			}
			return result;
		}
		finally
		{
			Release(transport);
			requests.Release();
		}
	}

	public void Dispose()
	{
		lock (clientsLock)
		{
			disposed = true;
			foreach (Transport value in clients.Values)
			{
				value.Client.Dispose();
			}
			clients.Clear();
		}
		client?.Dispose();
	}
}
