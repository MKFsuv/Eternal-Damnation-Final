using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Eternal_Damnation_Final;

/// <summary>
/// Solid, walkable box (platform, wall, crate, pillar, bridge) or ramp/wedge. Axis-aligned. Its top can slope
/// along X (Ramp=1) or Z (Ramp=2): TopA at the min edge, TopB at the max edge.
/// </summary>
public struct Block
{
    public float MinX, MaxX, MinZ, MaxZ, Bottom, TopA, TopB;
    public byte Ramp;

    public float TopMax => MathF.Max(TopA, TopB);

    public float TopAt(float x, float z)
    {
        if (Ramp == 0) return TopA;
        float t = Ramp == 1 ? (x - MinX) / (MaxX - MinX) : (z - MinZ) / (MaxZ - MinZ);
        t = MathHelper.Clamp(t, 0f, 1f);
        return TopA + (TopB - TopA) * t;
    }

    public bool Contains(float x, float z, float inflate = 0f) =>
        x >= MinX - inflate && x <= MaxX + inflate && z >= MinZ - inflate && z <= MaxZ + inflate;

    public static Block Box(float minX, float minZ, float maxX, float maxZ, float bottom, float top) =>
        new() { MinX = minX, MinZ = minZ, MaxX = maxX, MaxZ = maxZ, Bottom = bottom, TopA = top, TopB = top };
}

/// <summary>Vertical solid cylinder (trees, rocks, barrels, towers) used for collision only.</summary>
public struct Circle
{
    public float X, Z, R;
}

/// <summary>CPU result of generating one chunk (built on a worker thread).</summary>
public sealed class ChunkData
{
    public int Cx, Cz;
    public VertexPositionColorNormal[] TerrainV;
    public short[] TerrainI;
    public VertexPositionColorNormal[] LitV, GlowV;
    public Block[] Blocks;
    public Circle[] Circles;
    public float[] CellH;      // walk-surface height per 2 m cell (highest surface)
    public byte[] CellFlags;   // 1 = solid, 2 = slag
    public Vector3[] Chokes;   // lane chokepoints (ramp feet, stair feet, under bridges, wall ends, terrain ramps)
    public float MinY, MaxY;
}

/// <summary>A loaded chunk: GPU buffers plus collision/path data.</summary>
public sealed class Chunk : IDisposable
{
    public const float Size = 64f;
    public const int Cells = 32; // 2 m path cells per side

    public readonly int Cx, Cz;
    public readonly Block[] Blocks;
    public readonly Circle[] Circles;
    public readonly float[] CellH;
    public readonly byte[] CellFlags;
    public readonly Vector3[] Chokes;
    public readonly BoundingBox Bounds;

    readonly VertexBuffer _terrainVb, _litVb, _glowVb;
    readonly IndexBuffer _terrainIb;
    readonly int _terrainTris, _litTris, _glowTris;
    public int VertexCount { get; }

    public Chunk(GraphicsDevice gd, ChunkData d)
    {
        Cx = d.Cx; Cz = d.Cz;
        Blocks = d.Blocks; Circles = d.Circles; CellH = d.CellH; CellFlags = d.CellFlags; Chokes = d.Chokes ?? System.Array.Empty<Vector3>();
        Bounds = new BoundingBox(new Vector3(Cx * Size, d.MinY - 1f, Cz * Size), new Vector3((Cx + 1) * Size, d.MaxY + 12f, (Cz + 1) * Size));

        _terrainVb = new VertexBuffer(gd, VertexPositionColorNormal.Declaration, d.TerrainV.Length, BufferUsage.WriteOnly);
        _terrainVb.SetData(d.TerrainV);
        _terrainIb = new IndexBuffer(gd, IndexElementSize.SixteenBits, d.TerrainI.Length, BufferUsage.WriteOnly);
        _terrainIb.SetData(d.TerrainI);
        _terrainTris = d.TerrainI.Length / 3;

        if (d.LitV.Length >= 3)
        {
            _litVb = new VertexBuffer(gd, VertexPositionColorNormal.Declaration, d.LitV.Length, BufferUsage.WriteOnly);
            _litVb.SetData(d.LitV);
            _litTris = d.LitV.Length / 3;
        }
        if (d.GlowV.Length >= 3)
        {
            _glowVb = new VertexBuffer(gd, VertexPositionColorNormal.Declaration, d.GlowV.Length, BufferUsage.WriteOnly);
            _glowVb.SetData(d.GlowV);
            _glowTris = d.GlowV.Length / 3;
        }
        VertexCount = d.TerrainV.Length + d.LitV.Length + d.GlowV.Length;
    }

    public void DrawLit(Renderer3D r)
    {
        r.Draw(_terrainVb, _terrainIb, _terrainTris);
        if (_litVb != null) r.Draw(_litVb, _litTris);
    }

    public void DrawGlow(Renderer3D r)
    {
        if (_glowVb != null) r.Draw(_glowVb, _glowTris);
    }

    public void Dispose()
    {
        _terrainVb.Dispose();
        _terrainIb.Dispose();
        _litVb?.Dispose();
        _glowVb?.Dispose();
    }
}
