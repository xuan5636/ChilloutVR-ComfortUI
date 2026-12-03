using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ABI_RC.Core.InteractionSystem;
using ABI_RC.Core.Savior;
using ABI_RC.Core.UI;
using ABI_RC.Core.UI.UIRework;
using HarmonyLib;
using MelonLoader;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using cohtml.Net;

namespace ComfortUI;

public sealed class ComfortMod : MelonMod
{
	public sealed class Preferences
	{
		public string language = "zh";

		public bool largeText;

		public bool highContrast;

		public bool reducedMotion;

		public string motionStyle = "fade";

		public string motionSpeed = "normal";

		public bool theme = true;

		public bool cameraLayout = true;

		public bool nameplateTheme = true;

		public bool chatBubbleTheme = true;

		public bool chatTranslation = true;

		public bool detailTranslation = true;

		public bool keyboardEnabled = true;

		public bool keyboardSuggestions = true;

		public bool keyboardSystemInput = true;

		public bool keyboardLearning = true;

		public string[] keyboardLanguages;

		public string keyboardDefault = "";

		public string translationProvider = "google";

		public string proxyMode = "system";

		public string proxyAddress = "http://127.0.0.1:7890";

		public string translationKey = "F8";

		public string sourceLanguage = "auto";

		public string aiEndpoint = "https://api.openai.com/v1";

		public string aiModel = "";

		public string microsoftRegion = "";

		public string libreEndpoint = "http://127.0.0.1:5000";

		public string localAcceleration = "cpu";

		[JsonIgnore]
		internal int TranslationRevision;

		public string palette = "graphite";

		public string background = "#282c33";

		public string panel = "#343a43";

		public string accent = "#c1cbdc";
	}

	private sealed class AttachedView
	{
		public CohtmlControlledView Owner;

		public CohtmlViewTarget Target;

		public string Context;

		public readonly HudMicrophoneSync Microphone = new HudMicrophoneSync();

		public Func<string, bool> HudExecute;

		public Func<bool?, bool> MenuMicrophone;

		public BoundEventHandle SaveHandle;

		public BoundEventHandle ReportHandle;

		public BoundEventHandle TranslateHandle;

		public BoundEventHandle ToolsHandle;

		public BoundEventHandle ReadyHandle;

		public BoundEventHandle KeyboardHandle;

		public BoundEventHandle Easter67Handle;

		public volatile bool BridgeReady;

		public bool Bootstrapped;

		public bool? DesktopLogin;

		public CancellationTokenSource TranslationCancellation;

		public string TranslationRequest;
	}

	private sealed class TranslationDelivery
	{
		public AttachedView Entry;

		public string Request;

		public string Json;
	}

	internal static ComfortMod Instance;

	private readonly Dictionary<uint, AttachedView> views = new Dictionary<uint, AttachedView>();

