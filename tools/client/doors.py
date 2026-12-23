#!/usr/bin/env python3
"""doors.py [ROOT] [--dry]: takes raylib's names out of the client (track R, VK1) and puts the game's own doors in their place.

It changes the C# files of src/Rts.Client, tests and tools of ROOT (default: this checkout) that name Raylib_cs: types (Color -> Colour,
KeyboardKey -> Key, ...), calls (Raylib.DrawLineEx -> Draw2D.LineEx, ...) and the using line. Words of code only: comments and strings stay,
the code inside an interpolated string is code. A second run changes nothing.
A branch opened before VK1, in this order (tried on one: no conflict but its own with main):
  git merge 4b22fd45                      (main before VK1, with the doors and without the script's commit)
  python3 -I <main>/tools/client/doors.py <the branch's folder>, then commit
  git merge -s ours 19ea5c29              (the script's commit on main: the branch has just done the same)
  git merge main
It ends with what it could not convert (exit 1): names of raylib in files that are not in tools/client/raylib_files.txt, and words it could not judge.
Of a file on that list it prints the calls it does not know, with the file's module, and the exit code stays: a renderer keeps them until its module, but a
call that an old branch brought into a file whose drawing and input are ours already (a new Raylib.SetMouseCursor in UI/Ui.cs) wants a door.
"""
import os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
# Words that are only ever a type of raylib's.
TYPES = {"KeyboardKey": "Key", "MouseButton": "MouseKey", "Camera3D": "Camera3", "CameraProjection": "Projection", "ConfigFlags": "WindowFlags"}
# Words that are also names of the game's own members (army.Color): judged by what stands around them.
JUDGED = {"Color": "Colour", "Rectangle": "RectF", "Ray": "Ray3", "BlendMode": "Blend"}
PLATFORM = {"Colour", "RectF", "Ray3", "Key", "MouseKey", "Camera3", "Projection", "WindowFlags"}
STATICS = set("White Black Blank LightGray Gray DarkGray Red Green SkyBlue Gold Yellow Orange Pink Maroon Lime DarkGreen Blue DarkBlue Purple Violet "
              "DarkPurple Beige Brown DarkBrown Magenta RayWhite Alpha Additive Multiplied AddColors SubtractColors AlphaPremultiply Custom CustomSeparate".split())

def table(door, text):
    return {a: f"{door}.{b}" for a, b in (p.split(":") for p in text.split())}

CALLS = {
    **table("Draw2D", "ClearBackground:Clear DrawLine:Line DrawLineV:LineV DrawLineEx:LineEx DrawRectangle:Rectangle DrawRectangleV:RectangleV "
            "DrawRectangleRec:RectangleRec DrawRectangleLinesEx:RectangleLinesEx DrawRectangleGradientV:RectangleGradientV DrawRectangleGradientH:RectangleGradientH "
            "DrawTriangle:Triangle DrawTriangleFan:TriangleFan DrawPoly:Poly DrawCircleV:CircleV DrawCircleLinesV:CircleLinesV DrawRing:Ring "
            "BeginScissorMode:BeginScissor EndScissorMode:EndScissor BeginBlendMode:BeginBlend EndBlendMode:EndBlend"),
    **table("Draw3D", "BeginMode3D:Begin EndMode3D:End DrawLine3D:Line DrawCircle3D:Circle DrawTriangle3D:Triangle DrawSphere:Sphere DrawSphereEx:SphereEx "
            "DrawPlane:Plane DrawCube:Cube DrawCubeV:CubeV DrawCubeWires:CubeWires DrawCubeWiresV:CubeWiresV DrawCylinder:Cylinder DrawCylinderWires:CylinderWires "
            "GetWorldToScreen:WorldToScreen GetWorldToScreenEx:WorldToScreenEx GetScreenToWorldRay:ScreenToWorldRay"),
    **table("GameWindow", "InitWindow:Open CloseWindow:Close WindowShouldClose:ShouldClose IsWindowReady:IsReady IsWindowFocused:IsFocused SetConfigFlags:SetFlagsBeforeOpen "
            "IsWindowState:HasFlag SetWindowState:AddFlag ClearWindowState:RemoveFlag ToggleBorderlessWindowed:ToggleBorderless GetScreenWidth:Width GetScreenHeight:Height "
            "GetRenderWidth:RenderWidth GetRenderHeight:RenderHeight SetWindowSize:SetSize SetWindowPosition:SetPosition GetCurrentMonitor:Monitor GetMonitorWidth:MonitorWidth "
            "GetMonitorHeight:MonitorHeight BeginDrawing:BeginFrame EndDrawing:EndFrame SetTargetFPS:SetTargetFps GetFPS:Fps GetFrameTime:FrameTime GetTime:Time"),
    **table("UserInput", "IsKeyDown:KeyDown IsKeyPressed:KeyPressed IsKeyPressedRepeat:KeyRepeated GetKeyPressed:NextKey GetCharPressed:NextChar SetExitKey:SetExitKey "
            "IsMouseButtonDown:MouseDown IsMouseButtonPressed:MousePressed IsMouseButtonReleased:MouseReleased GetMousePosition:MousePosition GetMouseDelta:MouseDelta "
            "GetMouseWheelMove:Wheel ShowCursor:ShowCursor HideCursor:HideCursor IsCursorHidden:IsCursorHidden IsCursorOnScreen:IsCursorOnScreen SetMousePosition:MovePointer "
            "GetClipboardText_:ClipboardText"),
    "CheckCollisionPointRec": "RectF.Contains",
    # Raylib's own textures and pictures with our colours and rectangles: such a file stays on the list.
    **table("RaylibTypes", "DrawTexturePro:DrawTexturePro GenImageColor:GenImageColor ImageDraw:ImageDraw"),
}
# State of the card: through the door only where it frees a file of raylib; a renderer that stays keeps its Rlgl calls together.
RLGL = table("Draw3D", "SetClipPlanes:ClipPlanes DrawRenderBatchActive:Flush DisableDepthTest:DisableDepthTest EnableDepthTest:EnableDepthTest "
             "DisableBackfaceCulling:DisableBackfaceCulling EnableBackfaceCulling:EnableBackfaceCulling PushMatrix:PushMatrix PopMatrix:PopMatrix Translatef:Translate Rotatef:Rotate")
