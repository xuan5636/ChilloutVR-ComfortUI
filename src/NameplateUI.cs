using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using ABI_RC.Core.Player;
using ABI_RC.Systems.PlayerColors;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ComfortUI;

internal static class NameplateUI
{
	private sealed class Session
	{
		internal readonly PlayerNameplate Plate;

		private readonly List<Action> restore = new List<Action>();

		private readonly Image speaking;

		private readonly Outline trim;

		private readonly bool ownsTrim;

		private Color background;

		private Color accent;

		private Color foreground;

		private bool? active;

		internal Session(PlayerNameplate plate)
		{
			Session session = this;
			Plate = plate;
			SaveImage(plate.nameplateBackground);
			SaveImage(plate.friendsIndicator);
			SaveText(plate.usrNameText);
			SaveText(plate.rankText);
			if (plate.playerImage != null)
			{
				SaveRect(plate.playerImage.rectTransform);
			}
			GameObject gameObject = new GameObject("Comfort-Speaking", typeof(RectTransform), typeof(Image));
			try
			{
				trim = plate.nameplateBackground.GetComponent<Outline>();
				if (trim != null)
				{
					bool enabled = trim.enabled;
					Color colour = trim.effectColor;
					Vector2 distance = trim.effectDistance;
					bool useAlpha = trim.useGraphicAlpha;
					restore.Add(delegate
					{
						if (session.trim != null)
						{
							session.trim.enabled = enabled;
							session.trim.effectColor = colour;
							session.trim.effectDistance = distance;
							session.trim.useGraphicAlpha = useAlpha;
						}
					});
				}
				else
				{
					trim = plate.nameplateBackground.gameObject.AddComponent<Outline>();
					ownsTrim = true;
				}
				gameObject.layer = plate.nameplateBackground.gameObject.layer;
				gameObject.transform.SetParent(plate.nameplateBackground.transform, worldPositionStays: false);
				speaking = gameObject.GetComponent<Image>();
				speaking.raycastTarget = false;
				speaking.material = plate.nameplateBackground.material;
				speaking.sprite = Card();
				speaking.type = Image.Type.Sliced;
				speaking.pixelsPerUnitMultiplier = 12f;
				speaking.enabled = false;
			}
			catch
			{
				if (ownsTrim && trim != null)
				{
					UnityEngine.Object.Destroy(trim);
				}
				UnityEngine.Object.Destroy(gameObject);
				throw;
			}
		}

		private void SaveRect(RectTransform rect)
		{
			Vector2 min = rect.anchorMin;
			Vector2 max = rect.anchorMax;
			Vector2 pivot = rect.pivot;
			Vector2 position = rect.anchoredPosition;
			Vector2 size = rect.sizeDelta;
			Quaternion rotation = rect.localRotation;
			restore.Add(delegate
			{
				if (rect != null)
				{
					rect.anchorMin = min;
					rect.anchorMax = max;
					rect.pivot = pivot;
					rect.anchoredPosition = position;
					rect.sizeDelta = size;
					rect.localRotation = rotation;
				}
			});
		}

		private void SaveImage(Image image)
		{
			if (image == null)
			{
				return;
			}
			SaveRect(image.rectTransform);
			Sprite sprite = image.sprite;
			Image.Type type = image.type;
			Color colour = image.color;
			float density = image.pixelsPerUnitMultiplier;
			restore.Add(delegate
			{
				if (image != null)
				{
					image.sprite = sprite;
					image.type = type;
					image.color = colour;
					image.pixelsPerUnitMultiplier = density;
				}
			});
		}

		private void SaveText(TMP_Text text)
		{
			if (text == null)
			{
				return;
			}
			SaveRect(text.rectTransform);
			Vector4 margin = text.margin;
			FontStyles style = text.fontStyle;
			FontWeight weight = text.fontWeight;
			float min = text.fontSizeMin;
			float max = text.fontSizeMax;
			float size = text.fontSize;
			bool automatic = text.enableAutoSizing;
			TextAlignmentOptions alignment = text.alignment;
			TextOverflowModes overflow = text.overflowMode;
			Color colour = text.color;
			restore.Add(delegate
			{
				if (text != null)
				{
					text.margin = margin;
					text.fontStyle = style;
					text.fontWeight = weight;
					text.fontSizeMin = min;
					text.fontSizeMax = max;
					text.fontSize = size;
					text.enableAutoSizing = automatic;
					text.alignment = alignment;
					text.overflowMode = overflow;
					text.color = colour;
				}
			});
		}

