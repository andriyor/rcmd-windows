; Finds, focuses and hides windows.

class Windows {
    static order := []      ; window handles, least to most recently used
    static known := Map()   ; handle -> window object
    static waiting := 0     ; the window Focus() asked for, until it comes forward
    static hidden := Map()  ; app -> handles minimized by the "hide" action

    static Start() {
        ; Keeps `order` right: the z-order alone puts always-on-top windows first
        this.callback := CallbackCreate((hook, event, hwnd, *) => Windows.CameForward(hwnd), , 7)
        this.hook := DllCall("SetWinEventHook", "uint", 3, "uint", 3, "ptr", 0, "ptr", this.callback,
            "uint", 0, "uint", 0, "uint", 0, "ptr") ; EVENT_SYSTEM_FOREGROUND
        this.Stack()
    }

    ; Every normal window, least to most recently used
    static Stack() {
        open := Map(), fresh := []
        for hwnd in WinGetList()          ; top to bottom
            if this.IsNormal(hwnd)
                open[hwnd] := true, fresh.InsertAt(1, hwnd)
        order := []
        for hwnd in fresh                 ; not seen yet: below everything that was used
            if !this.Position(hwnd)
                order.Push(hwnd)
        for hwnd in this.order
            if open.Has(hwnd)
                order.Push(hwnd)
        this.order := order
        this.Touch(DllCall("GetForegroundWindow", "ptr"))

        for hwnd in [this.known*]
            if !open.Has(hwnd)
                this.known.Delete(hwnd)
        stack := []
        for hwnd in this.order
            if w := this.Info(hwnd)
                stack.Push(w)
        return stack
    }

    static Position(hwnd) {
        for h in this.order
            if h = hwnd
                return A_Index
        return 0
    }

    static Touch(hwnd) {
        hwnd := this.RootOwner(hwnd)
        if i := this.Position(hwnd)
            this.order.RemoveAt(i), this.order.Push(hwnd)
    }

    static CameForward(hwnd) {
        this.Touch(hwnd)
        if this.RootOwner(hwnd) = this.waiting
            this.waiting := 0
    }

    ; A dialog counts as the window it belongs to
    static RootOwner(hwnd) => DllCall("GetAncestor", "ptr", hwnd, "uint", 3, "ptr")

    static Active(stack) {
        hwnd := this.RootOwner(DllCall("GetForegroundWindow", "ptr"))
        for w in stack
            if w.hwnd = hwnd
                return w
        return ""
    }

    ; The windows Alt+Tab would show
    static IsNormal(hwnd) {
        try {
            style := WinGetStyle(hwnd), ex := WinGetExStyle(hwnd)
            if !(style & 0x10000000) || WinGetTitle(hwnd) = ""          ; WS_VISIBLE
                return false
            if !(ex & 0x40000) {                                       ; WS_EX_APPWINDOW
                if ex & 0x08000080                                     ; WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW
                    return false
                if DllCall("GetWindow", "ptr", hwnd, "uint", 4, "ptr") ; GW_OWNER
                    return false
            }
            ; Cloaked: suspended Store apps and windows on other virtual desktops
            cloaked := 0
            DllCall("dwmapi\DwmGetWindowAttribute", "ptr", hwnd, "uint", 14, "uint*", &cloaked, "uint", 4)
            return !cloaked
        }
        return false ; closed meanwhile
    }

    ; {hwnd, pid, ids: [program name, Store app id], app, launch}
    static Info(hwnd) {
        try {
            pid := WinGetPID(hwnd)
            if this.known.Has(hwnd) && this.known[hwnd].pid = pid
                return this.known[hwnd]
            complete := true
            owner := pid
            aumid := ""
            if WinGetClass(hwnd) = "ApplicationFrameWindow" {
                ; Store apps are drawn inside a window of ApplicationFrameHost
                aumid := this.WindowAumid(hwnd)
                complete := false
                for child in WinGetControlsHwnd(hwnd) {
                    p := WinGetPID(child)
                    if p != pid {
                        owner := p, complete := true
                        break
                    }
                }
            }
            if aumid = ""
                aumid := this.ProcessAumid(owner)
            ; "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App" -> "Microsoft.WindowsCalculator"
            name := complete ? RegExReplace(ProcessGetName(owner), "i)\.exe$")
                : RegExReplace(aumid, "_.*$")
            w := {hwnd: hwnd, pid: pid, ids: [name], app: Engine.Norm(aumid != "" ? aumid : name)}
            if aumid != ""
                w.ids.Push(aumid), w.launch := "shell:AppsFolder\" aumid
            else
                w.launch := ProcessGetPath(owner)
            if complete ; a suspended app has no process to ask yet: look again next time
                this.known[hwnd] := w
            return w
        }
        return ""
    }

    static ProcessAumid(pid) {
        ; PROCESS_QUERY_LIMITED_INFORMATION, which also works for administrator programs
        process := DllCall("OpenProcess", "uint", 0x1000, "int", 0, "uint", pid, "ptr")
        if !process
            return ""
        size := 512, text := Buffer(size * 2, 0)
        failed := DllCall("GetApplicationUserModelId", "ptr", process, "uint*", &size, "ptr", text)
        DllCall("CloseHandle", "ptr", process)
        return failed ? "" : StrGet(text, "UTF-16")
    }

    static WindowAumid(hwnd) {
        iid := Buffer(16), key := Buffer(20), value := Buffer(24, 0)
        DllCall("ole32\CLSIDFromString", "wstr", "{886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99}", "ptr", iid)
        DllCall("ole32\CLSIDFromString", "wstr", "{9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3}", "ptr", key)
        NumPut("uint", 5, key, 16) ; PKEY_AppUserModel_ID
        if DllCall("shell32\SHGetPropertyStoreForWindow", "ptr", hwnd, "ptr", iid, "ptr*", &store := 0)
            return ""
        ComCall(5, store, "ptr", key, "ptr", value) ; IPropertyStore::GetValue
        text := NumGet(value, "ushort") = 31 ? StrGet(NumGet(value, 8, "ptr"), "UTF-16") : ""
        DllCall("ole32\PropVariantClear", "ptr", value)
        ObjRelease(store)
        return text
    }

    static Focus(w) {
        if this.hidden.Has(w.app) {
            for hwnd in this.hidden[w.app]
                if hwnd != w.hwnd
                    this.Restore(hwnd)
            this.hidden.Delete(w.app)
        }
        this.waiting := w.hwnd
        this.Restore(w.hwnd)
        this.Raise(w)
        this.Touch(w.hwnd)
    }

    static Restore(hwnd) {
        try if WinGetMinMax(hwnd) = -1
            WinRestore(hwnd)
    }

    static Raise(w) {
        ; If the window has a dialog open, the dialog is what can take the focus
        target := DllCall("GetLastActivePopup", "ptr", w.hwnd, "ptr")
        ; Windows only lets the process behind the latest input change the focus: be that process,
        ; with a mouse event that does nothing
        input := Buffer(A_PtrSize = 8 ? 40 : 28, 0)
        DllCall("SendInput", "uint", 1, "ptr", input, "int", input.Size)
        try WinActivate(target)
    }

    ; Also true if it came forward and the user has already moved on
    static WasFocused(w) => this.waiting != w.hwnd
        || this.RootOwner(DllCall("GetForegroundWindow", "ptr")) = w.hwnd

    static Hide(wins) {
        handles := []
        for w in wins {
            try if WinGetMinMax(w.hwnd) != -1 {
                handles.Push(w.hwnd)
                WinMinimize(w.hwnd)
            }
        }
        this.hidden[wins[1].app] := handles
    }
}
