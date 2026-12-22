using System.Numerics;
using Raylib_cs;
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
        if (o.Scene == NavalScene.Name) NavalScene.ApplyDefaults(o);
        else if (o.Scene?.StartsWith(ExperimentalScene.Name) == true) ExperimentalScene.ApplyDefaults(o);
        else if (o.Scene == TransportScene.Name) TransportScene.ApplyDefaults(o);
        else if (o.Scene?.StartsWith(CybranScene.Name) == true) CybranScene.ApplyDefaults(o);
        else if (o.Scene?.StartsWith(Units8aScene.Name) == true) Units8aScene.ApplyDefaults(o);
        else if (FaScene.Matches(o.Scene)) FaScene.ApplyDefaults(o); // (12b-1)
        else if (o.Scene?.StartsWith(PropsScene.Name) == true) PropsScene.ApplyDefaults(o); // (8b) map props
        else if (o.Scene?.StartsWith(DeathScene.Name) == true) DeathScene.ApplyDefaults(o); // (9b)
        else if (CrowdScene.Matches(o.Scene)) CrowdScene.ApplyDefaults(o); // (R1)
        else if (ModelStudio.Matches(o.Scene)) ModelStudio.ApplyDefaults(o); // (owner session) model photo studio
    }
}
