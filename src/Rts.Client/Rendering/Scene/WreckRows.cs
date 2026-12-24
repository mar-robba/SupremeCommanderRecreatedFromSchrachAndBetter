using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Client.ShaderData;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// (VK7) A wreck as the shaders read it (wrecks.glsl): written when the wreck changes and never otherwise. How it lies, cools and sinks is a function of
/// the row and of the time: the part C# needs too is <see cref="At"/>, how it leans and where its turret lies only the shader knows.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public record struct WreckRow
{
    /// <summary>It lay there before anyone looked: cold, or on the ground of the sea.</summary>
    public const int LongAgo = -(1 << 30);
    /// <summary>On top of the model's number: how it lies. Deep: over water where it sinks out of sight.</summary>
    public const uint Structure = 1 << 16, Air = 1 << 17, Sub = 1 << 18, Rubble = 1 << 19, Deep = 1 << 20;

    public Vector3 Place;
    public float Heading;
    /// <summary>Four numbers from 0 to 1, 16 bits each.</summary>
    public uint Random12, Random34;
    /// <summary>The part of its mass that nobody has reclaimed.</summary>
    public float Left;
    /// <summary>The tick at which the player saw it first.</summary>
    public int Born;
    public uint Model;
    public float Height;
    /// <summary>Of its place on the map.</summary>
    public float Radius;
    public uint Unused;

    public readonly bool Is(uint flag) => (Model & flag) != 0;
    public readonly int Number => (int)(Model & 0xffff);
    public readonly float Random1 => (Random12 & 0xffff) / 65535f;
    public readonly float Random2 => (Random12 >> 16) / 65535f;

    private static uint Two(int id, int salt) => (uint)(PropRenderer.Hash(id, salt) * 65535) | (uint)(PropRenderer.Hash(id, salt + 1) * 65535) << 16;

    /// <param name="bp">Null: rubble, that of no unit.</param>
    public static WreckRow Of(in PropView p, UnitBlueprint? bp, int model, float height, float water, int born) => new()
    {
        Place = p.Pos, Heading = p.Heading, Random12 = Two(p.Id, 1), Random34 = Two(p.Id, 3), Born = born, Height = MathF.Max(0.3f, height), Radius = p.Radius,
        Left = p.MassMax > 0 ? Math.Clamp(p.Mass / p.MassMax, 0f, 1f) : 1f,
        Model = (uint)model | (bp == null ? Rubble : (bp.IsStructure ? Structure : PoseRules.IsAir(bp) ? Air : 0) | (bp.Movement.Layer == MotionLayer.Sub ? Sub : 0)
            | (water - p.Pos.Y >= PropRenderer.SinkMinDepth ? Deep : 0)),
    };

    public readonly float Age(int tick, float part) => MathF.Max(0, ((float)(tick - Born) + part) / 10);

    /// <summary>The same rule as PoseOf in wrecks.glsl: how much it glows, how far it has sunk (0 on land), and how much of it is still seen.</summary>
    public readonly (float Ember, float Sunk, float Visible) At(int tick, float part)
    {
        float age = Age(tick, part), ember = MathF.Pow(MathF.Max(0, 1 - age / PropRenderer.EmberSeconds), 1.5f);
        if (!Is(Deep)) return (ember, 0, 1);
        float sunk = Math.Clamp(age / Math.Clamp(5 + Height * 1.2f, 6f, 14f), 0f, 1f);
        return (ember * (1 - Math.Clamp(sunk / 0.3f, 0f, 1f)), sunk, 1 - Math.Clamp((sunk - 0.6f) / 0.4f, 0f, 1f));
    }
}

/// <summary>
/// (VK7) The wrecks the player knows, as numbered rows that follow the <see cref="SnapshotMirror"/>, without the card. The mirror holds only what the fog
/// of war lets the player know, in the state last seen: nothing here asks anyone else. A wreck keeps its row as long as it exists.
/// </summary>
/// <param name="models">The model of a number (<see cref="MeshPool"/>); <see cref="MeshPool.RubbleOf"/>: that of no blueprint.</param>
public sealed class WreckRows(BlueprintDb blueprints, WreckRows.ModelOf models, float width, float height, float water)
{
    public delegate ref readonly ModelRow ModelOf(int model);

    public const float Cell = PropRenderer.NatureCell;
    /// <summary>More changed rows than this are sent as one piece, from the first to the last.</summary>
    public const int MaxPieces = 64;
    /// <summary>Of <see cref="_gone"/>: nothing of the wreck is seen, so it is in no list.</summary>
    private const byte Hidden = 255;

    private readonly int _wide = Math.Max(1, (int)MathF.Ceiling(width / Cell)), _high = Math.Max(1, (int)MathF.Ceiling(height / Cell));
    private readonly Dictionary<int, int> _rowOf = new();
    private readonly Stack<int> _free = new();
    private readonly List<int> _changed = new(), _young = new();
    private readonly Dictionary<int, Held> _cells = new(); // only those that ever held a wreck, by z * wide + x
    private readonly List<int> _cellList = new();
    private WreckRow[] _rows = new WreckRow[64];
    private Beside[] _beside = new Beside[64];
    private int _end, _stamp, _version, _tick, _view;
    private SnapshotMirror? _mirror;

