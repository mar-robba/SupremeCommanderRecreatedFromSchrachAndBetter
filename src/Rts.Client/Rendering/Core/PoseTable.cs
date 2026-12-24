using System.Numerics;
using Rts.Client.ShaderData;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// (R3) How every unit stands at the last two snapshots: one <see cref="UnitRow"/> per sim slot for each, written once per tick with the
/// first half of <see cref="PoseRules"/>. A frame only mixes the two (<see cref="At"/>).
/// <list type="bullet">
/// <item>Index = the unit's slot. A slot without a unit in the current snapshot keeps an old row: ask only for units of that snapshot.</item>
/// <item>The two arrays change places; nothing is allocated once they have the size of the sim's slots.</item>
/// <item><see cref="Build"/> runs on a small pool of the client's own, and the calling thread (the main one) works and waits: whoever reads
/// after it reads a whole table, without a lock.</item>
/// <item>A unit without a row to come from (new, a slot used again, a teleport) has <see cref="UnitRow.NoPreviousPose"/>: all of it snaps.</item>
/// <item><see cref="UnitRow.TurretYaw"/> is a yaw of the map, not of the body: <see cref="PoseRules.Turret"/> brings it into the body's plane.</item>
/// </list>
/// </summary>
public sealed class PoseTable : IDisposable
{
    /// <summary>Threads beside the caller.</summary>
    public const int DefaultWorkers = 3;
    private const int ChunkSize = 512;

    /// <summary>The heading cannot be read back from a tilted rotation, and effects ask for it.</summary>
    private struct Heading { public float From, Turn; }

    private readonly BlueprintDb _db;
    private readonly Terrain? _terrain;
    private readonly PoseKind[] _kinds;
    private readonly ParPool _pool;
    private readonly ParBody _fill;
    private UnitRow[] _before = [], _now = [];
    private Heading[] _headings = [];

    // The snapshot _now was written from. Snapshots are pooled: the same object comes back with another tick.
    private SimSnapshot? _built;
    private int _builtTick;

    // The job of Fill.
    private SimSnapshot _cur = null!;
    private SimSnapshot? _prev;
    private bool _flightPitch;

    public PoseTable(BlueprintDb db, Terrain? terrain, int workers = DefaultWorkers)
    {
        _db = db;
        _terrain = terrain;
        _kinds = new PoseKind[db.Count];
        for (int i = 0; i < _kinds.Length; i++) _kinds[i] = PoseRules.KindOf(db[i]);
        Lists = new UnitLists(db);
        _pool = new ParPool(workers);
        _fill = new ParBody(Fill);
    }

    /// <summary>The units of the current snapshot by what a frame looks for.</summary>
    public UnitLists Lists { get; }

    /// <summary>The rows of the previous and of the current snapshot, by slot.</summary>
    public ReadOnlySpan<UnitRow> Before => _before;
    public ReadOnlySpan<UnitRow> Now => _now;

    /// <summary>How many times a tick's rows were written: one more = <see cref="Before"/> is the <see cref="Now"/> of before, two more = both are new.</summary>
    public int Writes { get; private set; }

    /// <summary>Writes the rows of <paramref name="cur"/>. Those of <paramref name="prev"/> are the ones of the last call, and are written
    /// again only when that call was for another snapshot (the first two of a game).</summary>
    public void Build(SimSnapshot cur, SimSnapshot? prev)
    {
        if (ReferenceEquals(cur, _built) && cur.Tick == _builtTick) return;
        int slots = Math.Max(cur.SlotToView.Length, prev?.SlotToView.Length ?? 0);
        if (_now.Length < slots)
        {
            Array.Resize(ref _now, slots);
            Array.Resize(ref _before, slots);
            Array.Resize(ref _headings, slots);
        }
        _flightPitch = UnitRenderer.AnimOn;
        if (prev != null && !(ReferenceEquals(prev, _built) && prev.Tick == _builtTick)) Write(prev, null);
        Write(cur, prev);
        _built = cur;
        _builtTick = cur.Tick;
    }

