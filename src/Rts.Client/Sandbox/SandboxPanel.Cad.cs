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
    /// the Units tab. C3 adds the clips, C5 the Nitrous.</summary>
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
            Ui.Text(e.Name, x + gap * 2, y + gap, Ui.F(12), Ui.TextColor, true);
            string sub = e.Error.Length > 0 ? "cannot load" : $"{e.Pieces} pieces, {e.Vertices / 1000}k vertices, {(e.Blueprint?.Id ?? "no blueprint")}{(e.StandIn ? " (stand-in)" : "")}";
            Ui.Text(sub, x + gap * 2, y + rowH * 0.55f, Ui.F(9.5f), Ui.TextDim, false);
            y += rowH + gap;
        }
    }
}