	private static readonly FieldInfo HudViewField = typeof(CohtmlHud).GetField("hudView", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

	private string javascript;

	private string keyboardJavascript;

	private string stylesheet;

	private string settingsPath;

	private string pending;

	private string localTranslations = "{}";

	private string settingsTranslations;

	private string languagePacks;

	private Preferences preferences = new Preferences();

	private float nextScan;

	private bool initialized;

	private CohtmlControlledView pendingLoginFocusOwner;

	private string pendingLoginFocusField;

	private float pendingLoginFocusUntil;

	private readonly ContentTranslator contentTranslator = new ContentTranslator();

	private readonly Easter67Player easter67 = new Easter67Player();

	private volatile bool uiTyping;

	private readonly ConcurrentQueue<string> translationCommands = new ConcurrentQueue<string>();

	private int commandCount;

	private int testRunning;

	private int credentialRevision;

	private TranslationSecrets translationSecrets;

	private LocalModelService localModels;

	private CancellationTokenSource localPreparation;

	private int preparingLocal;

	private string pendingLocalState;

	private string localState = "[\"localIdle\",-1]";

	private readonly ConcurrentQueue<string> translationNotices = new ConcurrentQueue<string>();

	private readonly ConcurrentQueue<TranslationDelivery> translations = new ConcurrentQueue<TranslationDelivery>();

	private bool microphoneLevelHooked;

	public override void OnInitializeMelon()
	{
		Instance = this;
		string text = ReadResource("ComfortUI.keyboard-core.js") + "\n" + ReadResource("ComfortUI.keyboard.js") + "\n" + ReadResource("ComfortUI.content-tools.js") + "\n" + ReadResource("ComfortUI.easter67.js") + "\n" + ReadResource("ComfortUI.comfort.js") + "\n});";
		string text2 = ReadResource("ComfortUI.native-bridge.js") + "\nwindow.ComfortNativeBridge.install(function(){\n";
		javascript = text2 + text;
		keyboardJavascript = text2 + ReadResource("ComfortUI.keyboard-data.js") + "\n" + ReadResource("ComfortUI.keyboard-layout-bridge.js") + "\n" + text;
		stylesheet = ReadResource("ComfortUI.comfort.css");
		settingsTranslations = UiDataJson.Serialize(JObject.Parse(ReadResource("ComfortUI.settings-zh.json")));
		languagePacks = UiDataJson.Serialize(JObject.Parse(ReadResource("ComfortUI.locales.json")));
		settingsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "UserData", "ComfortUI", "preferences.json");
		KeyboardInput.ConfigureVocabulary(Path.Combine(Path.GetDirectoryName(settingsPath), "keyboard-vocabulary.json"));
		bool flag = File.Exists(settingsPath);
		if (flag)
		{
			try
			{
				preferences = ParsePreferences(File.ReadAllText(settingsPath));
			}
			catch (Exception ex)
			{
				base.LoggerInstance.Warning("Preferences could not be read; using defaults: " + ex.GetType().Name);
			}
		}
		preferences.language = StartupLanguage.Choose(flag, preferences.language, StartupLanguage.SystemLocale);
		preferences.keyboardLanguages = KeyboardPolicy.Languages(preferences.keyboardLanguages, preferences.language);
		preferences.keyboardDefault = KeyboardPolicy.Initial(preferences.keyboardDefault, preferences.keyboardLanguages);
		if (!flag)
		{
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
				using FileStream stream = new FileStream(settingsPath, FileMode.CreateNew, FileAccess.Write);
				using StreamWriter streamWriter = new StreamWriter(stream);
				streamWriter.Write(JsonConvert.SerializeObject(preferences, Formatting.Indented));
			}
			catch (Exception ex2)
			{
				base.LoggerInstance.Warning("Initial preferences could not be saved: " + ex2.GetType().Name);
			}
		}
		try
		{
			translationSecrets = new TranslationSecrets(Path.Combine(Path.GetDirectoryName(settingsPath), "translation-credentials.dat"));
		}
		catch (Exception ex3)
		{
			base.LoggerInstance.Warning("Translation credentials unavailable: " + ex3.GetType().Name);
		}
		contentTranslator.Diagnostic = delegate(string value)
		{
			base.LoggerInstance.Msg("Translation connection: " + value);
		};
		localModels = new LocalModelService(Path.Combine(Path.GetDirectoryName(settingsPath), "LocalTranslation"), delegate(string code, int percent)
		{
			Interlocked.Exchange(ref pendingLocalState, UiDataJson.Serialize(new JArray(code, percent, Volatile.Read(ref preparingLocal) != 0)));
		});
		MethodInfo method = typeof(CohtmlControlledView).GetMethod("OnFinishLoad", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (method == null)
		{
			throw new MissingMethodException("CohtmlControlledView.OnFinishLoad");
		}
		base.HarmonyInstance.Patch(method, null, new HarmonyMethod(typeof(ComfortMod), "AfterPageLoaded"));
		try
		{
			CameraUI.Install(base.HarmonyInstance, ReadResource("ComfortUI.camera-zh.json"), languagePacks);
		}
		catch (Exception ex4)
		{
			base.LoggerInstance.Warning("Camera hooks unavailable: " + ex4.GetType().Name + ". Native camera retained.");
		}
		try
		{
			ChatTranslation.Install(base.HarmonyInstance);
		}
		catch (Exception ex5)
		{
			base.LoggerInstance.Warning("Chat translation hooks unavailable: " + ex5.GetType().Name);
		}
		try
		{
			NativeLocalization.Install(base.HarmonyInstance, languagePacks, () => preferences.language);
		}
		catch (Exception ex6)
		{
			base.LoggerInstance.Warning("Native message localization unavailable: " + ex6.GetType().Name);
		}
		try
		{
			NameplateUI.Install(base.HarmonyInstance, () => preferences);
		}
		catch (Exception ex7)
		{
			base.LoggerInstance.Warning("Nameplate theme unavailable: " + ex7.GetType().Name);
		}
		try
		{
			ChatBubbleUI.Install(base.HarmonyInstance, () => preferences);
		}
		catch (Exception ex8)
		{
			base.LoggerInstance.Warning("Chat bubble styling unavailable: " + ex8.GetType().Name);
		}
		try
		{
			MicrophoneSound.Install(base.HarmonyInstance);
		}
		catch (Exception ex9)
		{
			base.LoggerInstance.Warning("Microphone sound output unavailable: " + ex9.GetType().Name + ". Native audio retained.");
		}
		try
		{
			KeyboardInput.Install(base.HarmonyInstance);
		}
		catch (Exception ex10)
		{
			base.LoggerInstance.Warning("Keyboard input hooks unavailable: " + ex10.GetType().Name + ". Native keyboard retained.");
		}
		try
		{
			base.HarmonyInstance.Patch(AccessTools.Method(typeof(CVRUIManagerBaseInput), "ToggleView"), null, new HarmonyMethod(typeof(ComfortMod), "AfterEaster67MenuToggle"));
		}
		catch (Exception ex11)
		{
			base.LoggerInstance.Warning("Optional 67 menu lifecycle hook unavailable: " + ex11.GetType().Name);
		}
		try
		{
			MethodInfo methodInfo = AccessTools.Method(typeof(CohtmlHud), "SetMicValue", new Type[1] { typeof(float) });
			if (methodInfo == null)
			{
				throw new MissingMethodException("CohtmlHud.SetMicValue");
			}
			base.HarmonyInstance.Patch(methodInfo, null, new HarmonyMethod(typeof(ComfortMod), "AfterMicrophoneLevel"));
			microphoneLevelHooked = true;
		}
		catch (Exception ex12)
		{
			base.LoggerInstance.Warning("Microphone level observation unavailable: " + ex12.GetType().Name + ". Native HUD meter retained.");
		}
		try
		{
			localTranslations = ReadLocalTranslations();
		}
		catch (Exception ex13)
		{
			base.LoggerInstance.Warning("Optional translations skipped: " + ex13.GetType().Name);
		}
		initialized = true;
		base.LoggerInstance.Msg("Comfort UI 0.6.10 game-update compatibility build ready. Unified menus, multilingual keyboard, login and HUD; preferences in game Settings.");
	}

