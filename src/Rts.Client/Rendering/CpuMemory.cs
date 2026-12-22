using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Rts.Client.Rendering;

/// <summary>
/// (R1) CPU memory by owner in a measured run. Two parts: the copies raylib keeps of every mesh it uploads (native, taken
/// from <see cref="GpuMemory"/>: a buffer filled from CPU memory when it was made = one copy of that size), and the managed
/// objects each root given to <see cref="Track"/> reaches, walked once at the end of the run, first root first (an object
/// two roots share goes to the first). NOT walked: the simulation and its runner (the client never reads them while they
/// run), delegates, statics; so "rest" = sim world, pending snapshots, interface text, sounds, garbage not yet collected.
/// NOT counted anywhere: what the .NET runtime, raylib and the driver allocate for themselves; it is inside RSS.
/// </summary>
public static class CpuMemory
{
    private static (string Owner, object Root)[] _roots = [];

    /// <summary>The session's owners, in order. Kept only in a measured run.</summary>
    public static void Track(params (string Owner, object Root)[] roots) { if (PerfRun.On) _roots = roots; }

    public static string Report()
    {
        const double mb = 1048576.0;
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        long walked = 0;
        var parts = new List<string>();
        foreach (var (owner, root) in _roots)
        {
            long b = SizeOf(root, seen);
            walked += b;
            parts.Add($"{owner}={b / mb:F1}");
        }
        long heap = GC.GetTotalMemory(false);
        using var me = Process.GetCurrentProcess();
        return $"cpu memory MB: rss={me.WorkingSet64 / mb:F0} heap={heap / mb:F1} (committed {GC.GetGCMemoryInfo().TotalCommittedBytes / mb:F0}) {string.Join(" ", parts)} rest={(heap - walked) / mb:F1} | {GpuMemory.MeshCopies()}";
    }

    private static readonly Type[] _skip = [typeof(Delegate), typeof(MemberInfo), typeof(Assembly), typeof(Module), typeof(Thread), typeof(Task), typeof(Pointer), typeof(WaitHandle),
        typeof(Sim.SimRunner), typeof(Sim.Simulation), typeof(Sim.World.SimWorld)];
    private static readonly Dictionary<Type, FieldInfo[]> _fields = new();

    /// <summary>Bytes of the managed objects <paramref name="root"/> reaches that are not in <paramref name="seen"/> yet.</summary>
    public static long SizeOf(object root, HashSet<object> seen)
    {
        long sum = 0;
        var todo = new Stack<object>();
        void Push(object? o) { if (o != null && !_skip.Any(t => t.IsInstanceOfType(o)) && seen.Add(o)) todo.Push(o); }
        Push(root);
        while (todo.TryPop(out var o))
        {
            var type = o.GetType();
            if (o is string s) sum += 22 + 2L * s.Length;
            else if (o is Array a)
            {
                var el = type.GetElementType()!;
                sum += 24 + a.LongLength * ElementSize(el);
                if (HoldsReferences(el)) foreach (var e in (IEnumerable)a) if (e != null) Into(e, el);
            }
            else { sum += 16 + Fields(type).Sum(f => (long)ElementSize(f.FieldType)); Into(o, null); }
        }
        return sum;

        // A struct inside an array or a field is part of its holder: only what it points to is new.
        void Into(object o, Type? declared)
        {
            if (declared is { IsValueType: false }) { Push(o); return; }
            foreach (var f in Fields(o.GetType()))
                if (HoldsReferences(f.FieldType) && f.GetValue(o) is { } v)
                    if (f.FieldType.IsValueType) Into(v, f.FieldType); else Push(v);
        }
    }

    private static int ElementSize(Type t) => t.IsValueType ? RuntimeHelpers.SizeOf(t.TypeHandle) : IntPtr.Size;

    private static bool HoldsReferences(Type t) => !t.IsPointer && !t.IsFunctionPointer && (!t.IsValueType || !t.IsPrimitive && !t.IsEnum && Fields(t).Any(f => f.FieldType != t && HoldsReferences(f.FieldType)));

    private static FieldInfo[] Fields(Type t)
    {
        if (_fields.TryGetValue(t, out var known)) return known;
        var all = new List<FieldInfo>();
        for (var b = t; b != null && b != typeof(object); b = b.BaseType)
            all.AddRange(b.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
        return _fields[t] = all.ToArray();
    }
}
