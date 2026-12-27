using System.Numerics;
using Rts.Client.Rendering.Fx;
using Rts.Client.Rendering.Scene;
using Rts.Platform;

namespace Rts.Client.Rendering;

/// <summary>
/// The effects of the owner's laboratory in the particle pool (rendering.md "Effects of the laboratory"). A particle of theirs is an ordinary one
/// with <see cref="Particle.Lab"/> set: it moves by the same <see cref="Update"/>, but its size and colour come from the curves of its layer.
/// Books cover almost everything behind them, so they alone are drawn from the farthest to the nearest.
/// </summary>
public sealed partial class ParticleSystem
{
    private static readonly Vector3 NoArmy = Vector3.One;
    private FxDice _dice = new(0x2545F491);
    private float[] _bookFar = new float[256];
    private int[] _bookAt = new int[256];
    private int _books;

    /// <summary>Everything of an effect that happens at once: a muzzle, an impact, an explosion. <paramref name="along"/> = the way of the shot, length 1.</summary>
    public void Burst(int effect, Vector3 pos, Vector3 along, float size, Vector3? army = null, bool? ground = null)
    {
        FxLibrary library = FxLibrary.Current;
        FxEffect e = library.Effects[effect];
        Vector3 tint = army ?? NoArmy;
        size = Math.Clamp(size, e.MinSize, e.MaxSize);
        bool onGround = ground ?? pos.Y - GroundAt(pos) < 1.5f;
        for (int l = 0; l < e.Particles.Length; l++)
        {
            FxParticles layer = e.Particles[l];
            if (layer.NeedsGround && !onGround) continue;
            int n = layer.CountOf(size, _dice.Roll(), Lod);
            for (int i = 0; i < n; i++) Born(library.FirstLayer[effect] + l, layer, pos, along, size, tint);
        }
        foreach (FxLight light in e.Lights)
            Lights.Add(pos + new Vector3(0, light.Lift * size, 0), light.Radius * MathF.Pow(size, light.Grow), light.Color * Vector3.Lerp(Vector3.One, tint, light.Army), light.Life);
    }

    /// <summary>One particle of a layer: of a burst, of a shot's trail, of a beam's end.</summary>
    public void Born(int index, FxParticles layer, Vector3 pos, Vector3 along, float size, Vector3 army)
    {
        ref Particle p = ref Emit();
        layer.Birth(ref p, ref _dice, pos, along, size, army);
        p.Lab = index + 1;
        if (layer.Mode == PMode.Flat) p.Pos.Y = GroundAt(p.Pos) + (layer.Blend == PBlend.Decal ? 0.07f : 0.12f);
    }

    /// <summary>The laboratory's explosion or death of this size, where one is bound to it; false = the game's own recipe.</summary>
    private bool LabBurst(int effect, Vector3 pos, float size, bool ground)
    {
        if (effect < 0) return false;
        Burst(effect, pos, Vector3.UnitY, size, ground: ground);
        return true;
    }

    private void BuildLab(int at, FrameView fv)
    {
        ref Particle p = ref _p[at];
        FxParticles layer = FxLibrary.Current.Layers[p.Lab - 1];
        float t = p.Age / p.Life, size = p.Size0 * layer.SizeAt(t), speed = p.Mode == PMode.Streak ? p.Vel.Length() : 0;
        if (!fv.SphereVisible(p.Pos, size * MathF.Max(1, layer.Long) + speed * layer.Stretch)) return;
        if (layer.Book != null)
        {
            if (_books == _bookAt.Length) { Array.Resize(ref _bookAt, _books * 2); Array.Resize(ref _bookFar, _books * 2); }
            _bookFar[_books] = -Vector3.DistanceSquared(p.Pos, fv.CamPos);
            _bookAt[_books++] = at;
            return;
        }
        Colour col = LabColor(p, layer, t);
        EffectQuads list = p.Blend switch { PBlend.Additive => Additive, PBlend.Alpha => Alpha, _ => Decals };
        if (p.Mode == PMode.Flat) list.Flat(p.Pos, size, p.Rot, col, p.Shape, p.Seed);
        else if (p.Mode == PMode.Billboard) list.Billboard(p.Pos, size, p.Rot, fv.CamRight, fv.CamUp, col, p.Shape, p.Seed);
        else if (speed < 1e-3f) list.Billboard(p.Pos, size, 0, fv.CamRight, fv.CamUp, col, PShape.Glow, p.Seed);
        else list.Streak(p.Pos, p.Vel / speed, size * layer.Long + speed * layer.Stretch, size, fv.CamPos, col, p.Shape, p.Seed);
    }

    /// <summary>After all other rows of <see cref="Alpha"/>: the books, the farthest first.</summary>
    private void BuildBooks()
    {
        if (_books == 0) return;
        Array.Sort(_bookFar, _bookAt, 0, _books);
        var rows = (EffectRows)Alpha;
        for (int i = 0; i < _books; i++)
        {
            ref Particle p = ref _p[_bookAt[i]];
            FxParticles layer = FxLibrary.Current.Layers[p.Lab - 1];
            float t = p.Age / p.Life, size = p.Size0 * layer.SizeAt(t), page = layer.Pages.X + (layer.Pages.Y - layer.Pages.X) * t;
            Vector3 army = layer.HeatOfArmy ? new Vector3(p.C0.X, p.C0.Y, p.C0.Z) : default;
            // The colour of such a book is that of its smoke: the army's is for its heat.
            Colour col = layer.HeatOfArmy ? ColourOf(layer.ColorAt(t)) : LabColor(p, layer, t);
            if (p.Mode == PMode.Billboard) rows.Book(p.Pos, size, p.Rot, page, col, layer.BookRow, p.C0.W < 0, layer.Heat, army);
            else
            {
                float speed = p.Vel.Length(), length = size * layer.Long;
                Vector3 way = speed > 1e-3f ? p.Vel / speed : Vector3.UnitY;
                rows.BookAlong(p.Pos + way * (length / 2), way, length, size, page, col, layer.BookRow, p.C0.W < 0, layer.Heat);
            }
        }
        _books = 0;
    }

    private static Colour LabColor(in Particle p, FxParticles layer, float t)
    {
        Vector4 c = layer.ColorAt(t);
        return ColourOf(new Vector4(c.X * p.C0.X, c.Y * p.C0.Y, c.Z * p.C0.Z, c.W));
    }

    public static Colour ColourOf(Vector4 c)
    {
        c = Vector4.Clamp(c * 255f, Vector4.Zero, new Vector4(255f));
        return new Colour((byte)c.X, (byte)c.Y, (byte)c.Z, (byte)c.W);
    }
}
