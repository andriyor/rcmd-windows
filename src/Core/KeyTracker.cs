namespace Rcmd;

/// <summary>
/// Decides what happens to each key: finds trigger + letter and says which keys to block. Knows nothing about
/// hooks, so it can be tested. Called on the keyboard hook's thread, for every key: keep it quick.
/// </summary>
public class KeyTracker(Func<int, bool> isDown, Action<(int Vk, bool Up)[]> send)
{
    public const int RightAlt = 0xA5, RightWin = 0x5C, LeftWin = 0x5B, RightCtrl = 0xA3, Shift = 0x10;
    // Means nothing to any program, but an Alt or Win press with another key in between opens no menu
    public const int MaskKey = 0xE8;

    // Letters by physical key, so they work in every layout
    private static readonly Dictionary<int, char> Letters = new()
    {
        [0x10] = 'q', [0x11] = 'w', [0x12] = 'e', [0x13] = 'r', [0x14] = 't', [0x15] = 'y', [0x16] = 'u',
        [0x17] = 'i', [0x18] = 'o', [0x19] = 'p', [0x1E] = 'a', [0x1F] = 's', [0x20] = 'd', [0x21] = 'f',
        [0x22] = 'g', [0x23] = 'h', [0x24] = 'j', [0x25] = 'k', [0x26] = 'l', [0x2C] = 'z', [0x2D] = 'x',
        [0x2E] = 'c', [0x2F] = 'v', [0x30] = 'b', [0x31] = 'n', [0x32] = 'm',
    };

    public event Action? Held;                    // the trigger went down
    public event Action? Released;                // it went up, or is used for something else
    public event Action<char, bool>? LetterPressed; // letter, assign

    // Replaced as a whole when settings change, since they are read on the hook's thread
    public record Options(bool Enabled, bool UseAlt, bool UseWin, string PassThrough);
    public volatile Options Current = new(true, true, false, "u");

    private bool altHeld, winHeld;
    private bool winSent;   // left Win is pressed in place of the blocked right one
    private bool winUsed;   // something was pressed with right Win: its release must not open Start
    private bool masked;
    private readonly HashSet<int> blocked = []; // keys whose release has to be blocked too

    /// <returns>true to block the key</returns>
    public bool Handle(int vk, int scan, bool extended, bool down)
    {
        var o = Current;
        if (vk == RightAlt && o.UseAlt) return HandleAlt(down, o);
        if (vk == RightWin && (o.UseWin || winHeld)) return HandleWin(down, o);

        if (!down) return blocked.Remove(scan);
        if (blocked.Contains(scan) && !extended) return true; // repeats of a held letter

        // Right Alt was released while Windows did not tell us, for example on the lock screen
        if (altHeld && !isDown(RightAlt))
        {
            altHeld = false;
            Released?.Invoke();
        }
        if (!altHeld && !winHeld) return false;

        if (!extended && Letters.TryGetValue(scan, out char letter)
            && (winHeld || !o.PassThrough.Contains(letter, StringComparison.OrdinalIgnoreCase)))
        {
            blocked.Add(scan);
            winUsed = true;
            Mask();
            // Right Ctrl works as Shift too: on the MX Keys Mini it is the key next to right Cmd
            LetterPressed?.Invoke(letter, isDown(Shift) || isDown(RightCtrl) || (altHeld && winHeld));
            return true;
        }
        if (IsModifier(vk)) return false;

        // Some other shortcut, like AltGr + digit or Win + arrow: not for us
        Released?.Invoke();
        if (!winHeld || winSent) return false;
        winSent = winUsed = true;
        send([(LeftWin, false), (vk, false)]);
        return true;
    }

    private bool HandleAlt(bool down, Options o)
    {
        // Right Alt itself is never blocked, only the letters pressed with it: other shortcuts work as
        // before, and it cannot get stuck.
        if (down && !altHeld && o.Enabled)
        {
            altHeld = true;
            masked = false;
            Held?.Invoke();
        }
        else if (!down && altHeld)
        {
            altHeld = false;
            Released?.Invoke();
        }
        return false;
    }

    private bool HandleWin(bool down, Options o)
    {
        // Right Win has to be blocked, or Windows would lock the screen on L
        if (down)
        {
            if (winHeld) return true;
            if (!o.Enabled) return false;
            winHeld = true;
            winSent = winUsed = false;
            Held?.Invoke();
            return true;
        }
        if (!winHeld) return false;
        winHeld = false;
        Released?.Invoke();
        if (winSent) send([(LeftWin, true)]);
        else if (!winUsed) send([(LeftWin, false), (LeftWin, true)]); // pressed alone it still opens Start
        winSent = false;
        return true;
    }

    /// <summary>Also called when the overlay appears: releasing the trigger then opens no menu.</summary>
    public void Mask()
    {
        winUsed = true;
        if (!altHeld || masked) return;
        masked = true;
        send([(MaskKey, false), (MaskKey, true)]);
    }

    /// <summary>After the lock screen or sleep, where key releases get lost.</summary>
    public void Reset()
    {
        if (winSent) send([(LeftWin, true)]);
        altHeld = winHeld = winSent = false;
        blocked.Clear();
        Released?.Invoke();
    }

    private static bool IsModifier(int vk) => vk is >= 0xA0 and <= 0xA5 or >= 0x10 and <= 0x12 or LeftWin or RightWin;
}