	private static string ReadResource(string name)
	{
		using Stream stream = typeof(ComfortMod).Assembly.GetManifestResourceStream(name);
		using StreamReader streamReader = new StreamReader(stream ?? throw new FileNotFoundException(name));
		return streamReader.ReadToEnd();
	}

	private static void AfterPageLoaded(CohtmlControlledView __instance)
	{
		Instance?.Attach(__instance, reloaded: true);
	}

	private static void AfterMicrophoneLevel(float __0)
	{
		HudMicrophoneSync.Sample(__0, Time.realtimeSinceStartup);
	}

	private static void AfterEaster67MenuToggle(CVRUIManagerBaseInput __instance, bool __0)
	{
		if (!__0 && __instance is ViewManager)
		{
			Instance?.easter67.RequestStop();
		}
	}

	public override void OnUpdate()
	{
		if (!initialized)
		{
			return;
		}
		ViewManager instance = ViewManager.Instance;
		easter67.Tick(Time.realtimeSinceStartup, Application.isFocused && instance != null && instance.IsViewShown, Application.isFocused && Input.GetKeyDown(KeyCode.Escape));
		bool flag = Application.isFocused && KeyboardInput.HandleCloseShortcut(Input.GetKeyDown(KeyCode.Escape), Input.GetKeyDown(KeyCode.F9));
		KeyboardInput.TickCloseNotifications();
		InitializeReadyViews();
		UpdateLoginInputMode();
		KeyboardInput.TickVocabulary();
		KeyboardInput.TickLoginWatchdog(preferences.keyboardEnabled);
		foreach (KeyValuePair<uint, AttachedView> view in views)
		{
			if (view.Value.Bootstrapped && view.Value.Context == "keyboard")
			{
				KeyboardInput.Tick(view.Value.Owner, view.Value.Target, preferences);
			}
		}
		TranslationDelivery result;
		while (translations.TryDequeue(out result))
		{
			if (views.TryGetValue(result.Entry.Target.Id, out var value) && value == result.Entry && value.Bootstrapped && value.TranslationRequest == result.Request)
			{
				value.Target.Translation(result.Json);
			}
		}
		string text = Interlocked.Exchange(ref pending, null);
		if (text != null)
		{
			try
			{
				preferences = ParsePreferences(text);
				Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
				string text2 = settingsPath + ".tmp";
				File.WriteAllText(text2, JsonConvert.SerializeObject(preferences, Formatting.Indented));
				if (File.Exists(settingsPath))
				{
					File.Replace(text2, settingsPath, null);
				}
				else
				{
					File.Move(text2, settingsPath);
				}
				BroadcastPreferences();
			}
			catch (Exception ex)
			{
				base.LoggerInstance.Warning("Preference update failed: " + ex.GetType().Name);
				BroadcastPreferences();
				Broadcast("if(window.ComfortUI)window.ComfortUI.preferenceFailed();");
			}
		}
		CameraUI.Tick(preferences);
		NameplateUI.Tick(preferences);
		ChatBubbleUI.Tick(preferences);
		RefreshMicrophone();
		ChatTranslation.Tick(preferences, contentTranslator, uiTyping || flag);
		string result2;
		while (translationCommands.TryDequeue(out result2))
		{
			Interlocked.Decrement(ref commandCount);
			if (result2.StartsWith("{", StringComparison.Ordinal))
			{
				SaveTranslationCredential(result2);
				continue;
			}
			switch (result2)
			{
			case "chat":
				ChatTranslation.Trigger();
				break;
			case "clearCache":
				contentTranslator.ClearCache();
				translationNotices.Enqueue("cacheCleared");
				break;
			case "localCancel":
				localPreparation?.Cancel();
				break;
			case "localPrepare":
			{
				if (Interlocked.Exchange(ref preparingLocal, 1) != 0)
				{
					break;
				}
				ContentTranslator.Options options2 = TranslationOptions(preferences);
				CancellationTokenSource cancellation = new CancellationTokenSource();
				localPreparation = cancellation;
				Task.Run(async delegate
				{
					try
					{
						await localModels.Prepare(options2, cancellation.Token).ConfigureAwait(continueOnCapturedContext: false);
					}
					catch (OperationCanceledException)
					{
						Interlocked.Exchange(ref pendingLocalState, "[\"localCancelled\",-1]");
					}
					catch (ContentTranslator.Failure failure)
					{
						Interlocked.Exchange(ref pendingLocalState, UiDataJson.Serialize(new JArray(UiDataJson.Status(failure.Code), -1)));
					}
					catch
					{
						Interlocked.Exchange(ref pendingLocalState, "[\"localDownloadFailed\",-1]");
					}
					finally
					{
						Interlocked.Exchange(ref preparingLocal, 0);
					}
				});
				break;
			}
			case "test":
			{
				if (Interlocked.Exchange(ref testRunning, 1) != 0)
				{
					break;
				}
				translationNotices.Enqueue("testing");
				Preferences current2 = preferences;
				ContentTranslator.Options options = TranslationOptions(current2);
				options.BypassCache = true;
				Task.Run(async delegate
				{
					try
					{
						await contentTranslator.Translate(new string[1] { "Hello." }, current2.language, CancellationToken.None, options).ConfigureAwait(continueOnCapturedContext: false);
						translationNotices.Enqueue("testSuccess");
					}
					catch (ContentTranslator.Failure failure)
					{
						translationNotices.Enqueue(failure.Code);
					}
					catch
					{
						translationNotices.Enqueue("network");
					}
					finally
					{
						Interlocked.Exchange(ref testRunning, 0);
					}
				});
				break;
			}
			}
		}
		string result3;
		while (translationNotices.TryDequeue(out result3))
		{
			NotifyTranslation(result3);
		}
		string localUpdate = Interlocked.Exchange(ref pendingLocalState, null);
		if (localUpdate != null)
		{
			localState = localUpdate;
			BroadcastData((CohtmlViewTarget target) => target.LocalModelState(localUpdate));
		}
		if (!(Time.realtimeSinceStartup < nextScan))
		{
			nextScan = Time.realtimeSinceStartup + 10f;
			CohtmlControlledView[] array = Resources.FindObjectsOfTypeAll<CohtmlControlledView>();
			foreach (CohtmlControlledView owner in array)
			{
				Attach(owner, reloaded: false);
			}
		}
	}

