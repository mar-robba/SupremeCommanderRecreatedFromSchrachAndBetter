namespace Rts.Sim.Data;

/// <summary>Engineering stations and satellite centers (Rts.Sim/Economy/StationSystem, Rts.Sim/Experimental/NovaxCenter).</summary>
public sealed partial class UnitBlueprint
{
    /// <summary>Engineering station (Kennel, Hive): an immobile builder (its <c>Economy.BuildRate</c>) that repairs,
    /// assists and reclaims inside <see cref="StationBlueprint.Radius"/> without orders. null = not a station.</summary>
    public StationBlueprint? Station;

    /// <summary>Satellite center (Novax): builds and keeps one orbital satellite. null = none.</summary>
    public SatelliteBlueprint? Satellite;

    /// <summary>Blueprint index of <see cref="SatelliteBlueprint.Unit"/> (-1 = none), resolved by BlueprintDb.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public int SatelliteIndex = -1;

    /// <summary>True for engineering stations.</summary>
    public bool IsStation => Station != null && IsStructure && Economy.BuildRate > 0;
}

/// <summary>Engineering station data.</summary>
public sealed class StationBlueprint
{
    /// <summary>Work radius: a target whose edge is within this distance of the station's center is in range
    /// (it replaces the engineer build range base, <c>ConstructionSystem.BuildRangeBase</c>).</summary>
    public float Radius = 12f;
}

/// <summary>Satellite center data: the blueprint id of the satellite it builds (one at a time, with its BuildRate).</summary>
public sealed class SatelliteBlueprint
{
    public string Unit = "";
}
