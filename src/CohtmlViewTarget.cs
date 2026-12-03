using System;
using System.Reflection;
using System.Runtime.InteropServices;
using ABI_RC.Core.UI;
using cohtml;
using cohtml.Net;

namespace ComfortUI;

internal sealed class CohtmlViewTarget
{
	private static readonly FieldInfo Inner = typeof(CohtmlControlledViewWrapper).GetField("_view", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

	private static readonly FieldInfo Disposed = typeof(CohtmlControlledViewWrapper).GetField("<_disposed>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);

	private static readonly FieldInfo Pointer = typeof(View).GetField("swigCPtr", BindingFlags.Instance | BindingFlags.NonPublic);

	private readonly CohtmlControlledView owner;

	private readonly CohtmlControlledViewWrapper wrapper;

	private readonly View view;

	internal uint Id { get; private set; }

	internal bool IsCurrent
	{
		get
		{
			if (Inner == null || Disposed == null || Pointer == null || owner == null || !owner.FinishedLoading || wrapper == null || view == null)
			{
				return false;
			}
			try
			{
				return owner.View == wrapper && !(bool)Disposed.GetValue(wrapper) && ((CohtmlView)owner).View == view && Inner.GetValue(wrapper) == view && ((HandleRef)Pointer.GetValue(view)).Handle != IntPtr.Zero;
			}
			catch
			{
				return false;
			}
		}
	}

	private CohtmlViewTarget(CohtmlControlledView owner, CohtmlControlledViewWrapper wrapper, View view)
	{
		this.owner = owner;
		this.wrapper = wrapper;
		this.view = view;
	}

	internal static bool TryCreate(CohtmlControlledView owner, out CohtmlViewTarget target)
	{
		target = null;
		if (owner == null || !owner.FinishedLoading)
		{
			return false;
		}
		CohtmlViewTarget cohtmlViewTarget = new CohtmlViewTarget(owner, owner.View, ((CohtmlView)owner).View);
		if (!cohtmlViewTarget.IsCurrent)
		{
			return false;
		}
		try
		{
			if (!cohtmlViewTarget.view.IsReadyForBindings())
			{
				return false;
			}
			cohtmlViewTarget.Id = cohtmlViewTarget.view.GetId();
			target = cohtmlViewTarget;
			return true;
		}
		catch
		{
			return false;
		}
	}

	internal bool TryUse(Action<View> action)
	{
		if (!IsCurrent)
		{
			return false;
		}
		try
		{
			action(view);
			return true;
		}
		catch
		{
			return false;
		}
	}

	internal bool Execute(string script)
	{
		return TryUse(delegate(View current)
		{
			current.ExecuteScript(script);
		});
	}

	private bool SendJson(string name, string json, int limit)
	{
		if (json == null || json.Length > limit)
		{
			return false;
		}
		return TryUse(delegate(View current)
		{
			current.TriggerEvent(name, json);
		});
	}

	internal bool Bootstrap(string json)
	{
		return SendJson("ComfortUI_Bootstrap", json, 8388608);
	}

	internal bool Preferences(string json)
	{
		return SendJson("ComfortUI_Preferences", json, 16384);
	}

	internal bool Translation(string json)
	{
		return SendJson("ComfortUI_TranslationResult", json, 1048576);
	}

	internal bool TranslationNotice(string json)
	{
		return SendJson("ComfortUI_TranslationNotice", json, 256);
	}

	internal bool MicrophoneMute(bool? muted)
	{
		return SendJson("ComfortUI_MicrophoneMute", !muted.HasValue ? "{\"muted\":null}" : muted.Value ? "{\"muted\":true}" : "{\"muted\":false}", 32);
	}

	internal bool LocalModelState(string json)
	{
		return SendJson("ComfortUI_LocalModelState", json, 256);
	}

	internal bool Keyboard(string json)
	{
		return SendJson("ComfortUI_KeyboardState", json, 200000);
	}

	internal bool LoginInputMode(string json)
	{
		return SendJson("ComfortUI_LoginInputMode", json, 256);
	}

	internal bool Easter67State(string json)
	{
		return SendJson("ComfortUI_Easter67State", json, 256);
	}
}
