using System.Numerics;
using Rts.Client.Rendering.Cad;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// (Track C, C2) Units whose model has <see cref="UnitModel.Jointed"/> (the shape <c>cad:NAME</c>) are drawn with the
/// jointed CAD model (rendering.md "CAD models"): a unit drawn from the snapshot, built, not a hologram, ghost, cargo,
/// gallery, death, wreck, submerged or cloaked unit, adds one instance per pose node, <c>World[node] · unit matrix</c>,
/// to that node's chunks instead of its rigid body and turret; every other path draws the proxy. At every distance
/// (no LOD, no 110 u limit until C7), in the units' shadow pass and the lit pass, with the unit's team colour and
/// damage char. The switch <c>--cad on|off</c> (the graphics presets: Medium and up; Low = off = the fallback shape,
/// today's cost); a change of the switch or of a model swap rebuilds the models it touches.
/// </summary>
public sealed unsafe partial class UnitRenderer
{
    /// <summary>The graphics preset's value (<see cref="Menus.GraphicsSettings"/>: Medium and up); the CLI wins.</summary>
    public static bool CadPreset = true;
    /// <summary>CLI <c>--cad on|off</c> (null = the preset decides).</summary>
    public static bool? CadCli;
    public static bool CadOn => CadCli ?? CadPreset;

    /// <summary>Preset rule of the CAD switch: on from Medium (the materials' rule).</summary>
    public static bool CadPresetOn(int quality, string? postFxSpec = null) =>
        Materials.TerrainStrataRules.PresetLevel(quality, postFxSpec) >= 1;

    /// <summary>Units drawn with a jointed CAD model last frame and their triangles (perf log).</summary>
    public static int CadUnits { get; internal set; }
    public static long CadTriangles { get; internal set; }

    private readonly List<(CadMesh Mesh, UnitModel Model)> _cadActive = new();
    private int _cadFrame;
    private int _cadSwapVersion = -1;
    private bool _cadWasOn = CadOn;
    private Dictionary<string, string> _cadSwaps = new(StringComparer.Ordinal);

    /// <summary>Builds the model of every blueprint drawn with a CAD model (its <c>cad:</c> shape or swap) at session
    /// start, so the first sight of such a unit does not hitch (a 28 MB asset reads in ~0.3 s, its chunks build in more).</summary>
    public void PreloadCad()
    {
        if (!CadOn) return;
        bool tests = _db.All.Count(CadTestUnits.Is) <= CadTestUnits.PreloadMax; // (G1b) ten heavy models would take seconds and gigabytes
        foreach (var bp in _db.All)
            if ((tests || !CadTestUnits.Is(bp)) && UnitModels.IsCadShape(UnitModels.ShapeOf(bp), out _)) ModelFor(bp);
    }

    /// <summary>Start of a frame: models touched by a switch or swap change are dropped (they rebuild lazily), and the
    /// jointed models' instance lists start empty.</summary>
    private void BeginCad()
    {
        SyncCadModels();
        _cadFrame++;
        _cadActive.Clear();
        _cadTips.Clear();
        CadJets.Clear();
        CadAnim.Held = CadDebug.Pose;
        CadAnim.Forced = CadDebug.Clip;
        CadAnim.BeginFrame(CadTick());
        CadDebug.BeginFrame();
        CadUnits = 0;
        CadTriangles = 0;
    }

    /// <summary>(C3) The joint values of the CAD units on screen; the sandbox asks it for clips.</summary>
    public readonly CadAnimator CadAnim = new();

    private Func<float, float, float>? _cadGround;

    /// <summary>(C4) The thrusters of the CAD units drawn this frame, for the effects.</summary>
    public readonly List<CadJet> CadJets = new();

    /// <summary>The interpolated tick the units are drawn at. Not <c>_rigTick</c>: at a high game speed two snapshots are
    /// several ticks apart, and the positions cross that whole gap.</summary>
    private double CadTick() => _rigPrev == null ? _rigCur!.Tick : _rigPrev.Tick + (double)(_rigCur!.Tick - _rigPrev.Tick) * (_rigTick - _rigPrev.Tick);

