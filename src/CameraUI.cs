using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ABI_RC.Core.Savior;
using ABI_RC.Systems.Camera;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ComfortUI;

internal static class CameraUI
{
	private sealed class TextState
	{
		internal TMP_Text Node;

		internal string Original;

		internal string Applied;

		internal string Source;

		internal TMP_FontAsset Font;

		internal Color Color;

		internal float Size;
	}

	private sealed class ModState
	{
		internal VisualMod Mod;

		internal RectTransform Wrapper;

		internal CameraGroup Group;

		internal TMP_Text Caption;

		internal string Name;
	}

	private sealed class Session
	{
		internal readonly PortableCamera Camera;

		private readonly PortableCameraSetting fov;

		private readonly RectTransform canvas;

		private readonly Dictionary<TMP_Text, TextState> text = new Dictionary<TMP_Text, TextState>();

		private readonly List<Action> restore = new List<Action>();

		private readonly HashSet<int> savedRects = new HashSet<int>();

		private readonly HashSet<int> savedImages = new HashSet<int>();

		private readonly HashSet<int> savedButtons = new HashSet<int>();

		private readonly List<GameObject> owned = new List<GameObject>();

		private readonly List<ModState> mods = new List<ModState>();

		private readonly List<KeyValuePair<TMP_Text, string>> captions = new List<KeyValuePair<TMP_Text, string>>();

		private readonly Dictionary<TMP_Text, float> captionSizes = new Dictionary<TMP_Text, float>();

		private RectTransform common;

		private RectTransform drawer;

		private RectTransform modeOverlay;

		private Vector3 modeOverlayOrigin;

		private ScrollRect scroll;

		private CanvasGroup drawerGroup;

		private BoxCollider toolbarCollider;

		private BoxCollider drawerCollider;

		private Button effectsButton;

		private Button framingButton;

		private Button closeButton;

		private bool layoutVr;

		private Vector2 layoutSize;

		private CameraGroup? selected;

		private bool built;

		private bool lastLayoutRequested = true;

		private bool reported;

		private float animationFrom;

		private float animationTo;

		private float animationStart;

		private float animationDuration;

		private Color background;

		private Color panel;

		private Color accent;

		private Color foreground;

		internal int ModCount = -1;

		internal int SettingCount = -1;

		internal bool LayoutFailed;

		internal Session(PortableCamera camera, PortableCameraSetting zoom)
		{
			Camera = camera;
			fov = zoom;
			canvas = camera.cameraCanvasGroup.transform as RectTransform;
			if (canvas == null)
			{
				throw new InvalidOperationException("Native camera Canvas missing");
			}
			RememberTexts();
		}

		private void RememberTexts()
		{
			TMP_Text[] componentsInChildren = canvas.GetComponentsInChildren<TMP_Text>(includeInactive: true);
			foreach (TMP_Text tMP_Text in componentsInChildren)
			{
				if (!owned.Contains(tMP_Text.gameObject) && !text.ContainsKey(tMP_Text))
				{
					text[tMP_Text] = new TextState
					{
						Node = tMP_Text,
						Original = tMP_Text.text,
						Font = tMP_Text.font,
						Color = tMP_Text.color,
						Size = tMP_Text.fontSize
					};
				}
			}
		}

		internal void TranslateKnownText(TMP_Text node)
		{
			if (node == null || !this.text.TryGetValue(node, out var value))
			{
				return;
			}
			string text = ((value.Applied == node.text && value.Source != null) ? value.Source : labels.Source(node.text));
			if (text != null)
			{
				value.Source = text;
				string text2 = labels.Text(text, CameraLanguage);
				if (node.text != text2)
				{
					node.text = text2;
				}
				value.Applied = text2;
				TMP_FontAsset tMP_FontAsset = LocalizedFont ?? value.Font;
				if (node.font != tMP_FontAsset)
				{
					node.font = tMP_FontAsset;
				}
			}
		}

		internal void Refresh()
		{
			if (!preferences.cameraLayout && lastLayoutRequested)
			{
				RestoreLayout();
				LayoutFailed = false;
			}
			if (preferences.cameraLayout && !lastLayoutRequested)
			{
				LayoutFailed = false;
			}
			lastLayoutRequested = preferences.cameraLayout;
			if (preferences.cameraLayout && !LayoutFailed && !built)
			{
				Build();
			}
			RememberTexts();
			foreach (TextState value in text.Values)
			{
				TranslateKnownText(value.Node);
			}
			foreach (PortableCameraSettingsHeader header in Camera.@interface.headers)
			{
				if (header != null)
				{
					TranslateKnownText(header.HeaderText);
				}
			}
			foreach (PortableCameraSetting setting in Camera.@interface.settings)
			{
				if (setting != null)
				{
					TranslateKnownText(setting.DisplayNameText);
				}
			}
			if (built)
			{
				AddMods();
				Reflow();
				Theme();
				UpdateCaptions();
				UpdateVisibility();
				if (preferences.reducedMotion)
				{
					FinishAnimation();
				}
			}
			ModCount = Camera.loadedMods.Count;
			SettingCount = Camera.@interface.settings.Count;
			if (built && !reported)
			{
				reported = true;
				ComfortMod.Instance?.LoggerInstance.Msg("Camera UI attached: native FOV=1, native mods=" + mods.Count + ", grouped controls=2, layer=" + canvas.gameObject.layer + ", raycaster=" + (canvas.GetComponent<GraphicRaycaster>() != null) + ", language=" + CameraLanguage + ". Client interaction still requires user verification.");
			}
		}