	public override void OnSceneWasLoaded(int index, string name)
	{
		nextScan = 0f;
		easter67.RequestStop();
	}

	public override void OnDeinitializeMelon()
	{
		initialized = false;
		easter67.Dispose();
		KeyboardInput.FlushVocabulary();
		KeyboardInput.Reset();
		localPreparation?.Cancel();
		localModels?.Dispose();
		NameplateUI.Reset();
		ChatBubbleUI.Reset();
		MicrophoneSound.Reset();
	}

	private void Attach(CohtmlControlledView owner, bool reloaded)
	{
		try
		{
			if (!initialized || owner == null || string.IsNullOrEmpty(owner.Page))
			{
				return;
			}
			string page = owner.Page.Replace('\\', '/').ToLowerInvariant();
			string context = PageContext(page);
			if (context == null || !CohtmlViewTarget.TryCreate(owner, out var target))
			{
				return;
			}
			uint id = target.Id;
			if (views.TryGetValue(id, out var previous) && !reloaded && previous.Target.IsCurrent && (object)previous.Owner == owner)
			{
				return;
			}
			if (previous != null)
			{
				if (previous.Context == "main")
				{
					easter67.RequestStop();
				}
				previous.Target.TryUse(delegate(View view)
				{
					view.UnbindCall(previous.SaveHandle);
				});
				previous.Target.TryUse(delegate(View view)
				{
					view.UnbindCall(previous.ReportHandle);
				});
				previous.Target.TryUse(delegate(View view)
				{
					view.UnbindCall(previous.TranslateHandle);
				});
				previous.Target.TryUse(delegate(View view)
				{
					view.UnbindCall(previous.ToolsHandle);
				});
				previous.Target.TryUse(delegate(View view)
				{
					view.UnbindCall(previous.ReadyHandle);
				});
				if (previous.Context == "main")
				{
					previous.Target.TryUse(delegate(View view)
					{
						view.UnbindCall(previous.Easter67Handle);
					});
				}
				if (previous.Context == "keyboard")
				{
					previous.Target.TryUse(delegate(View view)
					{
						view.UnbindCall(previous.KeyboardHandle);
					});
					KeyboardInput.Detach();
				}
				lock (previous)
				{
					previous.TranslationCancellation?.Cancel();
					previous.TranslationRequest = null;
				}
			}
			AttachedView entry = new AttachedView
			{
				Owner = owner,
				Target = target,
				Context = context,
				HudExecute = target.Execute,
				MenuMicrophone = target.MicrophoneMute
			};
			if (target.TryUse(delegate(View view)
			{
				entry.ReadyHandle = view.BindCall("ComfortUI_BridgeReady", (Action<string>)delegate(string version)
				{
					if (version == "1")
					{
						entry.BridgeReady = true;
					}
				});
				entry.SaveHandle = view.BindCall("ComfortUI_Save", new Action<string>(QueuePreferences));
				entry.ReportHandle = view.BindCall("ComfortUI_Report", new Action<string>(ReportUI));
				entry.ToolsHandle = view.BindCall("ComfortUI_TranslationTools", (Action<string>)delegate(string value)
				{
					switch (value)
					{
					case "clearKeyboardVocabulary":
						KeyboardInput.QueueVocabularyClear();
						break;
					case "typing":
						uiTyping = true;
						break;
					case "idle":
						uiTyping = false;
						break;
					default:
						if (value.Length <= 4096)
						{
							switch (value)
							{
							default:
								if (!value.StartsWith("{", StringComparison.Ordinal))
								{
									break;
								}
								goto case "chat";
							case "chat":
							case "test":
							case "clearCache":
							case "localPrepare":
							case "localCancel":
								if (Interlocked.Increment(ref commandCount) <= 16)
								{
									translationCommands.Enqueue(value);
								}
								else
								{
									Interlocked.Decrement(ref commandCount);
								}
								break;
							}
						}
						break;
					case null:
						break;
					}
				});
				if (context == "main")
				{
					entry.TranslateHandle = view.BindCall("ComfortUI_Translate", (Action<string>)delegate(string json)
					{
						QueueTranslation(entry, json);
					});
				}
				if (context == "main")
				{
					entry.Easter67Handle = view.BindCall("ComfortUI_Easter67", (Action<string>)delegate(string verb)
					{
						easter67.Queue(entry.Target, verb);
					});
				}
				if (context == "keyboard")
				{
					entry.KeyboardHandle = view.BindCall("ComfortUI_Keyboard", (Action<string>)delegate(string json)
					{
						KeyboardInput.Queue(entry.Target, json);
					});
				}
			}))
			{
				views[id] = entry;
				if (!target.Execute((context == "keyboard") ? keyboardJavascript : javascript))
				{
					ForgetView(id);
					return;
				}
				base.LoggerInstance.Msg("Attached " + context + " (view " + id + ").");
			}
		}
		catch (Exception ex)
		{
			base.LoggerInstance.Warning("UI attach deferred: " + ex.GetType().Name);
		}
	}

