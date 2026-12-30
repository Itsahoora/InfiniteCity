namespace InfiniteCity.Gen;

/// <summary>The six primary district types.</summary>
public enum DistrictType
{
    Downtown,
    Commercial,
    Residential,
    Industrial,
    Park,
    Water,
    Street // used only for prop/facade selection on road surface
}

/// <summary>Per-district generation parameters. Values tuned for visual coherence.</summary>
public static class DistrictParams
{
    public static double SidewalkWidth(DistrictType d) => d switch
    {
        DistrictType.Downtown => 4.0,
        DistrictType.Commercial => 3.6,
        DistrictType.Residential => 3.0,
        DistrictType.Industrial => 2.6,
        DistrictType.Park => 3.0,
        _ => 3.0
    };

    /// <summary>Base building height (m) range for a district.</summary>
    public static (double Min, double Max) HeightRange(DistrictType d) => d switch
    {
        DistrictType.Downtown => (36.0, 170.0),
        DistrictType.Commercial => (14.0, 52.0),
        DistrictType.Residential => (8.0, 28.0),
        DistrictType.Industrial => (6.0, 16.0),
        _ => (0.0, 0.0)
    };

    /// <summary>0..1 probability that a lot is occupied by a building.</summary>
    public static double LotFill(DistrictType d) => d switch
    {
        DistrictType.Downtown => 0.97,
        DistrictType.Commercial => 0.94,
        DistrictType.Residential => 0.82,
        DistrictType.Industrial => 0.88,
        _ => 0.0
    };

    /// <summary>Target lot side length (m) for block subdivision.</summary>
    public static double TargetLotSize(DistrictType d) => d switch
    {
        DistrictType.Downtown => 46.0,
        DistrictType.Commercial => 34.0,
        DistrictType.Residential => 24.0,
        DistrictType.Industrial => 58.0,
        _ => 30.0
    };

    /// <summary>Local street count within one superblock side (avenue-to-avenue, ~300m).</summary>
    public static (int Min, int Max) StreetCount(DistrictType d) => d switch
    {
        DistrictType.Downtown => (2, 3),
        DistrictType.Commercial => (1, 2),
        DistrictType.Residential => (1, 2),
        DistrictType.Industrial => (0, 1),
        DistrictType.Park => (0, 1),
        DistrictType.Water => (0, 0),
        _ => (1, 1)
    };

    /// <summary>Density of street trees on sidewalks (trees per 100m of sidewalk).</summary>
    public static double TreeDensity(DistrictType d) => d switch
    {
        DistrictType.Downtown => 1.2,
        DistrictType.Commercial => 2.2,
        DistrictType.Residential => 5.0,
        DistrictType.Park => 0.0, // park interior trees handled separately
        DistrictType.Industrial => 0.4,
        _ => 0.0
    };

    /// <summary>Street lamps per 100m of sidewalk.</summary>
    public static double LampDensity(DistrictType d) => d switch
    {
        DistrictType.Downtown => 3.0,
        DistrictType.Commercial => 2.6,
        DistrictType.Residential => 2.2,
        DistrictType.Industrial => 1.6,
        DistrictType.Park => 1.6,
        _ => 0.0
    };

    /// <summary>Proportion of buildings with lit storefront ground floors at night.</summary>
    public static double StorefrontChance(DistrictType d) => d switch
    {
        DistrictType.Downtown => 0.85,
        DistrictType.Commercial => 0.9,
        DistrictType.Residential => 0.25,
        DistrictType.Industrial => 0.15,
        _ => 0.0
    };
}
