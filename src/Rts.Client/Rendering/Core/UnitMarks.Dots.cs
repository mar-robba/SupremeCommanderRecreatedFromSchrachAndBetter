using System.Numerics;
using Rts.Client.UI;
using Rts.Platform;
using Rts.Sim.Snapshot;

namespace Rts.Client.Rendering;

/// <summary>
/// The dots of the minimap and the radar contacts (marks.vert, "UnitDot" and "Blip"). The dots are the list of the icons again, so nothing more is sent for them; what lies on top is always the
/// same: structures, mobile units, the commander, the selected. The contacts are rows after the last-seen structures.
/// </summary>
public sealed unsafe partial class UnitMarks
{
    int _blips;
    bool _anySelected, _units, _teams;
    float _dot, _time;
    RectF _map;
    Vector2 _world;

    void ListBlips(SimSnapshot cur)
    {
        for (int i = 0; i < _blips; i++)
        {
            ref var b = ref cur.Blips[i];
            uint model = (uint)b.Bp < (uint)_db.Count ? (uint)b.Bp : 0xFFFF, army = (uint)b.Army < (uint)Math.Min(cur.Armies.Length, MaxArmies) ? (uint)b.Army : 0xFFFF;
            _contacts[_ghosts + i] = new MarkContact { Position = b.Pos, Velocity = b.Vel, ModelAndArmy = model | army << 16, Phase = (float)(b.Id * 1.7 % Math.Tau) };
        }
    }

    /// <summary>The radar contacts over the world, at every zoom. <paramref name="time"/> in seconds: they beat.</summary>
    public void AddBlips(double time)
    {
        if (_blips == 0) return;
        _time = (float)(time * 4 % Math.Tau) / 4;
        ((VulkanDraw2D)Draw2D.Backend).Insert(this, (int)Marks.Blips);
    }

    /// <summary>Everything the minimap shows of units, under the scissor that is open.</summary>
    /// <param name="map">Where the whole map lies, in pixels of the window; <paramref name="world"/>: its sides.</param>
    /// <param name="dot">Side of a mobile unit's dot, in pixels of the window.</param>
    /// <param name="units">Without: only last-seen structures and radar contacts.</param>
    /// <param name="teams">The shape of a dot says its team (<see cref="TeamPalette.MarkOf"/>).</param>
    public void AddDots(RectF map, Vector2 world, float dot, bool units, bool teams)
    {
        (_map, _world, _dot, _units, _teams) = (map, world, dot, units, teams);
        var into = (VulkanDraw2D)Draw2D.Backend;
        if ((units ? _count : _ghosts) > 0) into.Insert(this, (int)Marks.Dots);
        if (_blips > 0) into.Insert(this, (int)Marks.BlipDots);
    }

    /// <summary>Fills in what dots and contacts need; returns the instances.</summary>
    int Dots(ref MarksParameters p)
    {
        p.Form = new Vector4(_map.X, _map.Y, _map.Width / Math.Max(1, _world.X), _map.Height / Math.Max(1, _world.Y)) * _scale;
        p.Dot = MathF.Round(_dot * _scale);
        p.Time = _time;
        p.Count = (uint)_ghosts;
        if (p.What == (uint)Marks.Blips) return 2 * _blips;
        if (p.What == (uint)Marks.BlipDots) return _blips;
        p.Thick = (_dot * 0.5f + MathF.Max(1, Ui.P(1.5f))) * _scale;
        p.Teams = _teams ? 1u : 0;
        int once = _units ? _count : _ghosts;
        p.Count = (uint)once;
        return once * (1 + (_units && _teams ? 1 : 0) + (_units && _anySelected ? 1 : 0));
    }
}
