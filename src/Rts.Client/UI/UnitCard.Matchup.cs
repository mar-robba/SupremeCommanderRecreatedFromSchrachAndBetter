using System.Runtime.CompilerServices;
using Rts.Client.Sandbox;
using Rts.Sim.Data;

namespace Rts.Client.UI;

/// <summary>One "beats / beaten by" entry: the enemy blueprint and the strength ratio (&gt; 1 = this unit wins).</summary>
public readonly record struct Matchup(int Bp, string Name, float Ratio);

/// <summary>
/// (I4) A cheap duel estimate for the unit database: against every armed mobile unit it meets (<see cref="Meet"/>) of the enemy faction (by
/// <see cref="UnitCardModel.EnemyFaction"/>, never ids) of the same tier, equal mass on both sides (Lanchester's square
/// law: strength ∝ DPS against the other × health / mass²). Ratio = this side's strength over the other's; ≥ 1.25 =
/// beats, ≤ 0.8 = beaten by; a side that cannot hit the other at all loses outright. Pure, cached per blueprint.
/// </summary>
public static class UnitMatchups
{
    public const float BeatsAt = 1.25f, BeatenAt = 0.8f;
    private const int MaxListed = 5;

    public sealed record Result(Matchup[] Beats, Matchup[] BeatenBy);

    private static readonly ConditionalWeakTable<BlueprintDb, Result?[]> Cache = new();

    /// <summary>Strength ratio of <paramref name="a"/> against <paramref name="b"/> at equal mass (+inf: b cannot hurt a;
    /// 0: a cannot hurt b; NaN: neither can hurt the other).</summary>
    public static float Ratio(BlueprintDb db, UnitBlueprint a, UnitBlueprint b)
    {
        float dab = UnitCardModel.DpsAgainst(db, a, b), dba = UnitCardModel.DpsAgainst(db, b, a);
        if (dab <= 0 && dba <= 0) return float.NaN;
        if (dba <= 0) return float.PositiveInfinity;
        if (dab <= 0) return 0;
        float ma = MathF.Max(1, a.Economy.BuildCostMass), mb = MathF.Max(1, b.Economy.BuildCostMass);
        return dab * a.MaxHealth / (ma * ma) / (dba * b.MaxHealth / (mb * mb));
    }

    /// <summary>The best (beats) and worst (beaten by) matchups of blueprint <paramref name="index"/>, at most 5 each.</summary>
    public static Result For(BlueprintDb db, int index)
    {
        var arr = Cache.GetValue(db, d => new Result?[d.Count]);
        return arr[index] ??= Build(db, db[index]);
    }

    private static Result Build(BlueprintDb db, UnitBlueprint a)
    {
        var enemy = UnitCardModel.EnemyFaction(db, a.Faction);
        if (enemy == null || a.IsVariant || UnitCardModel.For(db, a.Index).Dps <= 0) return new Result([], []); // unarmed: no estimate
        int tier = SandboxCatalog.TierOf(a);
        var beats = new List<Matchup>();
        var beaten = new List<Matchup>();
        for (int i = 0; i < db.Count; i++)
        {
            var b = db[i];
            if (!b.IsMobile || b.IsVariant || !string.Equals(b.Faction, enemy, StringComparison.OrdinalIgnoreCase)) continue;
            if (SandboxCatalog.TierOf(b) != tier || b.Has(UnitCategory.Commander) || !Meet(a, b)) continue;
            if (UnitCardModel.For(db, i).Dps <= 0) continue; // unarmed: no duel
            float r = Ratio(db, a, b);
            if (float.IsNaN(r)) continue;
            if (r >= BeatsAt) beats.Add(new Matchup(i, b.Name, r));
            else if (r <= BeatenAt) beaten.Add(new Matchup(i, b.Name, r));
        }
        beats.Sort((x, y) => y.Ratio.CompareTo(x.Ratio) is var c && c != 0 ? c : x.Bp.CompareTo(y.Bp));
        beaten.Sort((x, y) => x.Ratio.CompareTo(y.Ratio) is var c && c != 0 ? c : x.Bp.CompareTo(y.Bp));
        return new Result(beats.Take(MaxListed).ToArray(), beaten.Take(MaxListed).ToArray());
    }

    private const int DomLand = 1, DomWater = 2, DomAir = 4;

    private static int Domain(UnitBlueprint b) => b.Movement.Layer switch
    {
        MotionLayer.Land => DomLand,
        MotionLayer.Hover or MotionLayer.Amphibious => DomLand | DomWater,
        MotionLayer.Water or MotionLayer.Sub => DomWater,
        MotionLayer.Air => DomAir,
        MotionLayer.Orbital => 0,
        _ => DomLand | DomWater, // structures
    };

    /// <summary>Units that meet in a fight (the "same layer" of the estimate): a shared surface (land; water; hover and
    /// amphibious units both), or one of them flies. A tank and a battleship do not; a bomber and a tank do.</summary>
    public static bool Meet(UnitBlueprint a, UnitBlueprint b)
    {
        int da = Domain(a), db = Domain(b);
        return da != 0 && db != 0 && ((da & db) != 0 || ((da | db) & DomAir) != 0);
    }

    /// <summary>"×2.4", "unanswered" (infinite: the other cannot hurt it), "cannot hurt it" (0).</summary>
    public static string RatioText(float r) => float.IsPositiveInfinity(r) ? "unanswered" : r <= 0 ? "cannot hurt it"
        : r < 0.01f ? "×<0.01" : r < 0.095f ? $"×{r:0.00}" : $"×{r:0.0}";
}
