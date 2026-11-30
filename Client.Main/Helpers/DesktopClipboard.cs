#nullable enable
using System;
using System.Runtime.InteropServices;

namespace Client.Main.Helpers
{
    /// <summary>
    /// Dependency-free clipboard reader for desktop builds so remote-control and PC users
    /// can paste usernames, passwords, and text via Ctrl+V / Shift+Insert.
    /// </summary>
    internal static class DesktopClipboard
    {
#if !ANDROID && !IOS
        private const uint CfUnicodeText = 13;

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool OpenClipboard(IntPtr hWndNewOwner);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseClipboard();

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsClipboardFormatAvailable(uint format);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr GetClipboardData(uint uFormat);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GlobalLock(IntPtr hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalUnlock(IntPtr hMem);
#endif

        public static string? TryGetSingleLineText()
        {
#if !ANDROID && !IOS
            if (!OperatingSystem.IsWindows())
                return null;

            try
            {
                if (!IsClipboardFormatAvailable(CfUnicodeText))
                    return null;

                if (!OpenClipboard(IntPtr.Zero))
                    return null;

                try
                {
                    IntPtr handle = GetClipboardData(CfUnicodeText);
                    if (handle == IntPtr.Zero)
                        return null;

                    IntPtr ptr = GlobalLock(handle);
                    if (ptr == IntPtr.Zero)
                        return null;

                    try
                    {
                        string? raw = Marshal.PtrToStringUni(ptr);
                        if (string.IsNullOrEmpty(raw))
                            return null;

                        // Strip CR/LF and non-printable control characters for single-line fields.
                        var chars = new char[raw.Length];
                        int count = 0;
                        for (int i = 0; i < raw.Length; i++)
                        {
                            char c = raw[i];
                            if (c == '\r' || c == '\n')
                                break;
                            if (c >= 0x20 && c != '\x7f')
                                chars[count++] = c;
                        }

                        return count > 0 ? new string(chars, 0, count) : null;
                    }
                    finally
                    {
                        GlobalUnlock(handle);
                    }
                }
                finally
                {
                    CloseClipboard();
                }
            }
            catch
            {
                return null;
            }
#else
            return null;
#endif
        }
    }
}
