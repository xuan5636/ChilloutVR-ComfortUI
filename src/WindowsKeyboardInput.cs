using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace ComfortUI;

internal sealed class WindowsKeyboardInput : IDisposable
{
	internal struct Snapshot
	{
		internal string Text;

		internal string Action;

		internal int Start;

		internal int End;

		internal bool Composing;

		internal bool Focused;
	}

	internal struct Bounds
	{
		internal int X;

		internal int Y;

		internal int Width;

		internal int Height;
	}

	private struct Rect
	{
		internal int Left;

		internal int Top;

		internal int Right;

		internal int Bottom;
	}

	[UnmanagedFunctionPointer(CallingConvention.Winapi)]
	private delegate IntPtr WindowProcedure(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

	private delegate bool EnumProcedure(IntPtr window, IntPtr arg);

	private IntPtr child;

	private IntPtr parent;

	private IntPtr previousProcedure;

	private IntPtr font;

	private WindowProcedure procedure;

	private bool dirty;

	private bool composing;

	private bool suppressEnter;

	private string pendingAction;

	private string lastText;

	private int lastStart = -1;

	private int lastEnd = -1;

	private bool lastComposing;

	private bool lastFocused;

	private Bounds bounds;

	private IntPtr originalLayout;

	internal bool Active
	{
		get
		{
			if (child != IntPtr.Zero)
			{
				return IsWindow(child);
			}
			return false;
		}
	}

	internal bool Focused
	{
		get
		{
			if (Active)
			{
				return GetFocus() == child;
			}
			return false;
		}
	}

	internal static IntPtr FindGameWindow()
	{
		uint process = (uint)Process.GetCurrentProcess().Id;
		IntPtr found = IntPtr.Zero;
		EnumWindows(delegate(IntPtr window, IntPtr ignored)
		{
			GetWindowThreadProcessId(window, out var process2);
			if (process2 != process || !IsWindowVisible(window) || GetWindow(window, 4u) != IntPtr.Zero)
			{
				return true;
			}
			StringBuilder stringBuilder = new StringBuilder(128);
			GetClassName(window, stringBuilder, stringBuilder.Capacity);
			if (stringBuilder.ToString() != "UnityWndClass")
			{
				return true;
			}
			found = window;
			return false;
		}, IntPtr.Zero);
		return found;
	}

	internal bool Open(IntPtr gameWindow, Bounds area, string text, int start, int end, int limit, bool hidden, bool multiline)
	{
		Dispose();
		uint process;
		uint windowThreadProcessId = GetWindowThreadProcessId(gameWindow, out process);
		if (gameWindow == IntPtr.Zero || !IsWindow(gameWindow) || process != (uint)Process.GetCurrentProcess().Id || windowThreadProcessId != GetCurrentThreadId() || !ValidBounds(gameWindow, area))
		{
			return false;
		}
		parent = gameWindow;
		bounds = area;
		int style = 0x50000080 | (multiline ? 4164 : 0) | (hidden ? 32 : 0);
		child = CreateWindowEx(524288, "EDIT", "", style, area.X, area.Y, area.Width, area.Height, parent, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
		if (child == IntPtr.Zero)
		{
			parent = IntPtr.Zero;
			return false;
		}
		if (!SetLayeredWindowAttributes(child, 0u, 1, 2u))
		{
			Dispose();
			return false;
		}
		SendMessage(child, 197u, new IntPtr(Math.Max(1, Math.Min(16000, limit))), IntPtr.Zero);
		font = CreateFont(-Math.Max(18, Math.Min(36, area.Height / 3)), 0, 0, 0, 400, 0u, 0u, 0u, 1u, 0u, 0u, 5u, 0u, "Segoe UI");
		if (font != IntPtr.Zero)
		{
			SendMessage(child, 48u, font, new IntPtr(1));
		}
		procedure = HandleMessage;
		previousProcedure = SetWindowLongPointer(child, -4, Marshal.GetFunctionPointerForDelegate(procedure));
		if (previousProcedure == IntPtr.Zero)
		{
			Dispose();
			return false;
		}
		Write(text, start, end);
		SetFocus(child);
		dirty = true;
		return true;
	}

	internal static bool ValidBounds(IntPtr window, Bounds area)
	{
		if (area.Width >= 60 && area.Height >= 22 && area.X >= 0 && area.Y >= 0 && GetClientRect(window, out var rect) && (long)area.X + (long)area.Width <= rect.Right)
		{
			return (long)area.Y + (long)area.Height <= rect.Bottom;
		}
		return false;
	}

	internal bool Move(Bounds area)
	{
		if (!Active || !ValidBounds(parent, area))
		{
			return false;
		}
		if (area.X != bounds.X || area.Y != bounds.Y || area.Width != bounds.Width || area.Height != bounds.Height)
		{
			SetWindowPos(child, IntPtr.Zero, area.X, area.Y, area.Width, area.Height, 20u);
			bounds = area;
		}
		return true;
	}

	internal void Write(string text, int start, int end)
	{
		if (Active && !composing)
		{
			text = KeyboardPolicy.Clean(text, 16000, multiline: true);
			if (ReadText() != text)
			{
				SetWindowText(child, text.Replace("\n", "\r\n"));
			}
			SendMessage(child, 177u, new IntPtr(ToNativeOffset(text, start)), new IntPtr(ToNativeOffset(text, end)));
			lastText = null;
			dirty = true;
		}
	}

	private static int ToNativeOffset(string text, int offset)
	{
		offset = Math.Max(0, Math.Min(offset, text.Length));
		int num = 0;
		for (int i = 0; i < offset; i++)
		{
			if (text[i] == '\n')
			{
				num++;
			}
		}
		return offset + num;
	}

	private static int FromNativeOffset(string text, int offset)
	{
		offset = Math.Max(0, Math.Min(offset, text.Length));
		int num = 0;
		for (int i = 0; i < offset; i++)
		{
			if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
			{
				num++;
			}
		}
		return offset - num;
	}

	internal Snapshot? Read()
	{
		if (!Active || (!dirty && pendingAction == null))
		{
			return null;
		}
		dirty = false;
		string text = ReadText();
		string text2 = KeyboardPolicy.Clean(text, 16000, multiline: true);
		SendMessageSelection(child, 176u, out var start, out var end);
		start = FromNativeOffset(text, start);
		end = FromNativeOffset(text, end);
		if (composing)
		{
			IntPtr intPtr = ImmGetContext(child);
			try
			{
				if (intPtr != IntPtr.Zero)
				{
					int num = ImmGetCompositionString(intPtr, 8u, null, 0);
					if (num > 0 && num <= 32000 && num % 2 == 0)
					{
						byte[] array = new byte[num];
						if (ImmGetCompositionString(intPtr, 8u, array, array.Length) == num)
						{
							string text3 = KeyboardPolicy.Clean(Encoding.Unicode.GetString(array), 16000, multiline: true);
							int num2 = Math.Max(0, Math.Min(text3.Length, ImmGetCompositionString(intPtr, 128u, null, 0)));
							start = Math.Min(start, text2.Length);
							end = Math.Max(start, Math.Min(end, text2.Length));
							text2 = KeyboardPolicy.Clean(text2.Substring(0, start) + text3 + text2.Substring(end), 16000, multiline: true);
							start = (end = Math.Min(text2.Length, start + num2));
						}
					}
				}
			}
			finally
			{
				if (intPtr != IntPtr.Zero)
				{
					ImmReleaseContext(child, intPtr);
				}
			}
		}
		string text4 = pendingAction;
		pendingAction = null;
		if (text4 == null && text2 == lastText && start == lastStart && end == lastEnd && composing == lastComposing && Focused == lastFocused)
		{
			return null;
		}
		lastText = text2;
		lastStart = start;
		lastEnd = end;
		lastComposing = composing;
		lastFocused = Focused;
		return new Snapshot
		{
			Text = text2,
			Start = start,
			End = end,
			Composing = composing,
			Focused = Focused,
			Action = text4
		};
	}

	private string ReadText()
	{
		StringBuilder stringBuilder = new StringBuilder(Math.Min(32000, Math.Max(0, GetWindowTextLength(child))) + 1);
		GetWindowText(child, stringBuilder, stringBuilder.Capacity);
		return stringBuilder.ToString();
	}

	internal void Blur()
	{
		if (Focused)
		{
			SetFocus(parent);
		}
		dirty = true;
	}

	internal bool UseLanguage(string language)
	{
		if (!Active)
		{
			return false;
		}
		IntPtr[] array = new IntPtr[64];
		int num = Math.Min(64, GetKeyboardLayoutList(array.Length, array));
		int num2 = 0;
		while (num2 < num)
		{
			int num3 = (int)(array[num2].ToInt64() & 0xFFFF);
			int num4 = num3 & 0x3FF;
			bool num5;
			if (!(language == "zh"))
			{
				if (!(language == "zh-Hant"))
				{
					num5 = num4 == language switch
					{
						"tr" => 31, 
						"pl" => 21, 
						"id" => 33, 
						"it" => 16, 
						"pt-BR" => 22, 
						"ru" => 25, 
						"fr" => 12, 
						"es" => 10, 
						"ko" => 18, 
						"ja" => 17, 
						"en" => 9, 
						_ => -1, 
					};
				}
				else
				{
					if (num3 == 1028 || num3 == 3076)
					{
						goto IL_0165;
					}
					num5 = num3 == 5124;
				}
			}
			else
			{
				if (num3 == 2052)
				{
					goto IL_0165;
				}
				num5 = num3 == 4100;
			}
			if (!num5)
			{
				num2++;
				continue;
			}
			goto IL_0165;
			IL_0165:
			if (originalLayout == IntPtr.Zero)
			{
				originalLayout = GetKeyboardLayout(0u);
			}
			return ActivateKeyboardLayout(array[num2], 0u) != IntPtr.Zero;
		}
		return false;
	}

	private IntPtr HandleMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam)
	{
		try
		{
			if (message == 269)
			{
				composing = true;
				dirty = true;
			}
			if (message == 270)
			{
				composing = false;
				suppressEnter = true;
				dirty = true;
			}
			long num = wParam.ToInt64();
			if (message == 256 && num == 13)
			{
				if (composing)
				{
					suppressEnter = true;
				}
				else if (!suppressEnter && (GetKeyState(16) & 0x8000) == 0)
				{
					pendingAction = "submit";
					dirty = true;
					return IntPtr.Zero;
				}
			}
			if (message == 257 && num == 13)
			{
				suppressEnter = false;
			}
			if (message == 258 && num == 13 && !composing && (GetKeyState(16) & 0x8000) == 0)
			{
				return IntPtr.Zero;
			}
			if (message == 256 && num == 27)
			{
				pendingAction = "close";
				dirty = true;
				return IntPtr.Zero;
			}
			if (message == 12 || (message >= 256 && message <= 271) || (message >= 512 && message <= 527) || message == 194 || message == 770 || message == 771 || message == 772 || message == 8)
			{
				dirty = true;
			}
			return CallWindowProc(previousProcedure, window, message, wParam, lParam);
		}
		catch
		{
			return (previousProcedure != IntPtr.Zero) ? CallWindowProc(previousProcedure, window, message, wParam, lParam) : DefWindowProc(window, message, wParam, lParam);
		}
	}

	public void Dispose()
	{
		if (child != IntPtr.Zero)
		{
			if (IsWindow(child))
			{
				if (GetFocus() == child && IsWindow(parent))
				{
					SetFocus(parent);
				}
				if (previousProcedure != IntPtr.Zero)
				{
					SetWindowLongPointer(child, -4, previousProcedure);
				}
				SetWindowText(child, "");
				DestroyWindow(child);
			}
			child = IntPtr.Zero;
		}
		if (font != IntPtr.Zero)
		{
			DeleteObject(font);
			font = IntPtr.Zero;
		}
		if (originalLayout != IntPtr.Zero)
		{
			ActivateKeyboardLayout(originalLayout, 0u);
			originalLayout = IntPtr.Zero;
		}
		parent = (previousProcedure = IntPtr.Zero);
		procedure = null;
		composing = (suppressEnter = (dirty = false));
		pendingAction = (lastText = null);
		lastStart = (lastEnd = -1);
	}

	internal static bool ClientSize(IntPtr window, out int width, out int height)
	{
		Rect rect;
		bool clientRect = GetClientRect(window, out rect);
		width = rect.Right;
		height = rect.Bottom;
		if (clientRect && width > 0)
		{
			return height > 0;
		}
		return false;
	}

	internal static bool GameIsForeground(IntPtr gameWindow)
	{
		if (gameWindow != IntPtr.Zero && GetAncestor(GetForegroundWindow(), 2u) == gameWindow)
		{
			return !IsIconic(gameWindow);
		}
		return false;
	}

	private static IntPtr SetWindowLongPointer(IntPtr window, int index, IntPtr value)
	{
		if (IntPtr.Size != 8)
		{
			return new IntPtr(SetWindowLong32(window, index, value.ToInt32()));
		}
		return SetWindowLongPtr64(window, index, value);
	}

	[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern IntPtr CreateWindowEx(int exStyle, string type, string text, int style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

	[DllImport("user32.dll")]
	private static extern bool EnumWindows(EnumProcedure callback, IntPtr arg);

	[DllImport("user32.dll")]
	private static extern bool IsWindow(IntPtr window);

	[DllImport("user32.dll")]
	private static extern bool IsWindowVisible(IntPtr window);

	[DllImport("user32.dll")]
	private static extern bool IsIconic(IntPtr window);

	[DllImport("user32.dll")]
	private static extern IntPtr GetWindow(IntPtr window, uint command);

	[DllImport("user32.dll")]
	private static extern IntPtr GetFocus();

	[DllImport("user32.dll")]
	private static extern IntPtr SetFocus(IntPtr window);

	[DllImport("user32.dll")]
	private static extern IntPtr GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern IntPtr GetAncestor(IntPtr window, uint flag);

	[DllImport("user32.dll")]
	private static extern bool GetClientRect(IntPtr window, out Rect rect);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

	[DllImport("kernel32.dll")]
	private static extern uint GetCurrentThreadId();

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetClassName(IntPtr window, StringBuilder value, int size);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetWindowTextLength(IntPtr window);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetWindowText(IntPtr window, StringBuilder text, int size);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern bool SetWindowText(IntPtr window, string text);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

	[DllImport("user32.dll", EntryPoint = "SendMessageW")]
	private static extern IntPtr SendMessageSelection(IntPtr window, uint message, out int start, out int end);

	[DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
	private static extern IntPtr SetWindowLongPtr64(IntPtr window, int index, IntPtr value);

	[DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
	private static extern int SetWindowLong32(IntPtr window, int index, int value);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern IntPtr CallWindowProc(IntPtr previous, IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern IntPtr DefWindowProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

	[DllImport("user32.dll")]
	private static extern bool DestroyWindow(IntPtr window);

	[DllImport("user32.dll")]
	private static extern bool SetLayeredWindowAttributes(IntPtr window, uint key, byte alpha, uint flags);

	[DllImport("user32.dll")]
	private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

	[DllImport("user32.dll")]
	private static extern short GetKeyState(int key);

	[DllImport("user32.dll")]
	private static extern int GetKeyboardLayoutList(int capacity, [Out] IntPtr[] layouts);

	[DllImport("user32.dll")]
	private static extern IntPtr GetKeyboardLayout(uint thread);

	[DllImport("user32.dll")]
	private static extern IntPtr ActivateKeyboardLayout(IntPtr layout, uint flags);

	[DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
	private static extern IntPtr CreateFont(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline, uint strikeout, uint charset, uint precision, uint clip, uint quality, uint pitch, string face);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteObject(IntPtr value);

	[DllImport("imm32.dll")]
	private static extern IntPtr ImmGetContext(IntPtr window);

	[DllImport("imm32.dll")]
	private static extern bool ImmReleaseContext(IntPtr window, IntPtr context);

	[DllImport("imm32.dll", EntryPoint = "ImmGetCompositionStringW")]
	private static extern int ImmGetCompositionString(IntPtr context, uint index, [Out] byte[] value, int length);
}
