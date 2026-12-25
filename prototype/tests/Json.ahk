; Just enough JSON to read switching.json: objects -> Map, arrays -> Array

ParseJson(text) {
    pos := 1
    return Value()

    Value() {
        c := Next()
        if c = "{" {
            result := Map(), pos++
            while Next() != "}" {
                key := Str()
                Expect(":")
                result[key] := Value()
                if Next() = ","
                    pos++
            }
            pos++
            return result
        }
        if c = "[" {
            result := [], pos++
            while Next() != "]" {
                result.Push(Value())
                if Next() = ","
                    pos++
            }
            pos++
            return result
        }
        if c = '"'
            return Str()
        if !RegExMatch(text, "\G(true|false|null|-?\d+)", &m, pos)
            throw Error("Bad JSON at " pos)
        pos += m.Len
        return m[1] = "true" ? true : m[1] = "false" ? false : m[1] = "null" ? "" : Number(m[1])
    }

    Str() {
        Next()
        if !RegExMatch(text, '\G"([^"\\]*)"', &m, pos)
            throw Error("Unsupported string at " pos)
        pos += m.Len
        return m[1]
    }

    Next() {
        pos := RegExMatch(text, "\S", , pos)
        if !pos
            throw Error("Unexpected end of JSON")
        return SubStr(text, pos, 1)
    }

    Expect(c) {
        if Next() != c
            throw Error("Expected " c " at " pos)
        pos++
    }
}
