using System.Text;
using System.Text.RegularExpressions;
using Rts.Sim.Data;

namespace Rts.Client.Tests;

/// <summary>
/// (R3) No new loop over all units in the client: 16,000 units, sixty times a second, were half of a frame. What a frame looks for is a
/// <see cref="Rts.Client.Rendering.UnitList"/>, found once per tick. The loops that stay are counted here, each file with its reason; a
/// new one is red, and so is a row whose loop has gone.
/// </summary>
public class UnitLoopsTests
{
    private static readonly string Client = Path.Combine(Path.GetFullPath(Path.Combine(DataPaths.FindDataRoot(), "..")), "src", "Rts.Client");

    private static readonly (string File, int Loops, string Why)[] Allowed =
    [
        // Every frame.
        ("Rendering/UnitRenderer.cs", 1, "Gather: what is in view, for each instance drawn; R4 moves it to the card"),
        ("UI/Minimap.cs", 1, "the dots: every unit is one (list Mobiles)"),
        ("UI/HealthBars.cs", 1, "list Mobiles only with 'Always show health bars', which means every unit"),
        // Every frame, in one case.
        ("Input/ContextOrders.cs", 1, "FactoryAt: engineers selected and the mouse on a unit being built"),
        ("UI/UnitPanel.cs", 1, "what the engineer of the panel captures"),
        // Once per tick.
        ("Rendering/Core/PoseTable.cs", 1, "writes the table and the lists, on the client's pool"),
        ("Rendering/Core/UnitSelection.cs", 1, "the spheres around the solid units, from which each frame's lists are made"),
        ("Input/UnitPicker.cs", 3, "the picker's list, once per snapshot, camera and window; box and type selection, on the click"),
        ("Input/PlacementGrid.cs", 1, "what is occupied, while a building is being placed or planned ones are shown"),
        ("Audio/GameAudio.Music.cs", 1, "the enemies near the camera"),
        ("Rendering/DeathAnimator.cs", 1, "over the previous snapshot, in a tick with a death that has an animation"),
        // On an event, a click, a key.
        ("Input/SelectionController.cs", 1, "NearestUnit: a click in the modes Capture and Guard"),
        ("Input/SelectionFilters.cs", 1, "a selection key"),
        ("UI/AlertMonitor.cs", 1, "an alert that needs the unit at a place"),
        ("Audio/GameAudio.Voice.cs", 1, "a voice line that needs the unit at a place"),
        ("Sandbox/SandboxController.Commander.cs", 3, "commands of the sandbox"),
        // Start, demos, debug.
        ("Rendering/DeathAnimator.WarpIn.cs", 1, "the commanders that arrive, once in a game"),
        ("Rendering/HitboxOverlay.cs", 1, "debug view"),
        ("Input/OrdersUiDemo.cs", 2, "screenshot hook"),
        ("UI/TechDemo.cs", 1, "demo"),
        ("UI/UiStartup.cs", 2, "screenshot hooks"),
        ("UI/UnitCard.cs", 1, "--unit-card live"),
        ("UI/ControlGroupBar.cs", 1, "--ui-groups, at the start"),
    ];

    /// <summary>The ways to walk all units: up to a snapshot's UnitCount (also kept in a variable or in a span), over its Units, over every
    /// slot, over the list of everything that moves.</summary>
    private static readonly Regex Loop = new(
        @"\bfor\s*\(.*\bUnitCount\b"
        + @"|AsSpan\([^)]*\.UnitCount\b"
        + @"|\b(int|var)\s+\w+\s*=\s*\w+(\.\w+)*\.UnitCount\s*[,;]"
        + @"|\bwhile\s*\(.*\bUnitCount\b"
        + @"|\bin\s+\w+(\.\w+)*\.Units\s*\)"
        + @"|\.Units\.(Where|Select|Any|All|Count|First|Last|OrderBy|ToArray|ToList|ToDictionary|ToHashSet|Sum|Max|Min|Aggregate|AsSpan|Take|Length)"
        + @"|\bfor\s*\(.*\b(SlotToView|Now|Before)\.Length\b"
        + @"|UnitList\.Mobiles", RegexOptions.Compiled);

    private static List<int> LoopsIn(string text) =>
        [.. text.Split('\n').Select((line, i) => (Code: line.Split("//")[0], i)).Where(l => Loop.IsMatch(l.Code)).Select(l => l.i + 1)];

    [Fact]
    public void NoNewLoopOverAllUnits()
    {
        var wrong = new StringBuilder();
        var allowed = Allowed.ToDictionary(a => a.File);
        foreach (string path in Directory.EnumerateFiles(Client, "*.cs", SearchOption.AllDirectories))
        {
            string file = Path.GetRelativePath(Client, path).Replace('\\', '/');
            if (file.StartsWith("bin/") || file.StartsWith("obj/") || file == "Rendering/Core/UnitLists.cs") continue;
            var found = LoopsIn(File.ReadAllText(path));
            int may = allowed.Remove(file, out var row) ? row.Loops : 0;
            if (found.Count > may)
                wrong.AppendLine($"  {file}: {found.Count} loops over all units, {may} allowed, lines {string.Join(", ", found)}. In a frame, read a UnitList " +
                    "(docs/architecture/rendering.md; a new question = a new list); on an event or once per tick, write it in Allowed with the reason.");
            else if (found.Count < may) wrong.AppendLine($"  {file}: {found.Count} loops over all units, the list says {may}: correct its row.");
        }
        foreach (string gone in allowed.Keys) wrong.AppendLine($"  {gone}: on the list, not in the client.");
        Assert.True(wrong.Length == 0, "Loops over all units of the client changed:\n" + wrong);
    }

    [Theory]
    [InlineData("for (int k = 0; k < snap.UnitCount; k++)", true)]
    [InlineData("for (int i = 0; i < _ctx.Snapshots.Current.UnitCount && n < 8; i++)", true)]
    [InlineData("foreach (ref readonly var v in cur.Units.AsSpan(0, cur.UnitCount))", true)]
    [InlineData("int n = cur.UnitCount;", true)]
    [InlineData("int n = cur.UnitCount, chunks = 4;", true)]
    [InlineData("foreach (var v in snap.Units)", true)]
    [InlineData("var tanks = snap.Units.Where(v => v.Bp == tank);", true)]
    [InlineData("for (int slot = 0; slot < s.SlotToView.Length; slot++)", true)]
    [InlineData("foreach (int slot in lists[UnitList.Mobiles])", true)]
    [InlineData("// for (int k = 0; k < snap.UnitCount; k++)", false)]
    [InlineData("foreach (int slot in lists[UnitList.Hurt])", false)]
    [InlineData("Ui.Text(Format(a.UnitCount, a.UnitCap), x, y);", false)]
    [InlineData("for (int i = 0; i < cur.ProjectileCount; i++)", false)]
    [InlineData("ref var v = ref snap.Units[k];", false)]
    public void KnowsALoopWhenItSeesOne(string line, bool loop) => Assert.Equal(loop, LoopsIn(line).Count == 1);
}
