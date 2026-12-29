using System.Numerics;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Sim.Map;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>How a unit of the snapshot is drawn: <see cref="Solid"/> by <see cref="UnitPass"/>, each of the others in a way of its own.</summary>
public enum UnitLook { Solid, Building, WarpingIn, Submerged, Cloaked, Cad }

/// <summary>The ways to draw a unit of a list, each with pipelines of its own. The groups of a list stand in this order.</summary>
public enum UnitWay : byte
{
    Near,
    /// <summary>Small in the picture (<see cref="UnitSelection.SmallPixel"/>).</summary>
    Small,
    /// <summary>Burning away (<see cref="UnitRow.BurnsAway"/>), solid where it is still there. The last of those that throw a shadow.</summary>
    Burning,
    /// <summary>Under construction or arriving: solid up to <see cref="UnitRow.Built"/>, a hologram above.</summary>
    Rising,
    /// <summary>Not solid at all: a shimmer over the picture. Also the glow of who stands deep under water (<see cref="UnitSelection.Deep"/>).</summary>
    Cloaked,
}

/// <summary>
/// Who is in view, on one thread. Once a tick <see cref="Update"/> puts a sphere around each solid unit that holds it from this tick to the next, side by
/// side; a frame then sets the level of detail of each (<see cref="SetLevels"/>, from the camera) and asks for as many lists as it has passes
/// (<see cref="Select"/>). The sun's list has only who throws a shadow into the picture, on a coarser level than the camera's where the shadow map cannot
/// show the difference.
/// </summary>
public sealed class UnitSelection(MeshPool pool, Terrain? terrain)
{
    /// <summary>Under this height below the water a unit is seen through it.</summary>
    const float Depth = 0.5f;

    /// <summary>In <c>_drawn</c>: its parts move, and its row of the frame is written when the first list asks (<see cref="Bones"/>).</summary>
    const uint Moving = uint.MaxValue;

    /// <summary>The most the shader moves a model beside its pose (<c>Stand</c>): the bob of ships and aircraft, and the tilt of a ship, radians.</summary>
    const float Bob = 0.08f, Tilt = 0.037f;

    Vector4[] _spheres = []; // on the map, and the radius
    uint[] _slots = [];
    ushort[] _models = [];
    UnitWay[] _ways = [];
    uint[] _drawn = [];      // what a list gets of each: the slot, a row of the frame, or Moving
    byte[] _levels = [];     // by slot: a unit keeps its level from frame to frame
    byte[] _frameLevels = [];
    int _all;                // the units of the tick, then the rows of the frame's own table
    readonly float _lowest = terrain == null ? 0 : terrain.Heights.Min(); // no shadow falls below it
    readonly List<(int Slot, UnitLook Look)> _special = [];
    PoseTable? _from;
    int _writes, _changes;

    /// <summary>The units of the tick that this class puts into lists: all but those that warp in (a row of the frame's table).</summary>
    public int Count { get; private set; }

    /// <summary>Found once a tick for <see cref="SpecialUnits"/>, as sim slots: who warps in, so that no list has it until the next tick, whenever its sequence
    /// begins or ends; and who stands <see cref="Deep"/> (Submerged), which is in the lists too.</summary>
    public List<(int Slot, UnitLook Look)> Special => _special;

    /// <summary>Whether the unit of this slot and generation is still a hologram that warps in (<c>DeathAnimator.WarpFrac</c>). Null: none is.</summary>
    public Func<int, int, bool>? WarpsIn { get; set; }

    /// <summary>Writes the moving parts of the units near the camera; null: all are rigid.</summary>
    public UnitBones? Bones { get; set; }