		private void SaveRect(RectTransform node)
		{
			if (node == null || !savedRects.Add(node.GetInstanceID()))
			{
				return;
			}
			Transform parent = node.parent;
			int index = node.GetSiblingIndex();
			Vector2 min = node.anchorMin;
			Vector2 max = node.anchorMax;
			Vector2 pivot = node.pivot;
			Vector3 pos = node.anchoredPosition3D;
			Vector2 size = node.sizeDelta;
			Vector3 scale = node.localScale;
			Quaternion rotation = node.localRotation;
			restore.Add(delegate
			{
				if (!(node == null))
				{
					if (parent != null)
					{
						node.SetParent(parent, worldPositionStays: false);
						node.SetSiblingIndex(index);
					}
					node.anchorMin = min;
					node.anchorMax = max;
					node.pivot = pivot;
					node.sizeDelta = size;
					node.anchoredPosition3D = pos;
					node.localScale = scale;
					node.localRotation = rotation;
				}
			});
		}

		private void SaveImage(Image image)
		{
			if (image == null || !savedImages.Add(image.GetInstanceID()))
			{
				return;
			}
			Sprite sprite = image.sprite;
			Image.Type type = image.type;
			Color color = image.color;
			restore.Add(delegate
			{
				if (image != null)
				{
					image.sprite = sprite;
					image.type = type;
					image.color = color;
				}
			});
		}

		private RectTransform NewRect(string name, Transform parent)
		{
			GameObject gameObject = new GameObject(name, typeof(RectTransform))
			{
				layer = canvas.gameObject.layer
			};
			owned.Add(gameObject);
			RectTransform obj = (RectTransform)gameObject.transform;
			obj.SetParent(parent, worldPositionStays: false);
			return obj;
		}

		private static void Place(RectTransform rect, float x, float y, float width, float height)
		{
			Vector2 vector = (rect.pivot = new Vector2(0.5f, 0.5f));
			Vector2 anchorMin = (rect.anchorMax = vector);
			rect.anchorMin = anchorMin;
			rect.localScale = Vector3.one;
			rect.localRotation = Quaternion.identity;
			rect.anchoredPosition3D = new Vector3(x, y, 0f);
			rect.sizeDelta = new Vector2(width, height);
		}

		private static void Stretch(RectTransform rect, float margin = 0f)
		{
			rect.anchorMin = Vector2.zero;
			rect.anchorMax = Vector2.one;
			rect.pivot = new Vector2(0.5f, 0.5f);
			rect.offsetMin = new Vector2(margin, margin);
			rect.offsetMax = new Vector2(0f - margin, 0f - margin);
			rect.localScale = Vector3.one;
		}

		private Image Panel(RectTransform rect)
		{
			Image image = rect.gameObject.AddComponent<Image>();
			image.sprite = RoundedPanel();
			image.type = Image.Type.Sliced;
			image.color = panel;
			return image;
		}

		private TMP_Text Caption(Transform parent, string source, float size = 36f)
		{
			TextMeshProUGUI textMeshProUGUI = NewRect("Comfort-Label", parent).gameObject.AddComponent<TextMeshProUGUI>();
			textMeshProUGUI.font = LocalizedFont ?? fov.DisplayNameText.font;
			textMeshProUGUI.spriteAsset = fov.DisplayNameText.spriteAsset;
			textMeshProUGUI.raycastTarget = false;
			textMeshProUGUI.enableWordWrapping = true;
			textMeshProUGUI.fontSize = size;
			textMeshProUGUI.alignment = TextAlignmentOptions.Center;
			textMeshProUGUI.color = foreground;
			textMeshProUGUI.enableAutoSizing = true;
			textMeshProUGUI.fontSizeMin = 24f;
			textMeshProUGUI.fontSizeMax = size;
			textMeshProUGUI.overflowMode = TextOverflowModes.Ellipsis;
			captionSizes[textMeshProUGUI] = size;
			textMeshProUGUI.text = labels.Text(source, CameraLanguage);
			captions.Add(new KeyValuePair<TMP_Text, string>(textMeshProUGUI, source));
			return textMeshProUGUI;
		}

		private Button GroupButton(string source, float x, float width, CameraGroup group)
		{
			RectTransform rectTransform = NewRect("Comfort-" + group, common);
			Place(rectTransform, x, 0f, width, 196f);
			Image image = Panel(rectTransform);
			Button button = rectTransform.gameObject.AddComponent<Button>();
			button.targetGraphic = image;
			StyleButton(button, image);
			Stretch(Caption(rectTransform, source, 39f).rectTransform, 18f);
			button.onClick.AddListener(delegate
			{
				SelectGroup((selected == group) ? ((CameraGroup?)null) : new CameraGroup?(group));
			});
			return button;
		}

