using System.Globalization;
using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Fx;
using Rts.Sim.Data;
using Rts.Sim.Map;

namespace Rts.Client.Tests;

/// <summary>The birth, the motion and the curves of the laboratory's particles against the values of the laboratory itself (<c>tools/effects/fx_golden.py</c>
/// writes the fixture and says what its rows hold): the same draws in the same order, the same signs and powers (rendering.md "Effects of the laboratory").</summary>
[Collection("HotkeyTable")] // the doors are shared by the whole process
public class FxGoldenTests
{
    private static readonly Vector3 Place = new(3, 5, -2), Along = new(0.6f, 0.48f, 0.64f), Army = new(0.3f, 0.6f, 1);

    private static float[] Numbers(string[] fields, int from) => [.. fields.Skip(from).Select(f => float.Parse(f, CultureInfo.InvariantCulture))];

    private static void Near(string where, float tolerance, float[] wanted, params float[] got)
    {
        Assert.Equal(wanted.Length, got.Length);
        for (int i = 0; i < got.Length; i++)
            Assert.True(MathF.Abs(wanted[i] - got[i]) <= tolerance * MathF.Max(1, MathF.Abs(wanted[i])), $"{where}, value {i}: {got[i]}, the laboratory has {wanted[i]}");
    }

    /// <summary>How far a curve read between two samples may be from the curve itself: a bend lies at most half a step from a sample.</summary>
    private static float Slack(Func<float, float> at)
    {
        float most = 0;
        for (int i = 1; i < FxParticles.Samples; i++) most = MathF.Max(most, MathF.Abs(at(i / (FxParticles.Samples - 1f)) - at((i - 1) / (FxParticles.Samples - 1f))));
        return most / 2 + 1e-3f;
    }

    [Fact]
    public void EveryParticleIsTheLaboratorys() => InterfaceSheetTests.Run(64, 64, _ =>
    {
        FxLibrary library = FxLibrary.Load(Path.Combine(DataPaths.FindDataRoot(), "effects"));
        string[] lines = File.ReadAllLines(Path.Combine(DataPaths.FindDataRoot(), "..", "tests", "Rts.Client.Tests", "Fixtures", "effects", "particles.golden.txt"));
        var ground = new Terrain(8, 8, new float[81], -100, [], [new Vector2(1, 1), new Vector2(7, 7)], 1);
        FxParticles? layer = null;
        FxDice dice = default;
        float size = 1;
        string where = "";
        int layers = 0, steps = 0, armyHeats = 0;
        Particle first = default;
        bool haveFirst = false;
        var atTheEnd = new List<string>();
        foreach (string line in lines)
        {
            if (line.StartsWith('#')) continue;
            string[] f = line.Split('\t');
            switch (f[0])
            {
                case "strato":
                    where = $"{f[1]}/{f[2]}";
                    layer = library.Effects[library.IndexOf(f[1])].Particles.Single(p => p.Name == f[2]);
                    dice = new FxDice(uint.Parse(f[3]));
                    size = float.Parse(f[4], CultureInfo.InvariantCulture);
                    Assert.True(int.Parse(f[5]) == layer.CountOf(size, dice.Roll(), 1), where + ": how many");
                    haveFirst = false;
                    layers++;
                    break;
                case "nato":
                    var p = default(Particle);
                    layer!.Birth(ref p, ref dice, Place, Along, size, Army);
                    Near(where + ": birth", 2e-4f, Numbers(f, 1), p.Age, p.Life, p.Pos.X, p.Pos.Y, p.Pos.Z, p.Vel.X, p.Vel.Y, p.Vel.Z, p.Size0, p.Rot, p.RotVel, p.Seed, p.C0.W < 0 ? 1 : 0);
                    if (!haveFirst) (first, haveFirst) = (p, true);
                    break;
                case "passo":
                    var system = new ParticleSystem(ground);
                    ref Particle moved = ref system.Emit();
                    moved = first;
                    int k = int.Parse(f[1]);
                    // It ends at this very step (both sides of its end, no further): the last bit of the sum decides whether it is still there. One that ends sooner or later is a fault.
                    if (MathF.Abs(first.Life - (first.Age + k / 60f)) < 1e-4f) { atTheEnd.Add($"{where} step {k}"); break; }
                    for (int i = 0; i < k; i++) system.Update(1 / 60f);
                    Assert.True(system.Count == 1, $"{where}: gone after {k} steps");
                    float[] wanted = Numbers(f, 2);
                    Near($"{where}: step {k}", 2e-3f, wanted[..6], moved.Pos.X, moved.Pos.Y, moved.Pos.Z, moved.Vel.X, moved.Vel.Y, moved.Vel.Z);
                    float t = moved.Age / moved.Life;
                    Near($"{where}: width at step {k}", Slack(layer!.SizeAt) * MathF.Max(1, moved.Size0), wanted[6..7], moved.Size0 * layer.SizeAt(t));
                    if (layer.HeatOfArmy) { Assert.Equal(Army, new Vector3(moved.C0.X, moved.C0.Y, moved.C0.Z)); armyHeats++; }
                    Vector4 c = layer.ColorAt(t), tint = layer.HeatOfArmy ? Vector4.One : moved.C0; // there C0 is the colour of the heat, not of the smoke
                    for (int i = 0; i < 4; i++)
                    {
                        int channel = i;
                        float times = i < 3 ? tint[i] : 1;
                        Near($"{where}: channel {i} at step {k}", Slack(x => layer.ColorAt(x)[channel]) * MathF.Max(1, times), wanted[(7 + i)..(8 + i)], MathF.Min(1, c[i] * times));
                    }
                    steps++;
                    break;
                default: Assert.Fail("unknown row: " + line); break;
            }
        }
        Assert.Equal(library.Layers.Count, layers); // a sheet that came in after the fixture was written shows up here
        Assert.Equal(["cannone_pesante_bocca/lampo step 6", "laser_bocca/alone step 6"], atTheEnd); // both live 0.1 s = 6 steps, and step 3 is compared; look at a new name before it is added here
        Assert.True(armyHeats > 0, "no layer with heat of the army's colour was compared");
        Assert.True(steps >= layers, $"{steps} steps for {layers} layers");
    });
}