    private void SyncCadModels()
    {
        if (_cadSwapVersion == UnitModels.SwapVersion && _cadWasOn == CadOn) return;
        bool first = _cadSwapVersion < 0, switched = _cadWasOn != CadOn;
        var changed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (id, shape) in UnitModels.ShapeSwaps)
            if (!_cadSwaps.TryGetValue(id, out var was) || was != shape) changed.Add(id);
        foreach (var id in _cadSwaps.Keys)
            if (!UnitModels.ShapeSwaps.ContainsKey(id)) changed.Add(id);
        _cadSwapVersion = UnitModels.SwapVersion;
        _cadWasOn = CadOn;
        _cadSwaps = new Dictionary<string, string>(UnitModels.ShapeSwaps, StringComparer.Ordinal);
        if (first && !switched) return; // the models built so far already saw these swaps
        foreach (var bp in _db.All)
        {
            if (!_models.TryGetValue(bp.Index, out var m)) continue;
            if (!changed.Contains(bp.Id) && !(switched && UnitModels.IsCadShape(UnitModels.ShapeOf(bp), out _))) continue;
            m.Body.Dispose(); m.Turret?.Dispose(); m.LodBody?.Dispose(); m.LodTurret?.Dispose();
            m.BodyNear?.Dispose(); m.TurretNear?.Dispose();
            foreach (var p in m.Parts) { p.Mesh.Dispose(); p.Lower?.Dispose(); }
            _models.Remove(bp.Index);
            _modelOf[bp.Index] = null;
            _active.Remove(m);
        }
    }

    /// <summary>The unit <see cref="AddUnit"/> is adding is drawn with its jointed model this frame.</summary>
    private bool CadFor(UnitModel model, bool building)
    {
        if (_rigK < 0 || model.Jointed == null || !CadOn) return false;
        if (building) CadAnim.SeenBuilding(_rigCur!.Units[_rigK].Index, _rigCur.Units[_rigK].Gen); // (C4) clips.onBuilt
        return !building;
    }

    /// <summary>(C4) The latest shot of (unit slot, generation, weapon, <c>WeaponView.ShotTick</c>), set by the effects, which count the barrels.</summary>
    public Func<int, int, int, int, CadShot>? LastShot;

    /// <summary>One instance per pose node of the unit's jointed model, in this frame's pose (<see cref="CadAnim"/> fills
    /// the mesh's scratch matrices); <paramref name="m"/> = the unit's matrix (row vectors, the rigid path's: tilt, hover,
    /// heading, position).</summary>
    private void AddCad(UnitModel model, in Matrix4x4 m, Vector4 col)
    {
        var j = model.Jointed!;
        if (j.Frame != _cadFrame)
        {
            j.Frame = _cadFrame;
            foreach (var c in j.Chunks) c.Mesh.Clear();
            _cadActive.Add((j, model));
        }
        ref var v = ref _rigCur!.Units[_rigK];
        var signals = GameSignals.Of(_rigPrev, _rigCur, _rigK, _rigTick, _db, m, LastShot); // (G1)
        // (G3) a land unit's feet and spine follow the terrain; any other stands on the flat of its own height
        CadAnim.Ground = model.Kind == PoseKind.Ground ? _cadGround ??= _terrain == null ? null : _terrain.GetHeight : null;
        var state = CadAnim.Animate(j.Pose, v.Index, v.Gen, signals, j.World);
        RecordCadMuzzles(j, v.Index, v.Gen, m); // (C4) UnitRenderer.Muzzle.cs
        j.Jets.Record(j.World, signals, CadJets); // (C4) EffectsRenderer.Cad.cs
        if (CadDebug.Joints) CadDebug.Record(j.Pose, state.Values, j.World, m);
        for (int n = 0; n < j.ChunksOfNode.Length; n++)
        {
            var world = j.World[n] * m;
            foreach (int c in j.ChunksOfNode[n]) j.Chunks[c].Mesh.Add(world, col);
        }
        CadUnits++;
        CadTriangles += j.Triangles;
    }

    /// <summary>Draws the jointed models' instances (shadow pass: <paramref name="sp"/> null; lit pass: the model's
    /// material uniforms first; <paramref name="again"/> = reuse the instances the shadow pass uploaded). Returns the
    /// draw calls.</summary>
    private int DrawCad(ShaderProgram? sp, bool again)
    {
        int calls = 0;
        foreach (var (j, model) in _cadActive)
        {
            if (sp != null) BindModelMaterial(sp, model);
            foreach (var c in j.Chunks)
            {
                if (c.Mesh.Count == 0) continue;
                if (again) c.Mesh.DrawAgain(); else c.Mesh.Draw();
                calls++;
            }
        }
        return calls;
    }
}
