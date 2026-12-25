; Runs rcmd-kde's shared switching cases against lib\Engine.ahk with a simulated desktop.
; Usage: AutoHotkey64.exe /ErrorStdOut prototype\tests\switching.ahk [path to switching.json]
#Requires AutoHotkey v2.0
#Include ..\lib\Engine.ahk
#Include Json.ahk

casesPath := A_Args.Length ? A_Args[1] : A_ScriptDir "\..\..\tests\switching.json"
cases := ParseJson(FileRead(casesPath, "UTF-8"))
passed := failed := skipped := 0

for c in cases["letters"] {
    assignments := Assigned(c.Get("assignments", ""))
    Report("letter: " c["name"], Engine.LetterFor([c["app"]], assignments, true, c.Get("share", true)), c["letter"])
}
for c in cases["switching"] {
    if InStr(c.Get("settings").Get("assignments", ""), "|expose") {
        Print("skip  " c["name"] " (Windows cannot show the windows of one app)")
        skipped++
        continue
    }
    expected := ""
    for e in c["expect"]
        expected .= e "; "
    Report(c["name"], Simulate(c), expected)
}
Print(passed " passed, " failed " failed, " skipped " skipped")
ExitApp(failed ? 1 : 0)

Simulate(c) {
    s := c["settings"], stack := [], active := "", results := ""
    settings := {
        enabled: s.Get("enabled", "true") = "true",
        automaticLetters: s.Get("automaticLetters", "true") = "true",
        shareLetters: s.Get("shareLetters", "true") = "true",
        launch: s.Get("launch", "true") = "true",
        whenFocused: s.Get("whenFocused", "adaptive")
    }
    assignments := Assigned(s.Get("assignments", ""))
    for w in c["windows"] {
        stack.Push({ids: [w[1]], app: Engine.Norm(w[1]), name: w[2]})
        if w[2] = c["active"]
            active := stack[stack.Length]
    }
    loop parse c["press"] {
        r := Engine.Press(A_LoopField, stack, active, settings, assignments)
        launched := ""
        switch r.do {
            case "focus":
                active := r.win
                for w in stack
                    if w == active {
                        stack.RemoveAt(A_Index)
                        break
                    }
                stack.Push(active)
            case "hide": active := ""
            case "launch": launched := "launch " assignments[r.letter].id
        }
        results .= (launched != "" ? launched : active ? active.name : "hidden") "; "
    }
    return results
}

; "z=app.zen|zen|hide,k=org.kde.konsole"
Assigned(text) {
    result := Map()
    loop parse text, ","
        if RegExMatch(A_LoopField, "^([a-z])=([^|]+)(?:\|([^|]*))?(?:\|([^|]*))?$", &m)
            result[m[1]] := {id: m[2], cls: m[3], action: m[4]}
    return result
}

Report(name, actual, expected) {
    global passed, failed
    if actual == expected
        passed++, Print("ok    " name)
    else
        failed++, Print("FAIL  " name "`n      expected " expected "`n      got      " actual)
}

Print(text) => FileAppend(text "`n", "*", "UTF-8")