		private void StyleButton(Button button, Image image)
		{
			if (button == null || image == null || !savedButtons.Add(button.GetInstanceID()))
			{
				return;
			}
			ColorBlock previous = button.colors;
			Selectable.Transition transition = button.transition;
			restore.Add(delegate
			{
				if (button != null)
				{
					button.colors = previous;
					button.transition = transition;
				}
			});
			button.transition = Selectable.Transition.ColorTint;
			ColorBlock colors = previous;
			Color normalColor = (colors.selectedColor = Color.white);
			colors.normalColor = normalColor;
			colors.highlightedColor = new Color(0.82f, 0.88f, 1f, 1f);
			colors.pressedColor = new Color(0.7f, 0.76f, 0.85f, 1f);
			colors.fadeDuration = 0.08f;
			button.colors = colors;
			EventTrigger component = button.GetComponent<EventTrigger>();
			if (component == null)
			{
				return;
			}
			foreach (EventTrigger.Entry trigger in component.triggers)
			{
				for (int num = 0; num < trigger.callback.GetPersistentEventCount(); num++)
				{
					if (!CameraPolicy.ReplaceHoverCallback(trigger.callback.GetPersistentMethodName(num), trigger.callback.GetPersistentTarget(num) == image))
					{
						continue;
					}
					EventTrigger.TriggerEvent callback = trigger.callback;
					int slot = num;
					UnityEventCallState state = callback.GetPersistentListenerState(slot);
					callback.SetPersistentListenerState(slot, UnityEventCallState.Off);
					restore.Add(delegate
					{
						if (button != null)
						{
							callback.SetPersistentListenerState(slot, state);
						}
					});
				}
			}
		}

		private void AddCloseButton()
		{
			RectTransform rectTransform = NewRect("Comfort-Camera-Close", canvas);
			Place(rectTransform, 816f, 468f, 240f, 104f);
			Image image = Panel(rectTransform);
			closeButton = rectTransform.gameObject.AddComponent<Button>();
			closeButton.targetGraphic = image;
			StyleButton(closeButton, image);
			Stretch(Caption(rectTransform, "Close camera", 35f).rectTransform, 14f);
			BoxCollider boxCollider = rectTransform.gameObject.AddComponent<BoxCollider>();
			boxCollider.isTrigger = true;
			boxCollider.size = new Vector3(240f, 104f, 0.025f);
			closeButton.onClick.AddListener(delegate
			{
				PortableCameraController instance = PortableCameraController.Instance;
				if (instance != null)
				{
					instance.Disable();
				}
			});
		}

		private void Reflow()
		{
			if (!built || canvas == null || common == null || drawer == null)
			{
				return;
			}
			bool flag = MetaPort.Instance != null && MetaPort.Instance.isUsingVr;
			Vector2 size = canvas.rect.size;
			if (!(layoutSize == size) || layoutVr != flag)
			{
				layoutSize = size;
				layoutVr = flag;
				CameraPolicy.LayoutPlan layoutPlan = CameraPolicy.Layout(flag, size.x, size.y);
				Place(common, 0f, layoutPlan.ToolbarY, 2440f, 220f);
				common.localScale = Vector3.one * layoutPlan.ToolbarScale;
				Place(drawer, 0f, layoutPlan.DrawerY, 2200f, 520f);
				drawer.localScale = Vector3.one * layoutPlan.DrawerScale;
				if (closeButton != null)
				{
					Place((RectTransform)closeButton.transform, layoutPlan.CloseX, layoutPlan.CloseY, 240f, 104f);
				}
				if (modeOverlay != null)
				{
					modeOverlay.anchoredPosition3D = modeOverlayOrigin + new Vector3(0f, (!flag) ? 895 : 0, 0f);
				}
			}
		}

