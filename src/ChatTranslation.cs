using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ABI_RC.Core.InteractionSystem;
using ABI_RC.Core.Player;
using ABI_RC.Systems.ChatBox;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ComfortUI;

internal static class ChatTranslation
{
	private sealed class Entry
	{
		internal ChatBoxBubbleBehavior Bubble;

		internal TMP_Text Label;

		internal string Original;

		internal string Applied;

		internal TMP_FontAsset Font;

		internal Material Material;

		internal Material TranslatedMaterial;

		internal HashSet<Material> NativeMaterials;

		internal bool RichText;

		internal int Generation;
	}

	private sealed class Delivery
	{
		internal Entry Entry;

		internal string Text;

		internal string Error;

		internal int Generation;

		internal CancellationTokenSource Completed;
	}

	private static readonly Dictionary<ChatBoxBubbleBehavior, Entry> entries = new Dictionary<ChatBoxBubbleBehavior, Entry>();

	private static readonly ConcurrentQueue<Delivery> deliveries = new ConcurrentQueue<Delivery>();

	private static readonly FieldInfo Bubbles = AccessTools.Field(typeof(ChatBoxBubbleBehavior), "ChatBoxes");

	private static readonly FieldInfo Output = AccessTools.Field(typeof(ChatBoxBubbleBehavior), "textBubbleOutputTMP");

	private static readonly FieldInfo Materials = AccessTools.Field(typeof(ChatBoxBubbleBehavior), "_materials");

	private static readonly FieldInfo InputField = AccessTools.Field(typeof(ViewManager), "_inputField");

	private static CancellationTokenSource cancellation;

	private static string settingsKey;

	private static ComfortMod.Preferences lastPreferences;

	private static int generation;

	private static bool trigger;

	private static bool keyboardOpen;

	private static bool enabled;

	private static float lastKey;

	private static float nextScan;

	internal static bool IsEnabled => enabled;

	internal static void Install(HarmonyLib.Harmony harmony)
	{
		if (Bubbles == null || Output == null)
		{
			throw new MissingFieldException("Native ChatBox fields unavailable");
		}
		harmony.Patch(AccessTools.Method(typeof(ChatBoxBubbleBehavior), "OnMessage"), new HarmonyMethod(typeof(ChatTranslation), "BeforeMessage"));
		MethodInfo methodInfo = AccessTools.Method(typeof(ChatBoxBubbleBehavior), "OnDestroy");
		if (methodInfo != null)
		{
			harmony.Patch(methodInfo, new HarmonyMethod(typeof(ChatTranslation), "BeforeMessage"));
		}
		Type type = AccessTools.TypeByName("ABI_RC.Core.UI.UIRework.Managers.KeyboardManager");
		if (!(type != null))
		{
			return;
		}
		harmony.Patch(AccessTools.Method(type, "ShowKeyboard"), null, new HarmonyMethod(typeof(ChatTranslation), "KeyboardShown"));
		string[] array = new string[4] { "OnKeyboardClose", "OnKeyboardSubmit", "OnMainMenuClose", "OnQuickMenuClose" };
		foreach (string name in array)
		{
			MethodInfo methodInfo2 = AccessTools.Method(type, name);
			if (methodInfo2 != null)
			{
				harmony.Patch(methodInfo2, null, new HarmonyMethod(typeof(ChatTranslation), "KeyboardClosed"));
			}
		}
	}

	private static void KeyboardShown()
	{
		keyboardOpen = true;
	}

	private static void KeyboardClosed()
	{
		keyboardOpen = false;
	}

	private static void BeforeMessage(ChatBoxBubbleBehavior __instance)
	{
		Forget(__instance);
	}

	internal static void Trigger()
	{
		trigger = true;
	}

	internal static bool ValidKey(string key)
	{
		if (string.IsNullOrWhiteSpace(key))
		{
			return false;
		}
		KeyCode result;
		if ((key.Length == 1 && key[0] >= 'A' && key[0] <= 'Z') || Regex.IsMatch(key, "^F(?:[1-9]|1[0-2])$") || Regex.IsMatch(key, "^Alpha[0-9]$"))
		{
			return Enum.TryParse<KeyCode>(key, out result);
		}
		return false;
	}

	private static void Forget(ChatBoxBubbleBehavior bubble)
	{
		if (!entries.TryGetValue(bubble, out var value))
		{
			return;
		}
		try
		{
			if (value.Label != null)
			{
				if (value.Applied != null && value.Label.text == value.Applied)
				{
					value.Label.text = value.Original;
				}
				ChatBubbleUI.PrepareFontChange(bubble);
				value.Label.font = value.Font;
				value.Label.fontSharedMaterial = value.Material;
				value.Label.richText = value.RichText;
				if (value.Applied != null && value.Label.isActiveAndEnabled)
				{
					value.Label.ForceMeshUpdate();
				}
				ChatBubbleUI.Refresh(bubble);
			}
		}
		catch
		{
		}
		finally
		{
			if (value.TranslatedMaterial != null)
			{
				value.NativeMaterials?.Remove(value.TranslatedMaterial);
				UnityEngine.Object.Destroy(value.TranslatedMaterial);
			}
			entries.Remove(bubble);
		}
	}

