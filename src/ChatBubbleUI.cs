using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ABI_RC.Systems.ChatBox;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ComfortUI;

internal static class ChatBubbleUI
{
	private sealed class Session
	{
		private readonly ChatBoxBubbleBehavior bubble;

		private readonly TMP_Text text;

		private readonly Image[] backgrounds;

		private readonly Transform messageRoot;

		private readonly Transform typingRoot;

		private readonly Image typingBackground;

		private readonly List<Image> typingFrames = new List<Image>();

		private readonly List<Image> arrows = new List<Image>();

		private Image typingArrow;

		private Vector3 nativeMessagePosition;

		private bool hasMessage;

		private bool hasTyping;

		private float cardHeight = 90f;

		private readonly List<Action> restore = new List<Action>();

		private readonly Color[] nativeColors = new Color[2];

		private ComfortMod.Preferences applied;

		private string content;

		private TMP_FontAsset font;

		private readonly FontStyles nativeStyle;

		private readonly FontWeight nativeWeight;

		internal Session(ChatBoxBubbleBehavior owner, TMP_Text label, Image hexagon, Image round)
		{
			bubble = owner;
			messageRoot = MessageRoot?.GetValue(owner) as Transform;
			typingRoot = TypingRoot?.GetValue(owner) as Transform;
			typingBackground = TypingBackground?.GetValue(owner) as Image;
			text = label;
			backgrounds = new Image[2] { hexagon, round };
			SaveRect(text.rectTransform);
			Vector4 margin = text.margin;
			TextAlignmentOptions alignment = text.alignment;
			Color color = text.color;
			FontStyles style = text.fontStyle;
			FontWeight weight = text.fontWeight;
			float size = text.fontSize;
			nativeStyle = style;
			nativeWeight = weight;
			float min = text.fontSizeMin;
			float max = text.fontSizeMax;
			bool auto = text.enableAutoSizing;
			bool wrapping = text.enableWordWrapping;
			TextOverflowModes overflow = text.overflowMode;
			restore.Add(delegate
			{
				if (text != null)
				{
					text.margin = margin;
					text.alignment = alignment;
					text.color = color;
					text.fontStyle = style;
					text.fontWeight = weight;
					text.fontSize = size;
					text.fontSizeMin = min;
					text.fontSizeMax = max;
					text.enableAutoSizing = auto;
					text.enableWordWrapping = wrapping;
					text.overflowMode = overflow;
				}
			});
			for (int num = 0; num < backgrounds.Length; num++)
			{
				int index = num;
				Image image = backgrounds[num];
				SaveRect(image.rectTransform);
				nativeColors[num] = image.color;
				Sprite sprite = image.sprite;
				Image.Type type = image.type;
				float density = image.pixelsPerUnitMultiplier;
				bool raycast = image.raycastTarget;
				restore.Add(delegate
				{
					if (image != null)
					{
						image.sprite = sprite;
						image.type = type;
						image.color = nativeColors[index];
						image.pixelsPerUnitMultiplier = density;
						image.raycastTarget = raycast;
					}
				});
			}
			if (messageRoot != null)
			{
				nativeMessagePosition = messageRoot.localPosition;
				restore.Add(delegate
				{
					if (messageRoot != null)
					{
						messageRoot.localPosition = nativeMessagePosition;
					}
				});
			}
			if (typingRoot != null)
			{
				Vector3 position = typingRoot.localPosition;
				Vector3 scale = typingRoot.localScale;
				restore.Add(delegate
				{
					if (typingRoot != null)
					{
						typingRoot.localPosition = position;
						typingRoot.localScale = scale;
					}
				});
			}
			if (typingBackground != null)
			{
				SaveImage(typingBackground);
			}
			if (!(TypingFrames?.GetValue(owner) is IList list))
			{
				return;
			}
			foreach (object item in list)
			{
				GameObject gameObject = item as GameObject;
				Image image2 = ((gameObject != null) ? gameObject.GetComponent<Image>() : null);
				if (image2 != null)
				{
					SaveImage(image2);
					typingFrames.Add(image2);
				}
			}
		}

		private void SaveImage(Image image)
		{
			SaveRect(image.rectTransform);
			Sprite sprite = image.sprite;
			Image.Type type = image.type;
			Color color = image.color;
			float density = image.pixelsPerUnitMultiplier;
			bool raycast = image.raycastTarget;
			restore.Add(delegate
			{
				if (image != null)
				{
					image.sprite = sprite;
					image.type = type;
					image.color = color;
					image.pixelsPerUnitMultiplier = density;
					image.raycastTarget = raycast;
				}
			});
		}