		private void Build()
		{
			scroll = Camera.@interface.modContentRow.GetComponentInParent<ScrollRect>();
			if (scroll == null || scroll.viewport == null || scroll.content == null || canvas.GetComponent<GraphicRaycaster>() == null)
			{
				throw new InvalidOperationException("Native camera interaction contract changed");
			}
			ReadColours();
			common = NewRect("Comfort-Camera-Common", canvas);
			Place(common, 0f, -710f, 2440f, 220f);
			Panel(common).color = background;
			toolbarCollider = common.gameObject.AddComponent<BoxCollider>();
			toolbarCollider.isTrigger = true;
			toolbarCollider.size = new Vector3(2440f, 220f, 0.025f);
			drawer = (RectTransform)scroll.transform.parent;
			SaveRect(drawer);
			bool active = drawer.gameObject.activeSelf;
			restore.Add(delegate
			{
				if (drawer != null)
				{
					drawer.gameObject.SetActive(active);
				}
			});
			Place(drawer, 0f, -1110f, 2200f, 520f);
			RectTransform rectTransform = (RectTransform)scroll.transform;
			SaveRect(rectTransform);
			Stretch(rectTransform);
			SaveRect(scroll.viewport);
			Stretch(scroll.viewport);
			SaveRect(scroll.content);
			scroll.content.anchorMin = new Vector2(0f, 1f);
			scroll.content.anchorMax = Vector2.one;
			scroll.content.pivot = new Vector2(0.5f, 1f);
			scroll.content.anchoredPosition = Vector2.zero;
			scroll.content.sizeDelta = Vector2.zero;
			bool oldHorizontal = scroll.horizontal;
			bool oldVertical = scroll.vertical;
			float oldSensitivity = scroll.scrollSensitivity;
			restore.Add(delegate
			{
				if (scroll != null)
				{
					scroll.horizontal = oldHorizontal;
					scroll.vertical = oldVertical;
					scroll.scrollSensitivity = oldSensitivity;
				}
			});
			scroll.horizontal = false;
			scroll.vertical = true;
			scroll.scrollSensitivity = 55f;
			GridLayoutGroup grid = scroll.content.GetComponent<GridLayoutGroup>();
			if (grid == null)
			{
				throw new InvalidOperationException("Native camera grid missing");
			}
			Vector2 oldCell = grid.cellSize;
			Vector2 oldSpacing = grid.spacing;
			GridLayoutGroup.Constraint oldConstraint = grid.constraint;
			int oldCount = grid.constraintCount;
			RectOffset oldPadding = grid.padding;
			TextAnchor oldAlign = grid.childAlignment;
			restore.Add(delegate
			{
				if (grid != null)
				{
					grid.cellSize = oldCell;
					grid.spacing = oldSpacing;
					grid.constraint = oldConstraint;
					grid.constraintCount = oldCount;
					grid.padding = oldPadding;
					grid.childAlignment = oldAlign;
				}
			});
			grid.cellSize = new Vector2(400f, 200f);
			grid.spacing = new Vector2(20f, 20f);
			grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
			grid.constraintCount = 5;
			grid.padding = new RectOffset(60, 60, 24, 24);
			grid.childAlignment = TextAnchor.UpperCenter;
			drawerCollider = scroll.GetComponent<BoxCollider>();
			if (drawerCollider != null)
			{
				Vector3 size = drawerCollider.size;
				Vector3 center = drawerCollider.center;
				bool enabled = drawerCollider.enabled;
				restore.Add(delegate
				{
					if (drawerCollider != null)
					{
						drawerCollider.size = size;
						drawerCollider.center = center;
						drawerCollider.enabled = enabled;
					}
				});
				drawerCollider.size = new Vector3(2200f, 520f, 0.025f);
				drawerCollider.center = Vector3.zero;
			}
			Image component = scroll.viewport.GetComponent<Image>();
			SaveImage(component);
			if (component != null)
			{
				component.sprite = RoundedPanel();
				component.type = Image.Type.Sliced;
				component.color = background;
			}
			drawerGroup = drawer.gameObject.GetComponent<CanvasGroup>();
			if (drawerGroup == null)
			{
				drawerGroup = drawer.gameObject.AddComponent<CanvasGroup>();
				restore.Add(delegate
				{
					if (drawerGroup != null)
					{
						UnityEngine.Object.Destroy(drawerGroup);
					}
				});
			}
			else
			{
				float alpha = drawerGroup.alpha;
				bool interactable = drawerGroup.interactable;
				bool block = drawerGroup.blocksRaycasts;
				restore.Add(delegate
				{
					if (drawerGroup != null)
					{
						drawerGroup.alpha = alpha;
						drawerGroup.interactable = interactable;
						drawerGroup.blocksRaycasts = block;
					}
				});
			}
			MoveZoom();
			Image image = ((Camera.settingsMenu != null) ? Camera.settingsMenu.GetComponent<Image>() : null);
			SaveImage(image);
			if (image != null)
			{
				image.sprite = RoundedPanel();
				image.type = Image.Type.Sliced;
			}
			effectsButton = GroupButton("Filters & effects", 600f, 360f, CameraGroup.Effects);
			framingButton = GroupButton("Framing & tracking", 1000f, 400f, CameraGroup.Framing);
			modeOverlay = canvas.Find("Background/TextOverlay") as RectTransform;
			if (modeOverlay != null)
			{
				SaveRect(modeOverlay);
				modeOverlayOrigin = modeOverlay.anchoredPosition3D;
			}
			AddButtonCaptions();
			AddCloseButton();
			built = true;
			layoutSize = Vector2.zero;
			Reflow();
			AddMods();
			drawerGroup.alpha = 0f;
			CanvasGroup canvasGroup = drawerGroup;
			bool interactable2 = (drawerGroup.blocksRaycasts = false);
			canvasGroup.interactable = interactable2;
			drawer.gameObject.SetActive(value: false);
		}

		private void MoveZoom()
		{
			RectTransform rectTransform = fov.settingsObject.transform as RectTransform;
			if (rectTransform == null || fov.DisplayNameText == null || fov.ValueText == null)
			{
				throw new InvalidOperationException("Native FOV control missing");
			}
			SaveRect(rectTransform);
			rectTransform.SetParent(common, worldPositionStays: false);
			Place(rectTransform, -640f, 0f, 1120f, 200f);
			RectTransform rectTransform2 = fov.DisplayNameText.rectTransform;
			RectTransform rectTransform3 = fov.ValueText.rectTransform;
			RectTransform rectTransform4 = (RectTransform)fov.Slider.transform;
			SaveRect(rectTransform2);
			SaveRect(rectTransform3);
			SaveRect(rectTransform4);
			Vector2 vector = (rectTransform2.pivot = new Vector2(0f, 1f));
			Vector2 anchorMin = (rectTransform2.anchorMax = vector);
			rectTransform2.anchorMin = anchorMin;
			rectTransform2.anchoredPosition = new Vector2(26f, -15f);
			rectTransform2.sizeDelta = new Vector2(800f, 56f);
			vector = (rectTransform3.pivot = Vector2.one);
			anchorMin = (rectTransform3.anchorMax = vector);
			rectTransform3.anchorMin = anchorMin;
			rectTransform3.anchoredPosition = new Vector2(-26f, -15f);
			rectTransform3.sizeDelta = new Vector2(210f, 56f);
			rectTransform4.anchorMin = Vector2.zero;
			rectTransform4.anchorMax = new Vector2(1f, 0f);
			rectTransform4.pivot = new Vector2(0.5f, 0.5f);
			rectTransform4.anchoredPosition = new Vector2(0f, 57f);
			rectTransform4.sizeDelta = new Vector2(-70f, 78f);
			SaveImage(rectTransform.GetComponent<Image>());
			Image component = rectTransform.GetComponent<Image>();
			if (component != null)
			{
				component.sprite = RoundedPanel();
				component.type = Image.Type.Sliced;
			}
		}

