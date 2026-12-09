using System.Numerics;
using Rts.Sim.Combat;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.Strategic;

/// <summary>
/// (U5) Tactical missile deflection, FAF 3810's MissileRedirect (lua/defaultantiprojectile.lua): a unit whose
/// <see cref="MissileDefenseBlueprint.Redirect"/> is set (Loyalist, Siren, Cybran carrier) sends the nearest enemy
/// tactical missile inside its <see cref="MissileDefenseBlueprint.Radius"/> back to its launcher, one per
/// 1 / RateOfFire s. The missile's path is re-planned from where it is to the launcher's ground position and it changes
/// side (army and source = the deflector): the deflector's side never deflects it again, the launcher's own missile
/// defences may shoot it down. A missile whose launcher is dead is destroyed instead (FAF: 30 damage to a 30 HP missile).
/// Called from <see cref="MissileSystem.UpdateDefenses"/>, sequential; no state beyond the missile's own fields.
/// </summary>
internal static class MissileDeflection
{
    /// <summary>Unit <paramref name="unit"/> deflects one missile if it can. Returns true when it acted (cooldown).</summary>
    internal static bool TryDeflect(StrategicState s, SimWorld w, int unit, MissileDefenseBlueprint md)
    {
        var u = w.Units;
        var P = w.Projectiles;
        var pos = u.Pos[unit];
        int army = u.Army[unit];
        int best = -1;
        float bestD2 = md.Radius * md.Radius;
        foreach (int p in s.Missiles)
        {
            if (s.Role[p] != MissileRole.Tactical || s.Engaged[p] > 0 || !P.Alive[p] || !s.IsEnemy(army, P.Army[p])) continue;
            float d2 = DMath.DistanceSquared(pos, new Vector2(P.Pos[p].X, P.Pos[p].Z));
            if (d2 > bestD2 || (d2 == bestD2 && best >= 0 && P.Id[p] > P.Id[best])) continue;
            best = p;
            bestD2 = d2;
        }
        if (best < 0) return false;
        Deflect(s, w, best, unit);
        return true;
    }

    /// <summary>Sends missile <paramref name="p"/> back to its launcher on behalf of unit <paramref name="deflector"/>.</summary>
    internal static void Deflect(StrategicState s, SimWorld w, int p, int deflector)
    {
        var u = w.Units;
        var P = w.Projectiles;
        var cur = P.Pos[p];
        var launcher = P.Source[p];
        Testing.SimCoverage.Hit(w, Testing.CoverageEvent.MissileDeflected);
        if (!u.IsActive(launcher))
        {
            CombatFx.Add(w, EffectKind.MissileIntercepted, cur, 1.2f, P.Army[p], P.SourceBp[p], P.WeaponIndex[p]);
            P.Free(p);
            s.MissileId[p] = 0;
            return;
        }
        var target = u.Pos[launcher.Index];
        var end = new Vector3(target.X, w.Terrain.GetSurfaceHeight(target), target.Y);
        var from = new Vector2(cur.X, cur.Z);
        float top = MathF.Max(cur.Y, end.Y);
        for (int k = 1; k < 24; k++)
            top = MathF.Max(top, w.Terrain.GetSurfaceHeight(DMath.Lerp(from, target, k / 24f)));
        float apex = MathF.Max(cur.Y, top + MissileSystem.DefaultCruise);
        var wb = w.Blueprints[P.SourceBp[p]].Weapons;
        float speed = MathF.Max(5f, (uint)P.WeaponIndex[p] < (uint)wb.Length ? wb[P.WeaponIndex[p]].MuzzleVelocity : 10f);
        float duration = (DMath.Distance(from, target) + 2f * (apex - MathF.Min(cur.Y, end.Y))) / speed;
        s.Start[p] = cur;
        s.Elapsed[p] = 0;
        s.Duration[p] = MathF.Max(1f, duration);
        s.Apex[p] = apex;
        P.TargetPos[p] = end;
        P.TimeLeft[p] = s.Duration[p] + 5f;
        P.Army[p] = u.Army[deflector];
        P.Source[p] = u.HandleOf(deflector);
        CombatFx.Add(w, EffectKind.MuzzleFlash, cur, 0.8f, u.Army[deflector], w.BpOf(deflector).Index, 0);
    }
}