		internal void NativeLayoutChanged()
		{
			if (messageRoot != null)
			{
				nativeMessagePosition = messageRoot.localPosition;
			}
			applied = null;
		}

		private void SaveRect(RectTransform rect)
		{
			Vector2 min = rect.anchorMin;
			Vector2 max = rect.anchorMax;
			Vector2 pivot = rect.pivot;
			Vector2 position = rect.anchoredPosition;
			Vector2 size = rect.sizeDelta;
			restore.Add(delegate
			{
				if (rect != null)
				{
					rect.anchorMin = min;
					rect.anchorMax = max;
					rect.pivot = pivot;
					rect.anchoredPosition = position;
					rect.sizeDelta = size;
				}
			});
		}

		internal void NativeColorChanged()
		{
			for (int i = 0; i < backgrounds.Length; i++)
			{
				if (backgrounds[i] != null)
				{
					nativeColors[i] = backgrounds[i].color;
				}
			}
			applied = null;
		}

		internal void PrepareFontChange()
		{
			if (text != null)
			{
				text.fontStyle = nativeStyle;
				text.fontWeight = nativeWeight;
			}
			applied = null;
		}

		internal void Apply(ComfortMod.Preferences value)
		{
			if (text == null)
			{
				return;
			}
			bool flag = applied != value || content != text.text || font != text.font;
			bool flag2 = hasMessage != bubble.IsChatBubbleActive || hasTyping != bubble.IsTypingIndicatorActive;
			if (!flag && !flag2)
			{
				return;
			}
			string htmlString = value.background;
			switch (value.palette)
			{
			case "graphite":
				htmlString = "#282c33";
				break;
			case "warm":
				htmlString = "#302d29";
				break;
			case "mist":
				htmlString = "#29323a";
				break;
			case "lavender":
				htmlString = "#302c37";
				break;
			}
			if (!ColorUtility.TryParseHtmlString(htmlString, out var color))
			{
				color = new Color(0.16f, 0.17f, 0.2f);
			}
			float num = 0.2126f * Linear(color.r) + 0.7152f * Linear(color.g) + 0.0722f * Linear(color.b);
			text.color = ((num > 0.179f) ? new Color(0.07f, 0.09f, 0.11f) : new Color(0.97f, 0.98f, 1f));
			color.a = 0.94f;
			if (flag)
			{
				text.margin = new Vector4(24f, 16f, 24f, 16f);
				text.alignment = TextAlignmentOptions.MidlineLeft;
				text.enableWordWrapping = true;
				text.enableAutoSizing = true;
				text.fontSizeMin = 18f;
				TMP_Text tMP_Text = text;
				float fontSize = (text.fontSizeMax = (value.largeText ? 46 : 42));
				tMP_Text.fontSize = fontSize;
				text.overflowMode = TextOverflowModes.Ellipsis;
				text.fontStyle = nativeStyle;
				text.fontWeight = nativeWeight;
				float num3 = Math.Max(200f, Math.Min(740f, text.GetPreferredValues(text.text ?? "", float.PositiveInfinity, float.PositiveInfinity).x + 48f));
				float num4 = (cardHeight = Math.Max(90f, Math.Min(360f, text.GetPreferredValues(text.text ?? "", num3 - 48f, float.PositiveInfinity).y + 32f)));
				Place(text.rectTransform, num3, num4);
				Image[] array = backgrounds;
				foreach (Image image in array)
				{
					if (image != null)
					{
						image.sprite = Card();
						image.type = Image.Type.Sliced;
						image.pixelsPerUnitMultiplier = 1f;
						image.color = color;
						image.raycastTarget = false;
						Place(image.rectTransform, num3, num4);
						Image image2 = ArrowFor(image);
						image2.color = color;
						image2.material = image.material;
						Place(image2.rectTransform, 40f, 24f);
						image2.rectTransform.anchoredPosition = new Vector2(0f, (0f - num4) / 2f - 11f);
					}
				}
			}
			Vector3 localScale = ((messageRoot != null) ? messageRoot.localScale : Vector3.one);
			Vector3 localPosition = nativeMessagePosition;
			localPosition.y += (cardHeight - 90f) * 0.5f * localScale.y;
			if (messageRoot != null)
			{
				messageRoot.localPosition = localPosition;
			}
			if (typingBackground != null)
			{
				typingBackground.sprite = Card();
				typingBackground.type = Image.Type.Sliced;
				typingBackground.pixelsPerUnitMultiplier = 1f;
				typingBackground.color = color;
				typingBackground.raycastTarget = false;
				Place(typingBackground.rectTransform, 190f, 88f);
				for (int j = 0; j < typingFrames.Count; j++)
				{
					if (typingFrames[j] != null)
					{
						Image image3 = typingFrames[j];
						image3.sprite = Dots((!value.reducedMotion) ? j : 0);
						image3.type = Image.Type.Simple;
						image3.color = text.color;
						image3.raycastTarget = false;
						Place(image3.rectTransform, 120f, 40f);
					}
				}
				typingArrow = ArrowFor(typingBackground);
				typingArrow.color = color;
				typingArrow.material = typingBackground.material;
				Place(typingArrow.rectTransform, 36f, 22f);
				typingArrow.rectTransform.anchoredPosition = new Vector2(0f, -54f);
				typingArrow.gameObject.SetActive(!bubble.IsChatBubbleActive);
				if (typingRoot != null)
				{
					Vector3 localPosition2 = nativeMessagePosition;
					if (bubble.IsChatBubbleActive)
					{
						localPosition2.y = localPosition.y + (cardHeight / 2f + 64f) * localScale.y;
					}
					typingRoot.localPosition = localPosition2;
					typingRoot.localScale = localScale;
				}
			}
			hasMessage = bubble.IsChatBubbleActive;
			hasTyping = bubble.IsTypingIndicatorActive;
			content = text.text;
			font = text.font;
			applied = value;
		}