# Types of raylib that no door has: one of them in a file keeps its using line.
RAYLIB = set("Raylib Rlgl Raymath Mesh Model Material MaterialMap MaterialMapIndex Shader ShaderUniformDataType ShaderLocationIndex Texture2D RenderTexture2D Image Font GlyphInfo "
             "FontType PixelFormat TextureFilter TextureWrap TraceLogLevel Sound Wave AudioStream Music CBool AutomationEvent NPatchInfo Transform BoundingBox".split())

TOKEN = re.compile(r'''(?P<skip>\s+|//[^\n]*|/\*.*?\*/)|(?P<raw>\$*"{3,})|(?P<str>\$@"|@\$"|\$"|@"|")|(?P<char>'(?:\\.[^']*|[^\\'])')|(?P<word>@?[A-Za-z_]\w*)|(?P<num>\d[\w.]*)|(?P<op>=>|==|!=|.)''', re.S)

def lex(s, i=0, hole=False):
    """The code words and signs of s as [kind, text, start]; for a hole of a string, up to its closing brace."""
    out, depth = [], 0
    while i < len(s):
        m = TOKEN.match(s, i)
        kind, t = m.lastgroup, m.group()
        if kind == "raw":
            quotes = t.lstrip("$")
            end = s.index(quotes, m.end()) + len(quotes)
            while s[end:end + 1] == '"': end += 1
            if "$" in t: holes(s, m.end(), end - len(quotes), len(t) - len(quotes), out)
            out.append(["lit", '"', i]); i = end; continue
        if kind == "str":
            i = string(s, m.end(), "@" in t, "$" in t, out); out.append(["lit", '"', m.start()]); continue
        if hole:
            if t in "([{" and kind == "op": depth += 1
            elif t in ")]" and kind == "op": depth -= 1
            elif t == "}":
                if depth == 0: return out, i
                depth -= 1
        if kind != "skip": out.append([kind, t, i])
        i = m.end()
    return out, i

def string(s, i, verbatim, interpolated, out):
    while True:
        c = s[i]
        if c == "\\" and not verbatim: i += 2
        elif c == '"':
            if verbatim and s[i + 1:i + 2] == '"': i += 2
            else: return i + 1
        elif interpolated and c in "{}" and s[i + 1] == c: i += 2
        elif interpolated and c == "{":
            toks, i = lex(s, i + 1, True)
            out += [["op", "(", -1]] + toks + [["op", ")", -1]]; i += 1
        else: i += 1

def holes(s, i, end, n, out):
    while (k := s.find("{" * n, i, end)) >= 0:
        while s[k + n] == "{": k += 1
        toks, i = lex(s, k + n, True)
        out += [["op", "(", -1]] + toks + [["op", ")", -1]]