		private void AddButtonCaptions()
		{
			Dictionary<string, string> dictionary = new Dictionary<string, string>
			{
				{ "ButtonCapture", "Capture" },
				{ "ButtonCaptureMode", "Mode" },
				{ "ButtonWorldSpace", "Pin view" },
				{ "ButtonLock", "Lock" },
				{ "ButtonTimer", "Timer" },
				{ "ButtonMirroring", "Mirror" },
				{ "ButtonSwitchSides", "Flip" },
				{ "ButtonSettings", "Settings" }
			};
			Transform transform = canvas.Find("Background");
			if (transform == null)
			{
				return;
			}
			foreach (KeyValuePair<string, string> item in dictionary)
			{
				RectTransform rectTransform = transform.Find(item.Key) as RectTransform;
				if (rectTransform == null)
				{
					continue;
				}
				Image component = rectTransform.GetComponent<Image>();
				SaveImage(component);
				if (component != null)
				{
					component.sprite = RoundedPanel();
					component.type = Image.Type.Sliced;
				}
				StyleButton(rectTransform.GetComponent<Button>(), component);
				TMP_Text tMP_Text = Caption(rectTransform, item.Value, 35f);
				Place(tMP_Text.rectTransform, 0f, -86f, 200f, 62f);
				tMP_Text.rectTransform.localScale = new Vector3((!(rectTransform.localScale.x < 0f)) ? 1 : (-1), 1f, 1f);
				foreach (Transform item2 in rectTransform)
				{
					if (item2.name.StartsWith("Icon", StringComparison.Ordinal) && item2 is RectTransform)
					{
						RectTransform rectTransform2 = (RectTransform)item2;
						SaveRect(rectTransform2);
						rectTransform2.anchoredPosition = new Vector2(rectTransform2.anchoredPosition.x, 26f);
					}
				}
			}
		}

		private void AddMods()
		{
			foreach (KeyValuePair<ICameraVisualMod, VisualMod> pair in Camera.loadedMods)
			{
				if (pair.Value == null || mods.Any((ModState m) => m.Mod == pair.Value))
				{
					continue;
				}
				VisualMod value = pair.Value;
				CameraGroup cameraGroup = CameraPolicy.Group(pair.Key.GetType().FullName);
				RectTransform rectTransform = value.transform as RectTransform;
				if (!(rectTransform == null))
				{
					SaveRect(rectTransform);
					RectTransform rectTransform2 = NewRect("Comfort-Group-Item", (cameraGroup == CameraGroup.Common) ? common : Camera.@interface.modContentRow);
					if (cameraGroup == CameraGroup.Common)
					{
						Place(rectTransform2, (pair.Key.GetType().Name == "AutoFocus") ? 50 : 290, 0f, 220f, 196f);
					}
					rectTransform.SetParent(rectTransform2, worldPositionStays: false);
					Stretch(rectTransform);
					Image component = rectTransform.GetComponent<Image>();
					SaveImage(component);
					if (component != null)
					{
						component.sprite = RoundedPanel();
						component.type = Image.Type.Sliced;
					}
					StyleButton(rectTransform.GetComponent<Button>(), component);
					RectTransform rectTransform3 = rectTransform.Find("Icon") as RectTransform;
					if (rectTransform3 != null)
					{
						SaveRect(rectTransform3);
						rectTransform3.anchoredPosition = new Vector2(0f, 26f);
					}
					if (value.activeOverlay != null)
					{
						SaveRect(value.activeOverlay.rectTransform);
						Stretch(value.activeOverlay.rectTransform);
						SaveImage(value.activeOverlay);
						value.activeOverlay.sprite = RoundedPanel();
						value.activeOverlay.type = Image.Type.Sliced;
					}
					string text;
					try
					{
						text = pair.Key.GetModName();
					}
					catch
					{
						text = pair.Key.GetType().Name;
					}
					TMP_Text tMP_Text = Caption(rectTransform, text, 34f);
					Place(tMP_Text.rectTransform, 0f, -65f, (cameraGroup == CameraGroup.Common) ? 205 : 380, 70f);
					mods.Add(new ModState
					{
						Mod = value,
						Wrapper = rectTransform2,
						Group = cameraGroup,
						Caption = tMP_Text,
						Name = text
					});
				}
			}
		}

		private void UpdateCaptions()
		{
			foreach (KeyValuePair<TMP_Text, string> caption in captions)
			{
				if (!(caption.Key == null))
				{
					string text = labels.Text(caption.Value, CameraLanguage);
					if (caption.Key.text != text)
					{
						caption.Key.text = text;
					}
					caption.Key.font = LocalizedFont ?? fov.DisplayNameText.font;
					caption.Key.fontSizeMax = captionSizes[caption.Key] * (preferences.largeText ? 1.08f : 1f);
					caption.Key.fontSize = caption.Key.fontSizeMax;
					caption.Key.color = foreground;
				}
			}
			foreach (ModState mod in mods)
			{
				if (mod.Mod.tooltipText != null)
				{
					TranslateKnownText(mod.Mod.tooltipText);
				}
			}
		}

		private void UpdateVisibility()
		{
			bool flag = Camera.settingsMenu != null && Camera.settingsMenu.activeSelf;
			if (common != null && common.gameObject.activeSelf == flag)
			{
				common.gameObject.SetActive(!flag);
			}
			if (flag && selected.HasValue)
			{
				selected = null;
				FinishAnimation();
			}
			foreach (ModState mod in mods)
			{
				if (mod.Mod != null && mod.Wrapper != null)
				{
					bool flag2 = CameraPolicy.Visible(mod.Group, selected, mod.Mod.IsModShown);
					if (mod.Wrapper.gameObject.activeSelf != flag2)
					{
						mod.Wrapper.gameObject.SetActive(flag2);
					}
				}
			}
			if (toolbarCollider != null)
			{
				toolbarCollider.enabled = true;
			}
			if (drawerCollider != null)
			{
				drawerCollider.enabled = selected.HasValue;
			}
		}