    /// <summary>The one place that says which units are not solid. Moving parts are not a case (<see cref="Bones"/>).</summary>
    public UnitLook LookOf(in UnitView unit)
    {
        var blueprint = pool.Blueprints[unit.Bp];
        if ((unit.Flags & UnitFlags.UnderConstruction) != 0) return UnitLook.Building;
        if (WarpsIn != null && WarpsIn(unit.Index, unit.Gen)) return UnitLook.WarpingIn;
        if (terrain != null && unit.Pos.Y < terrain.WaterLevel - Depth && !blueprint.IsStructure && !PoseRules.IsAir(blueprint)) return UnitLook.Submerged;
        if ((unit.Status & UnitStatus.Cloaked) != 0) return UnitLook.Cloaked;
        if (Bones?.Joints.Of(unit.Bp) != null) return UnitLook.Cad;
        return UnitLook.Solid;
    }

    /// <summary>How much a submerged unit needs a light of its own, 0 to 1: from about six map units down the water hides the solid one.</summary>
    public float Deep(in UnitView unit) =>
        terrain == null || unit.Pos.Y > terrain.WaterLevel - 3 || LookOf(unit) != UnitLook.Submerged ? 0 : MathF.Min((terrain.WaterLevel - 3 - unit.Pos.Y) / 4, 1);

    /// <summary>After <see cref="PoseTable.Build"/> for <paramref name="cur"/>, before a pass is declared: it brings models into the pool.</summary>
    public void Update(PoseTable poses, SimSnapshot cur)
    {
        int changes = Bones?.Joints.Changes ?? 0;
        if (ReferenceEquals(poses, _from) && poses.Writes == _writes && changes == _changes) return;
        (_from, _writes, _changes) = (poses, poses.Writes, changes);
        Room(cur.UnitCount);
        if (_levels.Length < poses.Now.Length) Array.Resize(ref _levels, poses.Now.Length);
        Count = 0;
        _special.Clear();
        Bones?.Hovering.Clear();
        for (int k = 0; k < cur.UnitCount; k++)
        {
            ref readonly UnitView unit = ref cur.Units[k];
            UnitLook look = LookOf(unit);
            if (look == UnitLook.WarpingIn || look == UnitLook.Submerged && Deep(unit) > 0) _special.Add((unit.Index, look));
            if (look == UnitLook.WarpingIn) continue;
            int model = unit.Bp;
            if (Bones?.Joints.Of(unit.Bp) is { } jointed)
            {
                if (look == UnitLook.Building) Bones.Animator.SeenBuilding(unit.Index, unit.Gen); // its clip for the moment it is finished
                if (look == UnitLook.Cad) model = jointed.Number;
                if (look == UnitLook.Cad && jointed.Mesh.Jets.Count > 0) Bones.Hovering.Add(unit.Index);
            }
            _ways[Count] = look switch { UnitLook.Building => UnitWay.Rising, UnitLook.Cloaked => UnitWay.Cloaked, _ => UnitWay.Near };
            _spheres[Count] = Around(pool[model], poses.Before[unit.Index], poses.Now[unit.Index]);
            _slots[Count] = (uint)unit.Index;
            _models[Count++] = (ushort)model;
        }
        _all = Count;
    }

    void Room(int most)
    {
        if (_spheres.Length >= most) return;
        most = Math.Max(most, _spheres.Length * 2);
        Array.Resize(ref _spheres, most);
        Array.Resize(ref _slots, most);
        Array.Resize(ref _drawn, most);
        Array.Resize(ref _models, most);
        Array.Resize(ref _ways, most);
    }

    /// <summary>Once a frame, before <see cref="SetLevels"/>: the rows of the frame's own table are chosen and cast shadows as the units do.</summary>
    public void Take(FrameUnits frame)
    {
        Room(_all = Count + frame.Count);
        if (_frameLevels.Length < frame.Count) Array.Resize(ref _frameLevels, Math.Max(frame.Count, _frameLevels.Length * 2));
        for (int k = 0; k < frame.Count; k++)
        {
            ref readonly UnitRow row = ref frame.Rows[k];
            int model = (int)(row.ModelAndArmy & 0xFFFF);
            (_spheres[Count + k], _slots[Count + k], _models[Count + k]) = (Around(pool[model], row, row), UnitEntry.FrameRow | (uint)k, (ushort)model);
            _ways[Count + k] = (row.Flags & UnitRow.BurnsAway) != 0 ? UnitWay.Burning : (row.Flags & UnitRow.Drowned) != 0 ? UnitWay.Cloaked : row.Built < 1 ? UnitWay.Rising : UnitWay.Near;
        }
    }