	private void InitializeReadyViews()
	{
		List<uint> list = new List<uint>();
		foreach (KeyValuePair<uint, AttachedView> view in views)
		{
			AttachedView value = view.Value;
			if (!value.Bootstrapped && value.BridgeReady)
			{
				JObject jObject = new JObject
				{
					["protocol"] = 1,
					["context"] = value.Context,
					["desktopLogin"] = value.Context == "login" && MetaPort.Instance != null && !MetaPort.Instance.isUsingVr,
					["preferences"] = PublicPreferences(),
					["chatEnabled"] = ChatTranslation.IsEnabled,
					["localModelState"] = JArray.Parse(localState),
					["microphone"] = ((value.Context == "hud") ? HudMicrophoneSync.Read() : null),
					["existingTranslations"] = JObject.Parse(localTranslations),
					["settingsTranslations"] = JObject.Parse(settingsTranslations),
					["locales"] = JObject.Parse(languagePacks),
					["styles"] = stylesheet
				};
				if (value.Target.Bootstrap(UiDataJson.Serialize(jObject)))
				{
					value.Bootstrapped = true;
					value.DesktopLogin = (bool)jObject["desktopLogin"];
				}
				else
				{
					list.Add(view.Key);
				}
			}
		}
		foreach (uint item in list)
		{
			ForgetView(item);
		}
	}

	private void UpdateLoginInputMode()
	{
		MetaPort instance = MetaPort.Instance;
		if (instance == null)
		{
			return;
		}
		bool flag = !instance.isUsingVr;
		if (KeyboardInput.TryTakeLoginFocus(out var view, out var id))
		{
			pendingLoginFocusOwner = view;
			pendingLoginFocusField = id;
			pendingLoginFocusUntil = Time.realtimeSinceStartup + 2f;
		}
		if (pendingLoginFocusOwner == null || Time.realtimeSinceStartup > pendingLoginFocusUntil)
		{
			pendingLoginFocusOwner = null;
			pendingLoginFocusField = null;
		}
		foreach (KeyValuePair<uint, AttachedView> view2 in views)
		{
			AttachedView value = view2.Value;
			if (!value.Bootstrapped || value.Context != "login")
			{
				continue;
			}
			bool flag2 = pendingLoginFocusField != null && (object)pendingLoginFocusOwner == value.Owner && flag;
			if (value.DesktopLogin == flag && !flag2)
			{
				continue;
			}
			JObject jObject = new JObject { ["desktopLogin"] = flag };
			if (flag2)
			{
				jObject["focus"] = pendingLoginFocusField;
			}
			if (value.Target.LoginInputMode(UiDataJson.Serialize(jObject)))
			{
				value.DesktopLogin = flag;
				if (flag2)
				{
					pendingLoginFocusOwner = null;
					pendingLoginFocusField = null;
				}
			}
		}
	}

	internal static string PageContext(string page)
	{
		string text = page.Replace('\\', '/').Split('?', '#')[0].ToLowerInvariant();
		if (text.EndsWith("/cvrtest/index.html"))
		{
			return "main";
		}
		if (text.EndsWith("/gameui/quickmenu.html") || text.EndsWith("/gameui/menu.html"))
		{
			return "quick";
		}
		if (text.EndsWith("/login/login.html"))
		{
			return "login";
		}
		if (text.EndsWith("/keyboardui/keyboard.html"))
		{
			return "keyboard";
		}
		if (text.EndsWith("/cvr_hud/default/index.html") || text.EndsWith("/cvr_hud/relative/index.html"))
		{
			return "hud";
		}
		return null;
	}

	private void QueuePreferences(string json)
	{
		if (json == null || json.Length > 4096)
		{
			return;
		}
		try
		{
			ParsePreferences(json);
			Interlocked.Exchange(ref pending, json);
		}
		catch
		{
		}
	}

	private void ReportUI(string json)
	{
		if (json != null && json.Length <= 4096)
		{
			base.LoggerInstance.Msg("UI " + json.Replace('\r', ' ').Replace('\n', ' '));
		}
	}

