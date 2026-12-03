using System;

namespace Eternal_Damnation_Final;

/// <summary>
/// Uniform-grid spatial hash on the XZ plane, re-centred on the player every frame (the world is endless).
/// Linked lists in flat arrays → zero allocations per frame.
/// </summary>
public sealed class SpatialGrid
{
    public const float CellSize = 2f;
    public const int Dim = 128; // 256 m square around the player
    float _ox, _oz;

    public readonly int[] Head = new int[Dim * Dim];
    public readonly int[] Next;

    public SpatialGrid(int maxItems) { Next = new int[maxItems]; }

    public void Clear(float centerX, float centerZ)
    {
        _ox = centerX - Dim * CellSize * 0.5f;
        _oz = centerZ - Dim * CellSize * 0.5f;
        Array.Fill(Head, -1);
    }

    public int CellX(float x) => Math.Clamp((int)((x - _ox) / CellSize), 0, Dim - 1);
    public int CellZ(float z) => Math.Clamp((int)((z - _oz) / CellSize), 0, Dim - 1);

    public void Insert(int id, float x, float z)
    {
        int c = CellZ(z) * Dim + CellX(x);
        Next[id] = Head[c];
        Head[c] = id;
    }
}
