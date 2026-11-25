using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Persistence;
using Rts.Sim.World;

namespace Rts.Sim.Core;

/// <summary>
/// (E12) Per-system sub-hashes of the saved sim state, for naming the system of a multiplayer desync. A separate walk:
/// <see cref="Simulation.StateHash"/> is untouched and stays the desync detector; these parts only say WHERE two peers
/// differ (compared by the host when the StateHash of a tick differs). Each part hashes the saved fields
/// (<see cref="TypeLayout.SavedFields"/>, so <c>[NoSave]</c> caches never count) of its roots: raw arrays as bytes,
/// other value-type arrays through a compiled per-type hasher, lists by count, dictionaries and sets order-independently
/// (a loaded peer's enumeration order may differ), references into the world / blueprints / terrain cut.
/// Integer-only mixing, so the parts are the same on every OS. Cost: about one save capture's walk without the writes.
/// </summary>
public static class StateHashParts
{
    /// <summary>Part names, in the order of <see cref="Compute"/> (append-only: the wire carries the count).</summary>
    public static readonly string[] Names =
    [
        "units", "projectiles", "economy", "intel", "paths", "ai", "props",
        "strategic", "transport", "experimental", "deathblast", "overcharge", "teleport", "other",
    ];

    public static ulong[] Compute(Simulation sim)
    {
        var w = sim.World;
        var r = new ulong[Names.Length];
        var tables = WorldState.Tables;
        object?[] TablesIn(params string[] ns) => tables.Where(t => ns.Any(n => t.Key.StartsWith("Rts.Sim." + n + ".", StringComparison.Ordinal)))
            .Select(t => t.Get(w)).ToArray();
        r[0] = Walk(w, w.Units, w.Cargo);
        r[1] = Walk(w, w.Projectiles);
        r[2] = Walk(w, w.Armies, TablesIn("Economy"));
        r[3] = Walk(w, w.Intel, TablesIn("Intel"));
        r[4] = Walk(w, w.Paths, w.Occupancy, TablesIn("Pathfinding"));
        r[5] = Walk(w, TablesIn("AI"));
        r[6] = Walk(w, w.Props);
        r[7] = Strategic.StrategicSystem.Hash(w);
        r[8] = Transport.TransportSystem.Hash(w);
        r[9] = Experimental.ExperimentalSystem.Hash(w);
        r[10] = Commander.CommanderDeathBlast.Hash(w);
        r[11] = Combat.OverchargeSystem.Hash(w);
        r[12] = Commander.TeleportSystem.Hash(w);
        var mine = new[] { "Economy", "Intel", "Pathfinding", "AI" };
        var rest = tables.Where(t => !mine.Any(n => t.Key.StartsWith("Rts.Sim." + n + ".", StringComparison.Ordinal))).Select(t => t.Get(w));
        r[13] = Walk(w, (ulong)w.Tick, w.WinningTeam, w.CheatsEnabled, w.Options, w.PendingDeaths, w.Events, rest.ToArray());
        return r;
    }

    /// <summary>Names of the parts that differ ("units, props"); "" when none (or when either side sent none).</summary>
    public static string Differing(ulong[]? a, ulong[]? b)
    {
        if (a == null || b == null) return "";
        var names = new List<string>();
        for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
            if (a[i] != b[i]) names.Add(i < Names.Length ? Names[i] : "part" + i);
        return string.Join(", ", names);
    }

    // ------------------------------------------------------------------ the walk

    private static ulong Walk(SimWorld w, params object?[] roots)
    {
        var s = new Walker();
        foreach (var o in roots) s.Value(o);
        return s.H;
    }

    private sealed class Walker
    {
        public ulong H = 1469598103934665603UL;
        private readonly HashSet<object> _seen = new(ReferenceEqualityComparer.Instance);

        public void Mix(ulong v) { H ^= v; H *= 1099511628211UL; H ^= H >> 29; }

