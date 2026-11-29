using System.Text.Json;
using Rts.Sim.Data;

namespace Rts.Client.Audio;

/// <summary>(I9) Sound family of a faction: the <c>"SoundStyle"</c> key of <c>data/factions/&lt;id&gt;.json</c>
/// ("industrial", "electronic"; missing or unknown = <see cref="Classic"/> = the pre-I9 sounds).</summary>
public enum SoundStyle { Classic, Industrial, Electronic }

/// <summary>What a shell or blast hit, decided client-side from the immutable terrain (<see cref="SoundRecipes.TargetOf"/>).</summary>
public enum ImpactTarget { Ground, Unit, Water }

/// <summary>
/// (I9) Pure choice of a weapon's sounds by (faction style, weapon class, size): the class comes from the weapon
/// blueprint data (projectile visual, ballistic, stun, damage), never from a unit id. Classic style = exactly the pre-I9
/// choice (<see cref="GameAudio.FireSound"/>). Strategic visuals (tactical, nuke, anti-nuke, interceptor, beam,
/// anti-torpedo) keep their own sounds in every style.
/// </summary>
public static class SoundRecipes
{
    /// <summary>Damage at or above which a direct-fire shell or laser counts as heavy (T2-T3 main guns, disintegrators).</summary>
    public const float HeavyDamage = 60f, LightDamage = 8f, MidLaserDamage = 20f;

    public static SoundId Fire(SoundStyle style, WeaponBlueprint w)
    {
        if (style == SoundStyle.Classic) return GameAudio.FireSound(w);
        bool electronic = style == SoundStyle.Electronic;
        if (electronic && w.StunDuration > 0) return SoundId.EmpCannon;
        return w.ProjectileVisual switch
        {
            "bomb" => SoundId.BombWhistle,
            "missile" => electronic ? SoundId.Nanodart : SoundId.UefMissile,
            "flak" => electronic ? SoundId.ElectronFlak : SoundId.UefFlak,
            "torpedo" => electronic ? SoundId.CybranTorpedo : SoundId.UefTorpedo,
            "laser" => electronic
                ? (w.Damage >= HeavyDamage ? SoundId.HeavyLaser : w.Damage >= MidLaserDamage ? SoundId.ElectronBolter : SoundId.PulseLaser)
                : SoundId.Railgun,
            "shell" or "" or null => w.Ballistic ? (electronic ? SoundId.ProtonArtillery : SoundId.UefArtillery)
                : w.Damage >= HeavyDamage ? (electronic ? SoundId.HeavyLaser : SoundId.GaussHeavy)
                : w.Damage >= LightDamage ? (electronic ? SoundId.ProtonCannon : SoundId.GaussCannon)
                : electronic ? SoundId.PulseLaser : SoundId.GunLight,
            _ => GameAudio.FireSound(w),
        };
    }

    /// <summary>Direct hit (impact event) of a projectile with visual <paramref name="visual"/>.</summary>
    public static SoundId Impact(SoundStyle style, string visual, ImpactTarget target)
    {
        bool energy = visual == "laser" || style == SoundStyle.Electronic;
        if (style == SoundStyle.Classic) return visual == "laser" ? SoundId.ImpactLaser : SoundId.Impact;
        return target switch
        {
            ImpactTarget.Water => SoundId.ImpactWater,
            ImpactTarget.Unit => energy ? SoundId.ImpactLaser : SoundId.ImpactMetal,
            _ => energy ? SoundId.ImpactLaser : SoundId.Impact,
        };
    }

    /// <summary>Splash (explosion event) of radius <paramref name="size"/>; in water a splash replaces the blast.</summary>
    public static SoundId Explosion(SoundStyle style, string visual, float size, ImpactTarget target)
    {
        if (style != SoundStyle.Classic && target == ImpactTarget.Water && visual != "flak")
            return size >= 1.5f || visual == "bomb" ? SoundId.SplashLarge : SoundId.ImpactWater;
        return visual switch { "flak" => SoundId.FlakBurst, "bomb" => SoundId.ExplosionLarge, _ => size >= 2.5f ? SoundId.ExplosionLarge : SoundId.ExplosionSmall };
    }

    /// <summary>Unit when the hit is more than 0.4 above the surface (ground or water), water when the ground there is
    /// under water, else ground.</summary>
    public static ImpactTarget TargetOf(float y, float groundHeight, float waterLevel)
    {
        float surface = MathF.Max(groundHeight, waterLevel);
        if (y - surface > 0.4f) return ImpactTarget.Unit;
        return groundHeight < waterLevel ? ImpactTarget.Water : ImpactTarget.Ground;
    }

    public static SoundStyle Parse(string? s) => s?.ToLowerInvariant() switch
    {
        "industrial" => SoundStyle.Industrial,
        "electronic" => SoundStyle.Electronic,
        _ => SoundStyle.Classic,
    };

    private static readonly Dictionary<string, SoundStyle> Cache = new();

    /// <summary>Style of a faction id, read once from its faction file (client only; FactionDb ignores the key).</summary>
    public static SoundStyle StyleOf(string? factionId)
    {
        string id = factionId ?? "";
        lock (Cache)
        {
            if (Cache.TryGetValue(id, out var s)) return s;
            s = SoundStyle.Classic;
            try
            {
                string path = Path.Combine(DataPaths.FindDataRoot(), "factions", id + ".json");
                if (id.Length > 0 && File.Exists(path))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(path),
                        new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                    if (doc.RootElement.TryGetProperty("SoundStyle", out var v) && v.ValueKind == JsonValueKind.String)
                        s = Parse(v.GetString());
                }
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
            Cache[id] = s;
            return s;
        }
    }
}
