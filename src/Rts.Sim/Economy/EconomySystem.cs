using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>
/// Mass/energy flow economy (SupCom style). Runs once per tick, before the consumers:
/// <list type="number">
/// <item>(M2) <see cref="FabricatorPolicy"/> switches the mass fabricators of armies with a policy (sequential).</item>
/// <item>Sums per army (in AliveList order, per-chunk partial sums merged in chunk order = deterministic):
///   storage capacity of complete units, production of complete non-paused units, reclaim income, and per priority
///   class (<see cref="EcoPriority"/>) the requests consumers made LAST tick
///   (<see cref="EconState.MassRequest"/>/<see cref="EconState.EnergyRequest"/>) and the upkeep
///   (<c>MaintenanceEnergy</c>) of complete non-paused units.</item>
/// <item>Energy is served class by class (High, Normal, Low): each class gets efficiency = min(1, left / (its
///   demand·dt)), left = stored + income·dt minus what the classes before it were granted. Production of units that
///   need energy upkeep (mass extractors) is scaled by their class's energy efficiency; then mass is served the same
///   way. With every unit at Normal this is exactly the one-class economy: min(1, (stored + income·dt) / (demand·dt)).</item>
/// <item>Each unit gets <see cref="EconState.Efficiency"/> = min of its class's efficiencies of the resources it
///   requested; consumers apply their work scaled by it, and exactly request·efficiency is deducted from storage.</item>
/// </list>
/// Pay-first model: builders request at tick T, pay at T+1 (here) and apply the work at T+1 (ConstructionSystem),
/// so resources spent always equal work done.
/// </summary>
public static class EconomySystem
{
    // Large chunks: the per-unit work is tiny, so below ~8k units a single inline chunk beats thread dispatch.
    private const int ChunkSize = 8192;

    /// <summary>The sums of one priority class.</summary>
    private struct ClassSums
    {
        public float DemandMass, DemandEnergy;
        /// <summary>Requests by what the unit asks for (its efficiency depends on it):
        /// mass only, energy only (incl. upkeep), both.</summary>
        public float MassOnly, EnergyOnly, BothMass, BothEnergy;
        /// <summary>Mass production of units with energy upkeep (scaled by the class's energy efficiency).</summary>
        public float ProdMassUpkeep;
    }

    /// <summary>Per-army partial sums of one chunk.</summary>
    private struct Sums
    {
        public float StorageMass, StorageEnergy;
        public float ProdMass, ProdEnergy;
        /// <summary>(M2) One set of demand sums per priority class (by <see cref="EcoPriority"/> value).</summary>
        public ClassSums Normal, High, Low;
    }

    private static ref ClassSums ClassOf(ref Sums s, EcoPriority p)
    {
        if (p == EcoPriority.High) return ref s.High;
        if (p == EcoPriority.Low) return ref s.Low;
        return ref s.Normal;
    }

    private sealed class Scratch
    {
        public Sums[] Partial = [];
        /// <summary>Efficiency per army and priority class: index army * <see cref="EcoPriorities.Count"/> + class.
        /// (New names in M2: a pre-M2 save loads them empty, so the getters fall back to the army values until the
        /// next step instead of reading the old per-army layout.)</summary>
        public float[] ClassEffMass = [];
        public float[] ClassEffEnergy = [];
        /// <summary>Energy demand of the classes served up to and including this one (same index).</summary>
        public float[] ClassEnergyDemand = [];
        /// <summary>Units that requested something (need a per-unit efficiency), per chunk.</summary>
        public readonly ChunkedBuffer<int> Consumers = new();
        // Pass 1 inputs of the current Run (set each tick) and its cached delegate (no closure per tick).
        [Persistence.NoSave] public SimWorld? W;
        [Persistence.NoSave] public Strategic.StrategicState? Strat;
        [Persistence.NoSave] public int Armies;
        [Persistence.NoSave] public Action<int, int, int>? Pass1Body;
        public void Pass1(int c, int start, int end) => EconomySystem.Pass1(this, c, start, end);
    }

    // One scratch per world (systems are static; worlds may coexist, e.g. in tests).
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SimWorld, Scratch> _scratch = new();

    public static void InitUnit(SimWorld w, int i, UnitBlueprint bp)
    {
        ref var e = ref w.Units.Econ[i];
        e = default;
        e.Efficiency = 1;
        e.Priority = EcoPriorities.DefaultFor(bp); // (M2) upkeep consumers High, the rest Normal
    }

