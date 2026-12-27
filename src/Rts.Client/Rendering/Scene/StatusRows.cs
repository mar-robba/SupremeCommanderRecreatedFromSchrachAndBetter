using System.Numerics;
using Rts.Platform;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering.Scene;

/// <summary>
/// (R5) What the status of a unit adds round it on Vulkan, as rows of the effects: lightning over who is stunned, the violet edge of a stealth field on the ground.
/// The rules (who gets what, the shape of a bolt) are <see cref="StatusFx"/>. The snapshot names fields only of one's own army and of allies, stun of everybody.
/// </summary>
public static class StatusRows
{
    static readonly Colour Lightning = new(70, 130, 255, 255), Violet = new(175, 95, 255, 255);

    /// <summary>The bright line of a field stands this far inside the edge of its net (effects.frag, <c>Field</c>).</summary>
    public const float Outside = 0.35f;
    const float Lift = 0.35f;
    const int FieldCells = 32;

    /// <summary>After the effects of the frame: <paramref name="cover"/> and <paramref name="light"/> hold them already.</summary>
    public static void Collect(EffectRows cover, EffectRows light, PoseTable poses, SimSnapshot cur, float alpha, BlueprintDb blueprints, FrameView view)
    {
        float fade = UnitRenderer.UnitMeshFade(Atmosphere.CameraDistance);
        if (fade <= 0.001f) return;
        foreach (int slot in poses.Lists[UnitList.Status])
        {
            ref readonly UnitView unit = ref cur.At(slot);
            StatusVisual shows = StatusFx.VisualsFor(unit.Status, (unit.Flags & UnitFlags.UnderConstruction) != 0);
            if ((shows & (StatusVisual.Field | StatusVisual.Stun)) == 0) continue;
            UnitBlueprint blueprint = blueprints[unit.Bp];
            Vector3 place = poses.PlaceAt(unit.Index, alpha);
            float reach = StatusFx.FieldRadius(blueprint, unit.Status);
            if (reach > 0 && view.SphereVisible(place, reach)) Field(cover, place, reach, Atmosphere.Time, fade);
            if ((shows & StatusVisual.Stun) == 0) continue;
            Vector3 size = blueprint.Visual.Size, middle = place + new Vector3(0, size.Y / 2, 0);
            float radius = MathF.Max(0.5f, size.Length() * 0.375f); // three quarters of half the diagonal
            if (view.SphereVisible(middle, radius * 1.5f)) Bolts(light, unit.Index, middle, radius, Atmosphere.Time, fade, view.CamPos);
        }
    }

    /// <summary>Crooked bolts over a ball, of other shapes 14 times a second.</summary>
    public static void Bolts(EffectRows light, int slot, Vector3 middle, float radius, float time, float fade, Vector3 camera)
    {
        float width = Math.Clamp(radius * 0.45f, 0.35f, 1.6f);
        int bucket = StatusFx.TimeBucket(time);
        Span<Vector3> points = stackalloc Vector3[StatusFx.BoltPoints];
        for (int bolt = 0; bolt < StatusFx.BoltsPerUnit; bolt++)
        {
            uint seed = StatusFx.FlickerSeed(slot, bucket, bolt);
            if (!StatusFx.BoltVisible(seed, bolt)) continue;
            Colour color = Lightning with { A = (byte)(255 * StatusFx.BoltIntensity(seed) * fade) };
            StatusFx.Bolt(seed, middle, radius, points);
            for (int i = 0; i + 1 < points.Length; i++)
            {
                Vector3 way = points[i + 1] - points[i];
                float length = way.Length();
                if (length < 1e-4f) continue;
                way /= length;
                float laps = width * 0.08f; // over the next piece, so that a bend has no gap
                light.Streak(points[i + 1] + way * laps, way, length + 2 * laps, width, camera, color, PShape.Spark, (seed & 1023) + i * 7);
            }
        }
    }

    /// <summary>A soft fill that rises to a bright line at <paramref name="reach"/>, on the ground and on the water.</summary>
    public static void Field(EffectRows cover, Vector3 middle, float reach, float time, float fade) =>
        cover.Net(middle, reach + Outside, FieldCells, Lift, Violet with { A = (byte)(150 * (0.85f + 0.15f * MathF.Sin(time * 2.2f)) * fade) }, PShape.Field, 0);
}
