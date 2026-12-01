using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Snapshot;

namespace Rts.Client.Input;

/// <summary>(V11) Follow the selected units (key <see cref="Hotkeys.FollowUnit"/>, again = stop): the units picked
/// when the key was pressed are kept; each frame the camera's follow point is their centroid in the latest snapshot
/// (hard rule 3). Any pan ends it (<see cref="RtsCamera.Following"/>), so does the death of the last unit.</summary>
public sealed class CameraFollow
{
    private readonly List<UnitHandle> _units = new();

    public void Update(RtsCamera cam, SimSnapshot snap, IReadOnlyList<UnitHandle> selected, bool keys)
    {
        if (keys && Hotkeys.FollowUnit.Pressed())
        {
            if (cam.Following) cam.Following = false;
            else
            {
                _units.Clear();
                _units.AddRange(selected);
                cam.Following = _units.Count > 0;
            }
        }
        if (!cam.Following) return;
        var sum = Vector2.Zero;
        int n = 0;
        foreach (var h in _units)
            if (snap.TryGetUnit(h.Index, h.Generation, out var v)) { sum += new Vector2(v.Pos.X, v.Pos.Z); n++; }
        if (n == 0) { cam.Following = false; return; }
        cam.FollowPoint = sum / n;
    }
}
