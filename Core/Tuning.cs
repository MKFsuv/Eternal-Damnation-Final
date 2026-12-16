namespace Eternal_Damnation_Final;

/// <summary>
/// Gameplay numbers that the tests and the W14 slice rely on, kept in one place.
/// </summary>
public static class Tuning
{
    /// <summary>Survive this long (seconds) to win the slice and see the result screen.</summary>
    public const float SurviveSeconds = 120f;

    /// <summary>
    /// Highest climb (metres) a drone may make between two neighbouring 2 m path cells. Ramps and 0.5 m stair
    /// steps are under it; terrace cliffs (≈4.5 m) are over it, so drones must go around them.
    /// </summary>
    public const float FlowMaxRise = 1.6f;
}

/// <summary>What the flow field needs from the world: path-cell heights/flags and a change counter.</summary>
public interface IPathGrid
{
    int Version { get; }
    bool CellInfo(int gx, int gz, out float h, out byte flags);
}
