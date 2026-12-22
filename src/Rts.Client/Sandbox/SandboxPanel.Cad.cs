using Raylib_cs;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;
using Rts.Client.UI;
using Rts.Sim.Data;

namespace Rts.Client.Sandbox;

/// <summary>(Track C, C2) A CAD model the sandbox can place: its asset folder, numbers (0 until it is loaded, (G1b)
/// <paramref name="Loaded"/>) and the blueprint drawn with it: the test unit (G1b), else the one whose shape is <c>cad:NAME</c>,
/// else the manifest's <c>standIn</c>, drawn with the asset by a model swap for this run; null = none.</summary>
public readonly record struct SandboxCadEntry(string Name, int Pieces, int Vertices, UnitBlueprint? Blueprint, bool StandIn, string Error, bool Loaded)
{
    public bool IsTest => Blueprint != null && CadTestUnits.Is(Blueprint);
}

public sealed partial class SandboxPanel
{
    /// <summary>The CAD models of the model folders, by name (rendering.md "CAD models"). (G1b) Loads none: ten can be 1.8 GB.</summary>
    public static List<SandboxCadEntry> CadEntries(BlueprintDb db)
    {
        var list = new List<SandboxCadEntry>();
        foreach (var name in CadAsset.Names())
        {
            string shape = UnitModels.CadPrefix + name;
            var own = db.TryGet(CadTestUnits.IdOf(name), out var test) ? test : db.All.FirstOrDefault(b => b.Visual.Shape == shape);
            bool loaded = CadAsset.TryPeek(name, out var a, out var error);
            UnitBlueprint? bp = own;
            if (bp == null && CadAsset.ManifestText(name, "standIn") is { Length: > 0 } standIn) bp = db.All.FirstOrDefault(b => b.Id == standIn);
            list.Add(new SandboxCadEntry(name, a?.Glb.Pieces.Length ?? 0, a?.Glb.Vertices ?? 0, bp, own == null && bp != null, error, loaded));
        }
        return list;
    }

    /// <summary>One line per CAD model (the console verb <c>cad</c>).</summary>
    public static string CadLine(in SandboxCadEntry e) =>
        e.Error.Length > 0 ? $"{e.Name}: cannot load ({e.Error})"
        : $"{e.Name}: {(e.Loaded ? $"{e.Pieces} pieces, {e.Vertices:N0} vertices" : "not loaded yet")}, blueprint {(e.Blueprint == null ? "none" : e.Blueprint.Id + (e.StandIn ? " (stand-in, model swap)" : e.IsTest ? $" ({CadTestUnits.Line(e.Blueprint)})" : ""))}";

    /// <summary>Arms the spawn tool with the entry's blueprint; a stand-in gets the CAD model by a swap first.</summary>
    private void PickCad(in SandboxCadEntry e)
    {
        if (e.Blueprint == null) return;
        if (!e.Loaded && UnitRenderer.CadOn) // (G1b) read it on a worker, arm the tool when it is there (LoadedCad)
        {
            string name = e.Name;
            _cadLoading ??= (name, Task.Run(() => { CadAsset.TryGet(name, out _, out _); }));
            return;
        }
        if (e.StandIn) UnitModels.SetSwap(e.Blueprint.Id, UnitModels.CadPrefix + e.Name); // the renderer rebuilds that model
        PickBlueprint(e.Blueprint);
    }

    private List<SandboxCadEntry>? _cadEntries;
    /// <summary>(G1b) The model a click is loading; one at a time.</summary>
    private (string Name, Task Work)? _cadLoading;

    /// <summary>(G1b) The clicked model is in memory: the list shows its numbers, the spawn tool is armed.</summary>
    private void LoadedCad()
    {
        if (_cadLoading is not { } l || !l.Work.IsCompleted) return;
        _cadLoading = null;
        _cadEntries = CadEntries(_c.Ctx.Db);
        foreach (var e in _cadEntries)
            if (e.Name == l.Name && e.Loaded && e.Error.Length == 0) PickCad(e);
    }