		private void SelectGroup(CameraGroup? group)
		{
			if (built)
			{
				selected = group;
				UpdateVisibility();
				Theme();
				scroll.verticalNormalizedPosition = 1f;
				if (group.HasValue)
				{
					drawer.gameObject.SetActive(value: true);
				}
				animationFrom = drawerGroup.alpha;
				animationTo = (group.HasValue ? 1 : 0);
				animationStart = Time.realtimeSinceStartup;
				animationDuration = (preferences.reducedMotion ? 0f : ((preferences.motionSpeed == "fast") ? 0.12f : ((preferences.motionSpeed == "gentle") ? 0.26f : 0.18f)));
				CanvasGroup canvasGroup = drawerGroup;
				bool interactable = (drawerGroup.blocksRaycasts = group.HasValue);
				canvasGroup.interactable = interactable;
				if (animationDuration == 0f)
				{
					FinishAnimation();
				}
			}
		}

		internal void Animate()
		{
			Reflow();
			if (built && !(drawerGroup == null) && !(animationDuration <= 0f))
			{
				float num = Mathf.Clamp01((Time.realtimeSinceStartup - animationStart) / animationDuration);
				drawerGroup.alpha = Mathf.Lerp(animationFrom, animationTo, 1f - Mathf.Pow(1f - num, 3f));
				if (num >= 1f)
				{
					FinishAnimation();
				}
			}
		}

		private void FinishAnimation()
		{
			animationDuration = 0f;
			if (!(drawerGroup == null))
			{
				drawerGroup.alpha = (selected.HasValue ? 1 : 0);
				if (!selected.HasValue && drawer != null)
				{
					drawer.gameObject.SetActive(value: false);
				}
			}
		}

		private void ReadColours()
		{
			string htmlString = preferences.background;
			string htmlString2 = preferences.panel;
			string htmlString3 = preferences.accent;
			switch (preferences.palette)
			{
			case "graphite":
				htmlString = "#282c33";
				htmlString2 = "#343a43";
				htmlString3 = "#c1cbdc";
				break;
			case "warm":
				htmlString = "#302d29";
				htmlString2 = "#3c3832";
				htmlString3 = "#dfcdb5";
				break;
			case "mist":
				htmlString = "#29323a";
				htmlString2 = "#35424d";
				htmlString3 = "#bfd4e2";
				break;
			case "lavender":
				htmlString = "#302c37";
				htmlString2 = "#3d3746";
				htmlString3 = "#d7c4e2";
				break;
			}
			ColorUtility.TryParseHtmlString(htmlString, out background);
			ColorUtility.TryParseHtmlString(htmlString2, out panel);
			ColorUtility.TryParseHtmlString(htmlString3, out accent);
			Color linear = panel.linear;
			float num = 0.2126f * linear.r + 0.7152f * linear.g + 0.0722f * linear.b;
			foreground = ((num > 0.179f) ? new Color(0.06f, 0.07f, 0.09f) : new Color(0.96f, 0.97f, 0.98f));
		}

		private void Theme()
		{
			ReadColours();
			if (common != null)
			{
				common.GetComponent<Image>().color = background;
			}
			if (effectsButton != null)
			{
				effectsButton.GetComponent<Image>().color = ((selected == CameraGroup.Effects) ? Color.Lerp(panel, accent, 0.32f) : panel);
			}
			if (framingButton != null)
			{
				framingButton.GetComponent<Image>().color = ((selected == CameraGroup.Framing) ? Color.Lerp(panel, accent, 0.32f) : panel);
			}
			if (closeButton != null)
			{
				closeButton.GetComponent<Image>().color = panel;
			}
			if (scroll != null && scroll.viewport != null && scroll.viewport.GetComponent<Image>() != null)
			{
				scroll.viewport.GetComponent<Image>().color = background;
			}
			foreach (ModState mod in mods)
			{
				if (!(mod.Mod == null))
				{
					Image component = mod.Mod.GetComponent<Image>();
					if (component != null)
					{
						component.color = panel;
					}
					if (mod.Mod.activeOverlay != null)
					{
						mod.Mod.activeOverlay.color = new Color(accent.r, accent.g, accent.b, 0.3f);
					}
				}
			}
			Image component2 = fov.settingsObject.GetComponent<Image>();
			if (component2 != null)
			{
				component2.color = panel;
			}
			TMP_Text displayNameText = fov.DisplayNameText;
			Color color = (fov.ValueText.color = foreground);
			displayNameText.color = color;
			if (Camera.settingsMenu != null)
			{
				Image component3 = Camera.settingsMenu.GetComponent<Image>();
				if (component3 != null)
				{
					component3.color = background;
				}
				foreach (TextState value in text.Values)
				{
					if (value.Node != null && value.Node.transform.IsChildOf(Camera.settingsMenu.transform))
					{
						value.Node.color = foreground;
						value.Node.fontSize = value.Size * (preferences.largeText ? 1.08f : 1f);
					}
				}
			}
			Transform transform = canvas.Find("Background");
			if (!(transform != null))
			{
				return;
			}
			foreach (Transform item in transform)
			{
				if (item.name.StartsWith("Button", StringComparison.Ordinal))
				{
					Image component4 = item.GetComponent<Image>();
					if (component4 != null)
					{
						component4.color = panel;
					}
				}
			}
		}