    /// <summary>True if the unit currently produces / pays upkeep (complete and not paused). A paused structure with
    /// an in-place upgrade in progress only pauses the upgrade: it keeps producing (SupCom).</summary>
    public static bool IsActiveProducer(UnitStore u, int i)
    {
        var f = u.Flags[i];
        if ((f & (UnitFlags.UnderConstruction | UnitFlags.Dead)) != 0) return false;
        if ((u.ToggleOff[i] & (Orders.ToggleMask.Production | Orders.ToggleMask.Dormant)) != 0) return false; // (M6) Economy/Toggles
        return (f & UnitFlags.Paused) == 0 || u.Upgrade[i].Active;
    }

    /// <summary>Energy upkeep (per second) the unit pays this tick: blueprint MaintenanceEnergy, none while a shield
    /// is collapsed/recharging (SupCom: a down shield costs nothing), reduced by adjacency (<see cref="EconState.AdjEnergyUse"/>).</summary>
    public static float Upkeep(SimWorld w, Strategic.StrategicState strat, int i, UnitBlueprint bp)
    {
        float upkeep = bp.Economy.MaintenanceEnergy;
        if (upkeep <= 0) return 0;
        if (bp.Shield != null && !strat.Shield[i].Up) return 0;
        return upkeep * (1f - w.Units.Econ[i].AdjEnergyUse);
    }

    /// <summary>(M2) What unit <paramref name="i"/> asks of the economy per second, as pass 1 sums it: mass and
    /// energy requests after adjacency, energy with the upkeep of a complete active producer. Read by the snapshot's
    /// <see cref="Snapshot.EconBreakdown"/> (the requests the next economy step pays); not used by the step itself.</summary>
    public static void RequestOf(SimWorld w, Strategic.StrategicState strat, int i, out float mass, out float energy)
    {
        var u = w.Units;
        ref readonly var e = ref u.Econ[i];
        float upkeep = (u.Flags[i] & UnitFlags.UnderConstruction) == 0 && IsActiveProducer(u, i) ? Upkeep(w, strat, i, w.BpOf(i)) : 0;
        mass = e.MassRequest * (1f - e.AdjMassUse);
        energy = e.EnergyRequest * (1f - e.AdjEnergyUse) + upkeep;
    }

    /// <summary>(M2) Energy efficiency the last economy step granted the priority class of an army (1 before the
    /// first step). With every unit at Normal it equals the army's <see cref="ArmyEconomy.EnergyEfficiency"/>.</summary>
    public static float EnergyEfficiencyFor(SimWorld w, int army, EcoPriority p)
    {
        if (!_scratch.TryGetValue(w, out var s) || (uint)p >= EcoPriorities.Count) return w.Armies[army].Eco.EnergyEfficiency;
        int k = army * EcoPriorities.Count + (int)p;
        return k < s.ClassEffEnergy.Length ? s.ClassEffEnergy[k] : w.Armies[army].Eco.EnergyEfficiency;
    }

    /// <summary>(M2) Mass efficiency of the priority class of an army in the last economy step (see
    /// <see cref="EnergyEfficiencyFor"/>).</summary>
    public static float MassEfficiencyFor(SimWorld w, int army, EcoPriority p)
    {
        if (!_scratch.TryGetValue(w, out var s) || (uint)p >= EcoPriorities.Count) return w.Armies[army].Eco.MassEfficiency;
        int k = army * EcoPriorities.Count + (int)p;
        return k < s.ClassEffMass.Length ? s.ClassEffMass[k] : w.Armies[army].Eco.MassEfficiency;
    }

    /// <summary>(M2) Energy demand (per second) of the classes the economy serves before and with class
    /// <paramref name="p"/> in the last step: what a consumer of that class competes with. All-Normal = the army's
    /// <see cref="ArmyEconomy.EnergyDemand"/>.</summary>
    public static float EnergyDemandThrough(SimWorld w, int army, EcoPriority p)
    {
        if (!_scratch.TryGetValue(w, out var s) || (uint)p >= EcoPriorities.Count) return w.Armies[army].Eco.EnergyDemand;
        int k = army * EcoPriorities.Count + (int)p;
        return k < s.ClassEnergyDemand.Length ? s.ClassEnergyDemand[k] : w.Armies[army].Eco.EnergyDemand;
    }

