; Settings and assigned letters, kept in rcmd.ini.

class Config {
    static Template := "
    (
; rcmd settings. Choose Reload in the tray menu after editing.
[settings]
enabled=true
; Trigger keys: RAlt, RWin or RAlt,RWin
trigger=RAlt
; Letters left alone with right Alt. U types ґ in the Ukrainian layout
passThrough=u
; Give running apps the first letter of their name
automaticLetters=true
; ...even if that letter is assigned to another app
shareLetters=true
; Launch assigned apps that are not running
launch=true
; Letter of the focused app: adaptive (next window, or hide if there is only one), cycle-apps,
; cycle-windows, hide or none
whenFocused=adaptive

; letter=app name|what to launch|action
; The action is optional and replaces whenFocused for that letter
[assignments]

    )"

    __New(path) {
        this.path := path
        if !FileExist(path)
            FileAppend(Config.Template, path, "UTF-16") ; the only Unicode encoding ini files support
        this.settings := {
            enabled: this.Bool("enabled", true),
            automaticLetters: this.Bool("automaticLetters", true),
            shareLetters: this.Bool("shareLetters", true),
            launch: this.Bool("launch", true),
            whenFocused: this.Action(this.Read("whenFocused", ""), "adaptive"),
            trigger: this.Read("trigger", "RAlt"),
            passThrough: StrLower(this.Read("passThrough", "u"))
        }
        this.assignments := Map()
        loop parse IniRead(path, "assignments", , ""), "`n", "`r" {
            if !RegExMatch(A_LoopField, "i)^\s*([a-z])\s*=\s*([^|]+)\|([^|]+)(?:\|([^|]*))?$", &m)
                continue
            target := Trim(m[3])
            this.assignments[StrLower(m[1])] := {
                id: Trim(m[2]),
                cls: Config.AumidOf(target),
                launch: target,
                action: this.Action(Trim(m[4]), "")
            }
        }
    }

    ; "shell:AppsFolder\<app id>" -> app id; "" for normal programs
    static AumidOf(target) => RegExMatch(target, "i)^shell:AppsFolder\\(.+)$", &m) ? m[1] : ""

    Read(key, fallback) => Trim(IniRead(this.path, "settings", key, fallback))
    Bool(key, fallback) => this.Read(key, fallback ? "true" : "false") ~= "i)^(true|1|yes|on)$" ? true : false

    Action(value, fallback) {
        for action in Engine.Actions
            if value = action
                return action
        return fallback
    }

    SetEnabled(on) {
        this.settings.enabled := on
        IniWrite(on ? "true" : "false", this.path, "settings", "enabled")
    }

    ; One letter per app: the app's old letter is freed, and its action moves along
    Assign(letter, w) {
        action := ""
        if old := Engine.AssignedLetter(w.ids, this.assignments) {
            action := this.assignments[old].action
            this.Unassign(old)
        }
        this.assignments[letter] := {id: w.ids[1], cls: Config.AumidOf(w.launch), launch: w.launch, action: action}
        this.Save(letter)
    }

    Unassign(letter) {
        this.assignments.Delete(letter)
        IniDelete(this.path, "assignments", letter)
    }

    Save(letter) {
        a := this.assignments[letter]
        IniWrite(a.id "|" a.launch (a.action != "" ? "|" a.action : ""), this.path, "assignments", letter)
    }
}
