using System.Numerics;
using Rts.Gpu;
using Rts.Platform;

namespace Rts.Client.Rendering;

/// <summary>
/// The wrecks of the strategic zoom: small gray squares under the icons, one instance a wreck (marks.vert, "WreckDot"). Every wreck the player knows has one, also a ship that has sunk
/// out of sight: its mass is still there. The list is made again when a wreck came, changed or went, and sent only when it is another.
/// </summary>
public sealed unsafe partial class UnitMarks
{
    /// <summary>The wrecks of the list: place, and side of the square in pixels of the window.</summary>
    Vector4[] _wreckDots = [], _newWreckDots = [];
    BufferHandle _wrecksOnCard;
    WreckRows? _wrecksOf;
    int _wrecks, _wreckRoom, _wreckChanges;

    /// <summary>Puts the dots of the wrecks into the interface here: before <see cref="Marks.Icons"/>. <paramref name="shown"/>: <see cref="IconRenderer.IconFade"/>.</summary>
    public void AddWrecks(WreckRows wrecks, float shown)
    {
        if (shown <= 0.001f) return;
        if (_wrecksOf != wrecks || _wreckChanges != wrecks.Changes) ListWrecks(wrecks);
        if (_wrecks == 0) return;
        _shown = shown;
        ((VulkanDraw2D)Draw2D.Backend).Insert(this, (int)Marks.Wrecks);
    }

    void ListWrecks(WreckRows wrecks)
    {
        (_wrecksOf, _wreckChanges) = (wrecks, wrecks.Changes);
        ReadOnlySpan<WreckRow> rows = wrecks.Rows;
        if (_newWreckDots.Length < rows.Length) _newWreckDots = new Vector4[wrecks.Room];
        int count = 0;
        for (int i = 0; i < rows.Length; i++)
            if (wrecks.IsHeld(i)) _newWreckDots[count++] = new Vector4(rows[i].Place, rows[i].Radius >= 2 ? 4 : 3);
        bool same = _newWreckDots.AsSpan(0, count).SequenceEqual(_wreckDots.AsSpan(0, _wrecks));
        (_wreckDots, _newWreckDots, _wrecks) = (_newWreckDots, _wreckDots, count);
        if (same || count == 0) return;
        Room(ref _wrecksOnCard, ref _wreckRoom, _wreckDots.Length, sizeof(Vector4), "wrecks");
        Send<Vector4>(_wrecksOnCard, _wreckDots.AsSpan(0, count));
    }
}
