using System.Reflection;
using System.Text.RegularExpressions;
using Rts.Sim.Data;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>(E14, LESSONS "Un valore nei blueprint che nessun codice leggeva") A blueprint field that no code reads
/// looks like a working setting (`Movement.MaxSlope` was set on three units and did nothing). Every public settable
/// field / property of the blueprint data classes must be read somewhere: as `.Name` in another file of src/ or
/// tools/Rts.Bench, or on a non-comment line of its own file besides the declaration.</summary>
public class BlueprintFieldUseTests
{
    // Read outside C#: SupComId by tools/balance/fidelity.py and BalanceSheetTests (the reference sheet's key).
    private static readonly HashSet<string> ReadElsewhere = ["SupComId",
        // (U1) descriptive fields for later modules: M5 veterancy, track I audio / HUD, track V rig mounts (V7)
        "VeteranMass", "StrategicIcon", "Sounds", "Mount"];

    [Fact]
    public void EveryBlueprintFieldIsReadByCode()
    {
        string dir = AppContext.BaseDirectory;
        while (dir != null && !Directory.Exists(Path.Combine(dir, "src", "Rts.Sim"))) dir = Path.GetDirectoryName(dir)!;
        Assert.NotNull(dir);
        var files = new[] { "src", Path.Combine("tools", "Rts.Bench") }
            .SelectMany(d => Directory.EnumerateFiles(Path.Combine(dir!, d), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToDictionary(f => f, f => File.ReadAllLines(f).Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)).ToArray());
        var types = typeof(UnitBlueprint).Assembly.GetTypes()
            .Where(t => t.Namespace == "Rts.Sim.Data" && t.IsClass && !t.IsAbstract && (t.Name.EndsWith("Blueprint", StringComparison.Ordinal)
                || t == typeof(EnhancementEffects) || t == typeof(WeaponModifier)) && t != typeof(BlueprintDb));
        var unread = new List<string>();
        foreach (var t in types)
        {
            var members = t.GetFields(BindingFlags.Public | BindingFlags.Instance).Where(f => !f.IsInitOnly).Select(f => f.Name)
                .Concat(t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.SetMethod?.IsPublic == true).Select(p => p.Name));
            foreach (var name in members.Distinct())
            {
                if (ReadElsewhere.Contains(name)) continue;
                var word = new Regex(@"\b" + name + @"\b");
                var dot = new Regex(@"\." + name + @"\b");
                var decl = new Regex(@"\bpublic\b[^=;(]*\b" + name + @"\b");
                bool read = files.Any(kv => kv.Value.Any(l => dot.IsMatch(l) || (word.IsMatch(l) && !decl.IsMatch(l))));
                if (!read) unread.Add($"{t.Name}.{name}");
            }
        }
        Assert.True(unread.Count == 0, "Blueprint fields no code reads (use them, remove them, or list them in ReadElsewhere "
            + "with the reader):\n" + string.Join("\n", unread));
    }
}
