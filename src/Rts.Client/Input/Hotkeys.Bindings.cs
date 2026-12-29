using System.Reflection;
using Rts.Platform;

namespace Rts.Client.Input;

/// <summary>Outcome of <see cref="Hotkeys.TryBind"/>.</summary>
public enum BindResult : byte { Ok, Clash, Fixed, Invalid }

/// <summary>
/// (10b-1) The player's key bindings: an override layer on the table (the table's defaults never change). Every entry
/// has a stable <see cref="Hotkey.Id"/> (its field name); <see cref="Hotkey.Keys"/> / <see cref="Hotkey.Mods"/> /
/// <see cref="Hotkey.Label"/> read the effective binding. Rules: a single key or alternatives (= / keypad +) rebind to
/// ONE key + modifiers; a row of slots (arrows, 0-9, 1-5, Z X C V B N, Ctrl+Shift+L A N E) rebinds as a whole row (the
/// same number of distinct keys, one modifier set); entries on Esc stay fixed. The table is kept clash-free
/// (<see cref="Clashes"/>: same key + mods in overlapping scopes without a common Share tag). Persisted as one string in
/// <c>AppSettings.KeyBindings</c>: <c>"v3;scheme=Hotbuild;Stop=Ctrl+X;BuildSlots=Q W E R T Y"</c> (the player's bindings only; names of
/// <see cref="Key"/>, digits also "1"); unknown ids, bad keys and clashing entries are ignored, never a crash.
/// </summary>
public static partial class Hotkeys
{
    public const int BindingsVersion = 3;
    private const string SchemeItem = "scheme";

    /// <summary>(I6a) The current key scheme.</summary>
    public static KeyScheme Scheme { get; private set; }

    /// <summary>The player's own bindings, whatever the scheme (empty keys = "None"). The effective bindings are
    /// rebuilt from the scheme's base and this.</summary>
    private static readonly Dictionary<Hotkey, (Key[] Keys, KeyMods Mods)> Own = [];
    private const string NoKey = "None";

    /// <summary>Keyboard source of <see cref="Hotkey.Pressed"/> (tests inject a fake).</summary>
    public static IKeyState Input = RaylibKeyState.Instance;

    /// <summary>Bumped on every binding change (for caches of labels).</summary>
    public static int Revision { get; private set; }

    private static Dictionary<string, Hotkey>? _byId;

    private static int AssignIds()
    {
        int n = 0;
        foreach (var f in typeof(Hotkeys).GetFields(BindingFlags.Public | BindingFlags.Static))
            if (f.FieldType == typeof(Hotkey) && f.GetValue(null) is Hotkey h) { h.Id = f.Name; n++; }
        return n;
    }

    /// <summary>The entry with this id (case-sensitive field name), or null.</summary>
    public static Hotkey? ById(string id)
    {
        _byId ??= All.ToDictionary(h => h.Id, StringComparer.Ordinal);
        return _byId.GetValueOrDefault(id);
    }

    /// <summary>Same effective keys and modifiers (shared keys such as D / E / U / M resolve by selection only then).</summary>
    public static bool SameBinding(Hotkey a, Hotkey b) => a.Mods == b.Mods && a.Keys.AsSpan().SequenceEqual(b.Keys);

    /// <summary>Keys that can never be bound (modifiers alone, Esc, Super).</summary>
    public static bool Bindable(Key k) => k is not (Key.Null or Key.Escape
        or Key.LeftShift or Key.RightShift or Key.LeftControl or Key.RightControl
        or Key.LeftAlt or Key.RightAlt or Key.LeftSuper or Key.RightSuper)
        && Enum.IsDefined(k);

    /// <summary>Is this a valid binding for <paramref name="h"/> (count, distinct, bindable keys)?</summary>
    public static bool ValidBinding(Hotkey h, Key[] keys)
    {
        if (keys.Length == 0 || keys.Length != (h.IsRow ? h.DefaultKeys.Length : 1) && !(h.Alternatives && keys.Length <= h.DefaultKeys.Length)) return false;
        for (int i = 0; i < keys.Length; i++)
        {
            if (!Bindable(keys[i])) return false;
            for (int j = 0; j < i; j++) if (keys[j] == keys[i]) return false;
        }
        return true;
    }

