using System.Numerics;
using Rts.Platform;
using Rts.Client.UI;

namespace Rts.Client.Menus;

/// <summary>
/// Menu widgets on top of the HUD toolkit (<see cref="Ui"/>): big buttons, cycle buttons (left click next,
/// right click previous), segmented choices, sliders, a numeric text field, toggles and headings. Immediate mode:
/// call <see cref="Ui.BeginDraw"/> at the start of the menu frame and <see cref="Ui.DrawTooltip"/> at the end.
/// </summary>
public static class MenuUi
{
    public static Colour PrimaryTint => UiSkin.Current.Primary; // (I5) skin
    public static readonly Colour DangerTint = new(110, 42, 38, 255);
    private static int _activeSlider = -1;
    private static int _focusedField = -1;

    /// <summary>Automated screenshot runs: menus ignore real keyboard/mouse input (stray desktop input).</summary>
    public static bool Automated;

    /// <summary>Start of a menu/overlay frame: resets the UI toolkit; swallows clicks in automated runs.</summary>
    public static void BeginFrame()
    {
        Ui.BeginDraw();
        if (Automated) Ui.ConsumeClicks();
    }

    /// <summary>Key shortcut for menus (always false in automated runs).</summary>
    public static bool KeyPressed(Key k) => !Automated && UserInput.KeyPressed(k);

    public static bool BigButton(RectF r, string label, bool enabled = true, bool primary = false, float size = 15)
    {
        var st = Ui.Button(r, enabled, false, primary ? PrimaryTint : null);
        Ui.TextCentered(label, r, Ui.F(size), enabled ? Colour.White : Ui.TextFaint, true);
        return st.Left;
    }

    /// <summary>Main-menu style entry: left-aligned label with an accent bar on hover.</summary>
    public static bool MenuEntry(RectF r, string label, string? hint = null, bool enabled = true)
    {
        bool hover = enabled && Ui.Hover(r);
        // (I5) colours from the faction skin (UI/UiSkin.cs); a chamfered right end like the panel frames.
        var bg = hover ? ColorUtil.WithAlpha(ColorUtil.Lerp(UiSkin.Current.Button, Ui.Accent, 0.18f), 220) : ColorUtil.WithAlpha(Ui.PanelBg, 170);
        Draw2D.RectangleRec(r, bg);
        Draw2D.Rectangle((int)r.X, (int)r.Y, (int)Ui.P(hover ? 5 : 3), (int)r.Height, hover ? Ui.Accent : Ui.PanelBorder);
        Draw2D.RectangleLinesEx(r, 1, ColorUtil.WithAlpha(hover ? Ui.PanelEdge : Ui.PanelBorder, 200));
        float n = Ui.P(8);
        Draw2D.Triangle(new Vector2(r.X + r.Width - n, r.Y + r.Height), new Vector2(r.X + r.Width, r.Y + r.Height),
            new Vector2(r.X + r.Width, r.Y + r.Height - n), hover ? Ui.Accent : Ui.PanelEdge);
        int fs = Ui.F(19);
        Ui.Text(label.ToUpperInvariant(), r.X + Ui.P(18), r.Y + (r.Height - fs) * 0.5f - (hint != null ? Ui.P(6) : 1), fs, enabled ? Ui.TextColor : Ui.TextFaint, true);
        if (hint != null) Ui.Text(hint, r.X + Ui.P(18), r.Y + r.Height * 0.5f + Ui.P(5), Ui.F(11), Ui.TextDim);
        bool clicked = enabled && Ui.LeftClickIn(r);
        if (clicked) Audio.UiSounds.Click();
        return clicked;
    }

    /// <summary>Cycle button: returns +1 on left click, -1 on right click, 0 otherwise.</summary>
    public static int Cycle(RectF r, string text, bool enabled = true, Colour? textColor = null)
    {
        var st = Ui.Button(r, enabled);
        int fs = Ui.F(12.5f);
        var c = enabled ? textColor ?? Ui.TextColor : Ui.TextFaint;
        Ui.TextCentered(text, r, fs, c, true);
        if (enabled && st.Hover)
        {
            Ui.Text("<", r.X + Ui.P(5), r.Y + (r.Height - fs) * 0.5f - 1, fs, Ui.TextDim, true);
            Ui.TextRight(">", r.X + r.Width - Ui.P(5), r.Y + (r.Height - fs) * 0.5f - 1, fs, Ui.TextDim, true);
        }
        return st.Left ? 1 : st.Right ? -1 : 0;
    }

    /// <summary>Row of mutually exclusive buttons; returns the (possibly new) selected index.</summary>
    public static int Segmented(RectF r, string[] labels, int selected, bool enabled = true, float fontSize = 12.5f)
    {
        float gap = Ui.P(4);
        float w = (r.Width - gap * (labels.Length - 1)) / labels.Length;
        for (int i = 0; i < labels.Length; i++)
        {
            var b = Ui.R(r.X + i * (w + gap), r.Y, w, r.Height);
            bool sel = i == selected;
            var st = Ui.Button(b, enabled, sel, sel ? PrimaryTint : null);
            Ui.TextCentered(labels[i], b, Ui.F(fontSize), sel ? Colour.White : enabled ? Ui.TextColor : Ui.TextFaint, sel);
            if (st.Left) selected = i;
        }
        return selected;
    }

