using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

/// <summary>
/// Horde pathing: one breadth-first flow field toward the player over 2 m cells (224 m square around them),
/// shared by every enemy, so the cost doesn't grow with enemy count. A cell can be entered from a neighbour if the climb is
/// at most MaxRise (ramps, stairs, 0.5 m steps); dropping down any height is allowed (enemies leap off ledges).
/// Solid props and molten slag are avoided. Rebuilt only when the player changes cell or chunks load/unload.
/// </summary>
public sealed class FlowField
{
    public const int N = 112;
    public const float Cell = 2f;
    const float MaxRise = Tuning.FlowMaxRise;

    readonly float[] _h = new float[N * N];
    readonly byte[] _f = new byte[N * N];
    readonly int[] _dist = new int[N * N];
    readonly sbyte[] _dx = new sbyte[N * N], _dz = new sbyte[N * N];
    readonly int[] _queue = new int[N * N];
    int _ox, _oz, _lastPx = int.MinValue, _lastPz = int.MinValue, _lastVersion = -1;

    public static int CellOf(float v) => (int)MathF.Floor(v / Cell);

    public void Invalidate() => _lastVersion = -1;

    public void Update(IPathGrid w, Vector3 target)
    {
        int px = CellOf(target.X), pz = CellOf(target.Z);
        if (px == _lastPx && pz == _lastPz && w.Version == _lastVersion) return;
        _lastPx = px; _lastPz = pz; _lastVersion = w.Version;
        _ox = px - N / 2;
        _oz = pz - N / 2;

        for (int j = 0; j < N; j++)
        for (int i = 0; i < N; i++)
        {
            int c = j * N + i;
            if (!w.CellInfo(_ox + i, _oz + j, out _h[c], out _f[c])) _f[c] = 1;
            _dist[c] = -1;
            _dx[c] = 0; _dz[c] = 0;
        }

        // BFS outward from the player's cell (4-neighbour).
        int start = (pz - _oz) * N + (px - _ox);
        _h[start] = MathF.Min(_h[start], target.Y); // player may stand under a deck: use their actual height
        _dist[start] = 0;
        int head = 0, tail = 0;
        _queue[tail++] = start;
        while (head < tail)
        {
            int c = _queue[head++];
            int ci = c % N, cj = c / N;
            int nd = _dist[c] + 1;
            float hc = _h[c];
            for (int k = 0; k < 4; k++)
            {
                int ni = ci + (k == 0 ? 1 : k == 1 ? -1 : 0), nj = cj + (k == 2 ? 1 : k == 3 ? -1 : 0);
                if ((uint)ni >= N || (uint)nj >= N) continue;
                int n = nj * N + ni;
                if (_dist[n] != -1 || (_f[n] & 3) != 0) continue;
                if (hc - _h[n] > MaxRise) continue; // an enemy at n would have to climb too high to reach c
                _dist[n] = nd;
                _queue[tail++] = n;
            }
        }

        // Each reached cell points at its best reachable neighbour (8-way).
        for (int j = 0; j < N; j++)
        for (int i = 0; i < N; i++)
        {
            int c = j * N + i;
            int d = _dist[c];
            if (d <= 0) continue;
            int best = d;
            sbyte bx = 0, bz = 0;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dz == 0) continue;
                int ni = i + dx, nj = j + dz;
                if ((uint)ni >= N || (uint)nj >= N) continue;
                int n = nj * N + ni;
                int nd = _dist[n];
                if (nd < 0 || nd >= best) continue;
                if (_h[n] - _h[c] > MaxRise) continue;
                if (dx != 0 && dz != 0 && (_dist[j * N + ni] < 0 || _dist[nj * N + i] < 0)) continue; // no corner cutting
                best = nd;
                bx = (sbyte)dx; bz = (sbyte)dz;
            }
            _dx[c] = bx; _dz[c] = bz;
        }
    }

    /// <summary>Direction toward the player along walkable ground. False if the cell is unreached / out of field.</summary>
    public bool Sample(Vector3 pos, out Vector2 dir, out int dist)
    {
        dir = Vector2.Zero;
        dist = -1;
        int i = CellOf(pos.X) - _ox, j = CellOf(pos.Z) - _oz;
        if ((uint)i >= N || (uint)j >= N) return false;
        int c = j * N + i;
        dist = _dist[c];
        if (dist <= 0 || (_dx[c] == 0 && _dz[c] == 0)) return false;
        dir = new Vector2(_dx[c], _dz[c]);
        dir.Normalize();
        return true;
    }

    /// <summary>True if an enemy placed at (x,z) could path to the player; h = that cell's surface height.</summary>
    public bool Reachable(float x, float z, out float h)
    {
        h = 0f;
        int i = CellOf(x) - _ox, j = CellOf(z) - _oz;
        if ((uint)i >= N || (uint)j >= N) return false;
        int c = j * N + i;
        h = _h[c];
        return _dist[c] > 0;
    }
}