		private Image ArrowFor(Image background)
		{
			foreach (Image arrow in arrows)
			{
				if (arrow != null && arrow.transform.parent == background.transform)
				{
					return arrow;
				}
			}
			GameObject gameObject = new GameObject("ComfortUI-Chat-Pointer", typeof(RectTransform), typeof(Image));
			gameObject.layer = background.gameObject.layer;
			gameObject.transform.SetParent(background.transform, worldPositionStays: false);
			Image component = gameObject.GetComponent<Image>();
			component.sprite = Pointer();
			component.raycastTarget = false;
			component.material = background.material;
			arrows.Add(component);
			return component;
		}

		internal void Restore()
		{
			foreach (Action item in restore)
			{
				try
				{
					item();
				}
				catch
				{
				}
			}
			foreach (Image arrow in arrows)
			{
				if (arrow != null)
				{
					arrow.gameObject.SetActive(value: false);
					UnityEngine.Object.Destroy(arrow.gameObject);
				}
			}
			arrows.Clear();
		}
	}

	private static readonly FieldInfo Bubbles = AccessTools.Field(typeof(ChatBoxBubbleBehavior), "ChatBoxes");

	private static readonly FieldInfo Output = AccessTools.Field(typeof(ChatBoxBubbleBehavior), "textBubbleOutputTMP");

	private static readonly FieldInfo Hexagon = AccessTools.Field(typeof(ChatBoxBubbleBehavior), "textBubbleHexagonImg");

	private static readonly FieldInfo Round = AccessTools.Field(typeof(ChatBoxBubbleBehavior), "textBubbleRoundImg");

	private static readonly FieldInfo MessageRoot = AccessTools.Field(typeof(ChatBoxBubbleBehavior), "textBubbleTransform");

	private static readonly FieldInfo TypingRoot = AccessTools.Field(typeof(ChatBoxBubbleBehavior), "typingTransform");

	private static readonly FieldInfo TypingBackground = AccessTools.Field(typeof(ChatBoxBubbleBehavior), "typingBackground");

	private static readonly FieldInfo TypingFrames = AccessTools.Field(typeof(ChatBoxBubbleBehavior), "typingGoChildren");

	private static readonly Dictionary<ChatBoxBubbleBehavior, Session> sessions = new Dictionary<ChatBoxBubbleBehavior, Session>();

	private static readonly HashSet<ChatBoxBubbleBehavior> failed = new HashSet<ChatBoxBubbleBehavior>();

	private static readonly List<ChatBoxBubbleBehavior> removed = new List<ChatBoxBubbleBehavior>();

	private static ComfortMod.Preferences current;

	private static Sprite card;

	private static Texture2D texture;

	private static Sprite pointer;

	private static Texture2D pointerTexture;

	private static readonly Sprite[] dots = new Sprite[6];

	private static readonly Texture2D[] dotTextures = new Texture2D[6];

	private static float nextScan;

	private static bool installed;

