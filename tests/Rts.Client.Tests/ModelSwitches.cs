using System.Text.RegularExpressions;

namespace Rts.Client.Tests;

/// <summary>
/// The tests that change what a model is drawn from (<c>UnitModels.ShapeSwaps</c>, <c>UnitRenderer.CadCli</c>) run alone: both are one for the whole
/// program, and every test that builds models reads them. Seen 2026-12-29: the air scout swapped to a CAD model while <see cref="HitboxFitTests"/> fitted it.
/// </summary>
[CollectionDefinition(ModelSwitches.Name, DisableParallelization = true)]
public class ModelSwitches
{
    public const string Name = "ModelSwitches";
}

public class ModelSwitchesTests
{
    [Fact]
    public void WhoSetsAModelSwitchRunsAlone()
    {
        var writes = new Regex(@"\b(SetSwap|ParseSwaps)\s*\(|\bShapeSwaps\s*(\[[^\]]*\]\s*=[^=]|\.(Add|Remove|Clear)\b)|\bCad(Cli|Preset)\b[^=!<>;()]*\)?\s*=[^=>]");
        var type = new Regex(@"^(?:\[[^\n]*\]\s*)?(?:public|internal)[^\n(]*\bclass\s+(\w+)");
        var bad = new List<string>();
        int seen = 0;
        foreach (string file in Directory.EnumerateFiles(Path.Combine(Root(), "tests", "Rts.Client.Tests"), "*.cs"))
        {
            if (Path.GetFileName(file) == "ModelSwitches.cs") continue;
            string[] lines = File.ReadAllLines(file);
            string cls = "";
            bool alone = false;
            for (int i = 0; i < lines.Length; i++)
            {
                var m = type.Match(lines[i]);
                if (m.Success)
                {
                    cls = m.Groups[1].Value;
                    alone = false;
                    for (int k = i; k >= 0 && (k == i || lines[k].StartsWith('[') || lines[k].StartsWith("///")); k--)
                        alone |= lines[k].Contains("[Collection(ModelSwitches.Name)]");
                }
                if (!writes.IsMatch(lines[i])) continue;
                seen++;
                if (!alone) bad.Add($"{Path.GetFileName(file)}:{i + 1} ({cls})");
            }
        }
        Assert.True(seen > 0, "no write of a model switch found: the pattern is stale");
        Assert.True(bad.Count == 0, "set a model switch beside other tests, put them in [Collection(ModelSwitches.Name)]:\n" + string.Join("\n", bad));
    }

    static string Root()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "Rts.slnx"))) d = d.Parent;
        return d!.FullName;
    }
}