    private static bool Clash(Hotkey other, Key[] keys, KeyMods mods, Hotkey h)
    {
        if (!other.Active || other.Mods != mods || !Overlaps(other.Scope, h.Scope)) return false;
        if (h.Share != null && h.Share == other.Share) return false;
        foreach (var k in keys) if (other.Keys.Contains(k)) return true;
        return false;
    }

    /// <summary>The other entries that would clash if <paramref name="h"/> got this binding.</summary>
    public static List<Hotkey> ClashesWith(Hotkey h, Key[] keys, KeyMods mods)
    {
        var res = new List<Hotkey>();
        foreach (var o in All) if (!ReferenceEquals(o, h) && Clash(o, keys, mods, h)) res.Add(o);
        return res;
    }

    /// <summary>Binds <paramref name="h"/> unless the binding is invalid, the entry fixed or another entry clashes
    /// (<paramref name="clashes"/>; nothing changes then: the caller may offer <see cref="TrySwap"/>).</summary>
    public static BindResult TryBind(Hotkey h, Key[] keys, KeyMods mods, out List<Hotkey> clashes)
    {
        clashes = [];
        if (!h.Rebindable) return BindResult.Fixed;
        if (!ValidBinding(h, keys)) return BindResult.Invalid;
        clashes = ClashesWith(h, keys, mods);
        if (clashes.Count > 0) return BindResult.Clash;
        Keep(h, keys, mods);
        Rebuild();
        return BindResult.Ok;
    }

    /// <summary>Binds <paramref name="h"/> and gives the clashing entries its old binding. Refused (nothing changes,
    /// <paramref name="why"/> says why) when a clashing entry is fixed or has another number of keys, or when the swap
    /// would leave any clash in the table.</summary>
    public static bool TrySwap(Hotkey h, Key[] keys, KeyMods mods, out string? why)
    {
        why = null;
        var r = TryBind(h, keys, mods, out var clashes);
        if (r == BindResult.Ok) return true;
        if (r != BindResult.Clash) { why = r == BindResult.Fixed ? "this key is fixed" : "not a valid key"; return false; }
        var oldKeys = h.Keys;
        var oldMods = h.Mods;
        if (oldKeys.Length == 0) { why = $"'{clashes[0].Action}' already uses that key"; return false; }
        foreach (var c in clashes)
            if (!c.Rebindable || !ValidBinding(c, oldKeys)) { why = $"'{c.Action}' cannot take {h.Label}"; return false; }
        var undo = clashes.Select(c => (c, c.Keys, c.Mods)).ToList();
        h.SetBinding(keys, mods);
        foreach (var c in clashes) c.SetBinding(oldKeys, oldMods);
        var left = Clashes(All);
        if (left.Count > 0)
        {
            h.SetBinding(oldKeys, oldMods);
            foreach (var (c, k, m) in undo) c.SetBinding(k, m);
            why = $"{left[0].A.Action} / {left[0].B.Action} would clash on {KeyName(left[0].Key)}";
            return false;
        }
        Keep(h, keys, mods);
        foreach (var c in clashes) Keep(c, oldKeys, oldMods);
        Rebuild();
        return true;
    }

    /// <summary>Back to the scheme's binding (refused like <see cref="TryBind"/> when another entry took that key).</summary>
    public static BindResult Reset(Hotkey h, out List<Hotkey> clashes) => TryBind(h, h.BaseKeys, h.BaseMods, out clashes);

    /// <summary>Forgets every binding of the player's; the scheme stays.</summary>
    public static void ResetAll()
    {
        Own.Clear();
        Rebuild();
    }