	internal static void Install(HarmonyLib.Harmony harmony, Func<ComfortMod.Preferences> source)
	{
		if (Bubbles == null || Output == null || Hexagon == null || Round == null)
		{
			throw new MissingFieldException("Native ChatBox UI unavailable");
		}
		current = source();
		harmony.Patch(AccessTools.Method(typeof(ChatBoxBubbleBehavior), "Start"), null, new HarmonyMethod(typeof(ChatBubbleUI), "Refresh"));
		harmony.Patch(AccessTools.Method(typeof(ChatBoxBubbleBehavior), "SetColor"), null, new HarmonyMethod(typeof(ChatBubbleUI), "AfterColor"));
		harmony.Patch(AccessTools.Method(typeof(ChatBoxBubbleBehavior), "OnMessage"), null, new HarmonyMethod(typeof(ChatBubbleUI), "Refresh"));
		harmony.Patch(AccessTools.Method(typeof(ChatBoxBubbleBehavior), "OnDestroy"), new HarmonyMethod(typeof(ChatBubbleUI), "Remove"));
		harmony.Patch(AccessTools.Method(typeof(ChatBoxBubbleBehavior), "OnTyping"), null, new HarmonyMethod(typeof(ChatBubbleUI), "Refresh"));
		harmony.Patch(AccessTools.Method(typeof(ChatBoxBubbleBehavior), "StopTyping"), null, new HarmonyMethod(typeof(ChatBubbleUI), "Refresh"));
		harmony.Patch(AccessTools.Method(typeof(ChatBoxBubbleBehavior), "UpdateChatBox"), null, new HarmonyMethod(typeof(ChatBubbleUI), "AfterNativeLayout"));
		installed = true;
	}

	internal static void Tick(ComfortMod.Preferences preferences)
	{
		if (!installed)
		{
			return;
		}
		bool flag = current != preferences;
		current = preferences;
		if (!preferences.theme || !preferences.chatBubbleTheme)
		{
			RestoreSessions();
		}
		else
		{
			if (!flag && Time.realtimeSinceStartup < nextScan)
			{
				return;
			}
			nextScan = Time.realtimeSinceStartup + 0.25f;
			if (Bubbles.GetValue(null) is IDictionary dictionary)
			{
				foreach (object value in dictionary.Values)
				{
					Refresh(value as ChatBoxBubbleBehavior);
				}
			}
			removed.Clear();
			foreach (KeyValuePair<ChatBoxBubbleBehavior, Session> session in sessions)
			{
				if (session.Key == null)
				{
					removed.Add(session.Key);
				}
			}
			foreach (ChatBoxBubbleBehavior item in removed)
			{
				Remove(item);
			}
		}
	}

	internal static void Refresh(ChatBoxBubbleBehavior __instance)
	{
		if (!installed || current == null || !current.theme || !current.chatBubbleTheme || __instance == null || failed.Contains(__instance))
		{
			return;
		}
		try
		{
			if (!sessions.TryGetValue(__instance, out var value))
			{
				TMP_Text tMP_Text = Output.GetValue(__instance) as TMP_Text;
				Image image = Hexagon.GetValue(__instance) as Image;
				Image image2 = Round.GetValue(__instance) as Image;
				if (tMP_Text == null || image == null || image2 == null)
				{
					return;
				}
				value = new Session(__instance, tMP_Text, image, image2);
				sessions.Add(__instance, value);
			}
			value.Apply(current);
		}
		catch (Exception ex)
		{
			Remove(__instance);
			failed.Add(__instance);
			if (failed.Count <= 3)
			{
				ComfortMod.Instance?.LoggerInstance.Warning("Chat bubble styling skipped: " + ex.GetType().Name);
			}
		}
	}

	private static void AfterColor(ChatBoxBubbleBehavior __instance)
	{
		if (sessions.TryGetValue(__instance, out var value))
		{
			value.NativeColorChanged();
		}
		Refresh(__instance);
	}

	private static void AfterNativeLayout(ChatBoxBubbleBehavior __instance)
	{
		if (sessions.TryGetValue(__instance, out var value))
		{
			value.NativeLayoutChanged();
		}
		Refresh(__instance);
	}

	internal static void PrepareFontChange(ChatBoxBubbleBehavior bubble)
	{
		if (bubble != null && sessions.TryGetValue(bubble, out var value))
		{
			value.PrepareFontChange();
		}
	}

	private static void Remove(ChatBoxBubbleBehavior __instance)
	{
		if ((object)__instance != null)
		{
			if (sessions.TryGetValue(__instance, out var value))
			{
				value.Restore();
				sessions.Remove(__instance);
			}
			failed.Remove(__instance);
		}
	}

	private static void RestoreSessions()
	{
		foreach (Session value in sessions.Values)
		{
			value.Restore();
		}
		sessions.Clear();
		failed.Clear();
	}

