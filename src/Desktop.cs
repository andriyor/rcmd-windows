using System.IO;
using System.Text;

namespace Rcmd;

public record AppWindow(nint Handle, uint Pid, IReadOnlyList<string> Ids, string App, string Launch) : IAppWindow;

/// <summary>Finds, focuses and hides windows. Used on the UI thread only.</summary>
public class Desktop
{
    private List<nint> order = [];                              // least to most recently used
    private readonly Dictionary<nint, AppWindow> known = [];
    private readonly Dictionary<string, List<nint>> hidden = []; // app -> windows minimized by Hide
    private readonly Native.WinEventProc foregroundProc;
    private nint waiting;                                       // asked to come forward, and has not yet

    /// <summary>The focus moved to another window.</summary>
    public event Action? FocusChanged;

    public Desktop()
    {
        // Keeps `order` right: the z-order alone puts always-on-top windows first
        foregroundProc = (_, _, hwnd, _, _, _, _) =>
        {
            Touch(hwnd);
            if (RootOwner(hwnd) == waiting) waiting = 0;
            FocusChanged?.Invoke();
        };
        Native.SetWinEventHook(3, 3, 0, foregroundProc, 0, 0, 0); // EVENT_SYSTEM_FOREGROUND
        Stack();
    }

    /// <summary>Every normal window, from least to most recently used.</summary>
    public List<AppWindow> Stack()
    {
        var open = new List<nint>(); // top to bottom
        Native.EnumWindows((hwnd, _) =>
        {
            if (IsNormal(hwnd)) open.Add(hwnd);
            return true;
        }, 0);
        var isOpen = open.ToHashSet();
        var seen = order.ToHashSet();
        // Windows not seen yet go below everything that was used
        order = [.. open.Where(h => !seen.Contains(h)).Reverse(), .. order.Where(isOpen.Contains)];
        Touch(Native.GetForegroundWindow());
        foreach (var hwnd in known.Keys.Where(h => !isOpen.Contains(h)).ToList()) known.Remove(hwnd);
        return order.Select(Info).OfType<AppWindow>().ToList();
    }

    public static AppWindow? Active(List<AppWindow> stack)
    {
        var hwnd = RootOwner(Native.GetForegroundWindow());
        return stack.Find(w => w.Handle == hwnd);
    }

    private void Touch(nint hwnd)
    {
        hwnd = RootOwner(hwnd);
        if (order.Remove(hwnd)) order.Add(hwnd);
    }

    // A dialog counts as the window it belongs to
    private static nint RootOwner(nint hwnd) => Native.GetAncestor(hwnd, 3);

    /// <summary>The windows Alt+Tab would show.</summary>
    private static bool IsNormal(nint hwnd)
    {
        if (!Native.IsWindowVisible(hwnd) || Native.GetWindowTextLength(hwnd) == 0) return false;
        long style = Native.GetWindowLong(hwnd, -20);
        if ((style & 0x40000) == 0)                         // WS_EX_APPWINDOW
        {
            if ((style & 0x08000080) != 0) return false;    // WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW
            if (Native.GetWindow(hwnd, 4) != 0) return false; // it has an owner
        }
        // Cloaked: suspended Store apps and windows on other virtual desktops
        return Native.DwmGetWindowAttribute(hwnd, 14, out int cloaked, 4) != 0 || cloaked == 0;
    }

    private AppWindow? Info(nint hwnd)
    {
        Native.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0) return null; // closed meanwhile
        if (known.TryGetValue(hwnd, out var found) && found.Pid == pid) return found;