	private static Material FontMaterial(Material original, TMP_FontAsset font)
	{
		if (original == null || font == null || font.material == null)
		{
			return null;
		}
		Material material = new Material(original)
		{
			name = "ComfortUI-Chat-Font",
			hideFlags = HideFlags.DontSave
		};
		try
		{
			material.SetTexture("_MainTex", font.material.GetTexture("_MainTex"));
			string[] array = new string[5] { "_TextureWidth", "_TextureHeight", "_GradientScale", "_WeightNormal", "_WeightBold" };
			foreach (string name in array)
			{
				if (material.HasProperty(name) && font.material.HasProperty(name))
				{
					material.SetFloat(name, font.material.GetFloat(name));
				}
			}
			return material;
		}
		catch
		{
			UnityEngine.Object.Destroy(material);
			throw;
		}
	}

	private static void Reset()
	{
		generation++;
		cancellation?.Cancel();
		cancellation = null;
		ChatBoxBubbleBehavior[] array = entries.Keys.ToArray();
		for (int i = 0; i < array.Length; i++)
		{
			Forget(array[i]);
		}
	}

	internal static void Tick(ComfortMod.Preferences preferences, ContentTranslator service, bool typing)
	{
		if (lastPreferences != preferences)
		{
			string text = string.Join("\n", preferences.language, preferences.translationProvider, preferences.proxyMode, preferences.proxyAddress, preferences.chatTranslation.ToString(), preferences.localAcceleration, preferences.sourceLanguage, preferences.aiEndpoint, preferences.aiModel, preferences.microsoftRegion, preferences.libreEndpoint, preferences.TranslationRevision.ToString());
			if (text != settingsKey)
			{
				Reset();
				settingsKey = text;
			}
			if (!preferences.chatTranslation)
			{
				enabled = false;
			}
			lastPreferences = preferences;
			lastKey = Time.realtimeSinceStartup;
		}
		bool flag = Time.realtimeSinceStartup >= nextScan;
		if (flag)
		{
			nextScan = Time.realtimeSinceStartup + 0.35f;
			KeyValuePair<ChatBoxBubbleBehavior, Entry>[] array = entries.ToArray();
			for (int i = 0; i < array.Length; i++)
			{
				KeyValuePair<ChatBoxBubbleBehavior, Entry> keyValuePair = array[i];
				if (keyValuePair.Key == null || !keyValuePair.Key.IsChatBubbleActive || keyValuePair.Value.Label == null || keyValuePair.Value.Label.text != (keyValuePair.Value.Applied ?? keyValuePair.Value.Original))
				{
					Forget(keyValuePair.Key);
				}
			}
		}
		string text2 = null;
		Delivery result;
		while (deliveries.TryDequeue(out result))
		{
			if (result.Completed != null)
			{
				if (cancellation == result.Completed)
				{
					cancellation = null;
				}
				if (result.Generation == generation && result.Completed.IsCancellationRequested)
				{
					text2 = "timeout";
				}
				result.Completed.Dispose();
			}
			else
			{
				if (result.Generation != generation || result.Entry.Bubble == null || !entries.TryGetValue(result.Entry.Bubble, out var value) || value != result.Entry || !value.Bubble.IsChatBubbleActive || value.Label == null || value.Label.text != value.Original)
				{
					continue;
				}
				if (result.Error != null)
				{
					text2 = result.Error;
					entries.Remove(value.Bubble);
					continue;
				}
				try
				{
					TMP_FontAsset font = CameraUI.FontFor(preferences.language);
					value.TranslatedMaterial = FontMaterial(value.Material, font);
					if (value.TranslatedMaterial != null)
					{
						value.NativeMaterials?.Add(value.TranslatedMaterial);
						ChatBubbleUI.PrepareFontChange(value.Bubble);
						value.Label.font = font;
						value.Label.fontSharedMaterial = value.TranslatedMaterial;
					}
					value.Label.richText = false;
					value.Applied = result.Text;
					value.Label.text = result.Text;
					value.Label.ForceMeshUpdate();
					ChatBubbleUI.Refresh(value.Bubble);
				}
				catch
				{
					Forget(value.Bubble);
					text2 = "response";
				}
			}
		}
		if (text2 != null)
		{
			enabled = false;
			Reset();
			ComfortMod.Instance?.NotifyTranslation(text2);
		}
		bool flag2 = trigger;
		trigger = false;
		if (!typing && !keyboardOpen && Application.isFocused)
		{
			try
			{
				InputField inputField = ((ViewManager.Instance == null) ? null : (InputField?.GetValue(ViewManager.Instance) as InputField));
				if (inputField == null || !inputField.isFocused)
				{
					flag2 |= Input.GetKeyDown((KeyCode)Enum.Parse(typeof(KeyCode), preferences.translationKey));
				}
			}
			catch
			{
			}
		}
		if (flag2 && Time.realtimeSinceStartup - lastKey >= 0.25f)
		{
			lastKey = Time.realtimeSinceStartup;
			if (enabled)
			{
				enabled = false;
				Reset();
				ComfortMod.Instance?.NotifyTranslation("restored");
				return;
			}
			if (!preferences.chatTranslation)
			{
				ComfortMod.Instance?.NotifyTranslation("disabled");
				return;
			}
			enabled = true;
			nextScan = 0f;
			flag = true;
			ComfortMod.Instance?.NotifyTranslation("chatEnabled");
		}
		if (enabled && flag && cancellation == null)
		{
			Start(preferences, service);
		}
	}