    /// <summary>The CAD tab: one row per model (name, pieces, vertices, blueprint); a click arms the spawn tool like
    /// the Units tab. Under it (C3) the model's clips.</summary>
    private void DrawCad(float x, float y, float w, float bottom)
    {
        LoadedCad();
        _cadEntries ??= CadEntries(_c.Ctx.Db);
        if (!_cadEntries.Any(e => e.IsTest))
        {
            Ui.Text("Start with --cad-test NAME or all: test units that fight", x, y, Ui.F(10), Ui.TextDim, false);
            y += Ui.F(16);
        }
        float rowH = Ui.F(34), gap = Ui.F(4);
        if (_cadEntries.Count == 0) Ui.Text("No CAD models (--cad-dir DIR adds a folder)", x, y, Ui.F(11), Ui.TextDim, true);
        // (G1b) the list scrolls like the other tabs, by rows that are whole: nothing half hidden takes a click
        float top = y;
        _listRect = new Rectangle(x, top, w, MathF.Max(1, bottom - top));
        _scroll = Math.Clamp(_scroll, 0, MathF.Max(0, _contentH - _listRect.Height));
        y -= _scroll;
        float y0 = y;
        w -= Ui.P(5);
        foreach (var e in _cadEntries)
        {
            bool clips = e.Loaded && e.Error.Length == 0;
            if (y < top || y + rowH > bottom)
            {
                y += rowH + gap;
                if (clips) y = ClipsAt(e.Name, y);
                continue;
            }
            var r = new Rectangle(x, y, w, rowH);
            bool picked = e.Blueprint != null && _c.Tool == SandboxTool.Spawn && _c.SpawnBlueprint == e.Blueprint.Index;
            string tip = CadLine(e) + (e.Blueprint == null ? "" : "\nClick, then click on the map to place it");
            if (Btn(r, "", picked, enabled: e.Blueprint != null, tip: tip)) PickCad(e);
            Ui.Text(e.Name, x + gap * 2, y + Ui.F(3), Ui.F(12), Ui.TextColor, true);
            string sub = e.Error.Length > 0 ? "cannot load" : _cadLoading?.Name == e.Name ? "loading the model ..." : e.IsTest ? TestLine(e.Blueprint!)
                : !e.Loaded ? $"not loaded, {(e.Blueprint?.Id ?? "no blueprint")}{(e.StandIn ? " (stand-in)" : "")}" : $"{e.Pieces} pieces, {e.Vertices / 1000}k vertices, {(e.Blueprint?.Id ?? "no blueprint")}{(e.StandIn ? " (stand-in)" : "")}";
            Ui.Text(Ui.Fit(sub, w - gap * 4, Ui.F(9.5f), false), x + gap * 2, y + Ui.F(20), Ui.F(9.5f), Ui.TextDim, false);
            y += rowH + gap;
            if (clips) y = ClipsAt(e.Name, y);
        }
        _contentH = y - y0;
        DrawScrollbar(_listRect);

        float ClipsAt(string model, float at)
        {
            if (_c.Ctx.CadAnim == null || !CadAsset.TryPeek(model, out var a, out _) || a == null || a.Sheet.Clips.Length == 0) return at;
            float room = ((a.Sheet.Clips.Length + 2) / 3) * Ui.F(26) + Ui.F(22); // DrawCadClips: rows of three, then Hold / Stop
            if (at >= top && at + room <= bottom) DrawCadClips(model, x, at, w);
            return at + room + gap;
        }
    }

    /// <summary>(G1b) The row of a test unit, short, what moves first: the tooltip has the rest.</summary>
    private static string TestLine(UnitBlueprint bp) => FormattableString.Invariant(
        $"{(bp.Description.Contains("no drivers") ? "no drivers: joints at rest" : "drivers")}, health {bp.MaxHealth:0}, damage {bp.Weapons.Length} x {(bp.Weapons.Length == 0 ? 0 : bp.Weapons[0].Damage):0}");

    /// <summary>(Track C, C3) One button per clip (a click plays it on a loop), then Hold / Stop and whom they act on: the
    /// selected units drawn with this model, all of them when none is (<see cref="SandboxController.PlayCad"/>). Returns
    /// the y under them.</summary>
    private float DrawCadClips(string model, float x, float y, float w)
    {
        if (_c.Ctx.CadAnim is not { } anim || !CadAsset.TryPeek(model, out var a, out _) || a == null || a.Sheet.Clips.Length == 0) return y;
        const int perRow = 3;
        float gap = Ui.F(4), h = Ui.F(22), bw = (w - gap * (perRow - 1)) / perRow;
        var sel = _c.CadSelected(model);
        var (index, gen) = sel.Count > 0 ? (sel[0].Index, sel[0].Gen) : (-1, -1);
        var now = CadDebug.Clip.Clip.Length > 0 ? CadDebug.Clip : anim.RequestOf(model, index, gen);
        bool playing = now.Clip.Length > 0, held = playing && !float.IsNaN(now.Hold);
        string whom = sel.Count > 0 ? $"{sel.Count} selected" : "all of them";
        for (int k = 0; k < a.Sheet.Clips.Length; k++)
        {
            var c = a.Sheet.Clips[k];
            if (k > 0 && k % perRow == 0) y += h + gap;
            if (Btn(new Rectangle(x + k % perRow * (bw + gap), y, bw, h), c.Name, now.Clip == c.Name, tip: $"Play on a loop, {c.Duration:0.#} s, {c.Tracks.Count} joints ({whom})"))
                _c.PlayCad(model, c.Name, float.NaN);
        }
        y += h + gap;
        if (Btn(new Rectangle(x, y, bw, h), held ? "Go on" : "Hold", held, playing, tip: held ? "Go on from here" : "Hold the pose of this moment"))
            _c.PlayCad(model, now.Clip, held ? float.NaN : CadClipRequest.Here);
        if (Btn(new Rectangle(x + bw + gap, y, bw, h), "Stop", false, playing, tip: "Back to rest")) _c.PlayCad(model, "", float.NaN);
        string at = index >= 0 && anim.StateOf(index, gen) is { Clip: { } clip } s ? $"{whom}, {s.ClipTime:0.0} / {clip.Duration:0.#} s" : whom;
        Ui.Text(Ui.Fit(at, bw, Ui.F(10), false), x + 2 * (bw + gap), y + Ui.F(6), Ui.F(10), Ui.TextDim, false);
        return y + h;
    }
}