		internal void Layout(ComfortMod.Preferences value, bool nativeRefresh)
		{
			string htmlString = value.background;
			string htmlString2 = value.accent;
			switch (value.palette)
			{
			case "graphite":
				htmlString = "#282c33";
				htmlString2 = "#c1cbdc";
				break;
			case "warm":
				htmlString = "#302d29";
				htmlString2 = "#dfcdb5";
				break;
			case "mist":
				htmlString = "#29323a";
				htmlString2 = "#bfd4e2";
				break;
			case "lavender":
				htmlString = "#302c37";
				htmlString2 = "#d7c4e2";
				break;
			}
			ColorUtility.TryParseHtmlString(htmlString, out background);
			ColorUtility.TryParseHtmlString(htmlString2, out accent);
			float num = 0.2126f * Linear(background.r) + 0.7152f * Linear(background.g) + 0.0722f * Linear(background.b);
			foreground = ((num > 0.179f) ? new Color(0.07f, 0.09f, 0.11f) : new Color(0.97f, 0.98f, 1f));
			background.a = 0.94f;
			bool num2 = Plate.playerImage != null && Plate.playerImage.gameObject.activeSelf;
			Plate.nameplateBackground.sprite = Card();
			Plate.nameplateBackground.type = Image.Type.Sliced;
			Plate.nameplateBackground.pixelsPerUnitMultiplier = 1f;
			TMP_Text usrNameText = Plate.usrNameText;
			usrNameText.margin = Vector4.zero;
			usrNameText.alignment = TextAlignmentOptions.Left;
			usrNameText.enableAutoSizing = true;
			float fontSize = (usrNameText.fontSizeMax = (value.largeText ? 0.27f : 0.25f));
			usrNameText.fontSize = fontSize;
			usrNameText.fontSizeMin = 0.12f;
			usrNameText.overflowMode = TextOverflowModes.Ellipsis;
			bool flag = Plate.rankText != null && Plate.rankText.enabled && Plate.rankText.gameObject.activeSelf && !string.IsNullOrWhiteSpace(Plate.rankText.text);
			float num4 = (num2 ? 0.61f : 0.16f);
			float num5 = Math.Max(1.55f, Math.Min(3.2f, usrNameText.GetPreferredValues(usrNameText.text).x + num4 + 0.38f));
			float num6 = (0f - num5) / 2f;
			float num7 = num5 - num4 - 0.28f;
			float x = num6 + num4 + num7 / 2f;
			Place(Plate.nameplateBackground.rectTransform, 0f, 0.06f, num5, flag ? 0.56f : 0.48f);
			Place(usrNameText.rectTransform, x, flag ? 0.15f : 0.06f, num7, 0.29f);
			Place(speaking.rectTransform, 0f, flag ? (-0.25f) : (-0.21f), num5 - 0.24f, 0.022f);
			TMP_FontWeightPair[] array = ((usrNameText.font != null) ? usrNameText.font.fontWeightTable : null);
			if (array != null && array.Length > 7 && array[7].regularTypeface == null && array[7].italicTypeface == null)
			{
				usrNameText.fontWeight = FontWeight.Bold;
				usrNameText.fontStyle |= FontStyles.Bold;
			}
			usrNameText.color = foreground;
			if (Plate.rankText != null)
			{
				Place(Plate.rankText.rectTransform, x, -0.075f, num7, 0.15f);
				Plate.rankText.margin = Vector4.zero;
				Plate.rankText.alignment = TextAlignmentOptions.Left;
				Plate.rankText.overflowMode = TextOverflowModes.Ellipsis;
				Plate.rankText.fontSize = 0.105f;
				Plate.rankText.color = foreground;
			}
			if (Plate.playerImage != null)
			{
				Place(Plate.playerImage.rectTransform, num6 + 0.3f, 0f, 0.4f, 0.4f);
			}
			if (Plate.friendsIndicator != null)
			{
				Place(Plate.friendsIndicator.rectTransform, num5 / 2f - 0.14f, 0f, 0.17f, 0.22f);
				Plate.friendsIndicator.color = accent;
			}
			Speaking(Plate.Player.IsMicActive(), nativeRepainted: true);
		}

