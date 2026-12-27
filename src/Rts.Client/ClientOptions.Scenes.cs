using System.Numerics;
using Rts.Client.Audio;
using Rts.Client.Input;
using Rts.Client.Menus;
using Rts.Client.Rendering;
using Rts.Client.UI;
using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Client;

public sealed partial class ClientOptions
{
    /// <summary>--scene NAME: the scene's own defaults (map size, players, camera, ...), applied after parsing.</summary>
    private static void ApplySceneDefaults(ClientOptions o)
    {
        string? name = o.Scene?.Split(':')[0]; // the whole word: "cybranx" is an unknown scene (GameSession.CreateSimulation says so)
        if (o.Scene == NavalScene.Name) NavalScene.ApplyDefaults(o);
        else if (name == StrategicScene.Name) StrategicScene.ApplyDefaults(o);
        else if (name == ExperimentalScene.Name) ExperimentalScene.ApplyDefaults(o);
        else if (o.Scene == TransportScene.Name) TransportScene.ApplyDefaults(o);
        else if (name == CybranScene.Name) CybranScene.ApplyDefaults(o);
        else if (name == Units8aScene.Name) Units8aScene.ApplyDefaults(o);
        else if (FaScene.Matches(o.Scene)) FaScene.ApplyDefaults(o); // (12b-1)
        else if (name == PropsScene.Name) PropsScene.ApplyDefaults(o); // (8b) map props
        else if (name == DeathScene.Name) DeathScene.ApplyDefaults(o); // (9b)
        else if (name == LooksScene.Name) LooksScene.ApplyDefaults(o); // (R5)
        else if (name == FxScene.Name) FxScene.ApplyDefaults(o); // the owner's effects laboratory
        else if (CrowdScene.Matches(o.Scene)) CrowdScene.ApplyDefaults(o); // (R1)
        else if (ModelStudio.Matches(o.Scene)) ModelStudio.ApplyDefaults(o); // (owner session) model photo studio
    }
}
