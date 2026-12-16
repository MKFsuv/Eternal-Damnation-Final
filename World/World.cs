using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Eternal_Damnation_Final;

/// <summary>
/// Endless streamed world. Chunks around the player are generated on worker threads and uploaded to the GPU on
/// the main thread (max 2 per frame); far chunks are disposed. Also owns every spatial query gameplay needs:
/// ground height (multi-level: terrain + platforms/bridges), movement with slide + push-out, ceilings and raycasts.
/// </summary>
public sealed class World : IPathGrid
{
    public const float Step = 0.6f;
    const int LoadRadius = 2, KeepRadius = 3;

    readonly GraphicsDevice _gd;
    readonly Dictionary<long, Chunk> _chunks = new();
    readonly HashSet<long> _pending = new();
    readonly ConcurrentQueue<ChunkData> _ready = new();
    readonly List<long> _scratch = new();
    readonly List<Chunk> _visible = new(64);
    readonly BoundingFrustum _frustum = new(Matrix.Identity);

    /// <summary>Bumps whenever chunks load/unload so path data can refresh.</summary>
    public int Version { get; private set; }
    public int LoadedCount => _chunks.Count;
    public int VisibleCount => _visible.Count;
    public int VisibleVerts { get; private set; }

    public World(GraphicsDevice gd) { _gd = gd; }

    static long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;
    public static int ChunkOf(float v) => (int)MathF.Floor(v / Chunk.Size);

    Chunk Get(int cx, int cz) => _chunks.TryGetValue(Key(cx, cz), out var c) ? c : null;
    Chunk At(float x, float z) => Get(ChunkOf(x), ChunkOf(z));

    // ---------------------------------------------------------------- streaming

    public void LoadSync(Vector3 center)
    {
        int pcx = ChunkOf(center.X), pcz = ChunkOf(center.Z);
        for (int dz = -LoadRadius; dz <= LoadRadius; dz++)
        for (int dx = -LoadRadius; dx <= LoadRadius; dx++)
        {
            long k = Key(pcx + dx, pcz + dz);
            if (_chunks.ContainsKey(k)) continue;
            _chunks[k] = new Chunk(_gd, WorldGen.Generate(pcx + dx, pcz + dz));
        }
        Version++;
    }

    public void Update(Vector3 center)
    {
        int pcx = ChunkOf(center.X), pcz = ChunkOf(center.Z);

        // Request missing chunks, nearest ring first.
        for (int ring = 0; ring <= LoadRadius; ring++)
        for (int dz = -ring; dz <= ring; dz++)
        for (int dx = -ring; dx <= ring; dx++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring) continue;
            int cx = pcx + dx, cz = pcz + dz;
            long k = Key(cx, cz);
            if (_chunks.ContainsKey(k) || _pending.Contains(k)) continue;
            _pending.Add(k);
            Task.Run(() =>
            {
                try { _ready.Enqueue(WorldGen.Generate(cx, cz)); }
                catch (Exception e) { Console.Error.WriteLine($"Chunk {cx},{cz} failed: {e}"); }
            });
        }

        // Upload finished chunks (bounded per frame to protect the frame budget).
        for (int n = 0; n < 2 && _ready.TryDequeue(out var data); n++)
        {
            long k = Key(data.Cx, data.Cz);
            _pending.Remove(k);
            if (Math.Abs(data.Cx - pcx) > KeepRadius || Math.Abs(data.Cz - pcz) > KeepRadius || _chunks.ContainsKey(k)) continue;
            _chunks[k] = new Chunk(_gd, data);
            Version++;
        }

