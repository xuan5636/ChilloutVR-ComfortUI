using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace ComfortUI;

internal sealed class LocalModelService : IDisposable
{
	private struct BasicLimits
	{
		internal long ProcessTime;

		internal long JobTime;

		internal uint Flags;

		internal UIntPtr MinWorkingSet;

		internal UIntPtr MaxWorkingSet;

		internal uint Processes;

		internal UIntPtr Affinity;

		internal uint Priority;

		internal uint Scheduling;
	}

	private struct IoCounters
	{
		internal ulong ReadOps;

		internal ulong WriteOps;

		internal ulong OtherOps;

		internal ulong ReadBytes;

		internal ulong WriteBytes;

		internal ulong OtherBytes;
	}

	private struct ExtendedLimits
	{
		internal BasicLimits Basic;

		internal IoCounters Io;

		internal UIntPtr ProcessMemory;

		internal UIntPtr JobMemory;

		internal UIntPtr PeakProcessMemory;

		internal UIntPtr PeakJobMemory;
	}

	internal sealed class Connection : IDisposable
	{
		internal string Endpoint;

		internal string Key;

		internal Action Release;

		public void Dispose()
		{
			Interlocked.Exchange(ref Release, null)?.Invoke();
		}
	}

	internal const string ModelName = "Qwen2.5-0.5B-Instruct-Q4_K_M";

	internal const string ModelUrl = "https://huggingface.co/Qwen/Qwen2.5-0.5B-Instruct-GGUF/resolve/9217f5db79a29953eb74d5343926648285ec7e67/qwen2.5-0.5b-instruct-q4_k_m.gguf";

	internal const string ModelHash = "74A4DA8C9FDBCD15BD1F6D01D621410D31C6FC00986F5EB687824E7B93D7A9DB";

	private const string Release = "https://github.com/ggml-org/llama.cpp/releases/download/b11718/";

	internal const string CpuArchive = "llama-b11718-bin-win-cpu-x64.zip";

	internal const string GpuArchive = "llama-b11718-bin-win-vulkan-x64.zip";

	internal const string CpuHash = "92CC529B29A43F9A30E21D490CB2E95062ACD0B59AF6FEE8B3B52B28074F838C";

	internal const string GpuHash = "237E5736031A9CDCF9EFF54E1F4E9BD871945DE1D56EC542ECB9EBAF8D45BDB6";

	private readonly string root;

	private readonly Action<string, int> report;

