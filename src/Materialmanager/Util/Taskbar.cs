using System.Runtime.InteropServices;

namespace Materialmanager.Util;

/// <summary>Fortschrittsbalken im Taskleistensymbol (ITaskbarList3).</summary>
public static class Taskbar
{
    public enum State { None = 0, Indeterminate = 1, Normal = 2, Error = 4, Paused = 8 }

    [ComImport, Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList3
    {
        void HrInit();
        void AddTab(IntPtr hwnd);
        void DeleteTab(IntPtr hwnd);
        void ActivateTab(IntPtr hwnd);
        void SetActiveAlt(IntPtr hwnd);
        void MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fullscreen);
        void SetProgressValue(IntPtr hwnd, ulong completed, ulong total);
        void SetProgressState(IntPtr hwnd, State state);
    }

    [ComImport, Guid("56fdf344-fd6d-11d0-958a-006097c9a090"), ClassInterface(ClassInterfaceType.None)]
    private class TaskbarInstance;

    private static ITaskbarList3? _list;
    private static bool _failed;

    /// <summary>Nur aus dem Fenster-Thread aufrufen. percent &lt; 0 blendet den Balken aus.</summary>
    public static void Set(IntPtr hwnd, State state, int percent)
    {
        if (_failed || hwnd == IntPtr.Zero) return;
        try
        {
            if (_list == null)
            {
                _list = (ITaskbarList3)new TaskbarInstance();
                _list.HrInit();
            }
            _list.SetProgressState(hwnd, state);
            if (state is State.Normal or State.Paused or State.Error)
                _list.SetProgressValue(hwnd, (ulong)Math.Clamp(percent, 0, 100), 100);
        }
        catch (Exception ex)
        {
            _failed = true;   // Explorer ohne Taskleiste (z. B. Server Core): einfach weglassen
            Log.Error("Taskleiste", ex);
        }
    }
}