		internal void RestoreLayout()
		{
			for (int num = restore.Count - 1; num >= 0; num--)
			{
				try
				{
					restore[num]();
				}
				catch
				{
				}
			}
			foreach (GameObject item in owned)
			{
				if (item != null)
				{
					UnityEngine.Object.Destroy(item);
				}
			}
			restore.Clear();
			savedRects.Clear();
			savedImages.Clear();
			savedButtons.Clear();
			owned.Clear();
			mods.Clear();
			captions.Clear();
			captionSizes.Clear();
			common = null;
			drawer = null;
			modeOverlay = null;
			effectsButton = (framingButton = (closeButton = null));
			drawerGroup = null;
			toolbarCollider = (drawerCollider = null);
			built = false;
			reported = false;
			selected = null;
			animationDuration = 0f;
			foreach (TextState value in text.Values)
			{
				if (value.Node != null)
				{
					value.Node.color = value.Color;
					value.Node.fontSize = value.Size;
				}
			}
		}

		internal void Restore()
		{
			RestoreLayout();
			foreach (TextState value in text.Values)
			{
				if (value.Node != null)
				{
					if (value.Node.text == value.Applied)
					{
						value.Node.text = value.Source ?? value.Original;
					}
					value.Node.font = value.Font;
					value.Node.color = value.Color;
				}
			}
			text.Clear();
		}
	}

	private static CameraLabels labels;

	private static Session session;

	private static ComfortMod.Preferences preferences;

	private static readonly Dictionary<string, TMP_FontAsset> fonts = new Dictionary<string, TMP_FontAsset>();

	private static readonly Dictionary<string, Font> systemFonts = new Dictionary<string, Font>();

	private static readonly HashSet<string> fontAttempts = new HashSet<string>();

	private static bool dirty = true;

	private static bool wasInactive;

	private static float nextCheck;

	private static Sprite panelSprite;

	private static int warnings;

	private static TMP_FontAsset LocalizedFont
	{
		get
		{
			if (preferences == null || !fonts.TryGetValue(preferences.language, out var value))
			{
				return null;
			}
			return value;
		}
	}

	private static string CameraLanguage
	{
		get
		{
			if (!(LocalizedFont != null))
			{
				return "en";
			}
			return preferences.language;
		}
	}

	internal static void Install(HarmonyLib.Harmony harmony, string dictionary, string languagePacks)
	{
		Dictionary<string, Dictionary<string, string>> dictionary2 = new Dictionary<string, Dictionary<string, string>> { ["zh"] = JsonConvert.DeserializeObject<Dictionary<string, string>>(dictionary) };
		JObject jObject = JObject.Parse(languagePacks);
		string[] codes = LanguageSupport.Codes;
		foreach (string text in codes)
		{
			if (text != "zh" && text != "en" && jObject[text]?["camera"] != null)
			{
				dictionary2[text] = jObject[text]["camera"].ToObject<Dictionary<string, string>>();
			}
		}
		labels = new CameraLabels(dictionary2);
		codes = new string[8] { "Start", "OnEnable", "OnDisable", "SetCaptureMode", "UpdateOptionsDisplay", "OnPostVRModeSwitch", "ToggleLockCameraUI", "ToggleSettings" };
		foreach (string name in codes)
		{
			MethodInfo methodInfo = AccessTools.Method(typeof(PortableCamera), name);
			if (methodInfo != null)
			{
				harmony.Patch(methodInfo, null, new HarmonyMethod(typeof(CameraUI), "CameraChanged"));
			}
		}
		MethodInfo methodInfo2 = AccessTools.Method(typeof(PortableCameraInterface), "Push");
		if (methodInfo2 != null)
		{
			harmony.Patch(methodInfo2, null, new HarmonyMethod(typeof(CameraUI), "ControlsChanged"));
		}
		MethodInfo methodInfo3 = AccessTools.Method(typeof(PortableCameraSetting), "Load");
		if (methodInfo3 != null)
		{
			harmony.Patch(methodInfo3, null, new HarmonyMethod(typeof(CameraUI), "ControlsChanged"));
		}
		MethodInfo methodInfo4 = AccessTools.Method(typeof(VisualMod), "SetShow");
		if (methodInfo4 != null)
		{
			harmony.Patch(methodInfo4, null, new HarmonyMethod(typeof(CameraUI), "ControlsChanged"));
		}
		MethodInfo methodInfo5 = AccessTools.Method(typeof(PortableCamera), "FlashMainText");
		if (methodInfo5 != null)
		{
			harmony.Patch(methodInfo5, new HarmonyMethod(typeof(CameraUI), "TranslateFlash"));
		}
	}

	private static void CameraChanged(PortableCamera __instance)
	{
		dirty = true;
		if (session != null && session.Camera == __instance)
		{
			session.TranslateKnownText(__instance.captureModeText);
		}
	}

	private static void ControlsChanged()
	{
		dirty = true;
	}

	private static void TranslateFlash(ref string __0)
	{
		if (preferences != null && labels != null)
		{
			string text = labels.Source(__0);
			if (text != null)
			{
				__0 = labels.Text(text, CameraLanguage);
			}
		}
	}

