using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace GeminiPets.Services
{
    public static class AppLauncher
    {
        private const int SW_RESTORE = 9;
        private const byte VK_MENU = 0x12;
        private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const string GeminiUrl = "https://gemini.google.com";

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc enumProc, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        public static string FocusOrLaunchAntigravity()
        {
            IntPtr hWnd = FindAntigravityWindow();
            if (hWnd != IntPtr.Zero)
            {
                ForceForegroundWindow(hWnd);
                return "Focused Antigravity! *snort*";
            }

            string exe = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs", "antigravity", "Antigravity.exe");

            if (File.Exists(exe))
            {
                Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
                return "Launching Antigravity...";
            }

            Process.Start(new ProcessStartInfo("antigravity://") { UseShellExecute = true });
            return "Opening Antigravity URI...";
        }

        public static string OpenGemini(bool standaloneAppWindow = true)
        {
            try
            {
                if (standaloneAppWindow)
                {
                    // 1. Prefer native Gemini Desktop App window if already visible
                    IntPtr nativeWin = FindNativeGeminiWindow();
                    if (nativeWin != IntPtr.Zero)
                    {
                        ForceForegroundWindow(nativeWin);
                        return "Focused Gemini Desktop! ✦";
                    }

                    // 2. Launch/activate native Gemini Desktop App (including tray-minimized instances)
                    string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                    string[] nativeCandidates =
                    {
                        Path.Combine(localApp, "Google", "Gemini", "Gemini.exe"),
                        Path.Combine(localApp, "Google", "Gemini", "GeminiAppLauncher.exe"),
                        Path.Combine(appData, "Microsoft", "Windows", "Start Menu", "Programs", "Gemini.lnk")
                    };

                    foreach (string candidate in nativeCandidates)
                    {
                        if (File.Exists(candidate))
                        {
                            Process.Start(new ProcessStartInfo(candidate) { UseShellExecute = true });
                            return "Opening Gemini Desktop! ✦";
                        }
                    }

                    // 3. Fallback: existing Chrome/Edge Gemini window or --app web window
                    IntPtr existing = FindGeminiBrowserWindow();
                    if (existing != IntPtr.Zero)
                    {
                        ForceForegroundWindow(existing);
                        return "Focused Gemini! *happy snort*";
                    }

                    string[] candidates =
                    {
                        @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                        @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
                        @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
                        @"C:\Program Files\Microsoft\Edge\Application\msedge.exe"
                    };

                    foreach (string browser in candidates)
                    {
                        if (File.Exists(browser))
                        {
                            Process.Start(new ProcessStartInfo
                            {
                                FileName = browser,
                                Arguments = $"--app={GeminiUrl}",
                                UseShellExecute = true
                            });
                            return "Opening Gemini App! ✦";
                        }
                    }
                }

                Process.Start(new ProcessStartInfo(GeminiUrl) { UseShellExecute = true });
                return "Opening Gemini in browser! ✦";
            }
            catch (Exception ex)
            {
                return $"Gemini launch error: {ex.Message}";
            }
        }

        public static string CopyPromptAndFocusAntigravity(string prompt)
        {
            if (string.IsNullOrWhiteSpace(prompt))
            {
                return FocusOrLaunchAntigravity();
            }

            try
            {
                Clipboard.SetText(prompt.Trim());
            }
            catch
            {
            }

            FocusOrLaunchAntigravity();
            return "Copied prompt & focused Antigravity! Press Ctrl+V";
        }

        public static string LaunchQuickPromptInAgyCli(string prompt)
        {
            string trimmed = prompt.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                return "Type a prompt first! *sniff*";
            }

            try
            {
                Clipboard.SetText(trimmed);
            }
            catch
            {
            }

            string agyExe = ResolveAgyExe();
            string escaped = trimmed.Replace("\"", "\\\"");
            string args = $"/k \"\"{agyExe}\" -i \"{escaped}\"\"";

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = args,
                    UseShellExecute = true,
                    WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                });
                return "Sent prompt to agy CLI! *snort*";
            }
            catch (Exception ex)
            {
                return $"CLI launch error: {ex.Message}";
            }
        }

        private static string ResolveAgyExe()
        {
            string local = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "agy", "bin", "agy.exe");
            return File.Exists(local) ? local : "agy";
        }

        private static IntPtr FindAntigravityWindow()
        {
            var agyPids = new HashSet<uint>();
            foreach (Process p in Process.GetProcessesByName("Antigravity"))
            {
                try
                {
                    agyPids.Add((uint)p.Id);
                    IntPtr main = p.MainWindowHandle;
                    if (main != IntPtr.Zero && IsWindowVisible(main))
                    {
                        return main;
                    }
                }
                catch
                {
                }
            }

            if (agyPids.Count == 0)
            {
                return IntPtr.Zero;
            }

            IntPtr found = IntPtr.Zero;
            EnumWindows((hWnd, _) =>
            {
                if (!IsWindowVisible(hWnd)) return true;
                GetWindowThreadProcessId(hWnd, out uint pid);
                if (!agyPids.Contains(pid)) return true;

                string title = GetWindowTitle(hWnd);
                if (!string.IsNullOrWhiteSpace(title))
                {
                    found = hWnd;
                    return false;
                }
                return true;
            }, IntPtr.Zero);

            return found;
        }

        private static IntPtr FindNativeGeminiWindow()
        {
            var geminiPids = new HashSet<uint>();
            foreach (Process p in Process.GetProcessesByName("Gemini"))
            {
                try
                {
                    geminiPids.Add((uint)p.Id);
                    IntPtr main = p.MainWindowHandle;
                    if (main != IntPtr.Zero && IsWindowVisible(main))
                    {
                        return main;
                    }
                }
                catch
                {
                }
            }

            if (geminiPids.Count == 0)
            {
                return IntPtr.Zero;
            }

            IntPtr found = IntPtr.Zero;
            EnumWindows((hWnd, _) =>
            {
                if (!IsWindowVisible(hWnd)) return true;
                GetWindowThreadProcessId(hWnd, out uint pid);
                if (!geminiPids.Contains(pid)) return true;

                string title = GetWindowTitle(hWnd);
                if (!string.IsNullOrWhiteSpace(title))
                {
                    found = hWnd;
                    return false;
                }
                return true;
            }, IntPtr.Zero);

            return found;
        }

        private static IntPtr FindGeminiBrowserWindow()
        {
            var browserPids = new HashSet<uint>();
            foreach (string name in new[] { "chrome", "msedge" })
            {
                foreach (Process p in Process.GetProcessesByName(name))
                {
                    try
                    {
                        browserPids.Add((uint)p.Id);
                    }
                    catch
                    {
                    }
                }
            }

            if (browserPids.Count == 0)
            {
                return IntPtr.Zero;
            }

            IntPtr found = IntPtr.Zero;
            EnumWindows((hWnd, _) =>
            {
                if (!IsWindowVisible(hWnd)) return true;
                GetWindowThreadProcessId(hWnd, out uint pid);
                if (!browserPids.Contains(pid)) return true;

                string title = GetWindowTitle(hWnd);
                if (string.IsNullOrWhiteSpace(title)) return true;
                if (title.Contains("Antigravity", StringComparison.OrdinalIgnoreCase)) return true;

                if (string.Equals(title, "Google Gemini", StringComparison.OrdinalIgnoreCase) ||
                    title.StartsWith("Gemini -", StringComparison.OrdinalIgnoreCase) ||
                    title.StartsWith("Google Gemini -", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(title, "Gemini", StringComparison.OrdinalIgnoreCase))
                {
                    found = hWnd;
                    return false;
                }
                return true;
            }, IntPtr.Zero);

            return found;
        }

        private static string GetWindowTitle(IntPtr hWnd)
        {
            int len = GetWindowTextLength(hWnd);
            if (len <= 0) return string.Empty;
            var sb = new StringBuilder(len + 1);
            GetWindowText(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }

        private static void ForceForegroundWindow(IntPtr hWnd)
        {
            if (IsIconic(hWnd))
            {
                ShowWindow(hWnd, SW_RESTORE);
            }

            IntPtr fg = GetForegroundWindow();
            uint fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out _) : 0;
            uint myThread = GetCurrentThreadId();
            bool attached = false;

            try
            {
                if (fgThread != 0 && fgThread != myThread)
                {
                    attached = AttachThreadInput(myThread, fgThread, true);
                }

                // Brief synthetic Alt tap helps bypass Windows 11 foreground lock safely
                keybd_event(VK_MENU, 0, KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero);
                keybd_event(VK_MENU, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, UIntPtr.Zero);

                BringWindowToTop(hWnd);
                SetForegroundWindow(hWnd);
            }
            finally
            {
                if (attached)
                {
                    AttachThreadInput(myThread, fgThread, false);
                }
            }
        }
    }
}
