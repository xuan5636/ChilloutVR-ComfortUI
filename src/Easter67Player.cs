using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using ABI_RC.Core.AudioEffects;
using UnityEngine;
using UnityEngine.Networking;

namespace ComfortUI;

internal sealed class Easter67Player : IDisposable
{
	private sealed class Command
	{
		internal CohtmlViewTarget Target;

		internal string Verb;
	}

	private const float PlaybackSeconds = 30f;

	private const float LoadSeconds = 15f;

	private const ulong MaxMediaBytes = 16777216uL;

	private readonly ConcurrentQueue<Command> commands = new ConcurrentQueue<Command>();

	private int queued;

	private int stopRequested;

	private CohtmlViewTarget target;

	private UnityWebRequest request;

	private Task<string> resolving;

	private CancellationTokenSource loadingCancellation;

	private AudioSource source;

	private AudioClip clip;

	private float deadline;

	private float began;

	private bool playing;

	internal void Queue(CohtmlViewTarget owner, string verb)
	{
		if (owner != null && (!(verb != "start") || !(verb != "stop")))
		{
			if (Interlocked.Increment(ref queued) > 8)
			{
				Interlocked.Decrement(ref queued);
				return;
			}
			commands.Enqueue(new Command
			{
				Target = owner,
				Verb = verb
			});
		}
	}

	internal void RequestStop()
	{
		Interlocked.Exchange(ref stopRequested, 1);
	}

	internal void Tick(float now, bool menuVisible, bool escape)
	{
		bool flag = Interlocked.Exchange(ref stopRequested, 0) != 0 || escape || !menuVisible;
		for (int i = 0; i < 8; i++)
		{
			if (!commands.TryDequeue(out var result))
			{
				break;
			}
			Interlocked.Decrement(ref queued);
			if (result.Verb == "stop")
			{
				if (result.Target == target)
				{
					Stop("stopped");
				}
			}
			else if (flag || !result.Target.IsCurrent)
			{
				State(result.Target, "stopped");
			}
			else
			{
				if (target != null)
				{
					continue;
				}
				target = result.Target;
				try
				{
					loadingCancellation = new CancellationTokenSource();
					resolving = Easter67Media.ResolveAsync(loadingCancellation.Token);
					deadline = now + 15f;
					if (!State(target, "loading"))
					{
						Stop("stopped");
					}
				}
				catch
				{
					Stop("error");
				}
			}
		}
		if (target == null)
		{
			return;
		}
		if (flag || !target.IsCurrent)
		{
			Stop("stopped");
			return;
		}
		try
		{
			if (resolving != null)
			{
				if (now >= deadline)
				{
					Stop("error");
					return;
				}
				if (!resolving.IsCompleted)
				{
					return;
				}
				if (resolving.IsCanceled || resolving.IsFaulted)
				{
					_ = resolving.Exception;
					Stop("error");
					return;
				}
				string result2 = resolving.Result;
				resolving = null;
				request = UnityWebRequestMultimedia.GetAudioClip(result2, AudioType.MPEG);
				request.timeout = 12;
				request.redirectLimit = 0;
				if (request.downloadHandler is DownloadHandlerAudioClip downloadHandlerAudioClip)
				{
					downloadHandlerAudioClip.compressed = true;
				}
				request.SendWebRequest();
			}
			if (request != null)
			{
				if (now >= deadline || request.downloadedBytes > 16777216)
				{
					Stop("error");
					return;
				}
				if (!request.isDone)
				{
					return;
				}
				if (request.result != UnityWebRequest.Result.Success)
				{
					Stop("error");
					return;
				}
				clip = DownloadHandlerAudioClip.GetContent(request);
				request.Dispose();
				request = null;
				if (!clip || clip.length <= 0.1f)
				{
					Stop("error");
					return;
				}
				GameObject gameObject = new GameObject("ComfortUI 67 local music");
				UnityEngine.Object.DontDestroyOnLoad(gameObject);
				source = gameObject.AddComponent<AudioSource>();
				source.playOnAwake = false;
				source.loop = false;
				source.spatialBlend = 0f;
				source.spatialize = false;
				source.dopplerLevel = 0f;
				source.volume = 0.5f;
				AudioSource audioSource = ((InterfaceAudio.Instance == null) ? null : InterfaceAudio.Instance.UserInterfaceAudio);
				if ((bool)audioSource)
				{
					source.outputAudioMixerGroup = audioSource.outputAudioMixerGroup;
					source.volume = Math.Min(0.65f, audioSource.volume);
					source.mute = audioSource.mute;
				}
				source.clip = clip;
				source.time = 0f;
				source.Play();
				began = now;
				deadline = now + 30f;
				playing = true;
				if (!State(target, "running"))
				{
					Stop("stopped");
					return;
				}
			}
			if (playing && (now >= deadline || (now - began > 0.5f && (!source || !source.isPlaying))))
			{
				Stop("stopped");
			}
		}
		catch
		{
			Stop("error");
		}
	}

	private static bool State(CohtmlViewTarget owner, string state)
	{
		return owner?.Easter67State("{\"state\":\"" + state + "\"}") ?? false;
	}

	private void Stop(string state)
	{
		CohtmlViewTarget cohtmlViewTarget = target;
		target = null;
		playing = false;
		if (loadingCancellation != null)
		{
			try
			{
				loadingCancellation.Cancel();
			}
			catch
			{
			}
			loadingCancellation.Dispose();
			loadingCancellation = null;
		}
		if (resolving != null)
		{
			resolving.ContinueWith(delegate(Task<string> fault)
			{
				_ = fault.Exception;
			}, TaskContinuationOptions.OnlyOnFaulted);
			resolving = null;
		}
		if (request != null)
		{
			try
			{
				request.Abort();
				request.Dispose();
			}
			catch
			{
			}
			request = null;
		}
		if ((bool)source)
		{
			try
			{
				source.Stop();
				source.clip = null;
				UnityEngine.Object.Destroy(source.gameObject);
			}
			catch
			{
			}
		}
		source = null;
		if ((bool)clip)
		{
			try
			{
				UnityEngine.Object.Destroy(clip);
			}
			catch
			{
			}
		}
		clip = null;
		if (cohtmlViewTarget != null && cohtmlViewTarget.IsCurrent)
		{
			State(cohtmlViewTarget, state);
		}
	}

	public void Dispose()
	{
		Command result;
		while (commands.TryDequeue(out result))
		{
			Interlocked.Decrement(ref queued);
		}
		Stop("stopped");
	}
}
