using System;
using System.Collections.Concurrent;
using System.Reflection;
using System.Threading;
using ABI_RC.Core.InteractionSystem;
using ABI_RC.Core.Player;
using ABI_RC.Core.Savior;
using ABI_RC.Core.UI;
using ABI_RC.Core.UI.Login;
using ABI_RC.Core.UI.UIRework;
using ABI_RC.Core.UI.UIRework.Managers;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ComfortUI;

internal static class KeyboardInput
{
	private sealed class Command
	{
		internal CohtmlViewTarget Target;

		internal string Json;
	}

	private sealed class CloseNotice
	{
		internal CohtmlViewTarget Target;

		internal string Session;
	}

	private sealed class LoginFocus
	{
		internal CohtmlControlledView Owner;

		internal string Id;
	}

	private static readonly ConcurrentQueue<Command> commands = new ConcurrentQueue<Command>();

	private static readonly ConcurrentQueue<CloseNotice> closedNotices = new ConcurrentQueue<CloseNotice>();

	private static int pendingClosedNotices;

	private static LoginFocus pendingLoginFocus;

	private static readonly FieldInfo RendererField = AccessTools.Field(typeof(CVRUIManagerBase), "_uiRenderer");

	private static readonly FieldInfo ViewField = AccessTools.Field(typeof(CVRUIManagerBase), "cohtmlView");

	private static readonly MethodInfo CloseMethod = AccessTools.Method(typeof(KeyboardManager), "OnKeyboardClose");

	private static readonly WindowsKeyboardInput desktop = new WindowsKeyboardInput();

	private static KeyboardManager manager;

	private static CohtmlControlledView owner;

	private static CohtmlViewTarget target;

	private static string session;

	private static string initialText;

	private static string sentSession;

	private static string desktopLanguage;

	private static int maximum;

	private static int pendingCount;

	private static int revision;

	private static int lastRevision;

	private static bool multiline;

	private static bool hidden;

	private static bool enhancedActive;

	private static IntPtr window;

	private static double rectX;

	private static double rectY;

	private static double rectWidth;

	private static double rectHeight;

	private static bool hasRectangle;

	private static int browserRevision;

	private static KeyboardVocabulary vocabulary;

	private static bool loginInput;

	private static bool emailInput;

	private static bool learningAllowed;

	private static DateTime loginDeadline;

	private static bool loginVisible;

	private static string inputLanguage = "en";

	private static int vocabularyRevision = -1;

	private static int clearVocabulary;

	internal static void ConfigureVocabulary(string path)
	{
		vocabulary = new KeyboardVocabulary(path);
	}

	internal static void QueueVocabularyClear()
	{
		Interlocked.Exchange(ref clearVocabulary, 1);
	}

	internal static void TickVocabulary()
	{
		if (Interlocked.Exchange(ref clearVocabulary, 0) != 0)
		{
			vocabulary?.Clear();
			vocabularyRevision = -1;
		}
		vocabulary?.Tick();
	}

	internal static void TickCloseNotifications()
	{
		for (int i = 0; i < 8; i++)
		{
			if (!closedNotices.TryDequeue(out var result))
			{
				break;
			}
			Interlocked.Decrement(ref pendingClosedNotices);
			try
			{
				if (result.Target.IsCurrent)
				{
					result.Target.Keyboard(UiDataJson.Serialize(new JObject
					{
						["kind"] = "closed",
						["session"] = result.Session
					}));
				}
			}
			catch
			{
			}
		}
	}

	internal static bool EmergencyClose()
	{
		KeyboardManager instance = KeyboardManager.Instance;
		if (instance == null || !instance.IsViewShown || CloseMethod == null)
		{
			return false;
		}
		try
		{
			desktop.Dispose();
			CloseMethod.Invoke(instance, null);
			return !instance.IsViewShown;
		}
		catch
		{
			return false;
		}
	}

	internal static bool HandleCloseShortcut(bool escapePressed, bool fallbackPressed)
	{
		if (!escapePressed && !fallbackPressed)
		{
			return false;
		}
		return EmergencyClose();
	}