		internal void Speaking(bool value, bool nativeRepainted)
		{
			if (!(Plate == null) && !(Plate.nameplateBackground == null) && (nativeRepainted || active != value))
			{
				active = value;
				Plate.nameplateBackground.color = background;
				if (speaking != null)
				{
					speaking.color = accent;
					speaking.enabled = value;
				}
				if (nativeRepainted)
				{
					RefreshTrim();
				}
			}
		}

		internal void RefreshTrim()
		{
			if (trim == null)
			{
				return;
			}
			Color primaryColor = accent;
			string playerId = Plate.Player.PlayerId;
			if (!string.IsNullOrEmpty(playerId))
			{
				try
				{
					primaryColor = PlayerColorsManager.GetPlayerColors(playerId).PrimaryColor;
				}
				catch
				{
				}
			}
			if (!Finite(primaryColor.r) || !Finite(primaryColor.g) || !Finite(primaryColor.b))
			{
				primaryColor = accent;
			}
			primaryColor = new Color(Mathf.Clamp01(primaryColor.r), Mathf.Clamp01(primaryColor.g), Mathf.Clamp01(primaryColor.b), 0.65f);
			if (!trim.effectColor.Equals(primaryColor))
			{
				trim.effectColor = primaryColor;
			}
			Vector2 effectDistance = trim.effectDistance;
			if (effectDistance.x != 0.015f || effectDistance.y != 0.015f)
			{
				trim.effectDistance = new Vector2(0.015f, 0.015f);
			}
			if (trim.useGraphicAlpha)
			{
				trim.useGraphicAlpha = false;
			}
			if (!trim.enabled)
			{
				trim.enabled = true;
			}
		}

		private static bool Finite(float value)
		{
			if (!float.IsNaN(value))
			{
				return !float.IsInfinity(value);
			}
			return false;
		}

		internal void Restore()
		{
			foreach (Action item in restore)
			{
				item();
			}
			restore.Clear();
			Release();
		}

		internal void Release()
		{
			if (speaking != null)
			{
				UnityEngine.Object.Destroy(speaking.gameObject);
			}
			if (ownsTrim && trim != null)
			{
				UnityEngine.Object.Destroy(trim);
			}
		}
	}

	private static readonly Dictionary<PlayerNameplate, Session> sessions = new Dictionary<PlayerNameplate, Session>();

	private static readonly HashSet<PlayerNameplate> failed = new HashSet<PlayerNameplate>();

	private static readonly MethodInfo RefreshNative = AccessTools.Method(typeof(PlayerNameplate), "UpdateNamePlateSettings");

	private static readonly BindingFlags InstanceMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

	private static readonly BindingFlags StaticMembers = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

	private static object activeNameplateList;

	private static PropertyInfo activeItemsProperty;

	private static FieldInfo activeItemsField;

	private static PropertyInfo activeCountProperty;

	private static FieldInfo activeCountField;

	private static ComfortMod.Preferences current;

	private static bool installed;

	private static bool restoring;

	private static float nextScan;

	private static Sprite card;

	private static Texture2D texture;

	private static int warnings;

	private static int playerColoursChanged;

	internal static void Install(HarmonyLib.Harmony harmony, Func<ComfortMod.Preferences> source)
	{
		current = source();
		harmony.Patch(RefreshNative, null, new HarmonyMethod(typeof(NameplateUI), "AfterSettings"));
		harmony.Patch(AccessTools.Method(typeof(PlayerNameplate), "UpdateNamePlateState"), new HarmonyMethod(typeof(NameplateUI), "BeforeState"), new HarmonyMethod(typeof(NameplateUI), "AfterState"));
		harmony.Patch(AccessTools.Method(typeof(PlayerNameplate), "OnDestroy"), new HarmonyMethod(typeof(NameplateUI), "BeforeDestroy"));
		CacheActiveNameplates();
		PlayerColorsManager.OnRemotePlayerColorChanged = (Action<PlayerBase, PlayerColors>)Delegate.Combine(PlayerColorsManager.OnRemotePlayerColorChanged, new Action<PlayerBase, PlayerColors>(OnPlayerColoursChanged));
		installed = true;
	}