    private void Write(SimSnapshot cur, SimSnapshot? prev)
    {
        (_before, _now) = (_now, _before);
        Writes++;
        (_cur, _prev) = (cur, prev);
        int n = cur.UnitCount, chunks = (n + ChunkSize - 1) / ChunkSize;
        Lists.Begin(n);
        if (chunks < 2 || !_pool.TryRun(_fill, n, ChunkSize, chunks)) Fill(0, 0, n);
        Lists.Gather(n);
        (_cur, _prev) = (null!, null);
    }

    private void Fill(int chunk, int start, int end)
    {
        var (cur, prev) = (_cur, _prev);
        for (int k = start; k < end; k++)
        {
            ref readonly var v = ref cur.Units[k];
            int slot = v.Index;
            var bp = _db[v.Bp];
            var kind = _kinds[v.Bp];
            uint flags = UnitRow.NoPreviousPose;
            float turn = 0, pitch = 0, from = v.Heading, yaw = v.TurretHeading;
            int p = prev != null && (uint)slot < (uint)prev.SlotToView.Length ? prev.SlotToView[slot] : -1;
            bool known = p >= 0 && prev!.Units[p].Gen == v.Gen;
            Lists.Ask(k, in v, known ? prev!.Units[p].HealthFrac - v.HealthFrac : 0);
            if (known && !SnapshotInterpolator.Jumped(prev!.Units[p].Pos, v.Pos))
            {
                ref readonly var pv = ref prev.Units[p];
                flags = 0;
                from = pv.Heading;
                turn = DMath.AngleDiff(from, v.Heading);
                float last = _before[slot].TurretYaw;
                yaw = last + DMath.AngleDiff(last, v.TurretHeading);
                if (_flightPitch && kind == PoseKind.Air) pitch = PoseRules.FlightPitch(bp, pv.Pos, v.Pos);
            }
            _headings[slot] = new Heading { From = from, Turn = turn };
            _now[slot] = new UnitRow
            {
                Position = kind == PoseKind.Naval && _terrain != null && Rts.Sim.Naval.WalkingShips.IsWalkingShip(bp) ? OnItsLegs(v.Pos, bp.Visual.Size.Y) : v.Pos,
                Scale = 1,
                Rotation = PoseRules.Rotation(v.Heading, PoseRules.Up(kind, v.Pos, v.Heading, PoseRules.Bank(turn), pitch, _terrain)),
                TurretYaw = yaw,
                TurretPitch = bp.Weapons.Length > 0 ? cur.WeaponOf(k, 0).Pitch : 0,
                Damage = 1 - v.HealthFrac,
                Built = (v.Flags & UnitFlags.UnderConstruction) != 0 ? v.BuildFrac : 1,
                ModelAndArmy = (uint)v.Bp & 0xFFFF | (uint)v.Army << 16,
                Flags = flags,
            };
        }
    }

    /// <summary>Of a ship that walks ashore: what is drawn at its place (rings, bars, effects) rises with its hull.</summary>
    private Vector3 OnItsLegs(Vector3 at, float height) =>
        at with { Y = UnitRenderer.WalkingShipY(at.Y, _terrain!.GetHeight(at.X, at.Z), -UnitRenderer.WalkDraft * height, height) };

    /// <summary>What <see cref="UnitRow.ModelAndArmy"/> holds: the model is the blueprint's number.</summary>
    public static (int Bp, int Army) Who(in UnitRow row) => ((int)(row.ModelAndArmy & 0xFFFF), (int)(row.ModelAndArmy >> 16));

    /// <summary>The row of a unit at <paramref name="part"/> (0 to 1) of the tick, on the map (not from the camera).</summary>
    public UnitRow At(int slot, float part) => UnitRow.Between(new View { Part = part }, _before[slot], _now[slot]);

    /// <summary>Only the place of <see cref="At"/>.</summary>
    public Vector3 PlaceAt(int slot, float part) => UnitRow.PlaceBetween(new View { Part = part }, _before[slot], _now[slot]);

    public float HeadingAt(int slot, float part)
    {
        ref readonly var h = ref _headings[slot];
        return h.From + h.Turn * part;
    }

    public void Dispose() => _pool.Shutdown();
}