	internal static bool TryTakeLoginFocus(out CohtmlControlledView view, out string id)
	{
		LoginFocus loginFocus = Interlocked.Exchange(ref pendingLoginFocus, null);
		view = loginFocus?.Owner;
		id = loginFocus?.Id;
		return loginFocus != null;
	}

	internal static void TickLoginWatchdog(bool keyboardEnabled)
	{
		if (!keyboardEnabled || InVr() || !loginInput || loginVisible || manager == null || session == null || DateTime.UtcNow < loginDeadline)
		{
			return;
		}
		KeyboardManager obj = manager;
		desktop.Dispose();
		try
		{
			CloseMethod.Invoke(obj, null);
		}
		catch
		{
			Reset();
		}
	}

	internal static void FlushVocabulary()
	{
		vocabulary?.Flush();
	}

	internal static void Detach()
	{
		desktop.Dispose();
		target = null;
		sentSession = null;
		vocabularyRevision = -1;
	}

	internal static void Install(HarmonyLib.Harmony harmony)
	{
		if (ViewField == null || RendererField == null || CloseMethod == null)
		{
			throw new MissingMemberException("Keyboard view/close API changed");
		}
		harmony.Patch(AccessTools.Method(typeof(KeyboardManager), "ShowKeyboard"), null, new HarmonyMethod(typeof(KeyboardInput), "Shown"));
		harmony.Patch(AccessTools.Method(typeof(KeyboardManager), "OnKeyboardClose"), new HarmonyMethod(typeof(KeyboardInput), "Closed"));
		harmony.Patch(AccessTools.Method(typeof(KeyboardManager), "OnKeyboardSubmit"), new HarmonyMethod(typeof(KeyboardInput), "Submitted"));
		harmony.Patch(AccessTools.Method(typeof(CVRUIManagerBaseInput), "ToggleView"), null, new HarmonyMethod(typeof(KeyboardInput), "MenuToggled"));
		harmony.Patch(AccessTools.Method(typeof(CVRUIManagerBaseInput), "OnKeyboardShow"), new HarmonyMethod(typeof(KeyboardInput), "BeforeKeyboardShow"));
	}

	private static bool BeforeKeyboardShow(CVRUIManagerBaseInput __instance, string __5)
	{
		if (!(__instance is LoginUIManager) || MetaPort.Instance == null || MetaPort.Instance.isUsingVr)
		{
			return true;
		}
		if (__5 == "email" || __5 == "password")
		{
			Interlocked.Exchange(ref pendingLoginFocus, new LoginFocus
			{
				Owner = (ViewField.GetValue(__instance) as CohtmlControlledView),
				Id = __5
			});
		}
		return false;
	}

	private static void MenuToggled(CVRUIManagerBaseInput __instance, bool __0)
	{
		if (__0 && enhancedActive && !(manager == null) && session != null && target != null && !InVr() && (object)__instance != manager && (__instance is ViewManager || __instance is CVR_MenuManager))
		{
			KeyboardManager obj = manager;
			desktop.Dispose();
			CloseMethod.Invoke(obj, null);
		}
	}