	private static void OnPlayerColoursChanged(PlayerBase player, PlayerColors colours)
	{
		Interlocked.Exchange(ref playerColoursChanged, 1);
	}

	private static void CacheActiveNameplates()
	{
		try
		{
			FieldInfo activeField = typeof(PlayerNameplate).GetField("Active", StaticMembers);
			activeNameplateList = activeField?.GetValue(null);
			Type listType = activeNameplateList?.GetType();
			if (listType == null)
			{
				return;
			}
			activeItemsProperty = listType.GetProperty("Items", InstanceMembers);
			activeItemsField = listType.GetField("Items", InstanceMembers);
			activeCountProperty = listType.GetProperty("Count", InstanceMembers);
			activeCountField = listType.GetField("Count", InstanceMembers);
		}
		catch (Exception ex)
		{
			activeNameplateList = null;
			if (warnings++ < 3)
			{
				ComfortMod.Instance?.LoggerInstance.Warning("Nameplate list compatibility unavailable: " + ex.GetType().Name);
			}
		}
	}

	private static PlayerNameplate[] ReadActiveNameplates(out int count)
	{
		count = 0;
		if (activeNameplateList == null)
		{
			return null;
		}
		try
		{
			object rawItems = activeItemsProperty != null
				? activeItemsProperty.GetValue(activeNameplateList, null)
				: activeItemsField?.GetValue(activeNameplateList);
			PlayerNameplate[] items = rawItems as PlayerNameplate[];
			if (items == null)
			{
				return null;
			}
			object rawCount = activeCountProperty != null
				? activeCountProperty.GetValue(activeNameplateList, null)
				: activeCountField?.GetValue(activeNameplateList);
			count = rawCount == null ? items.Length : Convert.ToInt32(rawCount);
			count = Math.Max(0, Math.Min(count, items.Length));
			return items;
		}
		catch (Exception ex)
		{
			if (warnings++ < 3)
			{
				ComfortMod.Instance?.LoggerInstance.Warning("Nameplate list read failed: " + ex.GetType().Name);
			}
			return null;
		}
	}

	private static bool Eligible(PlayerNameplate plate)
	{
		if (installed && !restoring && current != null && current.theme && current.nameplateTheme && plate != null && plate.Player != null && !plate.Player.IsLocalPlayer && plate.usrNameText != null)
		{
			return plate.nameplateBackground != null;
		}
		return false;
	}

	internal static void AfterSettings(PlayerNameplate __instance)
	{
		Apply(__instance, nativeRefresh: true);
	}

	private static void Apply(PlayerNameplate __instance, bool nativeRefresh, bool colourOnly = false)
	{
		if (!Eligible(__instance) || failed.Contains(__instance))
		{
			return;
		}
		Session value = null;
		try
		{
			if (!sessions.TryGetValue(__instance, out value))
			{
				sessions.Add(__instance, value = new Session(__instance));
				value.Layout(current, nativeRefresh);
			}
			else if (colourOnly)
			{
				value.RefreshTrim();
			}
			else
			{
				value.Layout(current, nativeRefresh);
			}
		}
		catch (Exception ex)
		{
			value?.Restore();
			sessions.Remove(__instance);
			failed.Add(__instance);
			if (warnings++ < 3)
			{
				ComfortMod.Instance?.LoggerInstance.Warning("Nameplate theme restored: " + ex.GetType().Name);
			}
		}
	}

	internal static void BeforeState(bool ____isColorDirty, out bool __state)
	{
		__state = ____isColorDirty;
	}

