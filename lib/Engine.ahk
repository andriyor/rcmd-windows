; The letter and switching rules, ported from rcmd-kde (kwin/contents/code/main.js).
; Nothing here touches Windows, so tests/switching.ahk can run it against rcmd-kde's switching.json.
;
; A window is an object with at least {ids: [name, ...], app: "key that groups an app's windows"}.
; Assignments are a Map: letter -> {id, cls, action, ...}. An empty action means the global whenFocused.

class Engine {
    static Actions := ["adaptive", "cycle-apps", "cycle-windows", "hide", "none"]

    static Norm(id) {
        id := RegExReplace(StrLower(id), "\.desktop$")
        ; JetBrains Toolbox: jetbrains-webstorm-<uuid>
        return RegExReplace(id, "-[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$")
    }

    ; "org.kde.dolphin" -> "dolphin", "Microsoft.Photos" -> "photos"
    static ShortName(id) {
        parts := StrSplit(this.Norm(id), ".")
        return parts.Length ? parts[parts.Length] : ""
    }

    static IsAssignedApp(assignment, ids) {
        for id in ids {
            n := this.Norm(id)
            if n != "" && (n == this.Norm(assignment.id) || n == this.Norm(assignment.cls))
                return true
        }
        return false
    }

    static AssignedLetter(ids, assignments) {
        for letter, assignment in assignments
            if this.IsAssignedApp(assignment, ids)
                return letter
        return ""
    }

    ; First letter of the app's name. With share off, letters assigned to another app are skipped.
    ; It depends only on the settings, never on what else is running, so letters do not move around.
    static LetterFor(ids, assignments, automatic, share) {
        assigned := this.AssignedLetter(ids, assignments)
        if assigned != "" || !automatic
            return assigned
        for id in ids {
            if id = ""
                continue
            loop parse this.ShortName(id)
                if A_LoopField ~= "^[a-z]$" && (share || !assignments.Has(A_LoopField))
                    return A_LoopField
            break
        }
        return ""
    }

    ; What pressing a letter should do: {do: "focus", win}, {do: "hide", wins}, {do: "launch", letter}
    ; or {do: "nothing"}. stack is every window from least to most recently used; active is one of
    ; them, or "".
    static Press(letter, stack, active, settings, assignments) {
        if !settings.enabled
            return {do: "nothing"}
        own := assignments.Has(letter) ? assignments[letter] : ""
        wins := []
        for w in stack
            if this.LetterFor(w.ids, assignments, settings.automaticLetters, settings.shareLetters) == letter
                wins.Push(w)

        if active && this.Includes(wins, active) {
            action := own ? own.action : ""
            ; An own action that stays within the assigned app only applies there: from another app
            ; with this letter, go to the assigned one.
            leaves := action = "" || action = "cycle-apps" || action = "adaptive"
            if leaves || this.IsAssignedApp(own, active.ids)
                return this.WhenFocused(wins, active, action != "" ? action : settings.whenFocused)
        }
        ; The assigned app goes first, even if another app with this letter was used more recently
        if own {
            assigned := ""
            for w in wins
                if this.IsAssignedApp(own, w.ids)
                    assigned := w
            if assigned
                return {do: "focus", win: assigned}
            if settings.launch
                return {do: "launch", letter: letter}
        }
        return wins.Length ? {do: "focus", win: wins[wins.Length]} : {do: "nothing"}
    }

    static WhenFocused(wins, active, action) {
        sameApp := []
        for w in wins
            if w.app == active.app
                sameApp.Push(w)

        switch action {
            case "hide":
                return {do: "hide", wins: sameApp}
            case "cycle-windows":
                if sameApp.Length > 1
                    return {do: "focus", win: sameApp[1]}
            case "cycle-apps":
                ; The other app whose top window was used longest ago
                next := "", seen := Map()
                loop wins.Length {
                    w := wins[wins.Length + 1 - A_Index]
                    if w.app == active.app || seen.Has(w.app)
                        continue
                    seen[w.app] := true
                    next := w
                }
                if next
                    return {do: "focus", win: next}
            case "adaptive":
                ; Several windows: the bottom one is next, so repeated presses visit them all
                if wins.Length > 1
                    return {do: "focus", win: wins[1]}
                return {do: "hide", wins: sameApp}
        }
        return {do: "nothing"}
    }

    static Includes(list, item) {
        for x in list
            if x == item
                return true
        return false
    }
}