    /// <summary>A row of the frame has the level of the row that stood there in the frame before: mostly the same thing.</summary>
    ref byte LevelOf(uint entry) => ref (entry & UnitEntry.FrameRow) == 0 ? ref _levels[entry] : ref _frameLevels[entry & ~UnitEntry.FrameRow];

    /// <summary>The model moves on a line and turns on an arc: half of what each does in the tick is the farthest it is from the middle.</summary>
    internal static Vector4 Around(in ModelRow model, in UnitRow before, in UnitRow now)
    {
        ref readonly UnitRow from = ref (now.Flags & UnitRow.NoPreviousPose) != 0 ? ref now : ref before;
        Vector3 a = from.Placed(model.Middle), b = now.Placed(model.Middle), moved = now.Position - from.Position;
        float travel = (moved.Length() + (b - a - moved).Length()) / 2, scale = Math.Max(from.Scale, now.Scale);
        return new Vector4((a + b) / 2, (model.Radius + model.Slack + Tilt * model.Middle.Length()) * scale + travel + Bob);
    }

    /// <summary>The coarsest level whose error is under a pixel, with a band so that a unit at the border does not flicker.</summary>
    /// <param name="was">The level of the frame before.</param>
    /// <param name="pixels">Of one map unit at distance 1 (<see cref="UnitLod.PixelsAtUnitDistance"/>).</param>
    public static int LevelAt(in ModelRow model, int was, float distance, float pixels)
    {
        int level = (int)model.LevelCount - 1;
        while (level > 0 && !UnitLod.UseLod(was >= level, UnitLod.ProjectedRadius(model.Levels[level].Error, distance, pixels), 1)) level--;
        return level;
    }

    /// <summary>The coarsest level whose error is under one texel of a shadow map. It hangs on the model alone, and the texel changes in steps
    /// (<see cref="SunShadowFit"/>): it needs no band. The bias of sun.glsl, larger than a texel, keeps such a shadow off the finer model on the screen.</summary>
    /// <param name="texel">In map units.</param>
    public static int LevelFor(in ModelRow model, float texel)
    {
        int level = (int)model.LevelCount - 1;
        while (level > 0 && model.Levels[level].Error >= texel) level--;
        return level;
    }

    /// <summary>Map units: where a pixel shows as much or more, a unit is small. From there on units-lit.glsl leaves out bevels, rivets and dirt ("fine"), so
    /// that both ways to draw a unit look the same there; the far levels, which have none of them, are always small. Only a test changes it.</summary>
    public float SmallPixel { get; set; } = 0.1f;

    /// <summary>Once a frame, before the lists: the level of every unit, in view or not (the shadow of one that is not may be).</summary>
    /// <param name="far">False: everyone has the full model (<c>--unit-lod off</c>, the setting "Unit LOD").</param>
    public void SetLevels(in View view, float pixels, bool far = true)
    {
        // How large a pixel is hangs on the depth along the view (w on the screen), not on the distance: that is up to 1.3 times as long at the edge of the picture.
        var deep = new Vector4(view.ToScreen.M14, view.ToScreen.M24, view.ToScreen.M34, view.ToScreen.M44);
        for (int i = 0; i < _all; i++)
        {
            Vector4 sphere = _spheres[i];
            ref byte level = ref LevelOf(_slots[i]);
            Vector3 middle = view.FromCamera(new(sphere.X, sphere.Y, sphere.Z));
            level = !far ? (byte)0 : (byte)LevelAt(pool[_models[i]], level, middle.Length(), pixels);
            // A jointed model is drawn from its bones on every level.
            _drawn[i] = (level == 0 || _models[i] >= pool.FirstJointed) && i < Count && (_ways[i] is UnitWay.Near or UnitWay.Small or UnitWay.Cloaked) && Bones != null && Bones.Moves(_models[i], middle.LengthSquared()) ? Moving : _slots[i];
            if (_ways[i] <= UnitWay.Small) _ways[i] = level > 0 || Vector4.Dot(deep, new(middle, 1)) - sphere.W >= SmallPixel * pixels ? UnitWay.Small : UnitWay.Near;
        }
    }

