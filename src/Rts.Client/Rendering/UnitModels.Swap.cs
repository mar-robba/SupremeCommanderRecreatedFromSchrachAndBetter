using Rts.Sim.Data;

namespace Rts.Client.Rendering;

/// <summary>
/// (Owner session 2026-12-12) <c>--model-swap BP=SHAPE[,BP=SHAPE...]</c>: draw a blueprint with the model of another
/// shape (e.g. <c>uef_t2_amphibious_tank=nitrous</c>), client only, for this run: the sim, its blueprint and its
/// numbers are untouched; the swap reaches every <see cref="Build"/> (units, holograms, wrecks, the studio). A swapped
/// shape is built at the blueprint's Visual.Size.
/// </summary>
public static partial class UnitModels
{
    /// <summary>Blueprint id → the shape drawn for it (empty = none).</summary>
    public static readonly Dictionary<string, string> ShapeSwaps = new(StringComparer.Ordinal);

    /// <summary>The shape the client draws for <paramref name="bp"/>: its swap, else its Visual.Shape.</summary>
    public static string ShapeOf(UnitBlueprint bp) => ShapeSwaps.TryGetValue(bp.Id, out var s) ? s : bp.Visual.Shape;

    /// <summary>(Track C, C2) Bumped by every change of <see cref="ShapeSwaps"/>: the unit renderer rebuilds the models
    /// of the blueprints whose swap changed (<c>UnitRenderer.Cad.cs</c>).</summary>
    public static int SwapVersion { get; private set; }

    /// <summary>(Track C, C2) Sets (or, with an empty <paramref name="shape"/>, removes) the swap of one blueprint for
    /// this run, e.g. the sandbox CAD tab's stand-in drawn with a CAD model.</summary>
    public static void SetSwap(string id, string shape)
    {
        if (shape.Length == 0) { if (ShapeSwaps.Remove(id)) SwapVersion++; return; }
        if (ShapeSwaps.TryGetValue(id, out var was) && was == shape) return;
        ShapeSwaps[id] = shape;
        SwapVersion++;
    }

    /// <summary>Adds the swaps of a <c>--model-swap</c> spec (<c>id=shape</c>, comma separated, lower case); a malformed
    /// item throws <see cref="ArgumentException"/>.</summary>
    public static void ParseSwaps(string spec)
    {
        foreach (var item in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int eq = item.IndexOf('=');
            if (eq <= 0 || eq == item.Length - 1) throw new ArgumentException($"--model-swap: '{item}' is not BLUEPRINT=SHAPE");
            ShapeSwaps[item[..eq].Trim().ToLowerInvariant()] = item[(eq + 1)..].Trim().ToLowerInvariant();
            SwapVersion++;
        }
    }
}