    /// <summary>The wrecks of a cell, and a box around what they fill.</summary>
    private sealed class Held { public readonly List<int> Rows = new(); public float Low = float.MaxValue, Top = float.MinValue, Reach; }

    /// <summary>What the processor knows of a row.</summary>
    private struct Beside
    {
        public int Id, Bp, Cell, Seen;
        public Vector4 Sphere;
        public byte Gone, Level;
        public bool Young, Changed;
    }

    public int Count => _rowOf.Count;
    public ReadOnlySpan<WreckRow> Rows => _rows.AsSpan(0, _end);
    public int Room => _rows.Length;
    /// <summary>The rows the last <see cref="Follow"/> wrote with something else in them, in order.</summary>
    public IReadOnlyList<int> Changed => _changed;
    /// <summary>The rows younger than <see cref="PropRenderer.EmberSeconds"/>, as <see cref="Settle"/> left them.</summary>
    public IReadOnlyList<int> Young => _young;
    public int RowOf(int id) => _rowOf.GetValueOrDefault(id, -1);
    public bool IsHidden(int row) => _beside[row].Gone == Hidden;
    /// <summary>A wreck has this row now; one that is gone leaves its row empty, and that is not in <see cref="Changed"/>.</summary>
    public bool IsHeld(int row) => _beside[row].Cell >= 0;
    /// <summary>Another number whenever a wreck came, changed or went.</summary>
    public int Changes { get; private set; }

    /// <summary>Takes over what the mirror learned since the last call. A wreck that comes with a delta appears now; one that a loaded game, or a replay that
    /// jumped, already has lay there before; so does what is seen because the eyes are those of another player (<see cref="SnapshotMirror.ViewArmy"/>).</summary>
    public void Follow(SnapshotMirror mirror, int tick)
    {
        _changed.Clear();
        bool same = ReferenceEquals(mirror, _mirror), jumped = !same || tick < _tick || tick > _tick + 50 || mirror.ViewArmy != _view;
        (_tick, _view) = (tick, mirror.ViewArmy);
        if (same && mirror.PropVersion == _version) return;
        bool step = same && mirror.PropVersion == _version + 1 && !mirror.PropsReplaced;
        (_mirror, _version) = (mirror, mirror.PropVersion);
        Changes++;
        if (step)
            for (int k = 0; k < mirror.ChangedId.Count; k++)
            {
                if (mirror.ChangedKind[k] != PropKind.Wreck) continue;
                int id = mirror.ChangedId[k], at = mirror.IndexOf(id);
                if (at >= 0) Put(mirror.Props[at], tick);
                else if (_rowOf.TryGetValue(id, out int gone)) Remove(gone);
            }
        else
        {
            _stamp++;
            foreach (ref readonly PropView p in mirror.Props)
            {
                if (p.Kind != PropKind.Wreck) continue;
                int row = Put(p, jumped ? WreckRow.LongAgo : tick); // first: it may give _beside more room
                _beside[row].Seen = _stamp;
                if (jumped) Wake(row); // of a ship that had sunk, the time may be back at where it sinks
            }
            for (int row = 0; row < _end; row++)
                if (_beside[row].Cell >= 0 && _beside[row].Seen != _stamp) Remove(row);
        }
        _changed.Sort();
        foreach (int row in _changed) _beside[row].Changed = false;
    }

    private int Put(in PropView p, int born)
    {
        bool known = _rowOf.TryGetValue(p.Id, out int row);
        if (!known)
        {
            if (!_free.TryPop(out row)) row = _end++;
            if (row == _rows.Length) { Array.Resize(ref _rows, row * 2); Array.Resize(ref _beside, row * 2); }
            _rowOf[p.Id] = row;
        }
        else if (_rows[row].Born is var before && before <= _tick) born = before; // else a replay jumped back to before it was seen
        UnitBlueprint? bp = (uint)p.Bp < (uint)blueprints.Count ? blueprints[p.Bp] : null;
        int number = bp == null ? MeshPool.RubbleOf(blueprints) : p.Bp;
        ref readonly ModelRow model = ref models(number);
        WreckRow made = WreckRow.Of(p, bp, number, model.MaxY - model.MinY, water, born);
        ref Beside beside = ref _beside[row];
        if (known && _rows[row] == made) return row;
        if (!beside.Changed) { beside.Changed = true; _changed.Add(row); }
        _rows[row] = made;
        if (known) LetGo(row);
        // Hidden until Settle has asked: the unit's death sequence begins after the snapshot is taken over.
        else (beside.Id, beside.Level, beside.Gone) = (p.Id, 0, Hidden);
        beside.Bp = p.Bp;
        Wake(row);

        // Around the model however it leans, with a turret beside it, from where it floats down to where it lies.
        float reach = (model.Middle.Length() + model.Radius * 1.65f) * (bp == null ? MathF.Max(0.6f, p.Radius) : 1);
        float top = made.Is(WreckRow.Deep) ? water : p.Pos.Y, low = p.Pos.Y - made.Height;
        beside.Sphere = new Vector4(p.Pos.X, (top + low) / 2, p.Pos.Z, (top - low) / 2 + reach);
        int cell = Math.Clamp((int)(p.Pos.Z / Cell), 0, _high - 1) * _wide + Math.Clamp((int)(p.Pos.X / Cell), 0, _wide - 1);
        if (!_cells.TryGetValue(cell, out Held? held)) { _cells[cell] = held = new Held(); _cellList.Add(cell); }
        beside.Cell = cell;
        held.Rows.Add(row);
        (held.Low, held.Top, held.Reach) = (MathF.Min(held.Low, low), MathF.Max(held.Top, top), MathF.Max(held.Reach, reach));
        return row;
    }