	private void QueueTranslation(AttachedView entry, string json)
	{
		if (json == null || json.Length > 32000)
		{
			return;
		}
		try
		{
			JObject jObject = JObject.Parse(json);
			string id = (string?)jObject["id"];
			if (!UiDataJson.RequestId(id))
			{
				return;
			}
			if ((bool?)jObject["cancel"] == true)
			{
				lock (entry)
				{
					if (entry.TranslationRequest == id)
					{
						entry.TranslationCancellation?.Cancel();
						entry.TranslationRequest = null;
					}
					return;
				}
			}
			string language = (string?)jObject["language"];
			JArray jArray = jObject["texts"] as JArray;
			if (!LanguageSupport.Supported(language) || jArray == null || jArray.Count < 1 || jArray.Count > 2)
			{
				return;
			}
			string[] texts = new string[jArray.Count];
			for (int i = 0; i < texts.Length; i++)
			{
				if (jArray[i].Type != JTokenType.String || ((string?)jArray[i]).Length > 6000)
				{
					return;
				}
				texts[i] = (string?)jArray[i];
			}
			CancellationTokenSource cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(75.0));
			lock (entry)
			{
				entry.TranslationCancellation?.Cancel();
				entry.TranslationCancellation = cancellation;
				entry.TranslationRequest = id;
			}
			Preferences currentPreferences = preferences;
			ContentTranslator.Options options = TranslationOptions(currentPreferences);
			Task.Run(async delegate
			{
				string[] translated = null;
				string error = null;
				try
				{
					if (!currentPreferences.detailTranslation)
					{
						throw new ContentTranslator.Failure("disabled");
					}
					translated = await contentTranslator.Translate(texts, language, cancellation.Token, options).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (ContentTranslator.Failure failure)
				{
					error = failure.Code;
				}
				catch
				{
					error = "network";
				}
				finally
				{
					lock (entry)
					{
						if (entry.TranslationCancellation == cancellation)
						{
							entry.TranslationCancellation = null;
						}
					}
					cancellation.Dispose();
				}
				translations.Enqueue(new TranslationDelivery
				{
					Entry = entry,
					Request = id,
					Json = UiDataJson.Translation(id, language, translated, error)
				});
			});
		}
		catch
		{
		}
	}

	private string ReadLocalTranslations()
	{
		JObject jObject = new JObject();
		string text = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ChilloutVR_Data", "StreamingAssets", "Cohtml", "UIResources");
		try
		{
			foreach (JProperty item in ReadRegistration(Path.Combine(text, "CVRTest", "_CVR_CN", "dist", "translations", "chinese.translation.js")).Properties())
			{
				if (item.Value.Type == JTokenType.String)
				{
					jObject[item.Name] = item.Value.DeepClone();
				}
			}
			JObject jObject2 = ReadRegistration(Path.Combine(text, "GameUI", "translations", "english.translation.js"));
			JObject jObject3 = ReadRegistration(Path.Combine(text, "GameUI", "_CVR_CN", "dist", "translations", "chinese.translation.js"));
			foreach (JProperty item2 in jObject2.Properties())
			{
				if (item2.Value.Type == JTokenType.String)
				{
					JToken? jToken = jObject3[item2.Name];
					if (jToken != null && jToken.Type == JTokenType.String)
					{
						jObject[(string?)item2.Value] = jObject3[item2.Name].DeepClone();
					}
				}
			}
		}
		catch (Exception ex)
		{
			base.LoggerInstance.Warning("Optional existing translations unavailable: " + ex.GetType().Name);
		}
		return JsonConvert.SerializeObject(jObject);
	}

	private static JObject ReadRegistration(string path)
	{
		if (!File.Exists(path))
		{
			return new JObject();
		}
		string text = File.ReadAllText(path);
		int num = text.IndexOf('{');
		int num2 = text.LastIndexOf('}');
		if (num < 0 || num2 <= num)
		{
			return new JObject();
		}
		return JObject.Parse(text.Substring(num, num2 - num + 1));
	}

