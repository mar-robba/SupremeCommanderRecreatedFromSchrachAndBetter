using System.Numerics;
using Rts.Client.UI;
using Rts.Platform;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// Health, build, shield and fuel bars and the marks of rank near the camera. Who has one is <see cref="HealthBars.Candidates"/>'s rule; each piece is one
/// instance of two words (marks.glsl, "Bars"), written again when the tick, the selection, the zoom band or the option changes, not every frame.
/// </summary>
public sealed unsafe partial class UnitMarks
{
    const uint ShieldLine = 1 << 24, FuelLine = 2 << 24, Pips = 3 << 24;

    /// <summary>The colors after the armies' in marks.glsl.</summary>
    static readonly Colour[] Shades = [Ui.Good, Ui.Warn, Ui.Bad, Ui.BuildBlue, HealthBars.ShieldCol, HealthBars.ShieldDownCol, Ui.EnergyColor, new(235, 165, 60, 255), new(235, 70, 50, 255)];
    static uint Shade(int number) => (uint)(MaxArmies + number) << 16;

    readonly SlotSet _barred = new(), _shielded = new();
    int[] _shieldOf = []; // by slot, for those of _shielded
    uint[] _pieces = [];
    Rts.Gpu.BufferHandle _barsOnCard;
    int _barRoom, _bars;
    (HealthBars.Zoom Zoom, bool Always, int Writes, int Selections) _barsOf = (HealthBars.Zoom.Icon, false, -1, -1);

    /// <summary>The pieces of the bars, two words each.</summary>
    public ReadOnlySpan<uint> Pieces => _pieces.AsSpan(0, 2 * _bars);

    /// <summary>Puts the bars into the interface here; after <see cref="Update"/>, with the same tick and selection.</summary>
    public void AddBars(UnitLists lists, SimSnapshot cur, SlotSet selected, HealthBars.Zoom zoom, bool always)
    {
        var wanted = (zoom, always, _writes, _selections);
        if (wanted != _barsOf)
        {
            _barsOf = wanted;
            HealthBars.Candidates(_barred, lists, cur, selected, zoom, always);
            WriteBars(cur, selected);
        }
        if (_bars > 0) ((VulkanDraw2D)Draw2D.Backend).Insert(this, (int)Marks.Bars);
    }

    void WriteBars(SimSnapshot cur, SlotSet selected)
    {
        _shielded.Clear();
        if (_shieldOf.Length < cur.SlotToView.Length) _shieldOf = new int[cur.SlotToView.Length];
        for (int i = 0; i < cur.ShieldCount; i++)
        {
            _shielded.Add(cur.Shields[i].Unit);
            _shieldOf[cur.Shields[i].Unit] = i;
        }
        _bars = 0;
        for (int slot = _barred.Next(0); slot >= 0; slot = _barred.Next(slot + 1))
        {
            ref var v = ref cur.At(slot);
            bool building = (v.Flags & UnitFlags.UnderConstruction) != 0;
            float left = building ? v.BuildFrac : v.HealthFrac;
            Piece(slot, Part(left) | Shade(building ? 3 : left > 0.5f ? 0 : left > 0.25f ? 1 : 2));
            if (building) continue;
            if (_shielded.Contains(slot))
            {
                ref var s = ref cur.Shields[_shieldOf[slot]];
                Piece(slot, ShieldLine | Part(s.Up ? s.HpFrac : s.RechargeFrac) | Shade(s.Up ? 4 : 5));
            }
            if (v.VetLevel > 0) Piece(slot, Pips | v.VetLevel | Shade(6)); // (M5)
            if (v.Fuel >= 0 && selected.Contains(slot)) Piece(slot, FuelLine | Part(v.Fuel) | Shade(v.Fuel > 0.25f ? 7 : 8));
        }
        if (_bars == 0) return;
        Room(ref _barsOnCard, ref _barRoom, _pieces.Length, sizeof(uint), "bars");
        Send<uint>(_barsOnCard, Pieces);
    }

    static uint Part(float of) => (uint)MathF.Round(Math.Clamp(of, 0, 1) * 65535);

    void Piece(int slot, uint what)
    {
        if (_pieces.Length < 2 * _bars + 2) Array.Resize(ref _pieces, Math.Max(1024, 2 * _pieces.Length));
        (_pieces[2 * _bars], _pieces[2 * _bars + 1]) = ((uint)slot, what);
        _bars++;
    }

    /// <summary>In pixels of the card, whole ones: what <see cref="HealthBars.Height"/> and its neighbours are in the window's.</summary>
    Vector4 SizesOfBars() => new(Ui.S * _scale, MathF.Round(HealthBars.Height(Ui.S) * _scale), MathF.Round(MathF.Max(2, MathF.Round(2 * Ui.S)) * _scale), MathF.Round(MathF.Max(2, MathF.Round(3 * Ui.S)) * _scale));
}
