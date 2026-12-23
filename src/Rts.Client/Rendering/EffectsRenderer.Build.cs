using System.Numerics;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// (V6) Builder effects, client only, from the snapshot, with <see cref="BuildFx.On"/>: every unit whose
/// <see cref="UnitView.WorkTarget"/> is set (engineers, commanders, factories: build, assist, repair, upgrade, reclaim,
/// capture; enemy builders too, the sim fills the field for every visible unit) gets beams from its emitters to a
/// hit point that scans the target. Emitters: the model's <c>arm*</c> parts (V5 contract names; factories' cranes and
/// nanolathe arms, up to 3 closest to the target), else the model top (<see cref="BuildFxMath.PickEmitters"/>). The hit
/// point sweeps the target's footprint (<see cref="BuildFxMath.ScanPoint"/>) at the hologram's build front
/// (<see cref="BuildFxMath.BuildFront"/>, the cut of <see cref="UnitRenderer"/>), at mid height for repair / reclaim /
/// capture. Look by model style: UEF (and any non-Cybran) = nanolathe beams (<c>DrawWorkBeam</c>), Cybran = a stream
/// of nanite motes along curl noise (<see cref="BuildFxMath.NanoMote"/>, stateless quads, at most
/// <see cref="BuildFxMath.ParticleBudget"/> per frame for all builders). Reclaim pulls matter blobs from the target to the
/// emitter (<see cref="BuildFxMath.ReclaimBlob"/>; green from a prop, orange from a unit); capture sends gold pulses
/// down the beam and rings round the target (<see cref="BuildFxMath.CapturePulse"/>). A working factory blinks two
/// amber build-bay lamps. Each hit point and bay lamp is a V7 frame light, at most
/// <see cref="BuildFxMath.MaxBuilderLights"/> per frame. The Fatboy and the engineering stations keep their own beams
/// (EffectsRenderer.Fatboy.cs / Beams.cs). Off: nothing here runs.
/// </summary>
public sealed partial class EffectsRenderer
{
    /// <summary>Model source for the emitters (set by GameSession; null = the model-top fallback from the blueprint size).</summary>
    public UnitRenderer? Units;
    private byte[]? _bxStyle; // per blueprint: 0 = own beams elsewhere, 1 = UEF-style beams, 2 = Cybran nanites
    private readonly Vector3[] _bxCand = new Vector3[12];
    private readonly int[] _bxPick = new int[3];

    private static readonly Vector4 UefBuildCol = new(0.55f, 0.85f, 1f, 1), CyBuildCol = new(1f, 0.3f, 0.14f, 1);
    private static readonly Vector4 CaptureCol = new(1f, 0.82f, 0.3f, 1), MatterCol = new(0.5f, 1f, 0.35f, 1), UnitMatterCol = new(1f, 0.6f, 0.25f, 1);
    private static readonly Vector3 BayLamp = new(1.6f, 0.9f, 0.3f);

    private bool BuilderWorking(in UnitView v) =>
        v.WorkTarget != -1 && v.WorkTarget != v.Index && (uint)v.Bp < (uint)_bxStyle!.Length && _bxStyle[v.Bp] != 0
        && (v.Flags & UnitFlags.UnderConstruction) == 0;