    /// <summary>Pass 1 of one chunk of the AliveList (see <see cref="Run"/>).</summary>
    private static void Pass1(Scratch s, int c, int start, int end)
    {
        var w = s.W!;
        var u = w.Units;
        var strat = s.Strat!;
        int armies = s.Armies;
        var partial = s.Partial;
        var consumers = s.Consumers;
        int baseIdx = c * armies;
        var list = consumers[c];
        for (int k = start; k < end; k++)
        {
            int i = u.AliveList[k];
            ref var sum = ref partial[baseIdx + u.Army[i]];
            ref var e = ref u.Econ[i];
            ref var cls = ref ClassOf(ref sum, e.Priority);
            var bpi = w.BpOf(i);
            var eco = bpi.Economy;
            float upkeep = 0;
            float prodMass = 0, prodEnergy = 0;
            if ((u.Flags[i] & UnitFlags.UnderConstruction) == 0)
            {
                sum.StorageMass += eco.StorageMass;
                sum.StorageEnergy += eco.StorageEnergy;
                if (IsActiveProducer(u, i))
                {
                    upkeep = Upkeep(w, strat, i, bpi);
                    prodEnergy = eco.ProductionEnergy * (1f + e.AdjEnergyProd);
                    if (eco.MaintenanceEnergy > 0) cls.ProdMassUpkeep += eco.ProductionMass * (1f + e.AdjMassProd);
                    else prodMass = eco.ProductionMass * (1f + e.AdjMassProd);
                }
            }
            prodMass += e.ReclaimMass;
            prodEnergy += e.ReclaimEnergy;
            sum.ProdMass += prodMass;
            sum.ProdEnergy += prodEnergy;
            e.MassProduction = prodMass; // upkeep-dependent production is added in pass 2
            e.EnergyProduction = prodEnergy;

            float reqM = e.MassRequest * (1f - e.AdjMassUse); // adjacency: mexes / fabricators cut mass use
            float reqE = e.EnergyRequest * (1f - e.AdjEnergyUse) + upkeep; // adjacency: pgens cut energy use
            cls.DemandMass += reqM;
            cls.DemandEnergy += reqE;
            if (reqM > 0 && reqE > 0) { cls.BothMass += reqM; cls.BothEnergy += reqE; }
            else if (reqM > 0) cls.MassOnly += reqM;
            else if (reqE > 0) cls.EnergyOnly += reqE;
            else { e.Efficiency = 1; continue; }
            list.Add(i);
        }
    }