    uint Drawn(int i) => _drawn[i] != Moving ? _drawn[i] : _drawn[i] = Bones!.Take((int)_slots[i], _models[i]);

    /// <summary>The units whose sphere touches the picture, by model and level. The groups stand in the order of <see cref="UnitWay"/>.</summary>
    public void Select(in View view, UnitDraws into)
    {
        Span<Vector4> planes = stackalloc Vector4[6];
        planes = planes[..Planes(view.ToScreen, planes)];
        into.Begin(_all, pool.Count);
        for (int i = 0; i < _all; i++)
        {
            Vector4 sphere = _spheres[i];
            var middle = new Vector4(view.FromCamera(new(sphere.X, sphere.Y, sphere.Z)), 1);
            bool seen = true;
            foreach (ref readonly Vector4 plane in planes) seen &= Vector4.Dot(plane, middle) >= -sphere.W;
            if (!seen) continue;
            int level = LevelOf(_slots[i]);
            if (i < Count && _models[i] >= pool.FirstJointed) UnitRenderer.CadTriangles += pool[_models[i]].Levels[level].IndexCount / 3;
            into.Add(Drawn(i), _models[i], level, _ways[i]);
        }
        into.End(pool);
    }

    /// <summary>The units in the shadow map whose shadow touches the picture, in it themselves or not: the way of the sphere away from the sun, down to
    /// the lowest ground.</summary>
    /// <param name="far">False: the camera's levels, whatever the shadow map shows.</param>
    public void SelectCasters(in View view, in Sun sun, UnitDraws into, bool far = true)
    {
        Span<Vector4> map = stackalloc Vector4[6], picture = stackalloc Vector4[6];
        map = map[..Planes(sun.ToShadow, map)];
        picture = picture[..Planes(view.ToScreen, picture)];
        var toSun = new Vector3(sun.Direction.X, sun.Direction.Y, sun.Direction.Z);
        Span<float> nearer = stackalloc float[picture.Length]; // to the inside of each plane, for every map unit the shadow goes down
        for (int p = 0; p < picture.Length; p++)
            nearer[p] = MathF.Max(0, -Vector3.Dot(new(picture[p].X, picture[p].Y, picture[p].Z), toSun)) / MathF.Max(toSun.Y, 0.05f);
        into.Begin(_all, pool.Count);
        for (int i = 0; i < _all; i++)
        {
            if (_ways[i] > UnitWay.Burning) continue;
            Vector4 sphere = _spheres[i];
            var middle = new Vector4(view.FromCamera(new(sphere.X, sphere.Y, sphere.Z)), 1);
            float down = MathF.Max(0, sphere.Y + sphere.W - _lowest);
            bool casts = true;
            foreach (ref readonly Vector4 plane in map) casts &= Vector4.Dot(plane, middle) >= -sphere.W;
            for (int p = 0; p < picture.Length; p++) casts &= Vector4.Dot(picture[p], middle) + nearer[p] * down >= -sphere.W;
            if (!casts) continue;
            int level = LevelOf(_slots[i]);
            into.Add(Drawn(i), _models[i], far ? Math.Max(level, LevelFor(pool[_models[i]], sun.Direction.W)) : level, _ways[i] == UnitWay.Burning ? UnitWay.Burning : UnitWay.Near);
        }
        into.End(pool);
    }