	internal static void Tick(ComfortMod.Preferences value)
	{
		if (labels == null)
		{
			return;
		}
		if (preferences != value)
		{
			dirty = true;
		}
		preferences = value;
		if (session != null)
		{
			session.Animate();
		}
		float realtimeSinceStartup = Time.realtimeSinceStartup;
		if (!dirty && realtimeSinceStartup < nextCheck)
		{
			return;
		}
		nextCheck = realtimeSinceStartup + 1f;
		PortableCamera instance = PortableCamera.Instance;
		if (session != null && (session.Camera == null || session.Camera != instance))
		{
			session.Restore();
			session = null;
		}
		if (instance == null || instance.@interface == null || !instance.gameObject.activeInHierarchy)
		{
			wasInactive = true;
			dirty = false;
			return;
		}
		FontFor(preferences.language);
		if (wasInactive)
		{
			wasInactive = false;
			dirty = true;
		}
		if (session == null)
		{
			PortableCameraSetting portableCameraSetting = instance.@interface.settings.FirstOrDefault((PortableCameraSetting s) => s.OriginType == "PortableCamera" && s.SettingIdentifier == "Fov");
			if (portableCameraSetting == null || portableCameraSetting.Slider == null || instance.cameraCanvasGroup == null || instance.@interface.modContentRow == null)
			{
				return;
			}
			try
			{
				session = new Session(instance, portableCameraSetting);
			}
			catch (Exception ex)
			{
				dirty = false;
				Warn("Camera Canvas unavailable: " + ex.GetType().Name);
				return;
			}
			dirty = true;
		}
		if (session.ModCount != instance.loadedMods.Count || session.SettingCount != instance.@interface.settings.Count)
		{
			dirty = true;
		}
		if (!dirty)
		{
			return;
		}
		dirty = false;
		try
		{
			session.Refresh();
		}
		catch (Exception ex2)
		{
			session.RestoreLayout();
			session.LayoutFailed = true;
			Warn("Camera layout restored after " + ex2.GetType().Name + ". Original controls remain available.");
		}
	}

	private static void Warn(string message)
	{
		if (warnings++ < 4)
		{
			ComfortMod.Instance?.LoggerInstance.Warning(message);
		}
	}

	internal static TMP_FontAsset FontFor(string code)
	{
		if (fonts.TryGetValue(code, out var value))
		{
			return value;
		}
		if (!fontAttempts.Add(code))
		{
			return null;
		}
		string text = LanguageSupport.FontFile(code);
		string text2 = Path.Combine(Application.streamingAssetsPath, "Cohtml", "UIResources", "Fonts", text);
		string text3 = "No usable font face";
		for (int i = 0; i < 2; i++)
		{
			if (i == 0 && !File.Exists(text2))
			{
				continue;
			}
			Font font = null;
			TMP_FontAsset tMP_FontAsset = null;
			try
			{
				font = ((i == 0) ? new Font(text2) : Font.CreateDynamicFontFromOSFont(LanguageSupport.FontNames(code), 48));
				if (font == null)
				{
					throw new InvalidOperationException("Font source unavailable");
				}
				tMP_FontAsset = TMP_FontAsset.CreateFontAsset(font);
				if (tMP_FontAsset == null)
				{
					throw new InvalidOperationException("TMP font face unavailable");
				}
				tMP_FontAsset.name = "ComfortUI-Local-" + code;
				tMP_FontAsset.atlasPopulationMode = AtlasPopulationMode.Dynamic;
				tMP_FontAsset.isMultiAtlasTexturesEnabled = true;
				tMP_FontAsset.TryAddCharacters((labels == null) ? LanguageSupport.FontSample(code) : labels.Characters(code), out var _);
				string text4 = LanguageSupport.FontSample(code);
				foreach (char character in text4)
				{
					if (!tMP_FontAsset.HasCharacter(character, searchFallbacks: true))
					{
						throw new InvalidOperationException("Required glyphs unavailable");
					}
				}
				fonts[code] = tMP_FontAsset;
				systemFonts[code] = font;
				ComfortMod.Instance?.LoggerInstance.Msg("Local TMP font loaded for " + code + " from " + ((i == 0) ? text : "OS font") + ".");
				return tMP_FontAsset;
			}
			catch (Exception ex)
			{
				text3 = ex.GetType().Name + ": " + ex.Message;
				if (tMP_FontAsset != null)
				{
					UnityEngine.Object.Destroy(tMP_FontAsset);
				}
				if (font != null)
				{
					UnityEngine.Object.Destroy(font);
				}
			}
		}
		Warn("Local font unavailable for " + code + ": " + text3 + ". Original labels retained.");
		return null;
	}

	private static Sprite RoundedPanel()
	{
		if (panelSprite != null)
		{
			return panelSprite;
		}
		Texture2D texture2D = new Texture2D(48, 48, TextureFormat.RGBA32, mipChain: false)
		{
			name = "ComfortUI-Camera-Panel",
			wrapMode = TextureWrapMode.Clamp
		};
		Color32[] array = new Color32[2304];
		for (int i = 0; i < 48; i++)
		{
			for (int j = 0; j < 48; j++)
			{
				int num = Mathf.Max(10 - j, j - 37, 0);
				int num2 = Mathf.Max(10 - i, i - 37, 0);
				float num3 = Mathf.Clamp01(10.5f - Mathf.Sqrt(num * num + num2 * num2));
				array[i * 48 + j] = new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue, (byte)(num3 * 255f));
			}
		}
		texture2D.SetPixels32(array);
		texture2D.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		panelSprite = Sprite.Create(texture2D, new Rect(0f, 0f, 48f, 48f), new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect, new Vector4(10f, 10f, 10f, 10f));
		panelSprite.name = "ComfortUI-Camera-Rounded";
		return panelSprite;
	}
}