    /// <summary>(I6a) Switches the key scheme; the player's bindings stay. Where one of them takes a key the new scheme
    /// gives to another entry, the player's wins and that entry has no key.</summary>
    public static void SetScheme(KeyScheme scheme)
    {
        Scheme = scheme;
        Rebuild();
    }

    /// <summary>A binding equal to the scheme's base is no override. A loaded one is dropped only when it is the base
    /// in both schemes: else it may be the player's binding of the other scheme.</summary>
    private static void Keep(Hotkey h, Key[] keys, KeyMods mods, bool loading = false)
    {
        if (mods == h.BaseMods && keys.AsSpan().SequenceEqual(h.BaseKeys) && !(loading && h.HotbuildAlt)) Own.Remove(h);
        else Own[h] = (keys, mods);
    }

    private static void Overlay()
    {
        foreach (var h in All)
        {
            h.SetScheme(Scheme);
            if (Own.TryGetValue(h, out var o)) h.SetBinding(o.Keys, o.Mods);
            else h.SetBinding(h.BaseKeys, h.BaseMods);
        }
    }

    /// <summary>Of two entries of the player's, which one is left without a key: the family key, else the later one.</summary>
    private static Hotkey Loser(Hotkey a, Hotkey b) => a.SchemeOnly ? a : b;

    private static void Rebuild()
    {
        Overlay();
        for (var cl = Clashes(All); cl.Count > 0; cl = Clashes(All))
        {
            var (a, b, _) = cl[0];
            var lose = !Own.ContainsKey(a) ? a : !Own.ContainsKey(b) ? b : Loser(a, b);
            lose.SetBinding([], lose.BaseMods);
        }
        Revision++;
    }

    // ------------------------------------------------------------------ text form (settings file, --bind)

    /// <summary>"Ctrl+Shift+Z", "Q W E R T Y", "Alt+One Two" (names of <see cref="Key"/>; parsed by <see cref="TryParseSpec"/>).</summary>
    public static string Spec(Key[] keys, KeyMods mods) => ModsPrefix(mods) + string.Join(" ", keys.Select(k => k.ToString()));

