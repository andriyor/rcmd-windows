; End-to-end test: starts rcmd with its own settings, opens a few throwaway windows and presses real keys.
; Leave the keyboard and mouse alone while it runs (about 20 seconds), and exit your own rcmd first.
; Usage: AutoHotkey64.exe /ErrorStdOut tests\desktop.ahk [rcmd.exe]
; Without rcmd.exe it tests the AutoHotkey prototype.
#Requires AutoHotkey v2.0
#SingleInstance Force
SendLevel 1 ; or rcmd would ignore keys sent by another script
SendMode "Event"
SetKeyDelay 10, 10
SetWinDelay -1
SetTitleMatchMode 3

Z := "SC02C", Q := "SC010", U := "SC016", K := "SC025"
passed := failed := 0, rcmdPid := 0
dir := A_Temp "\rcmd-test-" A_TickCount
exe := A_Args.Length ? A_Args[1] : ""
ini := dir (exe ? "\rcmd.json" : "\rcmd.ini")
DirCreate(dir)
OnExit(CleanUp)
OnError((e, *) => (Print("ERROR " e.Message " (line " e.Line ")"), ExitApp(2)))

; Copies of AutoHotkey under other names count as different apps. Each runs the script next to it.
stub := "
(
#Requires AutoHotkey v2.0
#NoTrayIcon
; Sent by the test: switch this app to the Ukrainian (Enhanced) layout
OnMessage(0x8001, (*) => DllCall("ActivateKeyboardLayout", "ptr",
    DllCall("LoadKeyboardLayout", "str", "00020422", "uint", 0x80, "ptr"), "uint", 0, "ptr"))
loop COUNT {
    g := Gui("+Resize", "NAME " A_Index)
    g.MenuBar := MenuBar()
    g.MenuBar.Add("&File", Menu())
    g.AddEdit("w300 h80")
    g.OnEvent("Close", (*) => ExitApp())
    g.Show("NA x" 100 + 40 * A_Index " y" 100 + 40 * A_Index)
}
)"
for name, count in Map("zed", 1, "zen", 2, "kite", 1) {
    FileCopy(A_AhkPath, dir "\" name ".exe")
    FileAppend(StrReplace(StrReplace(stub, "COUNT", count), "NAME", name), dir "\" name ".ahk", "UTF-8")
    Run('"' dir "\" name '.exe"')
}
for title in ["zed 1", "zen 1", "zen 2", "kite 1"]
    if !WinWait(title, , 5)
        throw Error(title " did not open")

StartRcmd("RAlt", "adaptive")
Reset()
Press(Z), Expect("the assigned app comes forward", "zen 2")
Press(Z), Expect("again: the window used longest ago", "zed 1")
Press(Z), Expect("again: the next one", "zen 1")
Press(Z), Expect("again: back to the first", "zen 2")
Press(K), Expect("automatic letter", "kite 1")
Check("no menu is open and no key is stuck", Stuck(), "")
Press(K), start := A_TickCount
while WinGetMinMax("kite 1") != -1 && A_TickCount - start < 1000
    Sleep(10)
Check("a single window hides", WinGetMinMax("kite 1"), -1)
Press(K), Expect("and comes back", "kite 1")

WinMaximize("zed 1")
Reset()
WinMinimize("zed 1")
Press(Z), Press(Z), Expect("a minimized window comes back", "zed 1")
Check("still maximized", WinGetMinMax("zed 1"), 1)
WinRestore("zed 1")

WinSetAlwaysOnTop(1, "zed 1")
Reset()
Press(Z), Press(Z), Expect("always-on-top windows take turns too", "zed 1")
Press(Z), Expect("and do not block the others", "zen 1")
WinSetAlwaysOnTop(0, "zed 1")

Reset()
Press(Q, "Shift"), Sleep(100)
Check("trigger + Shift assigns", Assigned("q"), "kite|" dir "\kite.exe")
Press(Z), Press(Q), Expect("the new letter works", "kite 1")
Press(Q, "Shift"), Sleep(100)
Check("again removes it", Assigned("q"), "")

if exe {
    Reset()
    Send("{RAlt down}"), Sleep(700)
    Check("holding the trigger shows the overlay", WinExist("rcmd overlay") != 0, true)
    Expect("the overlay does not take the focus", "kite 1")
    Send("{RAlt up}"), Sleep(150)
    Check("releasing it hides the overlay", WinExist("rcmd overlay") != 0, false)
    Check("and opens no menu", Stuck(), "")
    Send("{RAlt down}"), Sleep(700)
    Press2(Z), Expect("switching works with the overlay open", "zen 2")
    Send("{RAlt up}"), Sleep(150)
    Check("and it hides again", WinExist("rcmd overlay") != 0, false)
}

; The Ukrainian (Enhanced) layout has AltGr: Windows adds a left Ctrl to right Alt
for title in ["kite 1", "zen 1", "zen 2", "zed 1"]
    PostMessage(0x8001, 0, 0, , title)
Sleep(200)
Reset()
Send("{" U "}")
Press(U), Sleep(100)
Check("right Alt + U types ґ", ControlGetText("Edit1", "kite 1"), "гґ")
Press(Z), Expect("AltGr layout: switching works", "zen 2")
Check("AltGr layout: no key is stuck", Stuck(), "")
Send("{" U "}"), Sleep(100)
Check("typing works after switching", ControlGetText("Edit1", "zen 2"), "г")
Check("switching typed nothing", ControlGetText("Edit1", "kite 1"), "гґ")

slow := 0, missed := 0
loop 40 {
    before := WinExist("A"), start := A_TickCount
    Press(Z)
    while WinExist("A") = before && A_TickCount - start < 1000
        Sleep(5)
    if WinExist("A") = before
        missed++
    slow := Max(slow, A_TickCount - start)
}
Check("40 quick switches, all reach the front", missed, 0)
Print("      slowest: " slow " ms, including the key presses")
Check("no key is stuck afterwards", Stuck(), "")

ProcessClose("zen.exe")
WinWaitClose("ahk_exe zen.exe", , 3)
Reset()
Press(Z)
Check("launches the assigned app", WinWaitActive("ahk_exe zen.exe", , 5) != 0, true)

StartRcmd("RWin", "cycle-windows")
Reset()
Send("{RWin down}{" Z " down}{" Z " up}")
Check("right Win is hidden from Windows", DllCall("GetAsyncKeyState", "int", 0x5C, "short") & 0x8000, 0)
Send("{RWin up}")
Check("right Win as the trigger", WinWaitActive("ahk_exe zen.exe", , 1) != 0, true)
Check("right Win: no key is stuck", Stuck(), "")

if FileExist(dir "\rcmd.log")
    Print("rcmd.log:`n" FileRead(dir "\rcmd.log", "UTF-8"))
Print(passed " passed, " failed " failed")
ExitApp(failed ? 1 : 0)

StartRcmd(trigger, whenFocused) {
    global rcmdPid
    if rcmdPid
        ProcessClose(rcmdPid), ProcessWaitClose(rcmdPid, 2)
    if FileExist(ini)
        FileDelete(ini)
    if exe {
        path := StrReplace(dir "\zen.exe", "\", "\\")
        FileAppend('{"triggers":["' (trigger = "RAlt" ? "right-alt" : "right-win") '"],"whenFocused":"' whenFocused
            '","assignments":{"z":{"id":"zen","launch":"' path '"}}}', ini, "UTF-8-RAW")
        Run('"' exe '" "' ini '"', , , &rcmdPid)
        Sleep(2500)
        if !ProcessExist(rcmdPid)
            throw Error("rcmd.exe did not stay running")
        return
    }
    FileAppend("[settings]`ntrigger=" trigger "`nwhenFocused=" whenFocused "`n[assignments]`nz=zen|" dir
        "\zen.exe`n", ini, "UTF-16")
    Run('"' A_AhkPath '" "' A_ScriptDir '\..\prototype\rcmd.ahk" "' ini '"', , , &rcmdPid)
    Sleep(800)
}

; Puts the windows in a known order, kite in front
Reset() {
    for title in ["zed 1", "zen 1", "zen 2", "kite 1"]
        if WinExist(title) {
            WinActivate(title), WinWaitActive(title, , 1)
            Sleep(60)
        }
}

Press(key, extra := "") {
    if extra
        Send("{RAlt down}{" extra " down}{" key "}{" extra " up}{RAlt up}")
    else
        Send("{RAlt down}{" key "}{RAlt up}")
    Sleep(60)
}

; With the trigger already held
Press2(key) {
    Send("{" key "}"), Sleep(60)
}

; The app a letter is assigned to, as "name|path"
Assigned(letter) {
    if !exe
        return IniRead(ini, "assignments", letter, "")
    if !RegExMatch(FileRead(ini, "UTF-8"), '"' letter '":\s*\{\s*"id": "([^"]*)",\s*"launch": "([^"]*)"', &m)
        return ""
    return m[1] "|" StrReplace(m[2], "\\", "\")
}

Expect(name, title) {
    WinWaitActive(title, , 1)
    actual := "nothing"
    try actual := WinGetTitle("A")
    ; do not print the title of a window that is not ours
    Check(name, actual ~= "^(zed|zen|kite) \d$" ? actual : "another window", title)
}

Stuck() {
    Sleep(50)
    held := ""
    for name, vk in Map("LShift", 0xA0, "RShift", 0xA1, "LCtrl", 0xA2, "RCtrl", 0xA3, "LAlt", 0xA4,
        "RAlt", 0xA5, "LWin", 0x5B, "RWin", 0x5C)
        if DllCall("GetAsyncKeyState", "int", vk, "short") & 0x8000
            held .= name " "
    info := Buffer(72, 0)
    NumPut("uint", 72, info)
    DllCall("GetGUIThreadInfo", "uint", 0, "ptr", info)
    return held (NumGet(info, 4, "uint") & 4 ? "menu" : "") ; GUI_INMENUMODE
}

Check(name, actual, expected) {
    global passed, failed
    if actual == expected
        passed++, Print("ok    " name)
    else
        failed++, Print("FAIL  " name "`n      expected " expected "`n      got      " actual)
}

Print(text) => FileAppend(text "`n", "*", "UTF-8")

CleanUp(*) {
    Send("{RAlt up}{RWin up}{Shift up}")
    if rcmdPid
        ProcessClose(rcmdPid)
    for name in ["zed", "zen", "kite"]
        while ProcessExist(name ".exe") && ProcessGetPath(name ".exe") = dir "\" name ".exe"
            ProcessClose(name ".exe"), ProcessWaitClose(name ".exe", 2)
    Sleep(200)
    try DirDelete(dir, true)
}