NOT_A_TYPE_BEFORE = set("new return is as in ref out params this static public private protected internal readonly const case else await throw sealed override virtual required event "
                        "abstract using scoped stackalloc and or not when yield unsafe extern partial async record struct class volatile".split())

MODIFIERS = set("static public private protected internal readonly override virtual sealed abstract async unsafe partial extern".split())

def judge(tk, i):
    """Is the word at i the type of raylib (True), a member with the same name (False), or unknown (None)?"""
    at = lambda k: tk[k] if 0 <= k < len(tk) else ["op", "", -1]
    (pk, p, _), (nk, n, _), n2 = at(i - 1), at(i + 1), at(i + 2)[1]
    if p == ".": return at(i - 2)[1] == "Raylib_cs"
    if n == "=": return False
    if n == ":" and at(i + 2)[1] != ":": return False
    if nk == "word" and n not in ("is", "as", "and", "or", "when", "in", "switch", "with"): return True
    if pk == "word" and p not in NOT_A_TYPE_BEFORE: return False
    if p in ("]", ">") and nk != "word": return False if n in (";", ",", ")", "{", "=") else None
    if n == ".": return n2 in STATICS
    if n == "(": return p == "new"
    if n in ("[", "?", "*"): return True if p in ("new", "<", "(", ",", ";", "{", "}", "static", "readonly", "public", "private", "internal", "stackalloc", "out", "ref", "in") else None
    if n == ">" or p == "<" or p == "new" or p in ("is", "as"): return True
    if p == "(" and n == ")":
        if at(i - 2)[1] in ("typeof", "sizeof", "default", "nameof"): return True
        after = at(i + 2)
        return at(i - 2)[0] != "word" and (after[0] in ("word", "num", "lit") or after[1] == "(")
    if p in ("(", ",") and n in (")", ","): # an argument, a tuple's or a generic's type: what opened the bracket?
        d, k = 0, i - 1
        while k >= 0:
            t = tk[k][1]
            if t in (")", "]"): d += 1
            elif t in ("(", "[", "{"):
                if d == 0: # after a modifier: the tuple a method gives back; after another word: the arguments of a call
                    w = tk[k - 1]
                    return True if w[1] == "<" or w[1] in MODIFIERS and t == "(" else False if w[0] == "word" else None
                d -= 1
            elif t == "<" and d == 0: return True
            k -= 1
        return None
    if n in (";", "+", "-", "/", "==", "!="): return False
    return None

METHODS = {"Draw2D": "DrawScreen", "Draw3D": "DrawWorld", "Key": "KeyPressed"}
MEMBERS = {"Model", "Material", "Image", "Font", "Mesh", "Shader", "Sound", "Wave", "Music", "Transform"} # also names of the game's members

def replaced(text, edits):
    for a, b, new in sorted(edits, reverse=True): text = text[:a] + new + text[b:]
    return text

