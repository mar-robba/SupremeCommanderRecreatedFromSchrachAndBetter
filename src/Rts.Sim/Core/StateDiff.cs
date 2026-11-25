using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Persistence;

namespace Rts.Sim.Core;

/// <summary>
/// (E12) Field-by-field comparison of two simulations' saved state (the reflection walk of DEV_GUIDE "Sim pitfalls",
/// made a tool: <c>Rts.Bench -- desync a b</c> on two desync dumps). Walks the <see cref="Simulation"/> graph and every
/// per-world table (<see cref="WorldState.Tables"/>) depth-first over <see cref="TypeLayout.SavedFields"/> (<c>[NoSave]</c>
/// skipped), arrays and lists by index, dictionaries by key, sets by membership; blueprints and terrain are shared, not
/// compared. Output: the first differing paths in walk order (at most a few per array), then the total count.
/// </summary>
public static class StateDiff
{
    public sealed class Result
    {
        public readonly List<string> Lines = new();
        /// <summary>Differing leaf values in total (also those past the printed lines).</summary>
        public long Differences;
        public bool Identical => Differences == 0;
    }

    public static Result Compare(Simulation a, Simulation b, int maxLines = 30, int perArray = 3)
    {
        var d = new Differ(maxLines, perArray);
        d.Value(a, b, "sim");
        foreach (var t in WorldState.Tables)
            d.Value(t.Get(a.World), t.Get(b.World), "table[" + t.Key + "]");
        return d.R;
    }

    private sealed class Differ(int maxLines, int perArray)
    {
        public readonly Result R = new();
        private readonly HashSet<object> _seen = new(ReferenceEqualityComparer.Instance);

        private void Report(string path, object? a, object? b)
        {
            R.Differences++;
            if (R.Lines.Count < maxLines) R.Lines.Add($"{path}: {Fmt(a)} vs {Fmt(b)}");
        }

        /// <summary>Compares; returns false when they differ (any leaf below).</summary>
        public bool Value(object? a, object? b, string path)
        {
            if (a == null || b == null)
            {
                if (a == null && b == null) return true;
                Report(path, a, b);
                return false;
            }
            var t = a.GetType();
            if (t != b.GetType()) { Report(path, t.Name, b.GetType().Name); return false; }
            if (a is string || t.IsPrimitive || t.IsEnum)
            {
                if (Leaf(a).Equals(Leaf(b))) return true;
                Report(path, a, b);
                return false;
            }
            if (a is BlueprintDb or Terrain || (!t.IsValueType && t.Namespace?.StartsWith("Rts.Sim.Data", StringComparison.Ordinal) == true))
                return true; // immutable shared data
            if (!t.IsValueType && !_seen.Add(a)) return true; // walked where it was first reached
            long before = R.Differences;
            if (a is Array aa) ArrayValue(aa, (Array)b, path);
            else if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) Sequence((IList)a, (IList)b, path);
            else if (a is IDictionary da)
            {
                var db = (IDictionary)b;
                if (da.Count != db.Count) Report(path + ".Count", da.Count, db.Count);
                foreach (DictionaryEntry e in da)
                    if (db.Contains(e.Key)) Value(e.Value, db[e.Key], $"{path}[{Fmt(e.Key)}]");
                    else Report($"{path}[{Fmt(e.Key)}]", e.Value, "(missing)");
                foreach (DictionaryEntry e in db)
                    if (!da.Contains(e.Key)) Report($"{path}[{Fmt(e.Key)}]", "(missing)", e.Value);
            }
            else if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(HashSet<>))
            {
                var sa = ((IEnumerable)a).Cast<object>().ToHashSet();
                var sb = ((IEnumerable)b).Cast<object>().ToHashSet();
                foreach (var x in sa) if (!sb.Contains(x)) Report($"{path}{{{Fmt(x)}}}", "present", "(missing)");
                foreach (var x in sb) if (!sa.Contains(x)) Report($"{path}{{{Fmt(x)}}}", "(missing)", "present");
            }
            else if (t.Namespace?.StartsWith("System", StringComparison.Ordinal) == true && a is IEnumerable ea)
                Sequence(ea.Cast<object>().ToList(), ((IEnumerable)b).Cast<object>().ToList(), path);
            else
                foreach (var f in TypeLayout.SavedFields(t)) Value(f.GetValue(a), f.GetValue(b), path + "." + (f.Name.StartsWith('<') ? f.Name[1..f.Name.IndexOf('>')] : f.Name)); // auto-property: its name
            return R.Differences == before;
        }

        private void ArrayValue(Array a, Array b, string path)
        {
            if (a.Length != b.Length) { Report(path + ".Length", a.Length, b.Length); return; }
            var et = a.GetType().GetElementType()!;
            if (a.Rank == 1 && TypeLayout.IsRaw(et))
            {
                int n = a.Length * TypeLayout.SizeOf(et);
                var sa = MemoryMarshal.CreateReadOnlySpan(ref MemoryMarshal.GetArrayDataReference(a), n);
                var sb = MemoryMarshal.CreateReadOnlySpan(ref MemoryMarshal.GetArrayDataReference(b), n);
                if (sa.SequenceEqual(sb)) return;
            }
            var la = new List<object?>(a.Length);
            var lb = new List<object?>(b.Length);
            foreach (var x in a) la.Add(x);
            foreach (var x in b) lb.Add(x);
            Sequence(la, lb, path);
        }

        private void Sequence(IList a, IList b, string path)
        {
            if (a.Count != b.Count) Report(path + ".Count", a.Count, b.Count);
            int shown = 0, hidden = 0;
            for (int i = 0; i < Math.Min(a.Count, b.Count); i++)
            {
                if (shown < perArray)
                {
                    if (!Value(a[i], b[i], $"{path}[{i}]")) shown++;
                    continue;
                }
                int lines = R.Lines.Count;
                if (!Value(a[i], b[i], $"{path}[{i}]")) hidden++;
                R.Lines.RemoveRange(lines, R.Lines.Count - lines); // counted, not printed
            }
            if (hidden > 0 && R.Lines.Count < maxLines) R.Lines.Add($"{path}: ... {hidden} more elements differ");
        }

        private static object Leaf(object o) => o switch
        {
            float f => BitConverter.SingleToUInt32Bits(f),
            double d => BitConverter.DoubleToUInt64Bits(d),
            _ => o,
        };

        private static string Fmt(object? o) => o switch
        {
            null => "null",
            float f => f.ToString("R", CultureInfo.InvariantCulture),
            double d => d.ToString("R", CultureInfo.InvariantCulture),
            string s => '"' + s + '"',
            IFormattable x => x.ToString(null, CultureInfo.InvariantCulture),
            _ => o.GetType().Name,
        };
    }
}