	internal static void Reset()
	{
		installed = false;
		RestoreSessions();
		current = null;
		nextScan = 0f;
		if (card != null)
		{
			UnityEngine.Object.Destroy(card);
		}
		if (texture != null)
		{
			UnityEngine.Object.Destroy(texture);
		}
		card = null;
		texture = null;
		if (pointer != null)
		{
			UnityEngine.Object.Destroy(pointer);
		}
		if (pointerTexture != null)
		{
			UnityEngine.Object.Destroy(pointerTexture);
		}
		pointer = null;
		pointerTexture = null;
		for (int i = 0; i < dots.Length; i++)
		{
			if (dots[i] != null)
			{
				UnityEngine.Object.Destroy(dots[i]);
			}
			if (dotTextures[i] != null)
			{
				UnityEngine.Object.Destroy(dotTextures[i]);
			}
			dots[i] = null;
			dotTextures[i] = null;
		}
	}

	private static Sprite Card()
	{
		if (card != null)
		{
			return card;
		}
		texture = new Texture2D(64, 64, TextureFormat.RGBA32, mipChain: false)
		{
			name = "ComfortUI-Chat-Card",
			wrapMode = TextureWrapMode.Clamp
		};
		Color32[] array = new Color32[4096];
		for (int i = 0; i < 64; i++)
		{
			for (int j = 0; j < 64; j++)
			{
				int num = Mathf.Max(12 - j, j - 51, 0);
				int num2 = Mathf.Max(12 - i, i - 51, 0);
				array[i * 64 + j] = new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue, (byte)(Mathf.Clamp01(12.5f - Mathf.Sqrt(num * num + num2 * num2)) * 255f));
			}
		}
		texture.SetPixels32(array);
		texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		card = Sprite.Create(texture, new Rect(0f, 0f, 64f, 64f), new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect, new Vector4(12f, 12f, 12f, 12f));
		return card;
	}

	private static void Place(RectTransform rect, float width, float height)
	{
		Vector2 vector = (rect.pivot = new Vector2(0.5f, 0.5f));
		Vector2 anchorMin = (rect.anchorMax = vector);
		rect.anchorMin = anchorMin;
		rect.anchoredPosition = Vector2.zero;
		rect.sizeDelta = new Vector2(width, height);
	}

	private static Sprite Pointer()
	{
		if (pointer != null)
		{
			return pointer;
		}
		pointerTexture = new Texture2D(40, 24, TextureFormat.RGBA32, mipChain: false)
		{
			name = "ComfortUI-Chat-Pointer",
			wrapMode = TextureWrapMode.Clamp
		};
		Color32[] array = new Color32[960];
		for (int i = 0; i < 24; i++)
		{
			for (int j = 0; j < 40; j++)
			{
				float num = Mathf.Clamp01(((float)i + 0.5f) * 40f / 48f + 0.5f - Math.Abs((float)j + 0.5f - 20f));
				array[i * 40 + j] = new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue, (byte)(num * 255f));
			}
		}
		pointerTexture.SetPixels32(array);
		pointerTexture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		pointer = Sprite.Create(pointerTexture, new Rect(0f, 0f, 40f, 24f), new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect, Vector4.zero);
		return pointer;
	}

	private static Sprite Dots(int frame)
	{
		frame %= dots.Length;
		if (dots[frame] != null)
		{
			return dots[frame];
		}
		Texture2D texture2D = new Texture2D(120, 40, TextureFormat.RGBA32, mipChain: false)
		{
			name = "ComfortUI-Typing-Dots-" + frame,
			wrapMode = TextureWrapMode.Clamp
		};
		Color32[] array = new Color32[4800];
		for (int i = 0; i < 40; i++)
		{
			for (int j = 0; j < 120; j++)
			{
				float num = 0f;
				for (int k = 0; k < 3; k++)
				{
					float num2 = (float)j + 0.5f - (float)(28 + k * 32);
					float num3 = (float)i + 0.5f - 20f;
					float num4 = Mathf.Clamp01(8.5f - Mathf.Sqrt(num2 * num2 + num3 * num3));
					float num5 = 0.62f + 0.38f * (float)Math.Cos((double)(frame - k * 2) * Math.PI / 3.0);
					num = Math.Max(num, num4 * num5);
				}
				array[i * 120 + j] = new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue, (byte)(num * 255f));
			}
		}
		texture2D.SetPixels32(array);
		texture2D.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		dotTextures[frame] = texture2D;
		dots[frame] = Sprite.Create(texture2D, new Rect(0f, 0f, 120f, 40f), new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect, Vector4.zero);
		return dots[frame];
	}

	private static float Linear(float channel)
	{
		if (!(channel <= 0.04045f))
		{
			return (float)Math.Pow((channel + 0.055f) / 1.055f, 2.4);
		}
		return channel / 12.92f;
	}
}