def convert(text, unsure, menu=False):
    """The new text of one file."""
    tk, _ = lex(text)
    edits, left, rl = [], set(), []
    for k, (kind, t, at) in enumerate(tk[:-1]): # the game's own methods with the name of a door or of a type make room for it
        if kind != "word" or t not in METHODS: continue
        call, menu_key = tk[k + 1][1] == "(" and tk[k - 1][1] != "new", t == "Key" and [x[1] for x in tk[max(0, k - 2):k]] == ["MenuUi", "."]
        if menu_key or call and (t != "Key" or menu and tk[k - 1][1] != "."): edits.append((at, at + len(t), METHODS[t]))
    if "Raylib_cs" not in text: return replaced(text, edits)
    def put(a, b, new): edits.append((tk[a][2], tk[b][2] + len(tk[b][1]), new))
    using, i = None, 0
    while i < len(tk):
        kind, t, at = tk[i]
        seq = [x[1] for x in tk[i:i + 8]]
        if t == "using" and seq[1:3] == ["Raylib_cs", ";"]: using = (at, tk[i + 2][2] + 1); i += 3; continue
        q = 2 if seq[:2] == ["Raylib_cs", "."] else 0 # a name written with its namespace
        w, last = (seq[q] if q else t), i + q
        prev = tk[i - 1][1] if i else ""
        if kind == "word" and (q or prev != "."):
            if w == "Raylib" and seq[q + 1:q + 2] == ["."]:
                name = seq[q + 2]
                if name == "SetTraceLogLevel" and seq[q + 3:q + 8] == ["(", "TraceLogLevel", ".", "Warning", ")"][:len(seq) - q - 3]:
                    put(i, last + 6, "GameWindow.WarningsOnly("); i = last + 7; continue
                if name in CALLS:
                    put(i, last + 2, CALLS[name])
                    if CALLS[name].startswith("RaylibTypes"): left.add("texture")
                    i = last + 3; continue
                left.add(name)
            elif w == "Rlgl" and seq[q + 1:q + 2] == ["."]:
                rl.append((i, last + 2, seq[q + 2])); i = last + 3; continue
            elif w in TYPES and not (w == t and prev == "."): put(i, last, TYPES[w])
            elif w in JUDGED:
                yes = True if q else judge(tk, i)
                if yes: put(i, last, JUDGED[w])
                elif yes is None: unsure.append((text.count("\n", 0, at) + 1, w))
            elif w in RAYLIB and (q or (judge(tk, i) is True if w in MEMBERS else seq[1:2] == ["."] or judge(tk, i) is not False)): left.add(w)
        i = last + 1
    if left or any(f not in RLGL for _, _, f in rl): left.add("Rlgl") if rl else None
    else:
        for a, b, f in rl: put(a, b, RLGL[f])
    text = replaced(text, edits)
    ours = "using Rts.Platform;" if re.search(r"\b(" + "|".join(PLATFORM) + r")\b", text) and "using Rts.Platform;" not in text else ""
    if not using and ours: # raylib's names were written with their namespace
        text = "\ufeff" * text.startswith("\ufeff") + ours + "\n" + ("" if text.lstrip("\ufeff").startswith("using") else "\n") + text.lstrip("\ufeff")
    if using:
        a, b = using
        keep = text[a:b] if left else ""
        new = "\n".join(x for x in (keep, ours) if x)
        text = text[:a] + new + (text[b:] if new else text[b:].removeprefix("\r").removeprefix("\n"))
    return text

def calls(text):
    """The calls of raylib and rlgl left in the code of a file, each once: Raylib.LoadShader, Rlgl.SetTexture, ..."""
    tk, _ = lex(text)
    return sorted({f"{a[1]}.{c[1]}" for a, b, c in zip(tk, tk[1:], tk[2:]) if a[1] in ("Raylib", "Rlgl") and b[1] == "." and c[0] == "word"})

def files(root):
    for top in ("src/Rts.Client", "tests", "tools"):
        for d, dirs, names in os.walk(os.path.join(root, top)):
            dirs[:] = sorted(x for x in dirs if x not in ("bin", "obj", ".claude"))
            for n in sorted(names):
                path = os.path.relpath(os.path.join(d, n), root).replace(os.sep, "/")
                if n.endswith(".cs") and not path.startswith("src/Rts.Client/Backend/Raylib/"): yield path

def allowed(root):
    with open(os.path.join(HERE, "raylib_files.txt"), encoding="utf-8") as f:
        return {l.split("|")[0].strip(): l.split("|")[1].strip() for l in f if "|" in l and not l.startswith("#")}

def main(argv):
    root = os.path.abspath(next((a for a in argv if not a.startswith("--")), os.path.join(HERE, "..", "..")))
    listed, changed, left, kept = allowed(root), 0, [], []
    for path in files(root):
        if listed.get(path) == "raylib itself": continue
        full = os.path.join(root, path)
        with open(full, encoding="utf-8", newline="") as f: old = f.read()
        unsure = []
        new = convert(old, unsure, os.path.basename(path).startswith("MenuUi"))
        if new != old:
            changed += 1
            if "--dry" not in argv:
                with open(full, "w", encoding="utf-8", newline="") as f: f.write(new)
        left += [f"{path}:{line}: is this {w} raylib's or a member of the game?" for line, w in unsure]
        if "Raylib_cs" not in new: continue
        names = calls(new)
        if path not in listed: left.append(f"{path}: still names raylib: {', '.join(names) or 'its types'}")
        elif names := [n for n in names if n.removeprefix("Rlgl.") not in RLGL]: kept.append(f"{path} ({listed[path]}): {', '.join(names)}")
    print(f"doors: {changed} files changed, {len(left)} left to do by hand")
    for l in left: print("  " + l)
    if kept: print(f"doors: {len(kept)} files on the list keep calls of raylib that no door has; new in a branch = give it a door by hand")
    for l in kept: print("  " + l)
    return 1 if left else 0

if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