        // Unload far chunks.
        _scratch.Clear();
        foreach (var kv in _chunks)
            if (Math.Abs(kv.Value.Cx - pcx) > KeepRadius || Math.Abs(kv.Value.Cz - pcz) > KeepRadius) _scratch.Add(kv.Key);
        for (int i = 0; i < _scratch.Count; i++)
        {
            _chunks[_scratch[i]].Dispose();
            _chunks.Remove(_scratch[i]);
            Version++;
        }
    }

    // ---------------------------------------------------------------- drawing

    public void Cull(Matrix viewProj, Vector3 camPos, float maxDist)
    {
        _frustum.Matrix = viewProj;
        _visible.Clear();
        int verts = 0;
        foreach (var kv in _chunks)
        {
            var c = kv.Value;
            float mx = (c.Cx + 0.5f) * Chunk.Size - camPos.X, mz = (c.Cz + 0.5f) * Chunk.Size - camPos.Z;
            if (MathF.Sqrt(mx * mx + mz * mz) - Chunk.Size * 0.71f > maxDist) continue;
            if (_frustum.Contains(c.Bounds) == ContainmentType.Disjoint) continue;
            _visible.Add(c);
            verts += c.VertexCount;
        }
        VisibleVerts = verts;
    }

    public void DrawLit(Renderer3D r)
    {
        for (int i = 0; i < _visible.Count; i++) _visible[i].DrawLit(r);
    }

    public void DrawGlow(Renderer3D r)
    {
        for (int i = 0; i < _visible.Count; i++) _visible[i].DrawGlow(r);
    }

    // ---------------------------------------------------------------- queries

    /// <summary>Highest walkable surface at (x,z) that is at or below y + Step (terrain, decks, ramps, crates…).</summary>
    public float GroundHeight(float x, float z, float y)
    {
        float g = TerrainFn.Height(x, z);
        var c = At(x, z);
        if (c == null) return g;
        var blocks = c.Blocks;
        for (int i = 0; i < blocks.Length; i++)
        {
            ref var b = ref blocks[i];
            if (!b.Contains(x, z)) continue;
            float top = b.TopAt(x, z);
            if (top <= y + Step && top > g) g = top;
        }
        return g;
    }

    /// <summary>Highest surface at (x,z), ignoring the entity's height (spawning, path cells).</summary>
    public float SurfaceTop(float x, float z) => GroundHeight(x, z, 10000f);

    /// <summary>Lowest block underside above y (for head bumps), or +inf.</summary>
    public float Ceiling(float x, float z, float y)
    {
        float best = float.PositiveInfinity;
        var c = At(x, z);
        if (c == null) return best;
        var blocks = c.Blocks;
        for (int i = 0; i < blocks.Length; i++)
        {
            ref var b = ref blocks[i];
            if (b.Bottom > y + 0.05f && b.Bottom < best && b.Contains(x, z)) best = b.Bottom;
        }
        return best;
    }

    bool TerrainBlocked(float x, float z, float y, float fromX, float fromZ, float maxSlope)
    {
        float h = TerrainFn.Height(x, z);
        if (h > y + Step) return true;
        float h0 = TerrainFn.Height(fromX, fromZ);
        if (h > y + 0.05f && MathF.Abs(y - h0) < 0.35f)
        {
            float dx = x - fromX, dz = z - fromZ;
            float dist = MathF.Sqrt(dx * dx + dz * dz);
            if (dist > 1e-4f && (h - h0) / dist > maxSlope) return true;
        }
        return false;
    }

    /// <summary>
    /// Horizontal move with collision: terrain cliffs block (with sliding along each axis), then solid blocks and
    /// circle props push the body out. bodyH = body height used to ignore decks you're walking under.
    /// Returns true if anything blocked or pushed.
    /// </summary>
    public bool Move(ref Vector3 pos, Vector2 delta, float radius, float bodyH, float maxSlope)
    {
        bool hit = false;
        float nx = pos.X + delta.X, nz = pos.Z + delta.Y;
        if (TerrainBlocked(nx, nz, pos.Y, pos.X, pos.Z, maxSlope))
        {
            hit = true;
            if (!TerrainBlocked(nx, pos.Z, pos.Y, pos.X, pos.Z, maxSlope)) nz = pos.Z;
            else if (!TerrainBlocked(pos.X, nz, pos.Y, pos.X, pos.Z, maxSlope)) nx = pos.X;
            else { nx = pos.X; nz = pos.Z; }
        }
        pos.X = nx;
        pos.Z = nz;
        return ResolveSolids(ref pos, radius, bodyH) || hit;
    }

    bool ResolveSolids(ref Vector3 pos, float radius, float bodyH)
    {
        bool hit = false;
        const float maxCircle = 2.5f;
        int x0 = ChunkOf(pos.X - radius - maxCircle), x1 = ChunkOf(pos.X + radius + maxCircle);
        int z0 = ChunkOf(pos.Z - radius - maxCircle), z1 = ChunkOf(pos.Z + radius + maxCircle);
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
        {
            var c = Get(cx, cz);
            if (c == null) continue;
            var blocks = c.Blocks;
            for (int i = 0; i < blocks.Length; i++)
            {
                ref var b = ref blocks[i];
                if (b.Bottom >= pos.Y + bodyH) continue;           // deck overhead
                if (!b.Contains(pos.X, pos.Z, radius)) continue;
                float qx = MathHelper.Clamp(pos.X, b.MinX, b.MaxX), qz = MathHelper.Clamp(pos.Z, b.MinZ, b.MaxZ);
                if (b.TopAt(qx, qz) <= pos.Y + Step) continue;     // low enough to step onto
                float dx = pos.X - qx, dz = pos.Z - qz;
                float d2 = dx * dx + dz * dz;
                if (d2 >= radius * radius) continue;
                hit = true;
                if (d2 > 1e-8f)
                {
                    float d = MathF.Sqrt(d2), push = (radius - d) / d;
                    pos.X += dx * push;
                    pos.Z += dz * push;
                }
                else
                {
                    // Centre inside the box: leave by the nearest face.
                    float l = pos.X - b.MinX, r = b.MaxX - pos.X, f = pos.Z - b.MinZ, k = b.MaxZ - pos.Z;
                    float m = MathF.Min(MathF.Min(l, r), MathF.Min(f, k));
                    if (m == l) pos.X = b.MinX - radius;
                    else if (m == r) pos.X = b.MaxX + radius;
                    else if (m == f) pos.Z = b.MinZ - radius;
                    else pos.Z = b.MaxZ + radius;
                }
            }
            var circles = c.Circles;
            for (int i = 0; i < circles.Length; i++)
            {
                ref var ci = ref circles[i];
                float dx = pos.X - ci.X, dz = pos.Z - ci.Z, min = ci.R + radius;
                float d2 = dx * dx + dz * dz;
                if (d2 >= min * min || d2 < 1e-8f) continue;
                if (TerrainFn.Height(ci.X, ci.Z) + 3f < pos.Y) continue; // standing on a deck above it
                float d = MathF.Sqrt(d2), push = (min - d) / d;
                pos.X += dx * push;
                pos.Z += dz * push;
                hit = true;
            }
        }
        return hit;
    }

    /// <summary>Ray vs terrain and solid blocks. Returns hit distance or tMax.</summary>
    public float Raycast(Vector3 o, Vector3 d, float tMin, float tMax)
    {
        float best = TerrainFn.RayMarch(o, d, tMin, tMax);
        Vector3 e = o + d * best;
        int x0 = ChunkOf(MathF.Min(o.X, e.X)), x1 = ChunkOf(MathF.Max(o.X, e.X));
        int z0 = ChunkOf(MathF.Min(o.Z, e.Z)), z1 = ChunkOf(MathF.Max(o.Z, e.Z));
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
        {
            var c = Get(cx, cz);
            if (c == null) continue;
            var blocks = c.Blocks;
            for (int i = 0; i < blocks.Length; i++)
            {
                ref var b = ref blocks[i];
                if (RayBox(o, d, b.MinX, b.Bottom, b.MinZ, b.MaxX, b.TopMax, b.MaxZ, out float t) && t >= tMin && t < best)
                {
                    if (b.Ramp != 0)
                    {
                        // Ramps are wedges: accept only if the hit point is under the sloped top.
                        Vector3 p = o + d * t;
                        if (p.Y > b.TopAt(p.X, p.Z) + 0.05f) continue;
                    }
                    best = t;
                }
            }
        }
        return best;
    }

    static bool RayBox(Vector3 o, Vector3 d, float minX, float minY, float minZ, float maxX, float maxY, float maxZ, out float t)
    {
        float tmin = float.NegativeInfinity, tmax = float.PositiveInfinity;
        t = 0f;
        if (!Slab(o.X, d.X, minX, maxX, ref tmin, ref tmax)) return false;
        if (!Slab(o.Y, d.Y, minY, maxY, ref tmin, ref tmax)) return false;
        if (!Slab(o.Z, d.Z, minZ, maxZ, ref tmin, ref tmax)) return false;
        if (tmax < 0f) return false;
        t = MathF.Max(tmin, 0f);
        return true;
    }

    static bool Slab(float o, float d, float min, float max, ref float tmin, ref float tmax)
    {
        if (MathF.Abs(d) < 1e-8f) return o >= min && o <= max;
        float inv = 1f / d, t0 = (min - o) * inv, t1 = (max - o) * inv;
        if (t0 > t1) (t0, t1) = (t1, t0);
        if (t0 > tmin) tmin = t0;
        if (t1 < tmax) tmax = t1;
        return tmin <= tmax;
    }

    /// <summary>Path-cell info for flow fields (2 m cells, global cell coords). False if the chunk isn't loaded.</summary>
    public bool CellInfo(int gx, int gz, out float h, out byte flags)
    {
        int cx = gx >= 0 ? gx / Chunk.Cells : (gx - Chunk.Cells + 1) / Chunk.Cells;
        int cz = gz >= 0 ? gz / Chunk.Cells : (gz - Chunk.Cells + 1) / Chunk.Cells;
        var c = Get(cx, cz);
        if (c == null) { h = 0f; flags = 1; return false; }
        int i = gx - cx * Chunk.Cells, j = gz - cz * Chunk.Cells;
        h = c.CellH[j * Chunk.Cells + i];
        flags = c.CellFlags[j * Chunk.Cells + i];
        return true;
    }

    /// <summary>Fills `buffer` with lane chokepoints from loaded chunks within maxDist (XZ) of center. Returns the count.</summary>
    public int CollectChokes(Vector3 center, float maxDist, Vector3[] buffer)
    {
        int n = 0;
        int x0 = ChunkOf(center.X - maxDist), x1 = ChunkOf(center.X + maxDist);
        int z0 = ChunkOf(center.Z - maxDist), z1 = ChunkOf(center.Z + maxDist);
        float md2 = maxDist * maxDist;
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
        {
            var c = Get(cx, cz);
            if (c == null) continue;
            var ch = c.Chokes;
            for (int i = 0; i < ch.Length && n < buffer.Length; i++)
            {
                float dx = ch[i].X - center.X, dz = ch[i].Z - center.Z;
                if (dx * dx + dz * dz <= md2) buffer[n++] = ch[i];
            }
        }
        return n;
    }

    /// <summary>True if (x,z,y) is standing on molten slag (terrain level, not on a deck).</summary>
    public static bool OnSlag(Vector3 p) =>
        MathF.Abs(p.Y - TerrainFn.Height(p.X, p.Z)) < 0.25f && TerrainFn.IsSlag(p.X, p.Z);
}