        bool complete = true;
        uint owner = pid;
        string appId = "";
        if (Native.ClassName(hwnd) == "ApplicationFrameWindow")
        {
            // Store apps are drawn inside a window of ApplicationFrameHost
            appId = WindowAppId(hwnd);
            complete = false;
            Native.EnumChildWindows(hwnd, (child, _) =>
            {
                Native.GetWindowThreadProcessId(child, out uint p);
                if (p == pid || p == 0) return true;
                owner = p;
                complete = true;
                return false;
            }, 0);
        }
        var (path, processAppId) = Process(owner);
        if (appId == "") appId = processAppId;
        // "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App" -> "Microsoft.WindowsCalculator"
        string name = complete ? Path.GetFileNameWithoutExtension(path) : appId.Split('_')[0];
        if (name == "") return null;
        var window = appId == ""
            ? new AppWindow(hwnd, pid, [name], Engine.Norm(name), path)
            : new AppWindow(hwnd, pid, [name, appId], Engine.Norm(appId), Assignment.AppsFolder + appId);
        if (complete) known[hwnd] = window; // a suspended app has no process to ask yet: look again next time
        return window;
    }

    private static (string Path, string AppId) Process(uint pid)
    {
        // PROCESS_QUERY_LIMITED_INFORMATION, which also works for administrator programs
        var process = Native.OpenProcess(0x1000, false, pid);
        if (process == 0) return ("", "");
        try
        {
            uint size = 1024;
            var path = new StringBuilder((int)size);
            if (!Native.QueryFullProcessImageName(process, 0, path, ref size)) path.Clear();
            size = 512;
            var id = new StringBuilder((int)size);
            if (Native.GetApplicationUserModelId(process, ref size, id) != 0) id.Clear();
            return (path.ToString(), id.ToString());
        }
        finally { Native.CloseHandle(process); }
    }

    private static string WindowAppId(nint hwnd)
    {
        if (Native.SHGetPropertyStoreForWindow(hwnd, typeof(Native.IPropertyStore).GUID, out var store) != 0) return "";
        // PKEY_AppUserModel_ID
        var key = new Native.PropertyKey { Format = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };
        if (store.GetValue(key, out var value) != 0) return "";
        var text = value.Type == 31 ? System.Runtime.InteropServices.Marshal.PtrToStringUni(value.Value) : "";
        Native.PropVariantClear(ref value);
        return text ?? "";
    }

    public void Focus(AppWindow w)
    {
        if (hidden.Remove(w.App, out var others))
            foreach (var hwnd in others.Where(h => h != w.Handle)) Restore(hwnd);
        waiting = w.Handle;
        Restore(w.Handle);
        Raise(w);
        Touch(w.Handle);
    }

    private static void Restore(nint hwnd)
    {
        if (Native.IsIconic(hwnd)) Show(hwnd, 9); // SW_RESTORE
    }

    // A window that hangs must not take us with it
    private static void Show(nint hwnd, int cmd)
    {
        if (Native.IsHungAppWindow(hwnd)) Native.ShowWindowAsync(hwnd, cmd);
        else Native.ShowWindow(hwnd, cmd);
    }

    public static void Raise(AppWindow w)
    {
        // If the window has a dialog open, the dialog is what can take the focus
        var target = Native.GetLastActivePopup(w.Handle);
        Raise(target);
    }

    public static void Raise(nint target)
    {
        Native.BecomeInputSource();
        Native.SetForegroundWindow(target);
        var front = Native.GetForegroundWindow();
        if (front == target || front == 0 || Native.IsHungAppWindow(front) || Native.IsHungAppWindow(target)) return;
        // Refused: join the focused window's input, which has the right to pass the focus on
        uint us = Native.GetCurrentThreadId(), them = Native.GetWindowThreadProcessId(front, out _);
        if (us == them || !Native.AttachThreadInput(us, them, true)) return;
        Native.BringWindowToTop(target);
        Native.SetForegroundWindow(target);
        Native.AttachThreadInput(us, them, false);
    }

    /// <summary>Did it come forward? Also true if it did and the user has already moved on.</summary>
    public bool CameForward(AppWindow w) =>
        waiting != w.Handle || RootOwner(Native.GetForegroundWindow()) == w.Handle || !Native.IsWindow(w.Handle);

    public void Hide(IReadOnlyList<AppWindow> windows)
    {
        var shown = windows.Where(w => !Native.IsIconic(w.Handle)).Select(w => w.Handle).ToList();
        foreach (var hwnd in shown) Show(hwnd, 6); // SW_MINIMIZE
        hidden[windows[0].App] = shown;
    }
}