	internal static void AfterState(PlayerNameplate __instance, bool ____wasMicActive, bool __state)
	{
		if (!restoring && installed && current != null && current.theme && current.nameplateTheme && sessions.TryGetValue(__instance, out var value))
		{
			value.Speaking(____wasMicActive, __state);
		}
	}

	internal static void BeforeDestroy(PlayerNameplate __instance)
	{
		if (sessions.TryGetValue(__instance, out var value))
		{
			sessions.Remove(__instance);
			value.Release();
		}
		failed.Remove(__instance);
	}

	internal static void Tick(ComfortMod.Preferences value)
	{
		if (!installed)
		{
			return;
		}
		bool flag = Interlocked.Exchange(ref playerColoursChanged, 0) != 0;
		bool flag2 = value != current;
		current = value;
		if (flag2 && (!value.theme || !value.nameplateTheme))
		{
			RestoreSessions();
		}
		if (!value.theme || !value.nameplateTheme || (!flag2 && !flag && Time.realtimeSinceStartup < nextScan))
		{
			return;
		}
		nextScan = Time.realtimeSinceStartup + 1f;
		PlayerNameplate[] activePlates = ReadActiveNameplates(out int activeCount);
		for (int index = 0; activePlates != null && index < activeCount; index++)
		{
			PlayerNameplate playerNameplate = activePlates[index];
			if (Eligible(playerNameplate))
			{
				Apply(playerNameplate, nativeRefresh: false, !flag2);
			}
		}
		List<PlayerNameplate> list = new List<PlayerNameplate>();
		foreach (KeyValuePair<PlayerNameplate, Session> session in sessions)
		{
			if (session.Key == null)
			{
				session.Value.Release();
				list.Add(session.Key);
			}
		}
		foreach (PlayerNameplate item in list)
		{
			sessions.Remove(item);
		}
		failed.RemoveWhere((PlayerNameplate plate) => plate == null);
	}

	private static void RestoreSessions()
	{
		restoring = true;
		try
		{
			foreach (Session value in sessions.Values)
			{
				value.Restore();
				if (value.Plate != null && value.Plate.Player != null)
				{
					try
					{
						RefreshNative.Invoke(value.Plate, null);
					}
					catch
					{
					}
				}
			}
			sessions.Clear();
			failed.Clear();
		}
		finally
		{
			restoring = false;
		}
	}

	internal static void Reset()
	{
		PlayerColorsManager.OnRemotePlayerColorChanged = (Action<PlayerBase, PlayerColors>)Delegate.Remove(PlayerColorsManager.OnRemotePlayerColorChanged, new Action<PlayerBase, PlayerColors>(OnPlayerColoursChanged));
		Interlocked.Exchange(ref playerColoursChanged, 0);
		installed = false;
		RestoreSessions();
		current = null;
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
	}

	private static Sprite Card()
	{
		if (card != null)
		{
			return card;
		}
		texture = new Texture2D(64, 64, TextureFormat.RGBA32, mipChain: false)
		{
			name = "ComfortUI-Nameplate-Card",
			wrapMode = TextureWrapMode.Clamp
		};
		Color32[] array = new Color32[4096];
		for (int i = 0; i < 64; i++)
		{
			for (int j = 0; j < 64; j++)
			{
				int num = Mathf.Max(8 - j, j - 55, 0);
				int num2 = Mathf.Max(8 - i, i - 55, 0);
				array[i * 64 + j] = new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue, (byte)(Mathf.Clamp01(8.5f - Mathf.Sqrt(num * num + num2 * num2)) * 255f));
			}
		}
		texture.SetPixels32(array);
		texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		card = Sprite.Create(texture, new Rect(0f, 0f, 64f, 64f), new Vector2(0.5f, 0.5f), 6400f, 0u, SpriteMeshType.FullRect, new Vector4(8f, 8f, 8f, 8f));
		return card;
	}

	private static void Place(RectTransform rect, float x, float y, float w, float h)
	{
		Vector2 vector = (rect.pivot = new Vector2(0.5f, 0.5f));
		Vector2 anchorMin = (rect.anchorMax = vector);
		rect.anchorMin = anchorMin;
		rect.anchoredPosition = new Vector2(x, y);
		rect.sizeDelta = new Vector2(w, h);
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
