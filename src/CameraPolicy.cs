using System;

namespace ComfortUI;

internal static class CameraPolicy
{
	internal struct LayoutPlan
	{
		internal float ToolbarY;

		internal float ToolbarScale;

		internal float DrawerY;

		internal float DrawerScale;

		internal float CloseX;

		internal float CloseY;
	}

	internal static LayoutPlan Layout(bool vr, float canvasWidth, float canvasHeight)
	{
		float num = ((canvasWidth > 480f) ? Math.Min(1920f, canvasWidth - 480f) : 1920f);
		float num2 = ((canvasHeight >= 360f) ? Math.Min(1080f, canvasHeight) : 1080f);
		float num3 = Math.Min(num / 2440f, num2 * 0.19f / 220f);
		float num4 = (0f - num2) / 2f + 14f + 110f * num3;
		float num5 = Math.Min(0.85f, Math.Min(num / 2200f, (num2 - 220f * num3 - 50f) / 520f));
		return new LayoutPlan
		{
			ToolbarY = (vr ? (-710f) : num4),
			ToolbarScale = (vr ? 1f : num3),
			DrawerY = (vr ? (-1110f) : (num4 + 110f * num3 + 22f + 260f * num5)),
			DrawerScale = (vr ? 1f : num5),
			CloseX = num / 2f - 142f,
			CloseY = num2 / 2f - 72f
		};
	}

	internal static bool ReplaceHoverCallback(string method, bool ownBackground)
	{
		if (ownBackground)
		{
			if (!(method == "set_sprite"))
			{
				return method == "set_color";
			}
			return true;
		}
		return false;
	}

	internal static CameraGroup Group(string type)
	{
		switch (type)
		{
		case "ABI_RC.Systems.Camera.VisualMods.AutoFocus":
		case "ABI_RC.Systems.Camera.VisualMods.ImageStabilization":
			return CameraGroup.Common;
		case "ABI_RC.Systems.Camera.VisualMods.AutoExposure":
		case "ABI_RC.Systems.Camera.VisualMods.Grayscale":
		case "ABI_RC.Systems.Camera.VisualMods.Greenscreen":
		case "ABI_RC.Systems.Camera.VisualMods.NightVision":
		case "ABI_RC.Systems.Camera.VisualMods.Sepia":
			return CameraGroup.Effects;
		default:
			return CameraGroup.Framing;
		}
	}

	internal static bool Visible(CameraGroup group, CameraGroup? selected, bool supported)
	{
		if (supported)
		{
			if (group != CameraGroup.Common)
			{
				return selected == group;
			}
			return true;
		}
		return false;
	}
}
