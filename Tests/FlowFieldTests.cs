using Eternal_Damnation_Final;
using Microsoft.Xna.Framework;

namespace EternalDamnation.Tests;

/// <summary>
/// Tests for the agent-built system: Swarm Drone pathing (FlowField), a goal-based agent whose goal is the player.
/// They drive the real FlowField over a small hand-made map, no graphics needed.
/// Break-one-number check: set Tuning.FlowMaxRise to 10 and CliffBlocksDrones fails.
/// </summary>
public class FlowFieldTests
{
    /// <summary>Hand-made map in 2 m path cells. Everything is flat ground unless a test sets a cell.</summary>
    sealed class TestGrid : IPathGrid
    {
        readonly Dictionary<(int, int), (float h, byte f)> _cells = new();
        public int Version { get; set; } = 1;
        public void Set(int gx, int gz, float h, byte flags = 0) => _cells[(gx, gz)] = (h, flags);
        public bool CellInfo(int gx, int gz, out float h, out byte flags)
        {
            if (_cells.TryGetValue((gx, gz), out var c)) { h = c.h; flags = c.f; }
            else { h = 0f; flags = 0; }
            return true;
        }
    }

    static Vector3 CellCentre(int gx, int gz, float h = 0f) => new(gx * FlowField.Cell + 1f, h, gz * FlowField.Cell + 1f);

    [Fact]
    public void CliffBlocksDrones()
    {
        // The player stands on a 4.5 m plateau (a terrace cliff) with no ramp. Drones below must not be able to reach it.
        var grid = new TestGrid();
        for (int x = -3; x <= 3; x++)
            for (int z = -3; z <= 3; z++)
                grid.Set(x, z, 4.5f);
        var flow = new FlowField();
        flow.Update(grid, CellCentre(0, 0, 4.5f));

        Assert.False(flow.Reachable(CellCentre(10, 0).X, CellCentre(10, 0).Z, out _),
            "A drone on low ground should not path up a 4.5 m cliff.");
    }

    [Fact]
    public void RampLetsDronesClimb()
    {
        // Same plateau, plus a ramp on its east side rising 1 m per cell: drones can now reach the player.
        var grid = new TestGrid();
        for (int x = -3; x <= 3; x++)
            for (int z = -3; z <= 3; z++)
                grid.Set(x, z, 4.5f);
        for (int i = 1; i <= 5; i++) grid.Set(3 + i, 0, 4.5f - i * 0.9f);
        var flow = new FlowField();
        flow.Update(grid, CellCentre(0, 0, 4.5f));

        Assert.True(flow.Reachable(CellCentre(10, 0).X, CellCentre(10, 0).Z, out _),
            "A drone should reach the plateau by the ramp.");
    }

    [Fact]
    public void DronesWalkAroundAWallToThePlayer()
    {
        // A solid wall at x = 3 from z = -6 to 6, player on the west side, drone on the east side.
        var grid = new TestGrid();
        for (int z = -6; z <= 6; z++) grid.Set(3, z, 0f, flags: 1);
        var flow = new FlowField();
        flow.Update(grid, CellCentre(0, 0));

        // Follow the flow directions cell by cell from the drone's start.
        var pos = CellCentre(6, 0);
        bool arrived = false;
        for (int step = 0; step < 200; step++)
        {
            int gx = FlowField.CellOf(pos.X), gz = FlowField.CellOf(pos.Z);
            Assert.False(gx == 3 && gz >= -6 && gz <= 6, "The drone walked into the wall.");
            if (gx == 0 && gz == 0) { arrived = true; break; }
            Assert.True(flow.Sample(pos, out Vector2 dir, out _), $"No direction at cell ({gx},{gz}).");
            pos = CellCentre(gx + Math.Sign(MathF.Round(dir.X)), gz + Math.Sign(MathF.Round(dir.Y)));
        }
        Assert.True(arrived, "The drone never reached the player.");
    }
}