	private static void Start(ComfortMod.Preferences preferences, ContentTranslator service)
	{
		if (!(Bubbles.GetValue(null) is IDictionary dictionary))
		{
			return;
		}
		PlayerSetup instance = PlayerSetup.Instance;
		Camera camera = ((instance == null) ? Camera.main : instance.activeCam);
		if (camera == null)
		{
			return;
		}
		List<ChatBoxBubbleBehavior> list = new List<ChatBoxBubbleBehavior>();
		foreach (object value in dictionary.Values)
		{
			ChatBoxBubbleBehavior chatBoxBubbleBehavior = value as ChatBoxBubbleBehavior;
			if (chatBoxBubbleBehavior == null || !chatBoxBubbleBehavior.isActiveAndEnabled || !chatBoxBubbleBehavior.IsChatBubbleActive || chatBoxBubbleBehavior.Player == null || chatBoxBubbleBehavior.Player.IsLocalPlayer || entries.ContainsKey(chatBoxBubbleBehavior))
			{
				continue;
			}
			TMP_Text tMP_Text = Output.GetValue(chatBoxBubbleBehavior) as TMP_Text;
			if (tMP_Text == null || !tMP_Text.isActiveAndEnabled || string.IsNullOrWhiteSpace(tMP_Text.text))
			{
				continue;
			}
			if (camera != null)
			{
				Vector3 vector = camera.WorldToViewportPoint(tMP_Text.transform.position);
				if (vector.z <= 0f || vector.x < 0f || vector.x > 1f || vector.y < 0f || vector.y > 1f)
				{
					continue;
				}
			}
			list.Add(chatBoxBubbleBehavior);
		}
		Entry[] work = (from b in list
			select new Entry
			{
				Bubble = b,
				Label = (Output.GetValue(b) as TMP_Text),
				NativeMaterials = (Materials?.GetValue(b) as HashSet<Material>)
			} into e
			where e.Label != null
			select e).Select(delegate(Entry e)
		{
			e.Original = e.Label.text;
			e.Font = e.Label.font;
			e.Material = e.Label.fontSharedMaterial;
			e.RichText = e.Label.richText;
			e.Generation = generation;
			return e;
		}).ToArray();
		if (work.Length == 0)
		{
			return;
		}
		Entry[] array = work;
		foreach (Entry entry in array)
		{
			entries[entry.Bubble] = entry;
		}
		ContentTranslator.Options options = ComfortMod.TranslationOptions(preferences);
		string target = preferences.language;
		CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(90.0));
		cancellation = cts;
		Task.Run(async delegate
		{
			string stopError = null;
			Entry[] array2 = work;
			foreach (Entry e in array2)
			{
				if (cts.IsCancellationRequested)
				{
					break;
				}
				try
				{
					if (stopError != null)
					{
						deliveries.Enqueue(new Delivery
						{
							Entry = e,
							Generation = e.Generation,
							Error = stopError
						});
					}
					else
					{
						string[] array3 = await service.Translate(new string[1] { e.Original }, target, cts.Token, options).ConfigureAwait(continueOnCapturedContext: false);
						deliveries.Enqueue(new Delivery
						{
							Entry = e,
							Generation = e.Generation,
							Text = array3[0]
						});
					}
				}
				catch (OperationCanceledException)
				{
					break;
				}
				catch (ContentTranslator.Failure failure)
				{
					stopError = failure.Code;
					deliveries.Enqueue(new Delivery
					{
						Entry = e,
						Generation = e.Generation,
						Error = failure.Code
					});
				}
				catch
				{
					stopError = "network";
					deliveries.Enqueue(new Delivery
					{
						Entry = e,
						Generation = e.Generation,
						Error = "network"
					});
				}
			}
			deliveries.Enqueue(new Delivery
			{
				Completed = cts,
				Generation = work[0].Generation
			});
		});
	}
}