	private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);

	private readonly CancellationTokenSource lifetime = new CancellationTokenSource();

	private readonly object sync = new object();

	private readonly Timer idle;

	private Process server;

	private SafeFileHandle serverJob;

	private string endpoint;

	private string secret;

	private string runningMode;

	private bool verified;

	private bool gpuVerified;

	private bool disposed;

	private int active;

	private DateTime lastUse = DateTime.UtcNow;

	private string ModelPath => Path.Combine(root, "model.gguf");

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateJobObject(IntPtr attributes, string name);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetInformationJobObject(SafeFileHandle job, int informationClass, ref ExtendedLimits information, uint length);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);

	internal LocalModelService(string directory, Action<string, int> progress)
	{
		root = Path.GetFullPath(directory);
		report = progress;
		idle = new Timer(delegate
		{
			lock (sync)
			{
				if (active == 0 && DateTime.UtcNow - lastUse > TimeSpan.FromSeconds(90.0))
				{
					Stop();
				}
			}
		}, null, 5000, 5000);
	}

	internal static string Hash(string path)
	{
		using FileStream inputStream = File.OpenRead(path);
		using SHA256 sHA = SHA256.Create();
		return BitConverter.ToString(sHA.ComputeHash(inputStream)).Replace("-", "");
	}

	private static bool Matches(string path, string hash)
	{
		if (File.Exists(path))
		{
			return Hash(path) == hash;
		}
		return false;
	}

	internal async Task Prepare(ContentTranslator.Options options, CancellationToken token)
	{
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
		await gate.WaitAsync(linked.Token).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			if (!Environment.Is64BitProcess && !Environment.Is64BitOperatingSystem)
			{
				throw new ContentTranslator.Failure("localPlatform");
			}
			Directory.CreateDirectory(root);
			HttpClientHandler httpClientHandler = new HttpClientHandler
			{
				UseProxy = (options.ProxyMode != "direct"),
				AllowAutoRedirect = true
			};
			if (options.ProxyMode == "manual")
			{
				if (!ContentTranslator.ValidProxy(options.ProxyAddress))
				{
					throw new ContentTranslator.Failure("proxy");
				}
				httpClientHandler.Proxy = new WebProxy(options.ProxyAddress);
			}
			else if (options.ProxyMode == "system")
			{
				string text = ContentTranslator.SystemProxyAddress();
				IWebProxy proxy;
				if (text.Length <= 0)
				{
					proxy = WebRequest.GetSystemWebProxy();
				}
				else
				{
					IWebProxy webProxy = new WebProxy(text);
					proxy = webProxy;
				}
				httpClientHandler.Proxy = proxy;
			}
			using (HttpClient client = new HttpClient(httpClientHandler)
			{
				Timeout = TimeSpan.FromMinutes(15.0)
			})
			{
				client.DefaultRequestHeaders.UserAgent.ParseAdd("ComfortUI/0.5.1");
				await Fetch(client, "https://github.com/ggml-org/llama.cpp/releases/download/b11718/llama-b11718-bin-win-cpu-x64.zip", Path.Combine(root, "llama-b11718-bin-win-cpu-x64.zip"), "92CC529B29A43F9A30E21D490CB2E95062ACD0B59AF6FEE8B3B52B28074F838C", "localRuntimeDownload", 24000000L, linked.Token).ConfigureAwait(continueOnCapturedContext: false);
				await Fetch(client, "https://huggingface.co/Qwen/Qwen2.5-0.5B-Instruct-GGUF/resolve/9217f5db79a29953eb74d5343926648285ec7e67/qwen2.5-0.5b-instruct-q4_k_m.gguf", ModelPath, "74A4DA8C9FDBCD15BD1F6D01D621410D31C6FC00986F5EB687824E7B93D7A9DB", "localModelDownload", 492000000L, linked.Token).ConfigureAwait(continueOnCapturedContext: false);
				if (options.LocalAcceleration == "auto")
				{
					try
					{
						await Fetch(client, "https://github.com/ggml-org/llama.cpp/releases/download/b11718/llama-b11718-bin-win-vulkan-x64.zip", Path.Combine(root, "llama-b11718-bin-win-vulkan-x64.zip"), "237E5736031A9CDCF9EFF54E1F4E9BD871945DE1D56EC542ECB9EBAF8D45BDB6", "localGpuDownload", 40000000L, linked.Token).ConfigureAwait(continueOnCapturedContext: false);
					}
					catch (OperationCanceledException)
					{
						throw;
					}
					catch
					{
						report?.Invoke("localCpuFallback", -1);
					}
				}
			}
			verified = false;
			Verify(linked.Token);
			report?.Invoke("localReady", -1);
		}
		finally
		{
			gate.Release();
		}
	}

	private async Task Fetch(HttpClient client, string url, string path, string hash, string stage, long maximum, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		if (Matches(path, hash))
		{
			return;
		}
		string temporary = path + "." + Guid.NewGuid().ToString("N") + ".part";
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
		deadline.CancelAfter(TimeSpan.FromMinutes(15.0));
		try
		{
			using (HttpResponseMessage response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(continueOnCapturedContext: false))
			{
				if (!response.IsSuccessStatusCode)
				{
					throw new ContentTranslator.Failure("localDownloadFailed");
				}
				long? expected = response.Content.Headers.ContentLength;
				if (expected > maximum)
				{
					throw new ContentTranslator.Failure("localIntegrity");
				}
				using Stream input = await response.Content.ReadAsStreamAsync().ConfigureAwait(continueOnCapturedContext: false);
				using FileStream output = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);
				byte[] buffer = new byte[65536];
				long total = 0L;
				int last = -5;
				int num;
				while ((num = await input.ReadAsync(buffer, 0, buffer.Length, deadline.Token).ConfigureAwait(continueOnCapturedContext: false)) > 0)
				{
					total += num;
					if (total > maximum)
					{
						throw new ContentTranslator.Failure("localIntegrity");
					}
					await output.WriteAsync(buffer, 0, num, deadline.Token).ConfigureAwait(continueOnCapturedContext: false);
					int num2 = (int)((expected > 0) ? (total * 100 / expected.Value) : 0);
					if (num2 >= last + 5)
					{
						last = num2;
						report?.Invoke(stage, num2);
					}
				}
			}
			token.ThrowIfCancellationRequested();
			if (!Matches(temporary, hash))
			{
				throw new ContentTranslator.Failure("localIntegrity");
			}
			if (File.Exists(path))
			{
				File.Delete(path);
			}
			File.Move(temporary, path);
		}
		catch (OperationCanceledException)
		{
			if (token.IsCancellationRequested)
			{
				throw;
			}
			throw new ContentTranslator.Failure("localDownloadFailed");
		}
		finally
		{
			if (File.Exists(temporary))
			{
				File.Delete(temporary);
			}
		}
	}

	internal static string SafeEntry(string directory, string entry)
	{
		string text = Path.GetFullPath(directory).TrimEnd(new char[1] { Path.DirectorySeparatorChar });
		char directorySeparatorChar = Path.DirectorySeparatorChar;
		string text2 = text + directorySeparatorChar;
		string fullPath = Path.GetFullPath(Path.Combine(text2, entry));
		if (!fullPath.StartsWith(text2, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidDataException("Archive path escapes local runtime");
		}
		return fullPath;
	}

	private void Extract(string archive, string directory, CancellationToken token)
	{
		using ZipArchive zipArchive = ZipFile.OpenRead(Path.Combine(root, archive));
		foreach (ZipArchiveEntry entry in zipArchive.Entries)
		{
			token.ThrowIfCancellationRequested();
			string text = SafeEntry(directory, entry.FullName);
			if (string.IsNullOrEmpty(entry.Name))
			{
				Directory.CreateDirectory(text);
				continue;
			}
			Directory.CreateDirectory(Path.GetDirectoryName(text));
			if (File.Exists(text))
			{
				using (Stream inputStream = entry.Open())
				{
					using SHA256 sHA = SHA256.Create();
					if (Hash(text) == BitConverter.ToString(sHA.ComputeHash(inputStream)).Replace("-", ""))
					{
						continue;
					}
				}
				lock (sync)
				{
					if (active != 0)
					{
						throw new ContentTranslator.Failure("busy");
					}
					Stop();
				}
			}
			entry.ExtractToFile(text, overwrite: true);
		}
	}

	private void Verify(CancellationToken token)
	{
		if (!verified)
		{
			report?.Invoke("localVerifying", -1);
			token.ThrowIfCancellationRequested();
			if (!Matches(ModelPath, "74A4DA8C9FDBCD15BD1F6D01D621410D31C6FC00986F5EB687824E7B93D7A9DB") || !Matches(Path.Combine(root, "llama-b11718-bin-win-cpu-x64.zip"), "92CC529B29A43F9A30E21D490CB2E95062ACD0B59AF6FEE8B3B52B28074F838C"))
			{
				throw new ContentTranslator.Failure("localMissing");
			}
			Extract("llama-b11718-bin-win-cpu-x64.zip", Path.Combine(root, "cpu"), token);
			gpuVerified = Matches(Path.Combine(root, "llama-b11718-bin-win-vulkan-x64.zip"), "237E5736031A9CDCF9EFF54E1F4E9BD871945DE1D56EC542ECB9EBAF8D45BDB6");
			if (gpuVerified)
			{
				Extract("llama-b11718-bin-win-vulkan-x64.zip", Path.Combine(root, "gpu"), token);
			}
			token.ThrowIfCancellationRequested();
			verified = true;
		}
	}

	internal async Task<Connection> Connect(string acceleration, CancellationToken token)
	{
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
		await gate.WaitAsync(linked.Token).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			Verify(linked.Token);
			lock (sync)
			{
				if (server != null && !server.HasExited && runningMode == acceleration)
				{
					return Lease();
				}
				if (active != 0)
				{
					throw new ContentTranslator.Failure("busy");
				}
				Stop();
			}
			if (acceleration == "auto" && gpuVerified)
			{
				try
				{
					await Start("gpu", linked.Token).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (OperationCanceledException)
				{
					lock (sync)
					{
						Stop();
					}
					throw;
				}
				catch
				{
					lock (sync)
					{
						Stop();
					}
					report?.Invoke("localCpuFallback", -1);
				}
			}
			bool flag;
			lock (sync)
			{
				flag = server != null && !server.HasExited;
			}
			if (!flag)
			{
				await Start("cpu", linked.Token).ConfigureAwait(continueOnCapturedContext: false);
			}
			lock (sync)
			{
				runningMode = acceleration;
				return Lease();
			}
		}
		finally
		{
			gate.Release();
		}
	}

	private Connection Lease()
	{
		active++;
		lastUse = DateTime.UtcNow;
		return new Connection
		{
			Endpoint = endpoint,
			Key = secret,
			Release = delegate
			{
				lock (sync)
				{
					active--;
					lastUse = DateTime.UtcNow;
				}
			}
		};
	}

	private async Task Start(string backend, CancellationToken token)
	{
		report?.Invoke("localStarting", -1);
		string[] files = Directory.GetFiles(Path.Combine(root, backend), "llama-server.exe", SearchOption.AllDirectories);
		if (files.Length != 1)
		{
			throw new ContentTranslator.Failure("localStartFailed");
		}
		TcpListener tcpListener = new TcpListener(IPAddress.Loopback, 0);
		tcpListener.Start();
		int port = ((IPEndPoint)tcpListener.LocalEndpoint).Port;
		tcpListener.Stop();
		string text = Guid.NewGuid().ToString("N");
		string arguments = "--model \"" + ModelPath + "\" --host 127.0.0.1 --port " + port + " --alias comfort-local --ctx-size 4096 --parallel 1 --batch-size 128 --threads " + Math.Min(4, Math.Max(1, Environment.ProcessorCount / 2)) + " --gpu-layers " + ((backend == "gpu") ? "99 --device Vulkan0" : "0 --device none") + " --api-key " + text + " --no-webui --no-warmup --log-disable";
		ProcessStartInfo startInfo = new ProcessStartInfo(files[0], arguments)
		{
			WorkingDirectory = Path.GetDirectoryName(files[0]),
			UseShellExecute = false,
			CreateNoWindow = true,
			WindowStyle = ProcessWindowStyle.Hidden,
			RedirectStandardError = true,
			RedirectStandardOutput = true
		};
		Process process = new Process
		{
			StartInfo = startInfo
		};
		process.OutputDataReceived += delegate
		{
		};
		process.ErrorDataReceived += delegate
		{
		};
		lock (sync)
		{
			if (disposed)
			{
				throw new OperationCanceledException();
			}
			SafeFileHandle safeFileHandle = CreateJobObject(IntPtr.Zero, null);
			ExtendedLimits information = new ExtendedLimits
			{
				Basic = new BasicLimits
				{
					Flags = 8192u
				}
			};
			if (safeFileHandle.IsInvalid || !SetInformationJobObject(safeFileHandle, 9, ref information, (uint)Marshal.SizeOf(typeof(ExtendedLimits))))
			{
				safeFileHandle.Dispose();
				process.Dispose();
				throw new ContentTranslator.Failure("localStartFailed");
			}
			serverJob = safeFileHandle;
			try
			{
				if (!process.Start())
				{
					throw new ContentTranslator.Failure("localStartFailed");
				}
				server = process;
				if (!AssignProcessToJobObject(safeFileHandle, process.Handle))
				{
					throw new ContentTranslator.Failure("localStartFailed");
				}
			}
			catch
			{
				Stop();
				throw;
			}
			endpoint = "http://127.0.0.1:" + port;
			secret = text;
			lastUse = DateTime.UtcNow;
		}
		process.BeginOutputReadLine();
		process.BeginErrorReadLine();
		try
		{
			using (HttpClient client = new HttpClient(new HttpClientHandler
			{
				UseProxy = false
			})
			{
				Timeout = TimeSpan.FromSeconds(2.0)
			})
			{
				DateTime until = DateTime.UtcNow.AddSeconds(75.0);
				while (DateTime.UtcNow < until)
				{
					token.ThrowIfCancellationRequested();
					if (process.HasExited)
					{
						throw new ContentTranslator.Failure("localStartFailed");
					}
					try
					{
						using HttpResponseMessage httpResponseMessage = await client.GetAsync(endpoint + "/health", token).ConfigureAwait(continueOnCapturedContext: false);
						if (httpResponseMessage.IsSuccessStatusCode)
						{
							report?.Invoke((backend == "gpu") ? "localRunningGpu" : "localRunningCpu", -1);
							return;
						}
					}
					catch (HttpRequestException)
					{
					}
					catch (OperationCanceledException)
					{
						token.ThrowIfCancellationRequested();
					}
					await Task.Delay(300, token).ConfigureAwait(continueOnCapturedContext: false);
				}
			}
			throw new ContentTranslator.Failure("localStartFailed");
		}
		catch
		{
			lock (sync)
			{
				Stop();
			}
			throw;
		}
	}

	private void Stop()
	{
		if (server != null)
		{
			try
			{
				if (!server.HasExited)
				{
					server.Kill();
				}
			}
			catch
			{
			}
			server.Dispose();
			server = null;
		}
		serverJob?.Dispose();
		serverJob = null;
		endpoint = (secret = null);
	}

	public void Dispose()
	{
		lock (sync)
		{
			if (disposed)
			{
				return;
			}
			disposed = true;
			lifetime.Cancel();
			Stop();
		}
		idle.Dispose();
	}
}
