; rcmd for Windows: hold right Alt (or right Win) and press a letter to focus or launch an app.
; Trigger + Shift + letter assigns the letter to the focused app; again removes it.
;
; Usage: AutoHotkey64.exe rcmd.ahk [settings file]
#Requires AutoHotkey v2.0 64-bit
#SingleInstance Force
#MaxThreadsPerHotkey 1
#Include lib\Engine.ahk
#Include lib\Config.ahk
#Include lib\Windows.ahk

SetWinDelay -1
CoordMode "ToolTip", "Screen"
Persistent

; Letters by physical key, so they work in every layout
Keys := Map("a", "SC01E", "b", "SC030", "c", "SC02E", "d", "SC020", "e", "SC012", "f", "SC021", "g", "SC022",
    "h", "SC023", "i", "SC017", "j", "SC024", "k", "SC025", "l", "SC026", "m", "SC032", "n", "SC031",
    "o", "SC018", "p", "SC019", "q", "SC010", "r", "SC013", "s", "SC01F", "t", "SC014", "u", "SC016",
    "v", "SC02F", "w", "SC011", "x", "SC02D", "y", "SC015", "z", "SC02C")

App := Rcmd(A_Args.Length ? FullPath(A_Args[1]) : A_ScriptDir "\rcmd.ini")

; Ini functions look for relative paths in the Windows folder
FullPath(path) {
    SetWorkingDir A_InitialWorkingDir
    size := DllCall("GetFullPathName", "str", path, "uint", 0, "ptr", 0, "ptr", 0, "uint")
    full := Buffer(size * 2)
    DllCall("GetFullPathName", "str", path, "uint", size, "ptr", full, "ptr", 0, "uint")
    return StrGet(full, "UTF-16")
}

class Rcmd {
    starting := ""  ; {letter, until, from}: the app being launched
    checked := 0    ; number of the latest switch, so an old check does not undo a newer switch
    switches := 0, retried := 0, failed := 0

    __New(path) {
        this.config := Config(path)
        this.log := RegExReplace(path, "\.ini$") ".log"
        this.statsSince := IniRead(path, "stats", "since", FormatTime(, "yyyy-MM-dd"))
        for key in ["switches", "retried", "failed"]
            this.%key% := Integer(IniRead(path, "stats", key, 0))
        Windows.Start()
        this.Hotkeys()
        this.Tray()
        OnExit((*) => this.SaveStats())
    }

    ; ---- Keys ----

    Hotkeys() {
        triggers := this.config.settings.trigger
        if InStr(triggers, "RAlt") {
            ; Right Alt itself is never blocked, only the letters pressed with it: everything else,
            ; like AltGr + digits, works as before, and it cannot get stuck. The * also covers the
            ; left Ctrl that Windows adds in layouts with AltGr.
            for letter, key in Keys
                if !InStr(this.config.settings.passThrough, letter)
                    Hotkey("*>!" key, this.OnKey.Bind(this, letter, key))
        }
        if InStr(triggers, "RWin") {
            ; Right Win has to be blocked, or Windows would lock the screen on L
            for letter, key in Keys
                Hotkey("RWin & " key, this.OnKey.Bind(this, letter, key))
            Hotkey("RWin", (*) => Send("{LWin}")) ; pressed alone it still opens Start
            for key in StrSplit("1 2 3 4 5 6 7 8 9 0 Left Right Up Down Tab Space Enter Home PrintScreen"
                . " SC033 SC034 SC00C SC00D", " ")
                Hotkey("RWin & " key, ((k, *) => Send("{Blind}{LWin down}{" k "}{LWin up}")).Bind(key))
        }
    }

    OnKey(letter, key, *) {
        Critical ; one switch at a time
        ; Right Ctrl works as Shift too: on the MX Keys Mini it is the key next to right Cmd
        if GetKeyState("Shift") || GetKeyState("RCtrl")
            this.ToggleAssigned(letter)
        else
            this.SwitchTo(letter)
        Critical "Off"
        KeyWait(key) ; ignore the repeats of a held key
    }

    ; ---- Switching ----

    SwitchTo(letter) {
        stack := Windows.Stack()
        result := Engine.Press(letter, stack, Windows.Active(stack), this.config.settings, this.config.assignments)
        switch result.do {
            case "focus":
                this.RefreshPath(letter, result.win)
                this.Focus(result.win)
            case "hide":
                this.checked++
                Windows.Hide(result.wins)
            case "launch":
                this.Launch(letter)
        }
    }