	internal static Preferences ParsePreferences(string json)
	{
		JObject jObject = JObject.Parse(json);
		Preferences preferences = new Preferences();
		if (jObject["language"] != null)
		{
			string text = (string?)jObject["language"];
			if (!LanguageSupport.Supported(text))
			{
				throw new FormatException("Unsupported language");
			}
			preferences.language = text;
		}
		preferences.largeText = ReadBool(jObject, "largeText", fallback: false);
		preferences.highContrast = ReadBool(jObject, "highContrast", fallback: false);
		preferences.reducedMotion = ReadBool(jObject, "reducedMotion", fallback: false);
		string text2 = (string?)jObject["motionStyle"];
		if (text2 != null && text2 != "fade" && text2 != "slide" && text2 != "zoom" && text2 != "orbit")
		{
			throw new FormatException("Unknown motion style");
		}
		if (text2 != null)
		{
			preferences.motionStyle = text2;
		}
		string text3 = (string?)jObject["motionSpeed"];
		if (text3 != null && text3 != "fast" && text3 != "normal" && text3 != "gentle")
		{
			throw new FormatException("Unknown motion speed");
		}
		if (text3 != null)
		{
			preferences.motionSpeed = text3;
		}
		preferences.theme = ReadBool(jObject, "theme", fallback: true);
		preferences.cameraLayout = ReadBool(jObject, "cameraLayout", fallback: true);
		preferences.nameplateTheme = ReadBool(jObject, "nameplateTheme", fallback: true);
		preferences.chatBubbleTheme = ReadBool(jObject, "chatBubbleTheme", fallback: true);
		preferences.chatTranslation = ReadBool(jObject, "chatTranslation", fallback: true);
		preferences.detailTranslation = ReadBool(jObject, "detailTranslation", fallback: true);
		preferences.keyboardEnabled = ReadBool(jObject, "keyboardEnabled", fallback: true);
		preferences.keyboardSuggestions = ReadBool(jObject, "keyboardSuggestions", fallback: true);
		preferences.keyboardLearning = ReadBool(jObject, "keyboardLearning", fallback: true);
		preferences.keyboardSystemInput = ReadBool(jObject, "keyboardSystemInput", fallback: true);
		if (jObject["keyboardLanguages"] != null)
		{
			if (!(jObject["keyboardLanguages"] is JArray { Count: not 0, Count: <=13 } jArray))
			{
				throw new FormatException("Invalid keyboard languages");
			}
			List<string> list = new List<string>();
			foreach (JToken item in jArray)
			{
				if (item.Type != JTokenType.String || !LanguageSupport.Supported((string?)item))
				{
					throw new FormatException("Unsupported keyboard language");
				}
				list.Add((string?)item);
			}
			preferences.keyboardLanguages = list.ToArray();
		}
		preferences.keyboardLanguages = KeyboardPolicy.Languages(preferences.keyboardLanguages, preferences.language);
		preferences.keyboardDefault = KeyboardPolicy.Initial((string?)jObject["keyboardDefault"], preferences.keyboardLanguages);
		string text4 = (string?)jObject["translationProvider"];
		if (text4 == "libre")
		{
			text4 = "local";
		}
		if (text4 != null && !TranslationProviders.ValidProvider(text4))
		{
			throw new FormatException("Unknown translation service");
		}
		if (text4 != null)
		{
			preferences.translationProvider = text4;
		}
		preferences.localAcceleration = ((string?)jObject["localAcceleration"]) ?? "cpu";
		if (preferences.localAcceleration != "cpu" && preferences.localAcceleration != "auto")
		{
			throw new FormatException("Unknown local acceleration");
		}
		preferences.sourceLanguage = ((string?)jObject["sourceLanguage"]) ?? preferences.sourceLanguage;
		if (preferences.sourceLanguage != "auto" && !LanguageSupport.Supported(preferences.sourceLanguage))
		{
			throw new FormatException("Unknown source language");
		}
		preferences.aiEndpoint = ((string?)jObject["aiEndpoint"]) ?? preferences.aiEndpoint;
		preferences.libreEndpoint = ((string?)jObject["libreEndpoint"]) ?? preferences.libreEndpoint;
		preferences.aiModel = ((string?)jObject["aiModel"]) ?? preferences.aiModel;
		preferences.microsoftRegion = ((string?)jObject["microsoftRegion"]) ?? preferences.microsoftRegion;
		if (!TranslationProviders.ValidEndpoint(preferences.aiEndpoint) || !TranslationProviders.ValidEndpoint(preferences.libreEndpoint) || !TranslationProviders.ValidValue(preferences.aiModel, 120) || !TranslationProviders.ValidValue(preferences.microsoftRegion, 64))
		{
			throw new FormatException("Invalid service configuration");
		}
		preferences.TranslationRevision = Instance?.credentialRevision ?? 0;
		string text5 = (string?)jObject["proxyMode"];
		if (text5 != null && text5 != "system" && text5 != "direct" && text5 != "manual")
		{
			throw new FormatException("Unknown proxy mode");
		}
		if (text5 != null)
		{
			preferences.proxyMode = text5;
		}
		string text6 = (string?)jObject["proxyAddress"];
		if (text6 != null && !ContentTranslator.ValidProxy(text6))
		{
			throw new FormatException("Invalid proxy address");
		}
		if (text6 != null)
		{
			preferences.proxyAddress = text6;
		}
		string text7 = (string?)jObject["translationKey"];
		if (text7 != null && !ChatTranslation.ValidKey(text7))
		{
			throw new FormatException("Invalid translation key");
		}
		if (text7 != null)
		{
			preferences.translationKey = text7;
		}
		string text8 = (string?)jObject["palette"];
		if (text8 != null && text8 != "graphite" && text8 != "warm" && text8 != "mist" && text8 != "lavender" && text8 != "custom")
		{
			throw new FormatException("Unknown palette");
		}
		if (text8 != null)
		{
			preferences.palette = text8;
		}
		preferences.background = ReadColour(jObject, "background", preferences.background);
		preferences.panel = ReadColour(jObject, "panel", preferences.panel);
		preferences.accent = ReadColour(jObject, "accent", preferences.accent);
		return preferences;
	}

	private static string ReadColour(JObject obj, string key, string fallback)
	{
		string text = (string?)obj[key];
		if (text == null)
		{
			return fallback;
		}
		if (!Regex.IsMatch(text, "^#[0-9a-fA-F]{6}$"))
		{
			throw new FormatException(key);
		}
		return text.ToLowerInvariant();
	}

	private static bool ReadBool(JObject obj, string key, bool fallback)
	{
		JToken jToken = obj[key];
		if (jToken == null)
		{
			return fallback;
		}
		if (jToken.Type != JTokenType.Boolean)
		{
			throw new FormatException(key);
		}
		return (bool)jToken;
	}

	private void BroadcastPreferences()
	{
		string json = UiDataJson.Serialize(new JObject
		{
			["preferences"] = PublicPreferences(),
			["chatEnabled"] = ChatTranslation.IsEnabled && preferences.chatTranslation
		});
		BroadcastData((CohtmlViewTarget target) => target.Preferences(json));
	}

