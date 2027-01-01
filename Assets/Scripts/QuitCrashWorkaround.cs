using System;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace SimWorldHost
{
    /// <summary>
    /// Works around a Unity 6000.5.0f1 bug that ends every windowed Windows player with an access violation in
    /// <c>UnityPlayer.dll</c> (+0x109401) after an otherwise clean shutdown. An empty project crashes the same way.
    ///
    /// <para/>When any UI Automation client asks the player window for its root provider
    /// (<c>WM_GETOBJECT</c>, <c>UiaRootObjectId</c>), Unity's window procedure sets a "connected" flag in
    /// <c>PlatformAccessibilityManager</c>. Its <c>NotifyUIADestroy</c>, run from the window's <c>WM_DESTROY</c>,
    /// is meant to clear it, but at quit the accessibility module is cleaned up (unregistering that callback)
    /// before the window is destroyed. The flag stays set, and at exit
    /// <c>RuntimeStatic&lt;PlatformAccessibilityManager&gt;::StaticDestroy</c> reads the window handle through the
    /// already freed window object. Even when the callback does run, it disconnects UI Automation, which asks for
    /// the root again on the spot and sets the flag again.
    ///
    /// <para/>So at <see cref="Application.quitting"/>, while the module is still registered, this destroys the
    /// main window itself. The callback runs, the flag stays clear, and the window is gone before the scripting
    /// runtime is. Nothing renders after <c>quitting</c>, so the window is not missed. Launch with
    /// <c>-no-quit-workaround</c> to see the bug again (for example after a Unity upgrade).
    ///
    /// <para/>The subclass in front of Unity's window procedure, which answers root queries with
    /// <c>DefWindowProc</c>, goes in at startup, not at quit (2026-12-06). Installed at quit it let the quit hang:
    /// a client that had connected during play was still connected at <c>WM_DESTROY</c>, where Unity calls
    /// <c>UiaDisconnectAllProviders</c>, and that waits on the client across processes. A dump of the release
    /// soak's hung player (main thread in <c>DestroyWindow</c> -> Unity's window procedure ->
    /// <c>UiaDisconnectAllProviders</c> -> <c>CoWaitForMultipleHandles</c>, process idle) showed it; the 2 in 6
    /// probe hangs of 2026-11-24 stopped at the same line. With no provider ever handed out, no client connects,
    /// so there is nothing to disconnect and nothing to wait on. The game uses none of Unity's accessibility
    /// API; a client still gets the window's default (MSAA proxy) object from <c>DefWindowProc</c>.
    ///
    /// <para/>Quits still hung now and then with the guard in (2026-12-09: one in twelve art-review runs stopped
    /// after "destroying the main window", inside <c>DestroyWindow</c>). So quitting also starts a watchdog: a
    /// player still alive <see cref="QuitDeadlineMs"/> after <c>quitting</c> has hung, and ends its own process.
    /// A clean quit takes well under that, and nothing the game keeps is written after <c>quitting</c> (player
    /// prefs are saved first).
    ///
    /// <para/>The deadline was 15 seconds until the release candidate run of 2026-12-31: on DougPC every quit then
    /// hung (the window gone at once, the process alive in the background until the watchdog), the Dec 19 and Dec 22
    /// builds the same, with several UI Automation clients running. A process that lingers that long after its window
    /// closes reads as still running to a launcher, and a second start waits on it. A clean quit is done well inside
    /// five seconds, so a player still alive then has hung.
    /// </summary>
    public static class QuitCrashWorkaround
    {
        private const uint WM_GETOBJECT = 0x003D;
        private const int UiaRootObjectId = -25;
        private const int GWLP_WNDPROC = -4;
        private const int QuitDeadlineMs = 5000;

        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
        private delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")] private static extern bool EnumThreadWindows(uint threadId, EnumWindowsProc callback, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int capacity);
        [DllImport("user32.dll")] private static extern IntPtr SetWindowLongPtrW(IntPtr hwnd, int index, IntPtr value);
        [DllImport("user32.dll")] private static extern IntPtr CallWindowProcW(IntPtr proc, IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern IntPtr DefWindowProcW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] private static extern bool TerminateProcess(IntPtr process, uint exitCode);

        // Held in a static so the delegate outlives the window it serves.
        private static WndProc s_guard;
        private static IntPtr s_unityProc;
        private static int s_refused;
        private static IntPtr s_guarded;

        // MainWindow's search, kept in statics: IL2CPP marshals only static callbacks marked MonoPInvokeCallback
        // to native code, so the callback cannot be a lambda over locals (the IL2CPP release, 2026-12-08).
        private static EnumWindowsProc s_find;
        private static IntPtr s_found;
        private static readonly StringBuilder s_name = new StringBuilder(32);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Application.isEditor || Application.platform != RuntimePlatform.WindowsPlayer) return;
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-no-quit-workaround") >= 0) return;
            IntPtr window = MainWindow();
            if (window != IntPtr.Zero) Guard(window);
            Application.quitting += DestroyMainWindow;
        }

        // The player window: the UnityWndClass window of the calling thread (the main thread owns it).
        private static IntPtr MainWindow()
        {
            s_found = IntPtr.Zero;
            s_find ??= FindUnityWindow;
            EnumThreadWindows(GetCurrentThreadId(), s_find, IntPtr.Zero);
            return s_found;
        }

        [AOT.MonoPInvokeCallback(typeof(EnumWindowsProc))]
        private static bool FindUnityWindow(IntPtr hwnd, IntPtr lParam)
        {
            GetClassName(hwnd, s_name, s_name.Capacity);
            if (s_name.ToString() == "UnityWndClass") s_found = hwnd;
            return s_found == IntPtr.Zero;
        }

        private static void Guard(IntPtr window)
        {
            if (s_guarded == window) return;
            s_guard = RefuseRootQueries;
            s_unityProc = SetWindowLongPtrW(window, GWLP_WNDPROC, Marshal.GetFunctionPointerForDelegate(s_guard));
            s_guarded = window;
        }

        private static void DestroyMainWindow()
        {
            // quitting runs on the main thread, which owns the player window; batchmode has none.
            // Two of seven probe quits on 2026-11-24 hung before the line below the DestroyWindow call; these two
            // lines say on which side of it the next one stops.
            Debug.Log("[QuitCrashWorkaround] quitting: finding the main window.");
            PlayerPrefs.Save();
            // A background thread does not keep the process alive: on a clean quit it simply dies with it.
            new System.Threading.Thread(EndHungQuit) { IsBackground = true, Name = "QuitWatchdog" }.Start();
            IntPtr window = MainWindow();
            if (window == IntPtr.Zero) return;

            Debug.Log($"[QuitCrashWorkaround] destroying the main window (guarded since startup: {s_guarded == window}).");
            Guard(window);
            bool destroyed = DestroyWindow(window);
            Debug.Log($"[QuitCrashWorkaround] Main window destroyed before module cleanup: {destroyed}; refused {s_refused} UI Automation root queries.");
        }

        private static void EndHungQuit()
        {
            System.Threading.Thread.Sleep(QuitDeadlineMs);
            Debug.Log($"[QuitCrashWorkaround] quit still running after {QuitDeadlineMs} ms: ending the process.");
            TerminateProcess(GetCurrentProcess(), 0);
        }

        [AOT.MonoPInvokeCallback(typeof(WndProc))]
        private static IntPtr RefuseRootQueries(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            if (msg == WM_GETOBJECT && (int)lParam.ToInt64() == UiaRootObjectId)
            {
                s_refused++;
                return DefWindowProcW(hwnd, msg, wParam, lParam);
            }
            return CallWindowProcW(s_unityProc, hwnd, msg, wParam, lParam);
        }
    }
}
