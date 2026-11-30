#nullable enable
using System;
using System.Runtime.InteropServices;
using Client.Main.Controllers;
using Microsoft.Xna.Framework;

namespace Client.Main.Helpers
{
    /// <summary>
    /// Bridges MonoGame DesktopGL (SDL2) and Windows IMM32 so native Chinese/CJK IME
    /// candidate windows appear at the focused text field and Pinyin composition keys
    /// are never misinterpreted as raw ASCII keystrokes.
    /// </summary>
    internal static class DesktopImeHelper
    {
#if !ANDROID && !IOS
        [StructLayout(LayoutKind.Sequential)]
        private struct SdlRect
        {
            public int X;
            public int Y;
            public int W;
            public int H;
        }

        private const uint GCS_COMPSTR = 0x0008;
        private const uint IME_CMODE_NATIVE = 0x0001;

        [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        private static extern int SDL_SetHint(string name, string value);

        [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
        private static extern void SDL_StartTextInput();

        [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
        private static extern void SDL_StopTextInput();

        [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
        private static extern void SDL_SetTextInputRect(ref SdlRect rect);

        [DllImport("imm32.dll")]
        private static extern IntPtr ImmGetContext(IntPtr hWnd);

        [DllImport("imm32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ImmReleaseContext(IntPtr hWnd, IntPtr hIMC);

        [DllImport("imm32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ImmGetOpenStatus(IntPtr hIMC);

        [DllImport("imm32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ImmGetConversionStatus(IntPtr hIMC, out uint lpfdwConversion, out uint lpfdwSentence);

        [DllImport("imm32.dll", CharSet = CharSet.Unicode)]
        private static extern int ImmGetCompositionStringW(IntPtr hIMC, uint dwIndex, IntPtr lpBuf, uint dwBufLen);

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetFocus();

        private static int _activeTextFieldCount;

        public static void BeginTextInput(Rectangle virtualRect)
        {
            _activeTextFieldCount++;
            try
            {
                SDL_SetHint("SDL_IME_SHOW_UI", "1");
                SDL_SetHint("SDL_IME_SUPPORT_EXTENDED_TEXT", "1");
                SDL_StartTextInput();
                UpdateTextInputRect(virtualRect);
            }
            catch
            {
                // Ignore on non-SDL2 backends or headless test runs.
            }
        }

        public static void UpdateTextInputRect(Rectangle virtualRect)
        {
            if (virtualRect.Width <= 0 || virtualRect.Height <= 0)
                return;

            try
            {
                Rectangle actual = UiScaler.ToActual(virtualRect);
                var rect = new SdlRect
                {
                    X = actual.X,
                    Y = actual.Y,
                    W = Math.Max(1, actual.Width),
                    H = Math.Max(1, actual.Height)
                };
                SDL_SetTextInputRect(ref rect);
            }
            catch
            {
                // Ignore if SDL2 is unavailable.
            }
        }

        public static void EndTextInput()
        {
            if (_activeTextFieldCount > 0)
                _activeTextFieldCount--;

            if (_activeTextFieldCount > 0)
                return;

            try
            {
                SDL_StopTextInput();
            }
            catch
            {
                // Ignore if SDL2 is unavailable.
            }
        }

        private static IntPtr ResolveWindowsHwnd()
        {
            IntPtr hwnd = MuGame.Instance?.Window?.Handle ?? IntPtr.Zero;
            if (hwnd != IntPtr.Zero)
                return hwnd;

            hwnd = GetFocus();
            return hwnd != IntPtr.Zero ? hwnd : GetActiveWindow();
        }

        /// <summary>
        /// Returns true when a Windows IME currently has an active composition string (e.g. Pinyin in progress).
        /// </summary>
        public static bool IsImeComposing()
        {
            if (!OperatingSystem.IsWindows())
                return false;

            try
            {
                IntPtr hwnd = ResolveWindowsHwnd();
                if (hwnd == IntPtr.Zero)
                    return false;

                IntPtr himc = ImmGetContext(hwnd);
                if (himc == IntPtr.Zero)
                    return false;

                try
                {
                    int bytes = ImmGetCompositionStringW(himc, GCS_COMPSTR, IntPtr.Zero, 0);
                    return bytes > 0;
                }
                finally
                {
                    ImmReleaseContext(hwnd, himc);
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Returns true when Windows IME is open in native (e.g. Chinese) conversion mode.
        /// </summary>
        public static bool IsNativeImeOpen()
        {
            if (!OperatingSystem.IsWindows())
                return false;

            try
            {
                IntPtr hwnd = ResolveWindowsHwnd();
                if (hwnd == IntPtr.Zero)
                    return false;

                IntPtr himc = ImmGetContext(hwnd);
                if (himc == IntPtr.Zero)
                    return false;

                try
                {
                    if (!ImmGetOpenStatus(himc))
                        return false;
                    return !ImmGetConversionStatus(himc, out uint conv, out _) || (conv & IME_CMODE_NATIVE) != 0;
                }
                finally
                {
                    ImmReleaseContext(hwnd, himc);
                }
            }
            catch
            {
                return false;
            }
        }
#else
        public static void BeginTextInput(Rectangle virtualRect) { }
        public static void UpdateTextInputRect(Rectangle virtualRect) { }
        public static void EndTextInput() { }
        public static bool IsImeComposing() => false;
        public static bool IsNativeImeOpen() => false;
#endif
    }
}
