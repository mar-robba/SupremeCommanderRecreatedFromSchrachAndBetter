using System.Numerics;
using Rts.Client.Audio;
using Rts.Client.Input;
using Rts.Client.Menus;
using Rts.Client.Persistence;
using Rts.Client.Rendering;
using Rts.Client.Sandbox;
using Rts.Client.UI;
using Rts.Sim;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.Systems;

namespace Rts.Client;

public sealed partial class GameSession
{
    /// <summary>Builds the simulation for a config (pure sim work, safe on a background thread).</summary>
    public static Simulation CreateSimulation(BlueprintDb db, GameConfig cfg, out int localArmy)
    {
        if (cfg.Scene != null) NavalScene.Configure(cfg);
        if (CrowdScene.Matches(cfg.Scene)) CrowdScene.Configure(cfg, db.Factions); // (R1)
        var settings = cfg.ToSkirmish(out localArmy);
        // AI slots: Army.IsAI + Army.AiDifficulty → driven by the in-sim skirmish AI (Rts.Sim/AI).
        // Sandbox: the other armies are passive unless "Enemy AI" is on (the sandbox panel/console can switch it later).
        if (cfg.Sandbox && !cfg.SandboxAi) settings.AiPlayers = new bool[settings.Players];
        var sim = GameSetup.CreateSkirmish(db, settings);
        if (cfg.Sandbox) SandboxSystem.Enable(sim.World);
        if (cfg.Demo)
        {
            GameApp.SpawnDemo(sim, cfg.Stress);
            FogRenderer.SpawnDemoRadars(sim);
        }
        string? name = cfg.Scene?.Split(':')[0];
        if (name == StrategicScene.Name) cfg.SceneCamera = StrategicScene.Setup(sim, cfg.Scene!);
        else if (cfg.Scene == NavalScene.Name) NavalScene.Spawn(sim, cfg);
        else if (name == ExperimentalScene.Name) ExperimentalScene.Setup(sim, cfg);
        else if (cfg.Scene == TransportScene.Name) TransportScene.Spawn(sim, cfg);
        else if (name == CybranScene.Name) CybranScene.Setup(sim, cfg);
        else if (name == Units8aScene.Name) Units8aScene.Setup(sim, cfg);
        else if (FaScene.Matches(cfg.Scene)) FaScene.Setup(sim, cfg); // (12b-1)
        else if (name == PropsScene.Name) PropsScene.Setup(sim, cfg); // (8b) map props
        else if (name == DeathScene.Name) DeathScene.Setup(sim, cfg); // (9b)
        else if (name == LooksScene.Name) LooksScene.Setup(sim, cfg); // (R5)
        else if (name == FxScene.Name) FxScene.Setup(sim, cfg); // the owner's effects laboratory
        else if (CrowdScene.Matches(cfg.Scene)) CrowdScene.Setup(sim, cfg); // (R1)
        else if (ModelStudio.Matches(cfg.Scene)) ModelStudio.Setup(sim, cfg); // (owner session) model photo studio
        else if (cfg.Scene != null) throw new ArgumentException("unknown scene " + cfg.Scene); // (R1) else it drew the plain demo, and a picture of it
        return sim;
    }
}
