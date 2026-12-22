using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;

namespace Rts.Client.Sandbox;

/// <summary>(Track C, C3) Clip playback of the CAD models, shared by the CAD tab's buttons and the console verb
/// <c>cad clip</c> / <c>cad stop</c>: client only, no command reaches the sim. Clips run on game time, so a request made
/// in a pause shows after it.</summary>
public sealed partial class SandboxController
{
    /// <summary>The selected units drawn with the CAD model <paramref name="model"/> (null = with any).</summary>
    public List<(int Index, int Gen, string Model)> CadSelected(string? model)
    {
        var list = new List<(int, int, string)>();
        var snap = Ctx.Snapshots.Current;
        foreach (var h in Selection.Selected)
            if (snap.TryGetUnit(h.Index, h.Generation, out var v) && UnitModels.IsCadShape(UnitModels.ShapeOf(Ctx.Db[v.Bp]), out var name) && (model == null || name == model))
                list.Add((h.Index, h.Generation, name));
        return list;
    }

    /// <summary>Plays <paramref name="clip"/> ("" = stop) on a loop (<paramref name="hold"/> NaN) or held at
    /// <paramref name="hold"/> seconds (<see cref="CadClipRequest.Here"/> = where it is), on the selected units drawn with
    /// <paramref name="model"/> (null = any CAD model), on every one when none is selected.</summary>
    public void PlayCad(string? model, string clip, float hold)
    {
        if (Ctx.CadAnim is not { } anim) return;
        if (!UnitRenderer.CadOn) { Error("The CAD models are off: --cad on, or Graphics from Medium up"); return; }
        var models = new List<CadAsset>();
        foreach (var name in CadAsset.Names())
            if ((model == null ? CadAsset.TryPeek(name, out var a, out _) : name == model && CadAsset.TryGet(name, out a, out _)) && a != null) models.Add(a); // (G1b) "every model" = the loaded ones
        CadDebug.Clip = CadClipRequest.None; // --cad-clip would hide the request
        var (ok, message) = RequestClip(anim, models, CadSelected(model), clip, hold);
        if (ok) Ok(message); else Error(message);
    }

    /// <summary>The requests of <see cref="PlayCad"/> to the animator and the line that tells what plays where. Clip
    /// names ignore case (the console lowers its words); units whose model lacks the clip keep what they play. Pure.</summary>
    public static (bool Ok, string Message) RequestClip(CadAnimator anim, IReadOnlyList<CadAsset> models,
        IReadOnlyList<(int Index, int Gen, string Model)> selected, string clip, float hold)
    {
        if (models.Count == 0) return (false, "No CAD models");
        var requests = new Dictionary<string, CadClipRequest>(StringComparer.Ordinal);
        string how = "at rest";
        foreach (var a in models)
        {
            if (clip.Length == 0) { requests[a.Name] = CadClipRequest.None; continue; }
            if (a.Sheet.Clips.FirstOrDefault(c => c.Name.Equals(clip, StringComparison.OrdinalIgnoreCase)) is not { } def) continue;
            float at = MathF.Min(hold, def.Duration); // NaN stays NaN
            requests[a.Name] = new CadClipRequest(def.Name, at);
            how = def.Name + (float.IsNaN(at) ? " on a loop" : at < 0 ? " held" : string.Create(System.Globalization.CultureInfo.InvariantCulture, $" held at {at:0.##} s"));
        }
        if (requests.Count == 0)
            return (false, $"No clip '{clip}' (" + string.Join("; ", models.Select(a => $"{a.Name}: {string.Join(", ", a.Sheet.Clips.Select(c => c.Name))}")) + ")");
        int n = 0;
        foreach (var (index, gen, model) in selected)
            if (requests.TryGetValue(model, out var r)) { anim.Play(index, gen, r); n++; }
        if (n > 0) return (true, $"CAD: {how}, {n} selected unit{(n == 1 ? "" : "s")}");
        if (selected.Count > 0) return (false, $"No selected unit has the clip '{clip}'");
        foreach (var (model, r) in requests) anim.Play(model, r);
        return (true, $"CAD: {how}, every {string.Join(", ", requests.Keys)}");
    }
}