        public void Value(object? o)
        {
            switch (o)
            {
                case null: Mix(0x9E37); return;
                case string str: Mix((ulong)str.Length); foreach (char c in str) Mix(c); return;
                case SimWorld or Simulation or BlueprintDb or Terrain: Mix(0xC07); return; // cut: shared or immutable
            }
            var t = o.GetType();
            if (t.IsPrimitive || t.IsEnum) { Mix(Bits(o)); return; }
            if (t.Namespace?.StartsWith("Rts.Sim.Data", StringComparison.Ordinal) == true && !t.IsValueType) { Mix(0xDA7A); return; }
            if (!t.IsValueType && !_seen.Add(o)) { Mix(0x5EE5); return; } // a shared reference: walked once
            if (o is Array a) { ArrayValue(a); return; }
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) { ListValue(o, t); return; }
            if (o is IDictionary d)
            {
                ulong sum = 0;
                foreach (DictionaryEntry e in d) sum += Sub(e.Key) * 31 + Sub(e.Value);
                Mix((ulong)d.Count); Mix(sum); return;
            }
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(HashSet<>))
            {
                ulong sum = 0; int n = 0;
                foreach (var x in (IEnumerable)o) { sum += Sub(x); n++; }
                Mix((ulong)n); Mix(sum); return;
            }
            if (t.Namespace?.StartsWith("System", StringComparison.Ordinal) == true && o is IEnumerable seq) // Queue, Stack, ...
            {
                foreach (var x in seq) Value(x);
                return;
            }
            foreach (var f in TypeLayout.SavedFields(t)) Value(f.GetValue(o));
        }

        /// <summary>Hash of one value on its own (order-independent containers add these up).</summary>
        private ulong Sub(object? o)
        {
            var save = H;
            H = 1469598103934665603UL;
            Value(o);
            var r = H;
            H = save;
            return r;
        }

        private void ArrayValue(Array a)
        {
            var et = a.GetType().GetElementType()!;
            Mix((ulong)a.Length);
            if (a.Rank == 1 && TypeLayout.IsRaw(et)) { Bytes(a, a.Length * TypeLayout.SizeOf(et)); return; }
            if (a.Rank == 1 && et.IsValueType && !TypeLayout.ContainsReferences(et))
            {
                var f = ElementHasher(et);
                for (int i = 0; i < a.Length; i++) H = f(a, i, H);
                return;
            }
            foreach (var x in a) Value(x);
        }

        private void ListValue(object list, Type t)
        {
            var (items, size) = ListFields(t);
            int n = (int)size.GetValue(list)!;
            Mix((ulong)n);
            var arr = (Array)items.GetValue(list)!;
            var et = arr.GetType().GetElementType()!;
            if (TypeLayout.IsRaw(et)) { Bytes(arr, n * TypeLayout.SizeOf(et)); return; }
            for (int i = 0; i < n; i++) Value(arr.GetValue(i));
        }

        private void Bytes(Array a, int length)
        {
            var span = MemoryMarshal.CreateReadOnlySpan(ref MemoryMarshal.GetArrayDataReference(a), length);
            var words = MemoryMarshal.Cast<byte, ulong>(span);
            foreach (ulong v in words) Mix(v);
            for (int i = words.Length * 8; i < span.Length; i++) Mix(span[i]);
        }

        private static ulong Bits(object o) => o switch
        {
            float f => BitConverter.SingleToUInt32Bits(f),
            double d => BitConverter.DoubleToUInt64Bits(d),
            bool b => b ? 1UL : 0UL,
            char c => c,
            ulong u => u,
            Enum e => Bits(Convert.ChangeType(e, Enum.GetUnderlyingType(e.GetType()))),
            _ => unchecked((ulong)Convert.ToInt64(o)),
        };
    }

    // ------------------------------------------------------------------ cached per-type helpers (no sim state)

    [NoSave] private static readonly ConditionalWeakTable<Type, Func<Array, int, ulong, ulong>> Hashers = new();
    [NoSave] private static readonly ConditionalWeakTable<Type, Tuple<FieldInfo, FieldInfo>> Lists = new();

    private static (FieldInfo items, FieldInfo size) ListFields(Type t)
    {
        var p = Lists.GetValue(t, static t => Tuple.Create(
            t.GetField("_items", BindingFlags.Instance | BindingFlags.NonPublic)!,
            t.GetField("_size", BindingFlags.Instance | BindingFlags.NonPublic)!));
        return (p.Item1, p.Item2);
    }

    private static ulong MixStep(ulong h, ulong v) { h ^= v; h *= 1099511628211UL; return h ^ (h >> 29); }

    /// <summary>A compiled (array, index, h) → h for a reference-free struct with padding: its leaf fields one by one.</summary>
    private static Func<Array, int, ulong, ulong> ElementHasher(Type et) => Hashers.GetValue(et, static et =>
    {
        var arr = Expression.Parameter(typeof(Array));
        var idx = Expression.Parameter(typeof(int));
        var h = Expression.Parameter(typeof(ulong));
        Expression body = h;
        var mix = typeof(StateHashParts).GetMethod(nameof(MixStep), BindingFlags.NonPublic | BindingFlags.Static)!;
        void Leaves(Expression e, Type t)
        {
            foreach (var f in TypeLayout.SavedFields(t))
            {
                var fe = Expression.Field(e, f);
                var ft = f.FieldType;
                if (ft.IsPrimitive || ft.IsEnum) body = Expression.Call(mix, body, ToBits(fe, ft));
                else Leaves(fe, ft);
            }
        }
        Leaves(Expression.ArrayIndex(Expression.Convert(arr, et.MakeArrayType()), idx), et);
        return Expression.Lambda<Func<Array, int, ulong, ulong>>(body, arr, idx, h).Compile();
    });

    private static Expression ToBits(Expression e, Type t)
    {
        if (t.IsEnum) { t = Enum.GetUnderlyingType(t); e = Expression.Convert(e, t); }
        if (t == typeof(float)) return Expression.Convert(Expression.Call(typeof(BitConverter).GetMethod(nameof(BitConverter.SingleToUInt32Bits))!, e), typeof(ulong));
        if (t == typeof(double)) return Expression.Call(typeof(BitConverter).GetMethod(nameof(BitConverter.DoubleToUInt64Bits))!, e);
        if (t == typeof(bool)) return Expression.Condition(e, Expression.Constant(1UL), Expression.Constant(0UL));
        return Expression.Convert(Expression.Convert(e, typeof(long)), typeof(ulong));
    }
}