	private static void Shown(KeyboardManager __instance, object[] __args)
	{
		Reset();
		manager = __instance;
		owner = ViewField.GetValue(manager) as CohtmlControlledView;
		if (__args != null && __args.Length >= 7)
		{
			maximum = (int)__args[4];
			hidden = (bool)__args[5];
			multiline = (bool)__args[6];
			object obj = (__args[1] as Delegate)?.Target;
			loginInput = (obj?.GetType().GetField("<>4__this", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(obj))?.GetType().FullName == "ABI_RC.Core.UI.Login.LoginUIManager";
			string a = obj?.GetType().GetField("targetId", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(obj) as string;
			emailInput = loginInput && !hidden && string.Equals(a, "email", StringComparison.OrdinalIgnoreCase);
			loginVisible = false;
			loginDeadline = DateTime.UtcNow.AddSeconds(10.0);
			initialText = KeyboardPolicy.Clean(__args[0] as string, maximum, multiline);
			session = Guid.NewGuid().ToString("N");
			revision = 1;
		}
	}

	private static void Submitted(string __0)
	{
		try
		{
			if (learningAllowed && enhancedActive)
			{
				vocabulary?.Learn(inputLanguage, __0, hidden || loginInput || !multiline);
			}
		}
		catch
		{
		}
		finally
		{
			Closed();
		}
	}

	private static void Closed()
	{
		try
		{
			if (KeyboardPolicy.ValidSession(session) && target != null)
			{
				if (Interlocked.Increment(ref pendingClosedNotices) <= 32)
				{
					closedNotices.Enqueue(new CloseNotice
					{
						Target = target,
						Session = session
					});
				}
				else
				{
					Interlocked.Decrement(ref pendingClosedNotices);
				}
			}
		}
		catch
		{
		}
		finally
		{
			Reset();
		}
	}

	internal static void Queue(CohtmlViewTarget current, string json)
	{
		if (current != null && json != null && json.Length <= 100000)
		{
			if (Interlocked.Increment(ref pendingCount) > 32)
			{
				Interlocked.Decrement(ref pendingCount);
				return;
			}
			commands.Enqueue(new Command
			{
				Target = current,
				Json = json
			});
		}
	}

	internal static void Tick(CohtmlControlledView view, CohtmlViewTarget current, ComfortMod.Preferences preferences)
	{
		if (manager != null)
		{
			CohtmlControlledView cohtmlControlledView = ViewField.GetValue(manager) as CohtmlControlledView;
			if ((object)owner != cohtmlControlledView)
			{
				owner = cohtmlControlledView;
				Detach();
			}
		}
		if (manager == null || session == null || owner == null || !manager.IsViewShown || !current.IsCurrent || (object)view != owner)
		{
			if ((object)view == owner && session != null)
			{
				Reset();
			}
			return;
		}
		enhancedActive = preferences.keyboardEnabled;
		if (learningAllowed != preferences.keyboardLearning)
		{
			vocabularyRevision = -1;
		}
		learningAllowed = preferences.keyboardLearning;
		if (!enhancedActive)
		{
			desktop.Dispose();
			target = null;
			return;
		}
		target = current;
		if (sentSession != session || lastRevision != revision)
		{
			string json = UiDataJson.Serialize(new JObject
			{
				["kind"] = "open",
				["session"] = session,
				["text"] = initialText,
				["maximum"] = ((maximum <= 0) ? 16000 : Math.Min(maximum, 16000)),
				["multiline"] = multiline,
				["hidden"] = hidden,
				["desktop"] = !InVr(),
				["revision"] = revision,
				["inputKind"] = (hidden ? "password" : (emailInput ? "email" : (loginInput ? "login" : "text")))
			});
			if (!target.Keyboard(json))
			{
				return;
			}
			sentSession = session;
			lastRevision = revision;
		}
		if (vocabulary != null && vocabularyRevision != vocabulary.Revision && target.Keyboard(UiDataJson.Serialize(new JObject
		{
			["kind"] = "vocabulary",
			["session"] = session,
			["words"] = ((learningAllowed && !hidden && !loginInput) ? vocabulary.Snapshot() : new JObject())
		})))
		{
			vocabularyRevision = vocabulary.Revision;
		}
		for (int i = 0; i < 8; i++)
		{
			if (!commands.TryDequeue(out var result))
			{
				break;
			}
			Interlocked.Decrement(ref pendingCount);
			if (result.Target == target)
			{
				try
				{
					Process(JObject.Parse(result.Json), preferences);
				}
				catch
				{
				}
			}
		}
		if (!desktop.Active)
		{
			return;
		}
		if (InVr())
		{
			desktop.Dispose();
			return;
		}
		if (WindowsKeyboardInput.GameIsForeground(window) && (!MapRectangle(out var result2) || !desktop.Move(result2)))
		{
			desktop.Dispose();
			return;
		}
		WindowsKeyboardInput.Snapshot? snapshot = desktop.Read();
		if (!snapshot.HasValue)
		{
			return;
		}
		WindowsKeyboardInput.Snapshot value = snapshot.Value;
		if (value.Action == "close")
		{
			EmergencyClose();
			return;
		}
		target.Keyboard(UiDataJson.Serialize(new JObject
		{
			["kind"] = "text",
			["session"] = session,
			["text"] = KeyboardPolicy.Clean(value.Text, maximum, multiline),
			["start"] = value.Start,
			["end"] = value.End,
			["composing"] = value.Composing,
			["focused"] = value.Focused,
			["action"] = value.Action ?? "",
			["revision"] = browserRevision
		}));
		if (value.Action != null)
		{
			desktop.Dispose();
		}
	}

	private static bool InVr()
	{
		if (MetaPort.Instance != null)
		{
			return MetaPort.Instance.isUsingVr;
		}
		return false;
	}

	private static void Process(JObject data, ComfortMod.Preferences preferences)
	{
		if ((string?)data["session"] != session || !KeyboardPolicy.ValidSession(session))
		{
			return;
		}
		JToken? jToken = data["action"];
		if (jToken == null || jToken.Type != JTokenType.String)
		{
			return;
		}
		string text = (string?)data["action"];
		switch (text)
		{
		case "visible":
			if (loginInput)
			{
				loginVisible = true;
			}
			return;
		case "clearVocabulary":
			vocabulary?.Clear();
			vocabularyRevision = -1;
			return;
		case "cancel":
		{
			KeyboardManager keyboardManager = manager;
			desktop.Dispose();
			if (keyboardManager != null)
			{
				CloseMethod.Invoke(keyboardManager, null);
			}
			return;
		}
		case "copy":
			if (!hidden)
			{
				JToken? jToken2 = data["text"];
				if (jToken2 != null && jToken2.Type == JTokenType.String && ((string?)data["text"]).Length <= 16000)
				{
					GUIUtility.systemCopyBuffer = KeyboardPolicy.Clean((string?)data["text"], 16000, multiline: true);
				}
			}
			return;
		case "ready":
			sentSession = null;
			return;
		case "blur":
			desktop.Blur();
			return;
		case "closed":
			desktop.Dispose();
			return;
		}
		if ((text != "focus" && text != "edit" && text != "layout") || !(data["rectangle"] is JArray { Count: 4 } jArray))
		{
			return;
		}
		foreach (JToken item in jArray)
		{
			if (item.Type != JTokenType.Float && item.Type != JTokenType.Integer)
			{
				return;
			}
		}
		double num = (double)jArray[0];
		double num2 = (double)jArray[1];
		double num3 = (double)jArray[2];
		double num4 = (double)jArray[3];
		if (!KeyboardPolicy.ValidRectangle(num, num2, num3, num4) || num + num3 > (double)(owner.Width + 1) || num2 + num4 > (double)(owner.Height + 1))
		{
			return;
		}
		rectX = num;
		rectY = num2;
		rectWidth = num3;
		rectHeight = num4;
		hasRectangle = true;
		if (text == "layout")
		{
			return;
		}
		JToken? jToken3 = data["text"];
		if (jToken3 == null || jToken3.Type != JTokenType.String)
		{
			return;
		}
		JToken? jToken4 = data["start"];
		if (jToken4 == null || jToken4.Type != JTokenType.Integer)
		{
			return;
		}
		JToken? jToken5 = data["end"];
		if (jToken5 == null || jToken5.Type != JTokenType.Integer)
		{
			return;
		}
		JToken? jToken6 = data["revision"];
		if (jToken6 == null || jToken6.Type != JTokenType.Integer)
		{
			return;
		}
		string text2 = (string?)data["text"];
		if (text2.Length > 16000)
		{
			return;
		}
		int num5 = (int)data["start"];
		int num6 = (int)data["end"];
		int num7 = (int)data["revision"];
		if (num5 < 0 || num6 < num5 || num6 > text2.Length || num7 < browserRevision)
		{
			return;
		}
		browserRevision = num7;
		text2 = KeyboardPolicy.Clean(text2, maximum, multiline);
		string text3 = (string?)data["language"];
		if (!LanguageSupport.Supported(text3))
		{
			return;
		}
		inputLanguage = text3;
		if (text == "edit")
		{
			if (desktop.Active)
			{
				desktop.Write(text2, Math.Min(num5, text2.Length), Math.Min(num6, text2.Length));
				if (desktopLanguage != text3)
				{
					desktop.UseLanguage(text3);
					desktopLanguage = text3;
				}
			}
			return;
		}
		if (!preferences.keyboardSystemInput || InVr() || loginInput)
		{
			Notice("unavailable");
			return;
		}
		window = WindowsKeyboardInput.FindGameWindow();
		if (window == IntPtr.Zero || !MapRectangle(out var result) || !desktop.Open(window, result, text2, num5, num6, (maximum <= 0) ? 16000 : maximum, hidden, multiline))
		{
			Notice("unavailable");
			return;
		}
		desktop.UseLanguage(text3);
		desktopLanguage = text3;
		Notice("focused");
	}

	private static void Notice(string code)
	{
		target?.Keyboard(UiDataJson.Serialize(new JObject
		{
			["kind"] = "status",
			["session"] = session,
			["code"] = code
		}));
	}

	private static bool MapRectangle(out WindowsKeyboardInput.Bounds result)
	{
		result = default(WindowsKeyboardInput.Bounds);
		if (!hasRectangle || owner == null || manager == null || owner.Width <= 0 || owner.Height <= 0)
		{
			return false;
		}
		PlayerSetup instance = PlayerSetup.Instance;
		Camera camera = ((instance == null) ? Camera.main : instance.activeCam);
		if (camera == null)
		{
			return false;
		}
		Renderer renderer = RendererField.GetValue(manager) as Renderer;
		if (renderer == null)
		{
			return false;
		}
		if (!WindowsKeyboardInput.ClientSize(window, out var width, out var height) || Screen.width <= 0 || Screen.height <= 0)
		{
			return false;
		}
		double num = double.MaxValue;
		double num2 = double.MaxValue;
		double num3 = double.MinValue;
		double num4 = double.MinValue;
		Vector2[] array = new Vector2[4]
		{
			new Vector2((float)rectX, (float)rectY),
			new Vector2((float)(rectX + rectWidth), (float)rectY),
			new Vector2((float)rectX, (float)(rectY + rectHeight)),
			new Vector2((float)(rectX + rectWidth), (float)(rectY + rectHeight))
		};
		for (int i = 0; i < array.Length; i++)
		{
			Vector2 vector = array[i];
			Vector3 position = renderer.transform.TransformPoint(new Vector3(vector.x / (float)owner.Width - 0.5f, 0.5f - vector.y / (float)owner.Height, 0f));
			Vector3 vector2 = camera.WorldToScreenPoint(position);
			if (vector2.z <= 0f)
			{
				return false;
			}
			float num5 = vector2.x * (float)width / (float)Screen.width;
			float num6 = ((float)Screen.height - vector2.y) * (float)height / (float)Screen.height;
			num = Math.Min(num, num5);
			num2 = Math.Min(num2, num6);
			num3 = Math.Max(num3, num5);
			num4 = Math.Max(num4, num6);
		}
		int num7 = Math.Max(0, (int)Math.Ceiling(num));
		int num8 = Math.Max(0, (int)Math.Ceiling(num2));
		result = new WindowsKeyboardInput.Bounds
		{
			X = num7,
			Y = num8,
			Width = Math.Min(width, (int)Math.Floor(num3)) - num7,
			Height = Math.Min(height, (int)Math.Floor(num4)) - num8
		};
		return WindowsKeyboardInput.ValidBounds(window, result);
	}

	internal static void Reset()
	{
		desktop.Dispose();
		manager = null;
		owner = null;
		target = null;
		window = IntPtr.Zero;
		session = (initialText = (sentSession = (desktopLanguage = null)));
		enhancedActive = false;
		hasRectangle = false;
		revision = (lastRevision = (browserRevision = 0));
		loginInput = (emailInput = (learningAllowed = false));
		inputLanguage = "en";
		vocabularyRevision = -1;
		loginVisible = false;
		loginDeadline = default(DateTime);
		Interlocked.Exchange(ref pendingLoginFocus, null);
		Command result;
		while (commands.TryDequeue(out result))
		{
			Interlocked.Decrement(ref pendingCount);
		}
	}
}
