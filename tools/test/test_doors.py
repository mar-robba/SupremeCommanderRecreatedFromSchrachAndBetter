"""Unit tests of tools/client/doors.py, the script that puts the game's own doors in place of raylib's names (track R, VK1).
Run: python3 -I -m unittest discover -s tools/test -p 'test_*.py' (also the [Fact] CheckPyTests of the sim suite)."""
import contextlib
import io
import os
import sys
import tempfile
import unittest
from unittest import mock

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "client"))
import doors

USING = "using Raylib_cs;\n"


class ConvertTests(unittest.TestCase):
    def convert(self, body, unsure=0):
        """body after the script, without its using lines."""
        doubts = []
        new = doors.convert(USING + body, doubts)
        self.assertEqual(len(doubts), unsure, doubts)
        return new.removeprefix(USING).removeprefix("using Rts.Platform;\n")

    def same(self, body):
        self.assertEqual(self.convert(body), body)

    def test_the_type_of_raylib(self):
        for old, new in [
            ("Color c;", "Colour c;"),
            ("Color[] a = new Color[3];", "Colour[] a = new Colour[3];"),
            ("Color? c = null;", "Colour? c = null;"),
            ("var c = new Color(1, 2, 3, 4);", "var c = new Colour(1, 2, 3, 4);"),
            ("List<Color> a; Dictionary<int, Rectangle> b;", "List<Colour> a; Dictionary<int, RectF> b;"),
            ("f(Color.White, Color.Blank);", "f(Colour.White, Colour.Blank);"),
            ("x = (Color)y; z = default(Rectangle);", "x = (Colour)y; z = default(RectF);"),
            ("static (Color, Rectangle) F(Color a, in Rectangle b) => default;", "static (Colour, RectF) F(Colour a, in RectF b) => default;"),
            ("if (o is Color c) { }", "if (o is Colour c) { }"),
            ("public Rectangle Bounds => new Rectangle(0, 0, 1, 1);", "public RectF Bounds => new RectF(0, 0, 1, 1);"),
            ("KeyboardKey k = KeyboardKey.Zero + i; MouseButton.Left;", "Key k = Key.Zero + i; MouseKey.Left;"),
            ("Raylib_cs.Color c; new Raylib_cs.Rectangle(0, 0, 1, 1);", "Colour c; new RectF(0, 0, 1, 1);"),
            ("Camera3D c = new() { Projection = CameraProjection.Perspective };", "Camera3 c = new() { Projection = Projection.Perspective };"),
        ]:
            with self.subTest(old): self.assertEqual(self.convert(old), new)

    def test_a_member_with_the_same_name_stays(self):
        for body in [
            "public int Color;",
            "var c = army.Color;",
            "var v = new View { Color = 3, Rectangle = r };",
            "Draw(Color: 3);",
            "Use(Color, 2);",
            "Use(a, Color);",
            "return Color;",
            "Color.Mix(a, b);",
            "x = Color + 1;",
        ]:
            with self.subTest(body): self.same(body)

    def test_type_and_member_on_one_line(self):
        self.assertEqual(self.convert("public Color Color = Color.White;"), "public Colour Color = Colour.White;")
        self.assertEqual(self.convert("army.Color = new Color(1, 2, 3);"), "army.Color = new Colour(1, 2, 3);")

    def test_what_it_cannot_judge_stays_and_is_reported(self):
        self.assertEqual(self.convert("x = [Color];", unsure=1), "x = [Color];")

    def test_comments_and_strings_stay(self):
        for body in [
            "// Color and Raylib.DrawLine",
            "/* Color c;\n Raylib.DrawLine(); */",
            "/// <see cref=\"KeyboardKey\"/>",
            'var s = "Color c; Raylib.DrawLine()";',
            'var s = "a \\" Color c;";',
            'var s = @"c:\\"; var t = @"a "" Color c;";',
            'var s = """Color c; "quoted" KeyboardKey k;""";',
            "var c = '\"'; // Color c;",
            "var c = '\\''; // Color c;",
            'var s = $"{{Color c}} KeyboardKey";',
        ]:
            with self.subTest(body): self.same(body)

    def test_code_inside_a_string_is_code(self):
        for old, new in [
            ('$"Color {Raylib.GetFPS()} fps";', '$"Color {GameWindow.Fps()} fps";'),
            ('$"{(new Color(1, 2, 3)).R:0} Color";', '$"{(new Colour(1, 2, 3)).R:0} Color";'),
            ('$"{$"{Raylib.GetTime():0.0} Raylib.GetTime()"} KeyboardKey";', '$"{$"{GameWindow.Time():0.0} Raylib.GetTime()"} KeyboardKey";'),
            ('$@"\\{KeyboardKey.A}\\";', '$@"\\{Key.A}\\";'),
            ('$"{(on ? "KeyboardKey" : $"{KeyboardKey.B}")}";', '$"{(on ? "KeyboardKey" : $"{Key.B}")}";'),
            ('$"""a "{KeyboardKey.C}" KeyboardKey""";', '$"""a "{Key.C}" KeyboardKey""";'),
            ('$$"""{KeyboardKey} {{KeyboardKey.D}}""";', '$$"""{KeyboardKey} {{Key.D}}""";'),
        ]:
            with self.subTest(old): self.assertEqual(self.convert(old), new)

    def test_calls(self):
        for old, new in [
            ("Raylib.DrawLineEx(a, b, 2, c);", "Draw2D.LineEx(a, b, 2, c);"),
            ("Raylib_cs.Raylib.GetScreenWidth();", "GameWindow.Width();"),
            ("Raylib.IsKeyDown(KeyboardKey.A) && Raylib.CheckCollisionPointRec(p, r);", "UserInput.KeyDown(Key.A) && RectF.Contains(p, r);"),
            ("Raylib.SetTraceLogLevel(TraceLogLevel.Warning);", "GameWindow.WarningsOnly();"),
            ("Raylib.BeginMode3D(cam); Rlgl.DisableDepthTest(); Raylib.EndMode3D();", "Draw3D.Begin(cam); Draw3D.DisableDepthTest(); Draw3D.End();"),
        ]:
            with self.subTest(old): self.assertEqual(self.convert(old), new)

    def test_the_using_line(self):
        self.assertEqual(doors.convert(USING + "Color c;", []), "using Rts.Platform;\nColor c;".replace("Color", "Colour"))
        self.assertEqual(doors.convert(USING + "Raylib.DrawLine(0, 0, 1, 1, c);", []), "Draw2D.Line(0, 0, 1, 1, c);")
        self.assertEqual(doors.convert(USING + "Mesh m; Color c;", []), USING + "using Rts.Platform;\nMesh m; Colour c;")
        self.assertEqual(doors.convert("Raylib_cs.Color c;", []), "using Rts.Platform;\n\nColour c;") # no using line before
        self.assertEqual(doors.convert("using System;\nColor c;", []), "using System;\nColor c;") # not raylib's: the file never names it

    def test_a_renderer_keeps_its_state_calls(self):
        self.same("Rlgl.DisableDepthTest(); Rlgl.LoadVertexBuffer(p, 3, true);")
        self.same("Rlgl.DisableDepthTest(); Raylib.DrawMesh(m, n, t);")

    def test_our_methods_make_room_for_the_doors(self):
        self.assertEqual(doors.convert("hud.Draw3D(cam); MenuUi.Key(k); new Draw3D(1);", []), "hud.DrawWorld(cam); MenuUi.KeyPressed(k); new Draw3D(1);")
        self.assertEqual(doors.convert("bool Key(int k) => Draw2D.Line(0);", [], menu=True), "bool KeyPressed(int k) => Draw2D.Line(0);")


class RunTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)
        for d in ("src/Rts.Client/Backend/Raylib", "tests", "tools/x/obj"): os.makedirs(os.path.join(self.dir.name, d))

    def write(self, path, text):
        with open(os.path.join(self.dir.name, path), "w", encoding="utf-8", newline="") as f: f.write(text)

    def read(self, path):
        with open(os.path.join(self.dir.name, path), encoding="utf-8", newline="") as f: return f.read()

    def run_script(self, *flags, listed=()):
        out = io.StringIO()
        with mock.patch.object(doors, "allowed", lambda root: dict(listed)), contextlib.redirect_stdout(out):
            code = doors.main([self.dir.name, *flags])
        return code, out.getvalue()

    def test_a_second_run_changes_nothing(self):
        self.write("src/Rts.Client/A.cs", "\ufeff" + USING.replace("\n", "\r\n") + "class A { Color Color = Color.White; void F() => Raylib.DrawLineV(a, b, Color); }\r\n")
        self.write("src/Rts.Client/Hud.cs", "class Hud { void Draw3D() { } void G() { Draw3D(); } }")
        self.assertEqual(self.run_script(), (0, "doors: 2 files changed, 0 left to do by hand\n"))
        first = self.read("src/Rts.Client/A.cs"), self.read("src/Rts.Client/Hud.cs")
        self.assertEqual(first, ("\ufeffusing Rts.Platform;\r\nclass A { Colour Color = Colour.White; void F() => Draw2D.LineV(a, b, Color); }\r\n",
                                 "class Hud { void DrawWorld() { } void G() { DrawWorld(); } }"))
        self.assertEqual(self.run_script(), (0, "doors: 0 files changed, 0 left to do by hand\n"))
        self.assertEqual((self.read("src/Rts.Client/A.cs"), self.read("src/Rts.Client/Hud.cs")), first)

    def test_an_unknown_function_is_reported_and_the_rest_converted(self):
        self.write("tests/T.cs", USING + "Raylib.TakeScreenshot(p); Raylib.DrawLine(0, 0, 1, 1, c);")
        code, out = self.run_script()
        self.assertEqual(code, 1)
        self.assertIn("1 left to do by hand", out)
        self.assertIn("tests/T.cs: still names raylib: Raylib.TakeScreenshot", out)
        self.assertEqual(self.read("tests/T.cs"), USING + "Raylib.TakeScreenshot(p); Draw2D.Line(0, 0, 1, 1, c);")
        self.assertEqual(self.run_script()[0], 1) # still to do: never silent
        code, out = self.run_script(listed={"tests/T.cs": "VK5"}) # on the list it may, but not in silence
        self.assertEqual(code, 0)
        self.assertIn("0 left to do by hand", out)
        self.assertIn("tests/T.cs (VK5): Raylib.TakeScreenshot\n", out)

    def test_the_calls_a_listed_file_keeps_are_words_of_code_and_not_the_doors_own(self):
        self.write("tests/T.cs", USING + 'Rlgl.PushMatrix(); Rlgl.SetTexture(1); /* Raylib.InComment( */ F("Raylib.InString", $"{Raylib.LoadShader(a, b)}");')
        self.assertIn("tests/T.cs (VK5): Raylib.LoadShader, Rlgl.SetTexture\n", self.run_script(listed={"tests/T.cs": "VK5"})[1])
        self.write("tests/T.cs", USING + "Texture2D t;") # types alone are no call
        self.assertEqual(self.run_script(listed={"tests/T.cs": "VK5"}), (0, "doors: 0 files changed, 0 left to do by hand\n"))

    def test_a_word_it_cannot_judge_is_reported_with_its_line(self):
        self.write("tests/T.cs", USING + "\nx = [Color];")
        code, out = self.run_script(listed={"tests/T.cs": "VK5"})
        self.assertEqual(code, 1)
        self.assertIn("tests/T.cs:3: is this Color raylib's or a member of the game?", out)

    def test_what_it_does_not_touch(self):
        text = USING + "Color c;"
        for path in ("src/Rts.Client/Backend/Raylib/R.cs", "tools/x/obj/O.cs", "tests/Same.cs"): self.write(path, text)
        self.assertEqual(self.run_script(listed={"tests/Same.cs": "raylib itself"}), (0, "doors: 0 files changed, 0 left to do by hand\n"))
        self.write("tests/T.cs", text)
        self.assertEqual(self.run_script("--dry", listed={"tests/Same.cs": "raylib itself"}), (0, "doors: 1 files changed, 0 left to do by hand\n"))
        self.assertEqual(self.read("tests/T.cs"), text)

    def test_the_real_list_names_a_module_for_each_file(self):
        rows = doors.allowed("")
        self.assertGreater(len(rows), 5)
        self.assertTrue(all(rows.values()))


if __name__ == "__main__":
    unittest.main()
