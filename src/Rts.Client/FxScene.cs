using System.Numerics;
using Rts.Client.Menus;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Fx;
using Rts.Sim;
using Rts.Sim.Map;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Client;

/// <summary>
/// <c>--scene effects[:NAME]</c>: the effects of the owner's laboratory (rendering.md "Effects of the laboratory") on open ground, each played again every
/// <see cref="Period"/> seconds: all of them side by side, or one at its smallest, its shown and its largest size. Muzzles, impacts and explosions burst in
/// place, shots fly their lane, beams stand for half the time. The places are printed. Plains preset, map 256, 2 players, no AI, fog off.
/// </summary>
public static class FxScene
{
    public const string Name = "effects";
    public const float Period = 3;
    private const int Across = 6;

    public readonly record struct Stand(int Effect, Vector2 At, float Size);

    // Client-side scene script (never sim state).
    private static Stand[] _stands = [];
    private static Terrain? _terrain;
    private static float _clock;

    private static string Variant(string scene) => scene.Contains(':') ? scene[(scene.IndexOf(':') + 1)..] : "";

    public static void ApplyDefaults(ClientOptions o)
    {
        string one = Variant(o.Scene!);
        if (one != "" && FxLibrary.Current.IndexOf(one) < 0)
            throw new ArgumentException($"unknown scene {o.Scene} ({Name}[:{string.Join("|:", FxLibrary.Current.Effects.Select(e => e.Name))}])");
        if (!o.PresetGiven) o.Preset = MapPreset.Plains;
        if (!o.MapSizeGiven) o.MapSize = 256;
        o.GameOptions ??= "victory=sandbox";
        o.Players = 2;
        o.NoFog = true;
    }

    /// <summary>Where each effect stands, round <paramref name="middle"/>.</summary>
    public static Stand[] StandsOf(FxLibrary library, string one, Vector2 middle)
    {
        int only = one == "" ? -1 : library.IndexOf(one);
        if (only >= 0)
        {
            FxEffect e = library.Effects[only];
            float[] sizes = [.. new[] { e.MinSize, e.ShownSize, e.MaxSize }.Distinct()];
            float apart = 5 + 3 * e.MaxSize;
            return [.. sizes.Select((s, i) => new Stand(only, middle + new Vector2((i - (sizes.Length - 1) / 2f) * apart, 0), s))];
        }
        int[] order = [.. Enumerable.Range(0, library.Effects.Count).OrderBy(i => library.Effects[i].Role)];
        int rows = (order.Length + Across - 1) / Across;
        return [.. order.Select((e, i) => new Stand(e, middle + new Vector2((i % Across - (Across - 1) / 2f) * 14, (i / Across - (rows - 1) / 2f) * 14), library.Effects[e].ShownSize))];
    }

    public static void Setup(Simulation sim, GameConfig cfg)
    {
        SimWorld w = sim.World;
        foreach (var a in w.Armies) a.IsAI = false;
        SandboxSystem.Enable(w);
        string one = Variant(cfg.Scene!);
        Vector2 middle = ModelStudio.FlattestSpot(w.Terrain, one == "" ? 40 : 18);
        var near = new List<int>();
        w.Props.QueryRadius(middle, 60, near);
        foreach (int p in near) w.Props.Free(p);
        sim.Step();
        _terrain = w.Terrain;
        _clock = 0;
        _stands = StandsOf(FxLibrary.Current, one, middle);
        float wide = _stands.Max(s => s.At.X) - _stands.Min(s => s.At.X);
        cfg.SceneCamera = new Vector3(middle.X, middle.Y, MathF.Max(14, wide * 0.85f));
        foreach (Stand s in _stands)
            Console.WriteLine($"effects scene: {FxLibrary.Current.Effects[s.Effect].Name} size {s.Size:0.##} at {s.At.X:0},{s.At.Y:0} (--camera {s.At.X:0},{s.At.Y:0},14)");
    }

    /// <summary>Called by the effects renderer each frame, inside its projectile batch.</summary>
    internal static void Frame(EffectsRenderer effects, GameContext ctx, float dt)
    {
        if (_terrain == null || !ReferenceEquals(ctx.Terrain, _terrain)) return;
        float before = _clock;
        _clock += dt;
        bool again = before == 0 && dt > 0 || MathF.Floor(before / Period) != MathF.Floor(_clock / Period);
        float t = _clock % Period / Period;
        for (int i = 0; i < _stands.Length; i++)
        {
            Stand s = _stands[i];
            FxRole role = FxLibrary.Current.Effects[s.Effect].Role;
            var at = new Vector3(s.At.X, _terrain.GetHeight(s.At.X, s.At.Y) + (role is FxRole.Impact or FxRole.Explosion ? 0.1f : 1.5f), s.At.Y);
            switch (role)
            {
                case FxRole.Muzzle or FxRole.Impact or FxRole.Explosion:
                    if (again) effects.PlayBurst(s.Effect, at, role == FxRole.Muzzle ? Vector3.UnitX : Vector3.UnitY, s.Size, i % 2);
                    break;
                case FxRole.Shot:
                    effects.PlayShot(s.Effect, -1000 - i, at + new Vector3(-6 + 12 * (t * 2 % 1), 0, 0), Vector3.UnitX, i % 2);
                    break;
                case FxRole.Beam:
                    if (t < 0.5f) effects.PlayBeam(s.Effect, at - new Vector3(5, 0, 0), at + new Vector3(5, -1.4f, 0), dt, i % 2);
                    break;
            }
        }
    }
}