    /// <summary>Horizontal slider 0..1 with a value label; id must be unique per slider.</summary>
    public static float Slider(int id, RectF r, float value, string? label = null)
    {
        var m = Ui.Mouse;
        var hit = new RectF(r.X - Ui.P(6), r.Y - Ui.P(6), r.Width + Ui.P(12), r.Height + Ui.P(12));
        if (_activeSlider < 0 && UserInput.MousePressed(MouseKey.Left) && Ui.Hover(hit) && Ui.LeftClickIn(hit)) _activeSlider = id;
        if (_activeSlider == id)
        {
            if (UserInput.MouseDown(MouseKey.Left)) value = Math.Clamp((m.X - r.X) / r.Width, 0f, 1f);
            else _activeSlider = -1;
        }
        Ui.Bar(r, value, Ui.Accent);
        float kx = r.X + r.Width * value;
        var knob = new RectF(kx - Ui.P(5), r.Y - Ui.P(4), Ui.P(10), r.Height + Ui.P(8));
        bool hot = _activeSlider == id || Ui.Hover(hit);
        Draw2D.RectangleRec(knob, hot ? new Colour(220, 235, 250, 255) : new Colour(170, 190, 210, 255));
        Draw2D.RectangleLinesEx(knob, 1, new Colour(20, 26, 34, 255));
        if (label != null) Ui.Text(label, r.X + r.Width + Ui.P(12), r.Y + (r.Height - Ui.F(12)) * 0.5f - 1, Ui.F(12), Ui.TextColor, true);
        return value;
    }

    /// <summary>Single-line numeric text field. Returns true when the text changed.</summary>
    public static bool NumberField(int id, RectF r, ref string text, int maxLen = 9)
    {
        bool changed = false;
        if (UserInput.MousePressed(MouseKey.Left))
        {
            if (Ui.Hover(r)) { _focusedField = id; Ui.LeftClickIn(r); }
            else if (_focusedField == id) _focusedField = -1;
        }
        bool focused = _focusedField == id;
        if (focused)
        {
            for (int ch = UserInput.NextChar(); ch != 0; ch = UserInput.NextChar())
            {
                if (ch >= '0' && ch <= '9' && text.Length < maxLen) { text += (char)ch; changed = true; }
            }
            if ((UserInput.KeyPressed(Key.Backspace) || UserInput.KeyRepeated(Key.Backspace)) && text.Length > 0)
            {
                text = text[..^1];
                changed = true;
            }
            if (UserInput.KeyPressed(Key.Enter) || UserInput.KeyPressed(Key.KpEnter)) _focusedField = -1;
        }
        Draw2D.RectangleRec(r, new Colour(8, 11, 16, 255));
        Draw2D.RectangleLinesEx(r, focused ? 2 : 1, focused ? Ui.Accent : Ui.PanelBorder);
        int fs = Ui.F(13);
        float ty = r.Y + (r.Height - fs) * 0.5f - 1;
        Ui.Text(text, r.X + Ui.P(8), ty, fs, Ui.TextColor, true);
        if (focused && (int)(FrameClock.Time * 2) % 2 == 0)
        {
            float cx = r.X + Ui.P(9) + Ui.Measure(text, fs, true);
            Draw2D.Rectangle((int)cx, (int)(ty + 1), 2, fs, Ui.Accent);
        }
        return changed;
    }

    public static bool FieldFocused => _focusedField >= 0;

    /// <summary>On/off toggle button.</summary>
    public static bool Toggle(RectF r, bool on)
    {
        var st = Ui.Button(r, true, on, on ? PrimaryTint : null);
        Ui.TextCentered(on ? "ON" : "OFF", r, Ui.F(12.5f), on ? Colour.White : Ui.TextDim, true);
        return st.Left ? !on : on;
    }

    /// <summary>Small caps label (left of a control).</summary>
    public static void Label(string s, float x, float y, float h)
    {
        int fs = Ui.F(11.5f);
        Ui.Text(s.ToUpperInvariant(), x, y + (h - fs) * 0.5f - 1, fs, Ui.TextDim, true);
    }

    /// <summary>Big screen title with an accent underline.</summary>
    public static void ScreenTitle(string title, string? subtitle, float x, float y)
    {
        int fs = Ui.F(30);
        Ui.TextShadow(title.ToUpperInvariant(), x, y, fs, Ui.TextColor, true);
        float w = Ui.Measure(title.ToUpperInvariant(), fs, true);
        Draw2D.Rectangle((int)x, (int)(y + fs + Ui.P(6)), (int)MathF.Min(w, Ui.P(120)), (int)Ui.P(3), Ui.Accent);
        if (subtitle != null) Ui.TextShadow(subtitle, x, y + fs + Ui.P(14), Ui.F(13), Ui.TextDim);
    }

    /// <summary>Darkens the screen (modal backdrop).</summary>
    public static void Dim(byte alpha = 150) => Draw2D.Rectangle(0, 0, Ui.Sw, Ui.Sh, new Colour(4, 7, 11, (int)alpha));

    public static void ColorSwatch(RectF r, Colour c, bool hover)
    {
        Draw2D.RectangleRec(r, c);
        Draw2D.RectangleGradientV((int)r.X, (int)r.Y, (int)r.Width, (int)(r.Height * 0.5f), new Colour(255, 255, 255, 60), new Colour(255, 255, 255, 0));
        Draw2D.RectangleLinesEx(r, hover ? 2 : 1, hover ? Colour.White : new Colour(0, 0, 0, 200));
    }

    /// <summary>Spinner for loading screens.</summary>
    public static void Spinner(Vector2 c, float radius, Colour col)
    {
        float t = (float)FrameClock.Time;
        for (int i = 0; i < 12; i++)
        {
            float a = i / 12f * MathF.Tau + t * 5f;
            float k = ((i + (int)(t * 12)) % 12) / 12f;
            Draw2D.CircleV(c + new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius, Ui.P(2.6f), ColorUtil.WithAlpha(col, (byte)(60 + 195 * k)));
        }
    }
}