	private void RefreshMicrophone()
	{
		bool? muted = HudMicrophoneSync.ReadMute();
		string state = HudMicrophoneSync.Read(muted);
		float realtimeSinceStartup = Time.realtimeSinceStartup;
		float level = HudMicrophoneSync.ReadLevel(state, realtimeSinceStartup);
		List<uint> list = null;
		foreach (KeyValuePair<uint, AttachedView> view in views)
		{
			AttachedView value = view.Value;
			if (value.Context != "hud" && value.Context != "main")
			{
				continue;
			}
			if (!value.Target.IsCurrent)
			{
				if (list == null)
				{
					list = new List<uint>();
				}
				list.Add(view.Key);
			}
			else if (value.Bootstrapped && value.Context == "main")
			{
				value.Microphone.DeliverMute(muted, realtimeSinceStartup, value.MenuMicrophone);
			}
			else if (value.Bootstrapped)
			{
				value.Microphone.Deliver(state, realtimeSinceStartup, value.HudExecute);
				if (microphoneLevelHooked)
				{
					value.Microphone.DeliverLevel(state, level, realtimeSinceStartup, value.HudExecute);
				}
			}
		}
		if (list == null)
		{
			return;
		}
		foreach (uint item in list)
		{
			ForgetView(item);
		}
	}

	private void ForgetView(uint id)
	{
		if (views.TryGetValue(id, out var value))
		{
			if (value.Context == "main")
			{
				easter67.RequestStop();
			}
			if (value.Context == "keyboard")
			{
				KeyboardInput.Detach();
			}
			lock (value)
			{
				value.TranslationCancellation?.Cancel();
				value.TranslationRequest = null;
			}
			views.Remove(id);
		}
	}

	private void Broadcast(string script)
	{
		List<uint> list = new List<uint>();
		foreach (KeyValuePair<uint, AttachedView> view in views)
		{
			if (!view.Value.Target.Execute(script))
			{
				list.Add(view.Key);
			}
		}
		foreach (uint item in list)
		{
			ForgetView(item);
		}
	}

	private void BroadcastData(Func<CohtmlViewTarget, bool> send)
	{
		List<uint> list = new List<uint>();
		foreach (KeyValuePair<uint, AttachedView> view in views)
		{
			if (view.Value.Bootstrapped && !send(view.Value.Target))
			{
				list.Add(view.Key);
			}
		}
		foreach (uint item in list)
		{
			ForgetView(item);
		}
	}

	internal static ContentTranslator.Options TranslationOptions(Preferences value)
	{
		return new ContentTranslator.Options
		{
			Provider = value.translationProvider,
			ProxyMode = value.proxyMode,
			ProxyAddress = value.proxyAddress,
			SourceLanguage = value.sourceLanguage,
			AiEndpoint = value.aiEndpoint,
			AiModel = value.aiModel,
			LocalAcceleration = value.localAcceleration,
			LocalConnect = (CancellationToken token) => Instance.localModels.Connect(value.localAcceleration, token),
			AiKey = (Instance?.translationSecrets?.Get("ai", value.aiEndpoint) ?? "")
		};
	}

	private JObject PublicPreferences()
	{
		JObject obj = (JObject)UiDataJson.FromObject(preferences);
		obj["hasAiKey"] = !string.IsNullOrEmpty(translationSecrets?.Get("ai", preferences.aiEndpoint));
		return obj;
	}

	private void SaveTranslationCredential(string json)
	{
		try
		{
			JObject jObject = JObject.Parse(json);
			string text = (string?)jObject["provider"];
			string text2 = (string?)jObject["key"];
			if ((string?)jObject["action"] != "credential" || text != "ai" || !TranslationProviders.ValidValue(text2, 1024))
			{
				throw new FormatException();
			}
			if (translationSecrets == null)
			{
				throw new InvalidOperationException();
			}
			string endpoint = ((text == "ai") ? preferences.aiEndpoint : ((text == "libre") ? preferences.libreEndpoint : ""));
			translationSecrets.Save(text, endpoint, text2);
			credentialRevision++;
			preferences = ParsePreferences(JsonConvert.SerializeObject(preferences));
			BroadcastPreferences();
			translationNotices.Enqueue((text2.Length == 0) ? "keyCleared" : "keySaved");
		}
		catch
		{
			translationNotices.Enqueue("keySaveFailed");
		}
	}

	internal void NotifyTranslation(string code)
	{
		base.LoggerInstance.Msg("Translation status: " + code + " (chat mode: " + (ChatTranslation.IsEnabled ? "on" : "off") + ").");
		string json = UiDataJson.Serialize(new JObject
		{
			["code"] = UiDataJson.Status(code),
			["chatEnabled"] = ChatTranslation.IsEnabled
		});
		BroadcastData((CohtmlViewTarget cohtmlViewTarget) => cohtmlViewTarget.TranslationNotice(json));
		try
		{
			if (CohtmlHud.Instance != null && CohtmlHud.IsReady && CohtmlViewTarget.TryCreate(HudViewField?.GetValue(CohtmlHud.Instance) as CohtmlControlledView, out var _) && (ViewManager.Instance == null || !ViewManager.Instance.IsViewShown))
			{
				CohtmlHud.Instance.ViewDropTextImmediate("Comfort UI", NativeLocalization.Label(code, preferences.language), "", "", parseHtml: false);
			}
		}
		catch
		{
		}
	}
}