    /// <summary>The sides of what a matrix shows, inside positive. A camera without a far plane has five: its sixth has no direction.</summary>
    internal static int Planes(in Matrix4x4 m, Span<Vector4> planes)
    {
        Vector4 x = new(m.M11, m.M21, m.M31, m.M41), y = new(m.M12, m.M22, m.M32, m.M42), z = new(m.M13, m.M23, m.M33, m.M43), w = new(m.M14, m.M24, m.M34, m.M44);
        int count = 0;
        foreach (Vector4 side in (ReadOnlySpan<Vector4>)[w + x, w - x, w + y, w - y, w - z, z])
        {
            float length = new Vector3(side.X, side.Y, side.Z).Length();
            if (length > 1e-9f) planes[count++] = side / length;
        }
        return count;
    }
}

/// <summary>What one pass draws of the units: their numbers, those of a model and level together, and one draw for each such group.</summary>
public sealed class UnitDraws
{
    uint[] _found = [], _entries = [];
    int[] _groupOf = [], _next = [];
    int _each; // the groups that there can be of one way
    readonly int[] _ends = new int[Ways];
    IndexedDraw[] _draws = [];

    /// <summary>How many units and how many groups of them.</summary>
    public int Units { get; private set; }
    public int Groups { get; private set; }

    public const int Ways = (int)UnitWay.Cloaked + 1;

    /// <summary>The groups that are drawn in this way.</summary>
    public (int From, int To) Of(UnitWay way) => (way == 0 ? 0 : _ends[(int)way - 1], _ends[(int)way]);
    public int Large => _ends[0];

    /// <summary>The list the shader reads with the instance's number (<see cref="UnitEntry"/>).</summary>
    public ReadOnlySpan<uint> Entries => _entries.AsSpan(0, Units);
    public ReadOnlySpan<IndexedDraw> Draws => _draws.AsSpan(0, Groups);

    /// <summary>What was added, in that order, before <see cref="End"/>.</summary>
    public ReadOnlySpan<uint> Found => _found.AsSpan(0, Units);

    internal void Begin(int most, int models)
    {
        (Units, _each) = (0, models * ModelRow.MaxLevels);
        if (_found.Length >= most) return;
        most = Math.Max(most, _found.Length * 2); // an army that grows does not allocate at every new unit
        (_found, _entries, _groupOf) = (new uint[most], new uint[most], new int[most]);
    }

    internal void Add(uint entry, int model, int level, UnitWay way)
    {
        _groupOf[Units] = (int)way * _each + model * ModelRow.MaxLevels + level;
        _found[Units++] = entry;
    }

    internal void End(MeshPool pool)
    {
        int groups = Ways * _each;
        if (_next.Length < groups) (_next, _draws) = (new int[groups], new IndexedDraw[groups]);
        Array.Clear(_next);
        for (int i = 0; i < Units; i++) _next[_groupOf[i]]++;
        Groups = 0;
        int first = 0;
        for (int group = 0; group < groups; group++)
        {
            if (group % _each == 0) _ends.AsSpan(group / _each).Fill(Groups);
            int count = _next[group];
            if (count == 0) continue;
            LevelRow level = pool[group % _each / ModelRow.MaxLevels].Levels[group % ModelRow.MaxLevels];
            _draws[Groups++] = new IndexedDraw { Indices = level.IndexCount, Instances = (uint)count, FirstIndex = level.FirstIndex, FirstVertex = (int)level.FirstVertex, FirstInstance = (uint)first };
            _ends[group / _each] = Groups;
            _next[group] = first;
            first += count;
        }
        for (int i = 0; i < Units; i++) _entries[_next[_groupOf[i]]++] = _found[i];
    }
}