    Focus(w) {
        this.checked++
        this.switches++
        Windows.Focus(w)
        SetTimer(this.Check.Bind(this, w, this.checked, true), -250)
    }

    ; Did the window really come forward? Counts the answer for the go / no-go decision.
    Check(w, number, retry) {
        if number != this.checked || Windows.WasFocused(w) || !WinExist(w.hwnd)
            return
        if retry {
            this.retried++
            Windows.Raise(w)
            SetTimer(this.Check.Bind(this, w, number, false), -250)
            return
        }
        this.failed++
        front := "nothing"
        try front := WinGetProcessName("A")
        FileAppend(FormatTime(, "yyyy-MM-dd HH:mm:ss") "  " w.ids[1] " did not come forward, " front
            . " kept the focus`n", this.log, "UTF-8")
        this.SaveStats()
    }

    Launch(letter) {
        if this.starting && this.starting.letter = letter
            return
        target := this.config.assignments[letter].launch
        try {
            if Config.AumidOf(target) != ""
                Run(target)
            else {
                SplitPath(target, , &dir)
                Run('"' target '"', dir)
            }
        } catch {
            this.Notify("Could not launch " target)
            return
        }
        this.starting := {letter: letter, until: A_TickCount + 10000, from: DllCall("GetForegroundWindow", "ptr")}
        SetTimer(this.waiting := () => this.WaitForLaunch(), 200)
    }

    ; A launched app may open behind the current window: bring it forward, unless the user moved on
    WaitForLaunch() {
        s := this.starting
        done := A_TickCount > s.until || !this.config.assignments.Has(s.letter)
            || DllCall("GetForegroundWindow", "ptr") != s.from
        if !done {
            for w in Windows.Stack()
                if Engine.IsAssignedApp(this.config.assignments[s.letter], w.ids) {
                    this.Focus(w)
                    done := true
                    break
                }
        }
        if done {
            SetTimer(this.waiting, 0)
            this.starting := ""
        }
    }

    ; Some apps, like Discord, move to a new folder with every update
    RefreshPath(letter, w) {
        if !this.config.assignments.Has(letter)
            return
        a := this.config.assignments[letter]
        if a.cls = "" && a.launch != w.launch && !FileExist(a.launch) && Engine.IsAssignedApp(a, w.ids) {
            a.launch := w.launch
            this.config.Save(letter)
        }
    }

    ToggleAssigned(letter) {
        w := Windows.Active(Windows.Stack())
        if !this.config.settings.enabled || !w
            return
        if Engine.AssignedLetter(w.ids, this.config.assignments) == letter {
            this.config.Unassign(letter)
            this.Notify(StrUpper(letter) " is no longer assigned to " w.ids[1])
        } else {
            this.config.Assign(letter, w)
            this.Notify(StrUpper(letter) " → " w.ids[1])
        }
    }

    ; ---- Tray ----

    Tray() {
        tray := A_TrayMenu
        tray.Delete()
        tray.Add("Pause", (*) => this.TogglePause())
        tray.Add("Edit settings", (*) => Run('notepad.exe "' this.config.path '"'))
        tray.Add("Reload", (*) => this.Restart())
        tray.Add("Reliability", (*) => MsgBox(this.Reliability(), "rcmd"))
        tray.Add()
        tray.Add("Exit", (*) => ExitApp())
        this.ShowState()
    }

    ShowState() {
        on := this.config.settings.enabled
        A_IconTip := on ? "rcmd" : "rcmd (paused)"
        if on
            A_TrayMenu.Uncheck("Pause")
        else
            A_TrayMenu.Check("Pause")
    }

    TogglePause() {
        this.config.SetEnabled(!this.config.settings.enabled)
        this.ShowState()
    }

    Restart() {
        this.SaveStats()
        Run('"' A_AhkPath '" /restart "' A_ScriptFullPath '" "' this.config.path '"')
    }

    Reliability() => "Since " this.statsSince ":`n" this.switches " switches`n" this.retried
        . " needed a second try`n" this.failed " failed (see " this.log ")"

    SaveStats() {
        IniWrite(this.statsSince, this.config.path, "stats", "since")
        for key in ["switches", "retried", "failed"]
            IniWrite(this.%key%, this.config.path, "stats", key)
    }

    Notify(text) {
        ToolTip(text, A_ScreenWidth // 2 - 100, A_ScreenHeight * 4 // 5)
        SetTimer(() => ToolTip(), -1500)
    }
}