    public static void Run(SimWorld w)
    {
        FabricatorPolicy.Run(w); // (M2) fabricator auto-toggle (sequential; nothing to do without a policy)
        var u = w.Units;
        int armies = w.Armies.Length;
        int n = u.AliveCount;
        int chunks = Par.ChunkCount(n, ChunkSize);
        var s = _scratch.GetValue(w, _ => new Scratch());
        int need = Math.Max(1, chunks) * armies;
        if (s.Partial.Length < need) s.Partial = new Sums[need];
        int perClass = armies * EcoPriorities.Count;
        if (s.ClassEffMass.Length < perClass || s.ClassEnergyDemand.Length < perClass)
        {
            s.ClassEffMass = new float[perClass];
            s.ClassEffEnergy = new float[perClass];
            s.ClassEnergyDemand = new float[perClass];
        }
        var partial = s.Partial;
        Array.Clear(partial, 0, need);
        var consumers = s.Consumers;
        consumers.Reset(chunks);
        var strat = Strategic.StrategicState.Of(w);

        // Pass 1 (parallel, each unit writes only its own Econ): storage, production, demand per class.
        s.W = w;
        s.Strat = strat;
        s.Armies = armies;
        Par.For(n, ChunkSize, s.Pass1Body ??= s.Pass1);

        float dt = SimWorld.Dt;
        for (int a = 0; a < armies; a++)
        {
            var t = Merge(partial, chunks, armies, a);
            var eco = w.Armies[a].Eco;
            float im = w.Armies[a].IncomeMult; // (M8) AI cheat: resource income x M (1 = untouched)
            if (im != 1f) { t.ProdMass *= im; t.ProdEnergy *= im; t.High.ProdMassUpkeep *= im; t.Normal.ProdMassUpkeep *= im; t.Low.ProdMassUpkeep *= im; }
            eco.MassMax = t.StorageMass;
            eco.EnergyMax = t.StorageEnergy;
            int k0 = a * EcoPriorities.Count;
            int kh = k0 + (int)EcoPriority.High, kn = k0 + (int)EcoPriority.Normal, kl = k0 + (int)EcoPriority.Low;

            // Energy, classes in order: each takes its whole grant from what the classes before it left (a unit
            // that also lacks mass uses less; the rest stays in storage, as in the one-class economy).
            float leftE = eco.Energy + t.ProdEnergy * dt;
            float effEH = ClassEfficiency(leftE, t.High.DemandEnergy, dt);
            leftE -= t.High.DemandEnergy * dt * effEH;
            float effEN = ClassEfficiency(leftE, t.Normal.DemandEnergy, dt);
            leftE -= t.Normal.DemandEnergy * dt * effEN;
            float effEL = ClassEfficiency(leftE, t.Low.DemandEnergy, dt);

            float incomeMass = t.ProdMass + t.High.ProdMassUpkeep * effEH + t.Normal.ProdMassUpkeep * effEN
                               + t.Low.ProdMassUpkeep * effEL;
            float leftM = eco.Mass + incomeMass * dt;
            float effMH = ClassEfficiency(leftM, t.High.DemandMass, dt);
            leftM -= t.High.DemandMass * dt * effMH;
            float effMN = ClassEfficiency(leftM, t.Normal.DemandMass, dt);
            leftM -= t.Normal.DemandMass * dt * effMN;
            float effML = ClassEfficiency(leftM, t.Low.DemandMass, dt);

            float demandEnergyHN = t.High.DemandEnergy + t.Normal.DemandEnergy;
            eco.EnergyIncome = t.ProdEnergy;
            eco.MassIncome = incomeMass;
            eco.EnergyDemand = demandEnergyHN + t.Low.DemandEnergy;
            eco.MassDemand = t.High.DemandMass + t.Normal.DemandMass + t.Low.DemandMass;
            // The army's efficiency = the worst class that asked for the resource (all Normal: the one-class value).
            eco.EnergyEfficiency = Worst(effEH, t.High.DemandEnergy, effEN, t.Normal.DemandEnergy, effEL, t.Low.DemandEnergy);
            eco.MassEfficiency = Worst(effMH, t.High.DemandMass, effMN, t.Normal.DemandMass, effML, t.Low.DemandMass);
            s.ClassEffMass[kh] = effMH; s.ClassEffMass[kn] = effMN; s.ClassEffMass[kl] = effML;
            s.ClassEffEnergy[kh] = effEH; s.ClassEffEnergy[kn] = effEN; s.ClassEffEnergy[kl] = effEL;
            s.ClassEnergyDemand[kh] = t.High.DemandEnergy;
            s.ClassEnergyDemand[kn] = demandEnergyHN;
            s.ClassEnergyDemand[kl] = eco.EnergyDemand;
            float consumedMass = Consumed(t.High.MassOnly, t.High.BothMass, effMH, effEH)
                                 + Consumed(t.Normal.MassOnly, t.Normal.BothMass, effMN, effEN)
                                 + Consumed(t.Low.MassOnly, t.Low.BothMass, effML, effEL);
            float consumedEnergy = Consumed(t.High.EnergyOnly, t.High.BothEnergy, effEH, effMH)
                                   + Consumed(t.Normal.EnergyOnly, t.Normal.BothEnergy, effEN, effMN)
                                   + Consumed(t.Low.EnergyOnly, t.Low.BothEnergy, effEL, effML);
            float rawMass = eco.Mass + (incomeMass - consumedMass) * dt;
            float rawEnergy = eco.Energy + (t.ProdEnergy - consumedEnergy) * dt;
            eco.Mass = Math.Clamp(rawMass, 0, eco.MassMax);
            eco.Energy = Math.Clamp(rawEnergy, 0, eco.EnergyMax);
            EconomyShare.NoteOverflow(w, a, rawMass - eco.MassMax, rawEnergy - eco.EnergyMax); // (6b) allied overflow
            var stats = w.Armies[a].Stats;
            stats.MassCollected += incomeMass * dt;
            stats.EnergyCollected += t.ProdEnergy * dt;
            stats.MassSpent += consumedMass * dt;
            stats.EnergySpent += consumedEnergy * dt;
            NoteCoverage(w, t, effEH, effEN, effEL, effMH, effMN, effML);
        }
        EconomyShare.Distribute(w); // (6b) allied overflow sharing + High start bank

        // Pass 2 (only units that requested something): per-unit efficiency, upkeep-scaled production.
        for (int c = 0; c < consumers.ChunkCount; c++)
        {
            foreach (int i in consumers[c])
            {
                ref var e = ref u.Econ[i];
                int k = u.Army[i] * EcoPriorities.Count + ClassIndex(e.Priority);
                float eff = 1;
                if (e.MassRequest > 0) eff = s.ClassEffMass[k];
                var eco = w.BpOf(i).Economy;
                bool active = eco.MaintenanceEnergy > 0 && IsActiveProducer(u, i);
                bool upkeep = active && Upkeep(w, strat, i, w.BpOf(i)) > 0;
                if (e.EnergyRequest > 0 || upkeep) eff = MathF.Min(eff, s.ClassEffEnergy[k]);
                e.Efficiency = eff;
                if (active) e.MassProduction += eco.ProductionMass * (1f + e.AdjMassProd) * s.ClassEffEnergy[k];
            }
        }
    }