    /// <summary>The next <see cref="Settle"/> looks at it again.</summary>
    private void Wake(int row)
    {
        if (_beside[row].Young) return;
        _beside[row].Young = true;
        _young.Add(row);
    }

    private void LetGo(int row)
    {
        List<int> rows = _cells[_beside[row].Cell].Rows;
        rows[rows.IndexOf(row)] = rows[^1];
        rows.RemoveAt(rows.Count - 1);
    }

    private void Remove(int row)
    {
        LetGo(row);
        _rowOf.Remove(_beside[row].Id);
        _beside[row].Cell = -1;
        if (_beside[row].Young) { _young.Remove(row); _beside[row].Young = false; }
        _free.Push(row);
    }

    /// <summary>Once a frame, after the death sequences have moved on: how much of the young wrecks is seen. Who is no longer young leaves the list.</summary>
    /// <param name="visible">Id, blueprint and place: the part that the death sequence of its unit shows (<see cref="DeathAnimator.WreckVisibility"/>). Null: all.</param>
    public void Settle(int tick, float part, Func<int, int, Vector3, float>? visible)
    {
        for (int i = _young.Count - 1; i >= 0; i--)
        {
            int row = _young[i];
            ref Beside beside = ref _beside[row];
            ref readonly WreckRow wreck = ref _rows[row];
            float age = wreck.Age(tick, part), shown = visible != null && age <= DeathAnim.MaxDuration ? visible(beside.Id, beside.Bp, wreck.Place) : 1;
            // What fades because it sinks the shader knows by itself: here only whether anything is left.
            beside.Gone = shown * wreck.At(tick, part).Visible <= 0.01f ? Hidden : (byte)Math.Min(254, (1 - shown) * 255);
            if (age < PropRenderer.EmberSeconds) continue;
            beside.Young = false;
            _young[i] = _young[^1];
            _young.RemoveAt(_young.Count - 1);
        }
    }

    /// <summary>The wrecks between some planes, by model and level (<paramref name="into"/>: <see cref="UnitDraws"/>); an entry is a row with how much of it is
    /// gone in the upper 8 bits.</summary>
    /// <param name="pixels">Of one map unit at distance 1, for the level.</param>
    /// <param name="texel">Of the shadow map, map units: a level may be as coarse as that. 0: the picture.</param>
    public void Choose(in View view, ReadOnlySpan<Vector4> planes, float pixels, float texel, bool far, UnitDraws into)
    {
        into.Begin(Count, MeshPool.CountOf(blueprints));
        foreach (int cell in _cellList)
        {
            Held held = _cells[cell];
            if (held.Rows.Count == 0) continue;
            float tall = (held.Top - held.Low) / 2;
            var middle = new Vector3((cell % _wide + 0.5f) * Cell, held.Low + tall, (cell / _wide + 0.5f) * Cell);
            if (!Within(planes, view.FromCamera(middle), MathF.Sqrt(Cell * Cell / 2 + tall * tall) + held.Reach)) continue;
            foreach (int row in held.Rows)
            {
                ref Beside beside = ref _beside[row];
                if (beside.Gone == Hidden) continue;
                Vector3 place = view.FromCamera(new(beside.Sphere.X, beside.Sphere.Y, beside.Sphere.Z));
                if (!Within(planes, place, beside.Sphere.W)) continue;
                int number = _rows[row].Number;
                ref readonly ModelRow model = ref models(number);
                beside.Level = far ? (byte)UnitSelection.LevelAt(model, beside.Level, place.Length(), pixels) : (byte)0;
                into.Add((uint)row | (uint)beside.Gone << 24, number, far && texel > 0 ? Math.Max(beside.Level, UnitSelection.LevelFor(model, texel)) : beside.Level, UnitWay.Near);
            }
        }
    }

    private static bool Within(ReadOnlySpan<Vector4> planes, Vector3 place, float radius)
    {
        foreach (ref readonly Vector4 plane in planes)
            if (Vector4.Dot(plane, new Vector4(place, 1)) < -radius) return false;
        return true;
    }
}
