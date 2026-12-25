using System.Runtime.InteropServices;

namespace Rcmd;

/// <summary>
/// Feeds every key to a KeyTracker. It has a thread of its own, so a busy window of ours never delays typing.
/// </summary>
public sealed class KeyboardHook : IDisposable
{
    private const int Reinstall = 0x8001, Quit = 0x12;
    private readonly Thread thread;
    private readonly KeyTracker tracker;
    private readonly Native.HookProc proc;           // kept here, or the garbage collector takes them
    private readonly Native.WinEventProc desktopProc;
    private uint threadId;
    private nint hook;

    public KeyTracker Tracker => tracker;

    public KeyboardHook()
    {
        tracker = new(vk => (Native.GetAsyncKeyState(vk) & 0x8000) != 0, Native.SendKeys);
        proc = OnKey;
        desktopProc = (_, _, _, _, _, _, _) => Restart();
        thread = new(Run) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "Keyboard" };
    }

    public void Start()
    {
        using var ready = new ManualResetEventSlim();
        thread.Start(ready);
        ready.Wait();
    }

    /// <summary>Windows can drop the hook during sleep, and keys released on the lock screen are never seen.</summary>
    public void Restart() => Native.PostThreadMessage(threadId, Reinstall, 0, 0);

    private void Run(object? ready)
    {
        threadId = Native.GetCurrentThreadId();
        Install();
        // EVENT_SYSTEM_DESKTOPSWITCH: lock screen and administrator prompts
        Native.SetWinEventHook(0x20, 0x20, 0, desktopProc, 0, 0, 0);
        ((ManualResetEventSlim)ready!).Set();
        while (Native.GetMessage(out var msg, 0, 0, 0) > 0)
        {
            if (msg is { Hwnd: 0, Message: Reinstall }) Install();
            else Native.DispatchMessage(ref msg);
        }
        Native.UnhookWindowsHookEx(hook);
        tracker.Reset();
    }

    private void Install()
    {
        if (hook != 0) Native.UnhookWindowsHookEx(hook);
        tracker.Reset();
        hook = Native.SetWindowsHookEx(13, proc, Native.GetModuleHandle(null), 0); // WH_KEYBOARD_LL
    }

    private nint OnKey(int code, nint wParam, nint lParam)
    {
        if (code == 0)
        {
            var key = Marshal.PtrToStructure<Native.KeyInfo>(lParam);
            // Flags: 1 = extended, 0x80 = released
            if (key.Extra != Native.OwnInput
                && tracker.Handle((int)key.Vk, (int)key.Scan, (key.Flags & 1) != 0, (key.Flags & 0x80) == 0))
                return 1;
        }
        return Native.CallNextHookEx(hook, code, wParam, lParam);
    }

    public void Dispose()
    {
        Native.PostThreadMessage(threadId, Quit, 0, 0);
        thread.Join(1000);
    }
}
