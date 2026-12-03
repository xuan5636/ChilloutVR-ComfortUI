using System;
using ABI_RC.Systems.Communications;

namespace ComfortUI;

internal sealed class HudMicrophoneSync
{
	private string delivered;

	private float nextSnapshot;

	private bool? deliveredMute;

	private bool deliveredMuteOnce;

	private float nextMuteSnapshot;

	private int deliveredLevel = -1;

	private float nextLevelUpdate;

	private float nextLevelSnapshot;

	private static float sampledLevel;

	private static float sampledAt = float.NegativeInfinity;

	internal static string Read()
	{
		return Read(ReadMute());
	}

	internal static bool? ReadMute()
	{
		return Comms_Manager.CommsManagerReady ? Comms_Manager.IsMicMuted : (bool?)null;
	}

	internal static string Read(bool? muted)
	{
		if (!muted.HasValue)
		{
			return null;
		}
		return Comms_Manager.IsTTSActive ? "tts" : muted.Value ? "muted" : "live";
	}

	internal bool DeliverMute(bool? muted, float now, Func<bool?, bool> send)
	{
		if (muted == deliveredMute && (!deliveredMuteOnce || now < nextMuteSnapshot))
		{
			return false;
		}
		if (!send(muted))
		{
			return false;
		}
		deliveredMute = muted;
		deliveredMuteOnce = true;
		nextMuteSnapshot = now + 1f;
		return true;
	}

	internal static void Sample(float level, float now)
	{
		sampledLevel = ((float.IsNaN(level) || float.IsInfinity(level)) ? 0f : Math.Max(0f, Math.Min(1f, level)));
		sampledAt = now;
	}

	internal static float ReadLevel(string state, float now)
	{
		if (state != "live" || !Comms_Manager.CommsManagerReady || now < sampledAt || now - sampledAt > 0.3f)
		{
			return 0f;
		}
		return sampledLevel;
	}

	internal bool DeliverLevel(string state, float level, float now, Func<string, bool> execute)
	{
		int num = ((state == "live" && !float.IsNaN(level) && !float.IsInfinity(level)) ? ((int)Math.Round(Math.Max(0f, Math.Min(1f, level)) * 100f)) : 0);
		if (num == deliveredLevel && now < nextLevelSnapshot)
		{
			return false;
		}
		if (num != 0 && deliveredLevel >= 0 && now < nextLevelUpdate)
		{
			return false;
		}
		bool num2 = execute("if(window.ComfortUI&&window.ComfortUI.hudMicrophoneLevel)window.ComfortUI.hudMicrophoneLevel(" + num + ");");
		if (num2)
		{
			deliveredLevel = num;
			nextLevelUpdate = now + 0.05f;
			nextLevelSnapshot = now + 1f;
		}
		return num2;
	}

	internal bool Deliver(string state, float now, Func<string, bool> execute)
	{
		if (state != "muted" && state != "live" && state != "tts")
		{
			return false;
		}
		if (state == delivered && now < nextSnapshot)
		{
			return false;
		}
		bool num = execute("if(window.ComfortUI&&window.ComfortUI.hudMicrophone)window.ComfortUI.hudMicrophone(\"" + state + "\");");
		if (num)
		{
			delivered = state;
			nextSnapshot = now + 1f;
		}
		return num;
	}
}