    public static bool TryParseSpec(string s, out Key[] keys, out KeyMods mods)
    {
        keys = [];
        mods = KeyMods.None;
        var tokens = s.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return false;
        var parts = tokens[0].Split('+');
        for (int i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].Trim().ToLowerInvariant())
            {
                case "ctrl" or "control": mods |= KeyMods.Ctrl; break;
                case "shift": mods |= KeyMods.Shift; break;
                case "alt": mods |= KeyMods.Alt; break;
                default: return false;
            }
        }
        tokens[0] = parts[^1];
        var list = new Key[tokens.Length];
        for (int i = 0; i < tokens.Length; i++)
            if (!TryParseKey(tokens[i], out list[i])) return false;
        keys = list;
        return true;
    }

    public static bool TryParseKey(string t, out Key k)
    {
        k = Key.Null;
        if (t.Length == 1 && t[0] is >= '0' and <= '9') { k = Key.Zero + (t[0] - '0'); return true; }
        if (t is ".") { k = Key.Period; return true; }
        if (t is "`") { k = Key.Grave; return true; }
        if (t.Length == 0 || char.IsDigit(t[0]) || t[0] == '-') return false; // Enum.TryParse would accept numbers
        return Enum.TryParse(t, ignoreCase: true, out k) && Bindable(k);
    }

    /// <summary>The scheme and the player's bindings as the settings string (empty = SupCom, all defaults).</summary>
    public static string ExportBindings()
    {
        var parts = new List<string>();
        if (Scheme != KeyScheme.SupCom) parts.Add(SchemeItem + "=" + Scheme);
        foreach (var h in All)
        {
            if (Own.TryGetValue(h, out var o)) parts.Add(h.Id + "=" + (o.Keys.Length == 0 ? NoKey : Spec(o.Keys, o.Mods)));
            // A newer entry that gave its key to an older binding of the player's (the file now says the newer version).
            else if (h.Keys.Length == 0 && h.Since > 1 && !h.SchemeDependent) parts.Add(h.Id + "=" + NoKey);
        }
        return parts.Count == 0 ? "" : "v" + BindingsVersion + ";" + string.Join(";", parts);
    }

    /// <summary>Settings file: SupCom and no binding of the player's, then applies the saved string.</summary>
    public static int LoadBindings(string? saved)
    {
        Own.Clear();
        Scheme = KeyScheme.SupCom;
        Rebuild();
        return ApplyBindings(saved, out _);
    }

    /// <summary>
    /// Applies "Id=Spec" items (separated by ';' or ','; a "vN" item = format version, "scheme=Hotbuild" = the scheme)
    /// on top of the current bindings. Unknown ids, unparsable or invalid keys and fixed entries are skipped
    /// (<paramref name="skipped"/>); of two clashing bindings the later-applied one is dropped, except between entries
    /// that depend on the scheme in a v3 string, where it is kept and only left without a key. Returns the entries applied.
    /// </summary>
    public static int ApplyBindings(string? text, out List<string> skipped)
    {
        skipped = [];
        if (string.IsNullOrWhiteSpace(text)) return 0;
        var applied = new List<Hotkey>();
        int version = 1; // the version of the saved string (none = 1)
        foreach (var raw in text.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int eq = raw.IndexOf('=');
            if (eq < 0)
            {
                if (raw.Length > 1 && raw[0] == 'v' && int.TryParse(raw.AsSpan(1), out int v)) version = v;
                else skipped.Add(raw);
                continue; // versions > 1 are read best-effort (same item format)
            }
            if (raw[..eq].Trim().Equals(SchemeItem, StringComparison.OrdinalIgnoreCase))
            {
                if (Enum.TryParse(raw[(eq + 1)..].Trim(), ignoreCase: true, out KeyScheme sc) && Enum.IsDefined(sc)) Scheme = sc;
                else skipped.Add(raw);
                continue;
            }
            var h = ById(raw[..eq].Trim());
            Key[] keys = [];
            var mods = KeyMods.None;
            // "None" = an entry newer than some binding of the player's, left without a key (see below).
            bool none = h is { Since: > 1 } && raw.AsSpan(eq + 1).Trim().Equals(NoKey, StringComparison.OrdinalIgnoreCase);
            if (h == null || !h.Rebindable || (!none && (!TryParseSpec(raw[(eq + 1)..], out keys, out mods) || !ValidBinding(h, keys))))
            {
                skipped.Add(raw);
                continue;
            }
            h.SetScheme(Scheme);
            if (none) mods = h.BaseMods;
            Keep(h, keys, mods, loading: true);
            applied.Remove(h);
            if (Own.ContainsKey(h)) applied.Add(h);
        }
        Overlay();
        for (var cl = Clashes(All); cl.Count > 0; cl = Clashes(All))
        {
            var (a, b, _) = cl[0];
            bool ownA = Own.ContainsKey(a), ownB = Own.ContainsKey(b);
            // An older string cannot know an entry added after it, and a v3 string was written knowing that the other
            // scheme's base may clash: the entry on its base gives up its key, never the player's one.
            var newer = !ownA && Yields(a, version) ? a : !ownB && Yields(b, version) ? b : null;
            if (newer == null && ownA && ownB && version >= 3 && (a.SchemeDependent || b.SchemeDependent)) newer = Loser(a, b);
            if (newer != null)
            {
                newer.SetBinding([], newer.BaseMods);
                continue;
            }
            var undo = !ownA ? b : !ownB ? a : applied.IndexOf(a) > applied.IndexOf(b) ? a : b;
            skipped.Add(undo.Id + "=" + Spec(undo.Keys, undo.Mods));
            Own.Remove(undo);
            undo.SetBinding(undo.BaseKeys, undo.BaseMods);
            applied.Remove(undo);
        }
        Revision++;
        return applied.Count;
    }

    private static bool Yields(Hotkey h, int version) => h.Since > version || (version >= 3 && h.SchemeDependent);
}