    private void BuildFrame(float dt, SimSnapshot cur, SimSnapshot? prev, float alpha, FrameView fv)
    {
        if (!BuildFx.On) return;
        if (_bxStyle == null)
        {
            _bxStyle = new byte[_ctx.Db.Count];
            for (int i = 0; i < _bxStyle.Length; i++)
            {
                var bp = _ctx.Db[i];
                bool own = bp.Visual.Shape == "fatboy" || Drones.KindOf(i).Item1 != StationDrones.Kind.None;
                _bxStyle[i] = own ? (byte)0 : UnitModels.IsCybranShape(bp.Visual.Shape) ? (byte)2 : (byte)1;
            }
        }
        int builders = 0;
        using (LoopTimer.Time(UnitLoop.Builders)) // (R1)
        for (int k = 0; k < cur.UnitCount; k++)
            if (BuilderWorking(in cur.Units[k]) && fv.SphereVisible(cur.Units[k].Pos, 30f)) builders++;
        if (builders == 0) return;
        int motes = BuildFxMath.MotesPerBuilder(builders), lights = 0;
        float zs = Math.Clamp(Atmosphere.CameraDistance / 90f, 1f, 3f), t = Atmosphere.Time;
        using (LoopTimer.Time(UnitLoop.BuilderFx)) // (R1)
        for (int k = 0; k < cur.UnitCount; k++)
        {
            ref var v = ref cur.Units[k];
            if (!BuilderWorking(in v)) continue;
            var (pos, h) = UnitRenderer.Interpolate(v, prev, alpha);
            if (!fv.SphereVisible((pos + v.WorkPos) * 0.5f, Vector3.Distance(pos, v.WorkPos) * 0.5f + 4f)) continue;
            var bp = _ctx.Db[v.Bp];
            var model = Units?.ModelFor(bp);
            float seed = v.Index * 0.137f;

            // The target: its ground point, heading, footprint and the height the hit point scans at.
            Vector3 tPos = v.WorkPos;
            float th = 0, halfX = 0.35f, halfZ = 0.35f, y = 0;
            bool unitTarget = false;
            int tv = v.WorkTarget >= 0 && v.WorkTarget < cur.SlotToView.Length ? cur.SlotToView[v.WorkTarget] : -1;
            if (tv >= 0)
            {
                ref var tu = ref cur.Units[tv];
                (tPos, th) = UnitRenderer.Interpolate(tu, prev, alpha);
                var tbp = _ctx.Db[tu.Bp];
                var size = tbp.Visual.Size;
                var tm = Units?.ModelFor(tbp);
                float minY = tm?.MinY ?? 0f, maxY = tm?.MaxY ?? size.Y;
                halfX = 0.42f * size.X; halfZ = 0.42f * size.Z;
                y = (tu.Flags & UnitFlags.UnderConstruction) != 0 ? BuildFxMath.BuildFront(minY, maxY, tu.BuildFrac) : (minY + maxY) * 0.5f;
                unitTarget = true;
            }
            else if (v.WorkTarget >= 0) { tPos = v.WorkPos - new Vector3(0, 0.5f, 0); y = 0.5f; unitTarget = true; }

            // Emitters: arm parts closest to the target, else the model top.
            int nc = 0;
            if (model != null)
                foreach (var part in model.Parts)
                    if (!part.OnTurret && part.Name.StartsWith("arm", StringComparison.Ordinal) && nc < _bxCand.Length)
                        _bxCand[nc++] = StationDrones.Local(pos, h, part.Pivot);
            if (nc == 0)
            {
                float top = model?.MaxY ?? bp.Visual.Size.Y;
                _bxCand[nc++] = StationDrones.Local(pos, h, new Vector3(0, top * 0.9f, 0.18f * bp.Visual.Size.Z));
            }
            int ne = BuildFxMath.PickEmitters(_bxCand.AsSpan(0, nc), tPos, _bxPick, model is { Structure: true } ? 3 : 1);

            var mode = v.WorkMode;
            bool cy = _bxStyle![v.Bp] == 2;
            var col = mode switch
            {
                BuilderMode.Repair => RepairCol,
                BuilderMode.Reclaim => ReclaimCol,
                BuilderMode.Capture => CaptureCol,
                _ => cy ? CyBuildCol : UefBuildCol,
            };
            for (int e = 0; e < ne; e++)
            {
                var from = _bxCand[_bxPick[e]];
                float es = seed + e * 0.31f;
                var hit = StationDrones.Local(tPos, th, BuildFxMath.ScanPoint(halfX, halfZ, y, t * (mode is BuilderMode.Build or BuilderMode.Assist or BuilderMode.None ? 1f : 0.45f), es));
                switch (mode)
                {
                    case BuilderMode.Reclaim:
                    {
                        DrawWorkBeam(from, hit, col, 0.045f * zs, t + es, fv);
                        int nb = Math.Max(2, motes / (6 * ne));
                        var mc = unitTarget ? UnitMatterCol : MatterCol;
                        float arc = 0.4f + 0.06f * Vector3.Distance(from, hit);
                        for (int b = 0; b < nb; b++)
                        {
                            float f = TpFrac(t * 0.6f + (float)b / nb + es);
                            var p = BuildFxMath.ReclaimBlob(hit, from, f, arc);
                            float s = (0.58f - 0.3f * f) * zs;
                            _proj.Billboard(p, s, 0, fv.CamRight, fv.CamUp, ToColor(mc with { W = 0.85f * MathF.Sin(MathF.PI * f) }), PShape.Glow, 0);
                        }
                        break;
                    }
                    case BuilderMode.Capture:
                    {
                        DrawWorkBeam(from, hit, col, 0.05f * zs, t + es, fv);
                        var d = hit - from;
                        for (int b = 0; b < 3; b++)
                        {
                            float f = TpFrac(t * 1.1f + b / 3f + es);
                            _proj.Billboard(from + d * f, 0.55f * zs, 0, fv.CamRight, fv.CamUp, ToColor(col with { W = 0.8f * MathF.Sin(MathF.PI * f) }), PShape.Glow, 0);
                        }
                        if (e == 0)
                        {
                            var (r, a) = BuildFxMath.CapturePulse(t + es, Math.Max(0f, v.WorkProgress));
                            float reach = MathF.Max(1f, MathF.Max(halfX, halfZ) * 2.4f);
                            _proj.Billboard(v.WorkPos, r * reach, 0, fv.CamRight, fv.CamUp, ToColor(col with { W = 0.7f * a }), PShape.Ring, 0);
                        }
                        break;
                    }
                    default:
                        if (cy)
                        {
                            int m = Math.Max(4, motes / ne);
                            float amp = 0.25f + 0.05f * Vector3.Distance(from, hit);
                            for (int b = 0; b < m; b++)
                            {
                                float f = TpFrac(t * 0.9f + (float)b / m + es);
                                var p = BuildFxMath.NanoMote(from, hit, f, t, es + b * 0.618f, amp);
                                _proj.Billboard(p, (0.14f + 0.08f * ((b & 3) == 0 ? 1 : 0)) * zs, 0, fv.CamRight, fv.CamUp,
                                    ToColor(Vector4.Lerp(col, Vector4.One, (b & 7) == 0 ? 0.5f : 0f) with { W = 0.9f * MathF.Sin(MathF.PI * f) }), PShape.Glow, 0);
                            }
                            _proj.Billboard(hit, 0.6f * zs, 0, fv.CamRight, fv.CamUp, ToColor(col with { W = 0.55f }), PShape.Glow, 0);
                        }
                        else DrawWorkBeam(from, hit, col, 0.06f * zs, t + es, fv);
                        break;
                }
                if (lights < BuildFxMath.MaxBuilderLights) { lights++; Lights.AddFrame(hit, 3.5f, new Vector3(col.X, col.Y, col.Z) * 1.2f); }
            }

            // A working factory: two amber build-bay lamps blinking out of phase.
            if (model is { Structure: true } && mode is BuilderMode.None or BuilderMode.Build && v.WorkProgress >= 0)
            {
                var size = bp.Visual.Size;
                for (int s = -1; s <= 1; s += 2)
                {
                    float blink = MathF.Max(0f, MathF.Sin(t * 6f + s * 1.5f + seed));
                    var lamp = StationDrones.Local(pos, h, new Vector3(s * 0.36f * size.X, 0.22f * size.Y, 0.47f * size.Z));
                    _proj.Billboard(lamp, 0.5f * zs, 0, fv.CamRight, fv.CamUp, ToColor(new Vector4(1f, 0.6f, 0.2f, 0.9f * blink)), PShape.Glow, 0);
                    if (lights < BuildFxMath.MaxBuilderLights && blink > 0.2f) { lights++; Lights.AddFrame(lamp, 5f, BayLamp * blink); }
                }
            }
        }
    }
}
