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
    /// main window itself, with a subclass in front of Unity's window procedure that answers root queries with
    /// <c>DefWindowProc</c>. The callback runs, the flag stays clear, and the window is gone before the scripting
    /// runtime is. Nothing renders after <c>quitting</c>, so the window is not missed. Launch with
    /// <c>-no-quit-workaround</c> to see the bug again (for example after a Unity upgrade).
    /// </summary>
    public static class QuitCrashWorkaround
    {
        private const uint WM_GETOBJECT = 0x003D;
        private const int UiaRootObjectId = -25;
        private const int GWLP_WNDPROC = -4;

        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
        private delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")] private static extern bool EnumThreadWindows(uint threadId, EnumWindowsProc callback, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int capacity);
        [DllImport("user32.dll")] private static extern IntPtr SetWindowLongPtrW(IntPtr hwnd, int index, IntPtr value);
        [DllImport("user32.dll")] private static extern IntPtr CallWindowProcW(IntPtr proc, IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern IntPtr DefWindowProcW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

        // Held in a static so the delegate outlives the window it serves.
        private static WndProc s_guard;
        private static IntPtr s_unityProc;
        private static int s_refused;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Application.isEditor || Application.platform != RuntimePlatform.WindowsPlayer) return;
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-no-quit-workaround") >= 0) return;
            Application.quitting += DestroyMainWindow;
        }

        private static void DestroyMainWindow()
        {
            // quitting runs on the main thread, which owns the player window; batchmode has none.
            // Two of seven probe quits on 2026-11-24 hung before the line below the DestroyWindow call; these two
            // lines say on which side of it the next one stops.
            Debug.Log("[QuitCrashWorkaround] quitting: finding the main window.");
            IntPtr window = IntPtr.Zero;
            var name = new StringBuilder(32);
            EnumThreadWindows(GetCurrentThreadId(), (hwnd, _) =>
            {
                GetClassName(hwnd, name, name.Capacity);
                if (name.ToString() == "UnityWndClass") window = hwnd;
                return window == IntPtr.Zero;
            }, IntPtr.Zero);
            if (window == IntPtr.Zero) return;

            Debug.Log("[QuitCrashWorkaround] destroying the main window.");
            s_guard = RefuseRootQueries;
            s_unityProc = SetWindowLongPtrW(window, GWLP_WNDPROC, Marshal.GetFunctionPointerForDelegate(s_guard));
            bool destroyed = DestroyWindow(window);
            Debug.Log($"[QuitCrashWorkaround] Main window destroyed before module cleanup: {destroyed}; refused {s_refused} UI Automation root queries.");
        }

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
