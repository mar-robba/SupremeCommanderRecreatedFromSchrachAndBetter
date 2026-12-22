using Raylib_cs;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;
using Rts.Client.UI;
using Rts.Sim.Data;

namespace Rts.Client.Sandbox;

/// <summary>(Track C, C2) A CAD model the sandbox can place: its asset folder, numbers (0 when it cannot load) and the
/// blueprint drawn with it (the one whose shape is <c>cad:NAME</c>, else the manifest's <c>standIn</c>, drawn with the
/// asset by a model swap for this run; null = none).</summary>
public readonly record struct SandboxCadEntry(string Name, int Pieces, int Vertices, UnitBlueprint? Blueprint, bool StandIn, string Error);

public sealed partial class SandboxPanel
{
    /// <summary>The CAD models of <c>data/models/cad/</c>, by name (rendering.md "CAD models").</summary>
    public static List<SandboxCadEntry> CadEntries(BlueprintDb db)
    {
        var list = new List<SandboxCadEntry>();
        foreach (var name in CadAsset.Names())
        {
            string shape = UnitModels.CadPrefix + name;
            var own = db.All.FirstOrDefault(b => b.Visual.Shape == shape);
            bool ok = CadAsset.TryGet(name, out var a, out var error);
            UnitBlueprint? bp = own;
            if (bp == null && ok && a!.Manifest.StandIn.Length > 0) bp = db.All.FirstOrDefault(b => b.Id == a.Manifest.StandIn);
            list.Add(new SandboxCadEntry(name, ok ? a!.Glb.Pieces.Length : 0, ok ? a!.Glb.Vertices : 0, bp, own == null && bp != null, error));
        }
        return list;
    }

    /// <summary>One line per CAD model (the console verb <c>cad</c>).</summary>
    public static string CadLine(in SandboxCadEntry e) =>
        e.Error.Length > 0 ? $"{e.Name}: cannot load ({e.Error})"
        : $"{e.Name}: {e.Pieces} pieces, {e.Vertices:N0} vertices, blueprint {(e.Blueprint == null ? "none" : e.Blueprint.Id + (e.StandIn ? " (stand-in, model swap)" : ""))}";

    /// <summary>Arms the spawn tool with the entry's blueprint; a stand-in gets the CAD model by a swap first.</summary>
    private void PickCad(in SandboxCadEntry e)
    {
        if (e.Blueprint == null) return;
        if (e.StandIn) UnitModels.SetSwap(e.Blueprint.Id, UnitModels.CadPrefix + e.Name); // the renderer rebuilds that model
        PickBlueprint(e.Blueprint);
    }

    private List<SandboxCadEntry>? _cadEntries;

    /// <summary>The CAD tab: one row per model (name, pieces, vertices, blueprint); a click arms the spawn tool like
    /// the Units tab. Under it (C3) the model's clips.</summary>
    private void DrawCad(float x, float y, float w, float bottom)
    {
        _cadEntries ??= CadEntries(_c.Ctx.Db);
        float rowH = Ui.F(34), gap = Ui.F(4);
        if (_cadEntries.Count == 0) Ui.Text("No CAD models in data/models/cad", x, y, Ui.F(11), Ui.TextDim, true);
        foreach (var e in _cadEntries)
        {
            if (y + rowH > bottom) break;
            var r = new Rectangle(x, y, w, rowH);
            bool picked = e.Blueprint != null && _c.Tool == SandboxTool.Spawn && _c.SpawnBlueprint == e.Blueprint.Index;
            string tip = CadLine(e) + (e.Blueprint == null ? "" : "\nClick, then click on the map to place it");
            if (Btn(r, "", picked, enabled: e.Blueprint != null, tip: tip)) PickCad(e);
            Ui.Text(e.Name, x + gap * 2, y + Ui.F(3), Ui.F(12), Ui.TextColor, true);
            string sub = e.Error.Length > 0 ? "cannot load" : $"{e.Pieces} pieces, {e.Vertices / 1000}k vertices, {(e.Blueprint?.Id ?? "no blueprint")}{(e.StandIn ? " (stand-in)" : "")}";
            Ui.Text(sub, x + gap * 2, y + Ui.F(20), Ui.F(9.5f), Ui.TextDim, false);
            y += rowH + gap;
            if (e.Error.Length == 0 && y + Ui.F(62) < bottom) y = DrawCadClips(e.Name, x, y, w) + gap;
        }
    }

    /// <summary>(Track C, C3) One button per clip (a click plays it on a loop), then Hold / Stop and whom they act on: the
    /// selected units drawn with this model, all of them when none is (<see cref="SandboxController.PlayCad"/>). Returns
    /// the y under them.</summary>
    private float DrawCadClips(string model, float x, float y, float w)
    {
        if (_c.Ctx.CadAnim is not { } anim || !CadAsset.TryGet(model, out var a, out _) || a!.Sheet.Clips.Length == 0) return y;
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
