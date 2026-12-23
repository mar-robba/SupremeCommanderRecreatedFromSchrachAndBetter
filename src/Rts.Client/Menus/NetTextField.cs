using Rts.Platform;
using Rts.Client.UI;

namespace Rts.Client.Menus;

/// <summary>
/// Single-line text input for the multiplayer screens (player name, address, port, lobby/in-game chat): click to
/// focus (click elsewhere unfocuses), typing at the end, Backspace with repeat, Ctrl+Backspace deletes a word,
/// Ctrl+V pastes, Enter = submit, Esc = unfocus. Ignores the keyboard in automated runs (<see cref="MenuUi.Automated"/>).
/// </summary>
public sealed class NetTextField
{
    public string Text;
    public bool Focused;
    public int MaxLength;
    /// <summary>Optional character filter (null = any printable character).</summary>
    public Func<char, bool>? Allow;
    /// <summary>The key that focused the field may still be in the char queue: drop it once.</summary>
    private bool _skipChars;

    public NetTextField(string text = "", int maxLength = 64, Func<char, bool>? allow = null)
    {
        Text = text;
        MaxLength = maxLength;
        Allow = allow;
    }

    public void Focus()
    {
        if (!Focused) _skipChars = true;
        Focused = true;
    }

    /// <summary>Mouse focus handling + this frame's typing. Returns true when Enter was pressed while focused.</summary>
    public bool Update(RectF r, bool enabled = true)
    {
        if (!enabled) { Focused = false; return false; }
        if (!MenuUi.Automated && UserInput.MousePressed(MouseKey.Left))
        {
            if (Ui.Hover(r)) { Focus(); Ui.LeftClickIn(r); }
            else Focused = false;
        }
        return HandleKeys();
    }

    /// <summary>Keyboard only (the owner decides when the field is focused, e.g. the in-game chat line).</summary>
    public bool HandleKeys()
    {
        if (!Focused || MenuUi.Automated) return false;
        bool ctrl = UserInput.KeyDown(Key.LeftControl) || UserInput.KeyDown(Key.RightControl);
        if (_skipChars)
        {
            _skipChars = false;
            while (UserInput.NextChar() != 0) { }
        }
        else
        {
            for (int ch = UserInput.NextChar(); ch != 0; ch = UserInput.NextChar())
            {
                if (ch < 32 || ch == 127 || ch > 0xFFFF) continue;
                char c = (char)ch;
                if (Allow != null && !Allow(c)) continue;
                if (Text.Length < MaxLength) Text += c;
            }
        }
        if (UserInput.KeyPressed(Key.Backspace) || UserInput.KeyRepeated(Key.Backspace))
        {
            if (ctrl)
            {
                string t = Text.TrimEnd();
                int i = t.LastIndexOf(' ');
                Text = i < 0 ? "" : t[..(i + 1)];
            }
            else if (Text.Length > 0) Text = Text[..^1];
        }
        if (ctrl && UserInput.KeyPressed(Key.V))
        {
            string clip = (UserInput.ClipboardText() ?? "").Replace("\r", "").Replace('\n', ' ');
            foreach (char c in clip)
                if (Text.Length < MaxLength && !char.IsControl(c) && (Allow == null || Allow(c))) Text += c;
        }
        if (UserInput.KeyPressed(Key.Escape)) Focused = false;
        return UserInput.KeyPressed(Key.Enter) || UserInput.KeyPressed(Key.KpEnter);
    }

    /// <summary>Frame, text (the end of long text), blinking caret, placeholder when empty and unfocused.</summary>
    public void Draw(RectF r, string placeholder = "", string prefix = "", float fontSize = 13, bool enabled = true)
    {
        Draw2D.RectangleRec(r, Focused ? new Colour(8, 12, 18, 240) : new Colour(10, 14, 20, 225));
        Draw2D.RectangleLinesEx(r, Focused ? 2 : 1, Focused ? Ui.Accent : Ui.PanelBorder);
        int fs = Ui.F(fontSize);
        float x = r.X + Ui.P(8), y = r.Y + (r.Height - fs) * 0.5f - 1;
        if (prefix.Length > 0)
        {
            Ui.Text(prefix, x, y, fs, Ui.Accent, true);
            x += Ui.Measure(prefix, fs, true) + Ui.P(4);
        }
        float avail = r.X + r.Width - Ui.P(8) - x;
        if (Text.Length == 0 && !Focused)
        {
            Ui.Text(Ui.Fit(placeholder, avail, fs), x, y, fs, Ui.TextFaint);
            return;
        }
        string shown = Text;
        while (shown.Length > 0 && Ui.Measure(shown, fs) > avail - Ui.P(6)) shown = shown[1..];
        Ui.Text(shown, x, y, fs, enabled ? Ui.TextColor : Ui.TextFaint);
        if (Focused && FrameClock.Time % 1.0 < 0.55)
        {
            float cx = x + Ui.Measure(shown, fs) + 1;
            Draw2D.Rectangle((int)cx, (int)(y + 1), Math.Max(1, (int)Ui.P(1.5f)), fs, Ui.Accent);
        }
    }

    public static bool IsDigit(char c) => c is >= '0' and <= '9';
    public static bool IsAddressChar(char c) => char.IsLetterOrDigit(c) || c is '.' or ':' or '-' or '[' or ']' or '_';
    public static bool IsNameChar(char c) => !char.IsControl(c) && c != '`';
}
