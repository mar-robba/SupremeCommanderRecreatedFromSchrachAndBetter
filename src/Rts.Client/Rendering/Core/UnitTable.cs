using System.Runtime.CompilerServices;
using Rts.Client.ShaderData;
using Rts.Gpu;

namespace Rts.Client.Rendering;

/// <summary>
/// The two tables of a <see cref="PoseTable"/> on the card. At a tick the new rows go over the older table and the two change places; both are sent only when
/// both are new: the first tick, a snapshot that was skipped, more slots, another game. A frame between two ticks sends nothing.
/// </summary>
public sealed class UnitTable(GpuDevice device) : IDisposable
{
    PoseTable? _from;
    int _writes, _slots, _room;

    public BufferHandle Before { get; private set; }
    public BufferHandle Now { get; private set; }

    /// <summary>What was sent since the start.</summary>
    public long BytesSent { get; private set; }

    /// <summary>After <see cref="PoseTable.Build"/>, before a pass asks for the two handles: they change with the tick.</summary>
    public void Update(PoseTable poses)
    {
        int slots = poses.Now.Length;
        if (slots == 0 && _room > 0 || ReferenceEquals(poses, _from) && poses.Writes == _writes) return;
        if (ReferenceEquals(poses, _from) && poses.Writes == _writes + 1 && slots == _slots) (Before, Now) = (Now, Before);
        else
        {
            if (slots > _room || _room == 0) // also before the first unit: what has no slot (ghosts, the gallery) is drawn by calls that name both tables
            {
                Free();
                _room = Math.Max(slots, 1);
                Before = device.CreateBuffer("units", "poses a", (long)_room * Unsafe.SizeOf<UnitRow>());
                Now = device.CreateBuffer("units", "poses b", (long)_room * Unsafe.SizeOf<UnitRow>());
            }
            Send(Before, poses.Before);
        }
        Send(Now, poses.Now);
        (_from, _writes, _slots) = (poses, poses.Writes, slots);
    }

    void Send(BufferHandle table, ReadOnlySpan<UnitRow> rows)
    {
        if (rows.IsEmpty) rows = new UnitRow[1]; // a pass may only read what was written
        device.Upload(table, 0, rows);
        BytesSent += (long)rows.Length * Unsafe.SizeOf<UnitRow>();
    }

    void Free()
    {
        if (_room == 0) return;
        device.Destroy(Before);
        device.Destroy(Now);
    }

    public void Dispose() => Free();
}
