using System;
using System.Reflection;
using ABI_RC.Core.AudioEffects;
using ABI_RC.Systems.Communications.Settings;
using HarmonyLib;
using UnityEngine;

namespace ComfortUI;

internal static class MicrophoneSound
{
	private static AudioSource source;

	internal static void Install(HarmonyLib.Harmony harmony)
	{
		MethodInfo methodInfo = AccessTools.Method(typeof(InterfaceAudio), "Play", new Type[1] { typeof(AudioClipField) });
		if (methodInfo == null)
		{
			throw new MissingMethodException("InterfaceAudio.Play(AudioClipField)");
		}
		harmony.Patch(methodInfo, new HarmonyMethod(typeof(MicrophoneSound), "BeforePlay"));
	}

	internal static bool BeforePlay(AudioClipField __0)
	{
		if (__0 != AudioClipField.MicMute && __0 != AudioClipField.MicUnmute)
		{
			return true;
		}
		if ((__0 == AudioClipField.MicMute) ? (!Comms_SettingsHandler.PlaySoundOnMute) : (!Comms_SettingsHandler.PlaySoundOnUnmute))
		{
			return true;
		}
		try
		{
			InterfaceAudio instance = InterfaceAudio.Instance;
			if (!instance || !instance.UserInterfaceAudio)
			{
				return true;
			}
			if (!instance.TryGetClip(__0, out var audioClip) || !audioClip)
			{
				return true;
			}
			if (!source)
			{
				GameObject gameObject = new GameObject("ComfortUI Microphone Feedback");
				UnityEngine.Object.DontDestroyOnLoad(gameObject);
				source = gameObject.AddComponent<AudioSource>();
				source.playOnAwake = false;
				source.loop = false;
				source.spatialBlend = 0f;
				source.spatialize = false;
				source.dopplerLevel = 0f;
			}
			AudioSource userInterfaceAudio = instance.UserInterfaceAudio;
			source.outputAudioMixerGroup = userInterfaceAudio.outputAudioMixerGroup;
			source.volume = userInterfaceAudio.volume;
			source.mute = userInterfaceAudio.mute;
			source.pitch = userInterfaceAudio.pitch;
			source.ignoreListenerPause = userInterfaceAudio.ignoreListenerPause;
			source.priority = userInterfaceAudio.priority;
			source.Stop();
			source.PlayOneShot(audioClip);
			return false;
		}
		catch
		{
			return true;
		}
	}

	internal static void Reset()
	{
		if ((bool)source)
		{
			UnityEngine.Object.Destroy(source.gameObject);
		}
		source = null;
	}
}