    /// <summary>The array index of a class (the enum value; an undefined value counts as Normal, like in pass 1).</summary>
    private static int ClassIndex(EcoPriority p) => (uint)p < EcoPriorities.Count ? (int)p : (int)EcoPriority.Normal;

    /// <summary>What one class takes of a resource: the units asking only for it at its efficiency, the units asking
    /// for both at the lower of the two.</summary>
    private static float Consumed(float only, float both, float eff, float effOther) => only * eff + both * MathF.Min(eff, effOther);

    private static float Worst(float e0, float d0, float e1, float d1, float e2, float d2)
    {
        float worst = 1;
        if (d0 > 0) worst = MathF.Min(worst, e0);
        if (d1 > 0) worst = MathF.Min(worst, e1);
        if (d2 > 0) worst = MathF.Min(worst, e2);
        return worst;
    }

    /// <summary>Coverage: a lower class got less than a higher one (priorities at work), a Low class was throttled.</summary>
    private static void NoteCoverage(SimWorld w, in Sums t, float effEH, float effEN, float effEL, float effMH, float effMN, float effML)
    {
        bool lowE = t.Low.DemandEnergy > 0 && effEL < 1, lowM = t.Low.DemandMass > 0 && effML < 1;
        if (lowE || lowM) Testing.SimCoverage.Hit(w, Testing.CoverageEvent.EcoLowThrottled);
        if ((t.High.DemandEnergy > 0 && effEH > effEN && t.Normal.DemandEnergy > 0)
            || (t.High.DemandMass > 0 && effMH > effMN && t.Normal.DemandMass > 0))
            Testing.SimCoverage.Hit(w, Testing.CoverageEvent.EcoHighProtected);
    }

    /// <summary>min(1, (stored + income·dt) / (demand·dt)); 1 when there is no demand.</summary>
    public static float Efficiency(float stored, float income, float demand, float dt) =>
        ClassEfficiency(stored + income * dt, demand, dt);

    /// <summary>min(1, available / (demand·dt)), 0 at worst; 1 when there is no demand.</summary>
    private static float ClassEfficiency(float avail, float demand, float dt)
    {
        if (demand <= 0) return 1;
        return avail >= demand * dt ? 1 : MathF.Max(0, avail / (demand * dt));
    }

    private static Sums Merge(Sums[] partial, int chunks, int armies, int a)
    {
        var t = new Sums();
        for (int c = 0; c < chunks; c++)
        {
            ref var p = ref partial[c * armies + a];
            t.StorageMass += p.StorageMass;
            t.StorageEnergy += p.StorageEnergy;
            t.ProdMass += p.ProdMass;
            t.ProdEnergy += p.ProdEnergy;
            Add(ref t.High, p.High);
            Add(ref t.Normal, p.Normal);
            Add(ref t.Low, p.Low);
        }
        return t;
    }

    private static void Add(ref ClassSums t, in ClassSums p)
    {
        t.DemandMass += p.DemandMass;
        t.DemandEnergy += p.DemandEnergy;
        t.MassOnly += p.MassOnly;
        t.EnergyOnly += p.EnergyOnly;
        t.BothMass += p.BothMass;
        t.BothEnergy += p.BothEnergy;
        t.ProdMassUpkeep += p.ProdMassUpkeep;
    }
}
