using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

/// <summary>
/// Deterministic AI Wasteland chunk generator (seeded by chunk coords, so the same place always looks the same).
/// Runs on worker threads: touches only its own builders and pure terrain functions.
/// Produces: terrain mesh, walkable structures (platforms + ramps, overpasses + stairs, walls, crate stacks,
/// server bunkers), dense props and glowing AI details.
/// </summary>
public static partial class WorldGen
{
    const float S = Chunk.Size;
    const int TN = 65; // terrain verts per side (1 m grid)

    static readonly Color Steel = new(78, 80, 92), SteelLight = new(116, 118, 130), SteelDark = new(40, 40, 48),
        Floor = new(98, 100, 110), Under = new(34, 32, 38), Hazard = new(222, 182, 30), HazardDark = new(32, 30, 28),
        Concrete = new(94, 86, 84), ConcreteDark = new(58, 52, 54), ConcreteTop = new(108, 98, 92),
        CrateC = new(124, 86, 46), CrateDark = new(82, 54, 28), CrateTop = new(140, 100, 56),
        Container = new(124, 34, 28), ContainerDark = new(76, 20, 18),
        Bark = new(72, 46, 30), BarkDark = new(44, 28, 20), RockA = new(96, 86, 88), RockB = new(56, 48, 52),
        Bone = new(214, 204, 180), BoneTip = new(244, 238, 222), Cable = new(26, 24, 28), CableHi = new(48, 44, 50),
        GrassC = new(70, 64, 34), GrassTip = new(128, 108, 58), Rust = new(116, 62, 38), RustDark = new(70, 38, 26),
        BarrelRed = new(150, 28, 22), BarrelYel = new(196, 150, 30), Stone = new(70, 52, 56), StoneTop = new(96, 66, 64),
        Door = new(110, 14, 12),
        Brick = new(128, 66, 52), BrickDark = new(88, 46, 38), BrickTop = new(116, 84, 72), Soot = new(44, 38, 40),
        Glass = new(20, 22, 30), Rubber = new(30, 28, 30), CarBody = new(96, 104, 112), CarRust = new(120, 70, 44),
        GlowRed = new(255, 40, 20), GlowDim = new(150, 16, 10), GlowAmber = new(255, 150, 30), GlowYellow = new(255, 220, 90);

    /// <summary>Texture material for a world-palette colour (structures and props texture themselves by colour).</summary>
    static readonly Dictionary<uint, byte> _worldMat = BuildWorldMat();
    static Dictionary<uint, byte> BuildWorldMat()
    {
        var d = new Dictionary<uint, byte>();
        void Add(byte m, params Color[] cs) { foreach (var c in cs) d[c.PackedValue] = m; }
        Add(Mat.Metal, Steel, SteelLight, SteelDark, Floor, Under, Hazard, HazardDark, Container, ContainerDark,
            Rust, RustDark, BarrelRed, BarrelYel, Door, Cable, CableHi);
        Add(Mat.Concrete, Concrete, ConcreteDark, ConcreteTop, Stone, StoneTop, Soot);
        Add(Mat.Brick, Brick, BrickDark, BrickTop);
        Add(Mat.Metal, CarBody, CarRust, Rubber);
        Add(Mat.None, Glass);
        Add(Mat.Wood, CrateC, CrateDark, CrateTop);
        Add(Mat.Bark, Bark, BarkDark);
        Add(Mat.Rock, RockA, RockB);
        Add(Mat.Shell, Bone, BoneTip);
        Add(Mat.None, GrassC, GrassTip);
        return d;
    }
    static byte WorldMat(Color c) => _worldMat.TryGetValue(c.PackedValue, out byte m) ? m : Mat.Shell;

    public static ChunkData Generate(int cx, int cz)
    {
        var d = new ChunkData { Cx = cx, Cz = cz };
        float ox = cx * S, oz = cz * S;
        var rng = new Random(Seed(cx, cz));
        var lit = new MeshBuilder { Auto = WorldMat, Round = 0.3f, BeamSides = 8 };
        var glow = new MeshBuilder { BeamSides = 6 };
        var blocks = new List<Block>();
        var circles = new List<Circle>();

        BuildTerrain(d, ox, oz, glow, rng);

        Vector2 gate = TerrainFn.GatePos;
        _chokes ??= new List<Vector3>();
        _chokes.Clear();
        if (gate.X >= ox && gate.X < ox + S && gate.Y >= oz && gate.Y < oz + S)
        {
            BuildGate(lit, glow, blocks, circles);
            Choke(new Vector2(gate.X - 8f, gate.Y + 4f));
            Choke(new Vector2(gate.X + 8f, gate.Y + 4f));
        }

        BuildCity(lit, glow, blocks, circles, ox, oz, rng);

        BuildProps(lit, glow, blocks, circles, ox, oz, rng);

        // Path cells: highest walk surface + flags.
        var cellH = new float[Chunk.Cells * Chunk.Cells];
        var cellF = new byte[Chunk.Cells * Chunk.Cells];
        float maxY = d.MaxY;
        for (int j = 0; j < Chunk.Cells; j++)
        for (int i = 0; i < Chunk.Cells; i++)
        {
            float x = ox + i * 2 + 1, z = oz + j * 2 + 1;
            TerrainFn.Sample(x, z, out float h, out float slag, out _);
            byte f = slag > 0.5f ? (byte)2 : (byte)0;
            foreach (var b in blocks)
            {
                if (x + 1f < b.MinX || x - 1f > b.MaxX || z + 1f < b.MinZ || z - 1f > b.MaxZ) continue;
                float top = b.TopAt(MathHelper.Clamp(x, b.MinX, b.MaxX), MathHelper.Clamp(z, b.MinZ, b.MaxZ));
                if (top > h) { h = top; f &= 1; }
            }
            foreach (var c in circles)
            {
                float dx = x - c.X, dz = z - c.Z, rr = c.R + 0.6f;
                if (dx * dx + dz * dz < rr * rr) f |= 1;
            }
            cellH[j * Chunk.Cells + i] = h;
            cellF[j * Chunk.Cells + i] = f;
        }
        foreach (var b in blocks) maxY = MathF.Max(maxY, b.TopMax + 3f);

        d.CellH = cellH;
        d.CellFlags = cellF;
        d.MaxY = maxY;
        d.Blocks = blocks.ToArray();
        d.Circles = circles.ToArray();

        // Terrain ramps (walkable slopes between terraces) are natural lanes too.
        int terrainChokes = 0;
        for (int j = 4; j < S && terrainChokes < 4; j += 8)
        for (int i = 4; i < S && terrainChokes < 4; i += 8)
        {
            float x = ox + i, z = oz + j;
            if (TerrainFn.RampMask(x, z) < 0.6f) continue;
            float sx = TerrainFn.Height(x + 1, z) - TerrainFn.Height(x - 1, z), sz = TerrainFn.Height(x, z + 1) - TerrainFn.Height(x, z - 1);
            float slope = MathF.Sqrt(sx * sx + sz * sz) * 0.5f;
            if (slope < 0.15f || slope > 0.6f || TerrainFn.IsSlag(x, z) || InsideBlocks(blocks, x, z, 1.5f)) continue;
            Choke(new Vector2(x, z));
            terrainChokes++;
        }
        d.Chokes = _chokes.ToArray();
        d.Lit = lit.Build();
        d.GlowV = glow.Build().V;
        return d;
    }

    // Chokepoints found while generating this chunk (worker-thread local).
    [ThreadStatic] static List<Vector3> _chokes;

    static void Choke(Vector2 p) => _chokes.Add(new Vector3(p.X, TerrainFn.Height(p.X, p.Y), p.Y));

    static int Seed(int cx, int cz)
    {
        unchecked { return (cx * 73856093) ^ (cz * 19349663) ^ 0x5EED1; }
    }

    static float R(Random r) => r.NextSingle();
    static float Range(Random r, float a, float b) => a + (b - a) * r.NextSingle();

    // ======================= TERRAIN =======================

    static void BuildTerrain(ChunkData d, float ox, float oz, MeshBuilder glow, Random rng)
    {
        var v = new VertexPositionColorNormal[TN * TN];
        var mats = new byte[TN * TN];
        float minY = float.MaxValue, maxY = float.MinValue;
        for (int j = 0; j < TN; j++)
        for (int i = 0; i < TN; i++)
        {
            float x = ox + i, z = oz + j;
            TerrainFn.Sample(x, z, out float h, out float slag, out float pad);
            float dx = TerrainFn.Height(x + 0.5f, z) - TerrainFn.Height(x - 0.5f, z);
            float dz = TerrainFn.Height(x, z + 0.5f) - TerrainFn.Height(x, z - 0.5f);
            var n = Vector3.Normalize(new Vector3(-dx, 1f, -dz));
            v[j * TN + i] = new VertexPositionColorNormal(new Vector3(x, h, z), TerrainFn.ColorAt(x, z, h, n.Y, slag, pad), n);
            mats[j * TN + i] = TerrainFn.MatAt(x, z, n.Y, slag, pad);
            minY = MathF.Min(minY, h);
            maxY = MathF.Max(maxY, h);
        }
        // Expanded to a triangle list grouped by material (each triangle takes its vertices' majority material).
        var ter = new MeshBuilder();
        void T(int a, int b, int c)
        {
            byte ma = mats[a], mb = mats[b], mc = mats[c];
            ter.Mat = mb == mc ? mb : ma;
            ter.TriSmooth(v[a].Position, v[a].Normal, v[a].Color, v[b].Position, v[b].Normal, v[b].Color, v[c].Position, v[c].Normal, v[c].Color);
        }
        for (int j = 0; j < TN - 1; j++)
        for (int i = 0; i < TN - 1; i++)
        {
            int a = j * TN + i, b = a + 1, c = a + TN, e = c + 1;
            T(a, c, b);
            T(b, c, e);
        }
        d.Terrain = ter.Build();
        d.MinY = minY;
        d.MaxY = maxY;

        // Glowing AI grid lines on tech pads (every 8 m).
        for (int line = 0; line < 8; line++)
        {
            float g = line * 8f;
            for (float t = 0; t < S; t += 2f)
            {
                GridSeg(glow, ox + g, oz + t, ox + g, oz + t + 2f);
                GridSeg(glow, ox + t, oz + g, ox + t + 2f, oz + g);
            }
        }

        // Ember vents bubbling in the slag.
        for (int i = 0; i < 10; i++)
        {
            float x = ox + Range(rng, 2, S - 2), z = oz + Range(rng, 2, S - 2);
            if (!TerrainFn.IsSlag(x, z)) continue;
            float h = TerrainFn.Height(x, z);
            glow.Cone(new(x, h, z), 0.5f, 0.9f + R(rng) * 0.8f, 4, GlowAmber, GlowYellow);
        }
    }

    static bool TechAt(float x, float z) => TerrainFn.PadMask(x, z) > 0.75f && TerrainFn.TechPad(x, z);

    static void GridSeg(MeshBuilder glow, float x0, float z0, float x1, float z1)
    {
        if (!TechAt(x0, z0) || !TechAt(x1, z1)) return;
        float y0 = TerrainFn.Height(x0, z0), y1 = TerrainFn.Height(x1, z1);
        if (MathF.Abs(y0 - y1) > 0.3f) return;
        const float hw = 0.07f, lift = 0.05f;
        if (x0 == x1)
            glow.Quad(new(x0 - hw, y0 + lift, z0), new(x0 + hw, y0 + lift, z0), new(x1 + hw, y1 + lift, z1), new(x1 - hw, y1 + lift, z1), GlowDim, Vector3.UnitY);
        else
            glow.Quad(new(x0, y0 + lift, z0 - hw), new(x0, y0 + lift, z0 + hw), new(x1, y1 + lift, z1 + hw), new(x1, y1 + lift, z1 - hw), GlowDim, Vector3.UnitY);
    }

    // ======================= BLOCK MESHES =======================

    static void DrawBlock(MeshBuilder b, in Block k, Color side, Color sideTop, Color top, bool hazardRamp = false, bool bottom = false)
    {
        b.Xf = Matrix.Identity;
        if (k.Ramp == 0 && b.Round > 0f)
        {
            // Rounded edges (bevel scales with the block, capped by the builder's Round).
            float r = MathF.Min(b.Round, 0.06f * MathF.Max(k.MaxX - k.MinX, k.MaxZ - k.MinZ) + 0.05f);
            b.RoundBox(new(k.MinX, k.Bottom, k.MinZ), new(k.MaxX, k.TopA, k.MaxZ), r, side, top, Under, sideTop);
            return;
        }
        float x0 = k.MinX, x1 = k.MaxX, z0 = k.MinZ, z1 = k.MaxZ, yb = k.Bottom;
        float t00 = k.TopAt(x0, z0), t10 = k.TopAt(x1, z0), t11 = k.TopAt(x1, z1), t01 = k.TopAt(x0, z1);

        if (k.Ramp != 0 && hazardRamp)
        {
            const int n = 8;
            for (int s = 0; s < n; s++)
            {
                float a = s / (float)n, c = (s + 1) / (float)n;
                Color col = (s & 1) == 0 ? Hazard : HazardDark;
                if (k.Ramp == 1)
                {
                    float xa = MathHelper.Lerp(x0, x1, a), xc = MathHelper.Lerp(x0, x1, c);
                    float ya = k.TopAt(xa, z0), yc = k.TopAt(xc, z0);
                    b.Quad(new(xa, ya, z0), new(xc, yc, z0), new(xc, yc, z1), new(xa, ya, z1), col, Vector3.UnitY);
                }
                else
                {
                    float za = MathHelper.Lerp(z0, z1, a), zc = MathHelper.Lerp(z0, z1, c);
                    float ya = k.TopAt(x0, za), yc = k.TopAt(x0, zc);
                    b.Quad(new(x0, ya, za), new(x1, ya, za), new(x1, yc, zc), new(x0, yc, zc), col, Vector3.UnitY);
                }
            }
        }
        else b.Quad(new(x0, t00, z0), new(x1, t10, z0), new(x1, t11, z1), new(x0, t01, z1), top, Vector3.UnitY);

        Side(b, new(x0, yb, z0), new(x1, yb, z0), new(x1, t10, z0), new(x0, t00, z0), side, sideTop, -Vector3.UnitZ);
        Side(b, new(x0, yb, z1), new(x1, yb, z1), new(x1, t11, z1), new(x0, t01, z1), side, sideTop, Vector3.UnitZ);
        Side(b, new(x0, yb, z0), new(x0, yb, z1), new(x0, t01, z1), new(x0, t00, z0), side, sideTop, -Vector3.UnitX);
        Side(b, new(x1, yb, z0), new(x1, yb, z1), new(x1, t11, z1), new(x1, t10, z0), side, sideTop, Vector3.UnitX);
        if (bottom) b.Quad(new(x0, yb, z0), new(x1, yb, z0), new(x1, yb, z1), new(x0, yb, z1), Under, -Vector3.UnitY);
    }

    static void Side(MeshBuilder b, Vector3 a0, Vector3 a1, Vector3 b1, Vector3 b0, Color cb, Color ct, Vector3 outward)
    {
        b.Tri(a0, a1, b1, cb, cb, ct, outward);
        b.Tri(a0, b1, b0, cb, ct, ct, outward);
    }

    static void EdgeGlow(MeshBuilder glow, in Block k, Color col)
    {
        glow.Xf = Matrix.Identity;
        float y = k.TopA + 0.06f;
        glow.Beam(new(k.MinX, y, k.MinZ), new(k.MaxX, y, k.MinZ), 0.05f, col);
        glow.Beam(new(k.MinX, y, k.MaxZ), new(k.MaxX, y, k.MaxZ), 0.05f, col);
        glow.Beam(new(k.MinX, y, k.MinZ), new(k.MinX, y, k.MaxZ), 0.05f, col);
        glow.Beam(new(k.MaxX, y, k.MinZ), new(k.MaxX, y, k.MaxZ), 0.05f, col);
    }

    // ======================= STRUCTURES =======================

    static bool GroundRange(float x0, float z0, float x1, float z1, out float min, out float max)
    {
        min = float.MaxValue; max = float.MinValue;
        for (int j = 0; j <= 4; j++)
        for (int i = 0; i <= 4; i++)
        {
            float x = MathHelper.Lerp(x0, x1, i / 4f), z = MathHelper.Lerp(z0, z1, j / 4f);
            TerrainFn.Sample(x, z, out float h, out float slag, out _);
            if (slag > 0.2f) return false;
            min = MathF.Min(min, h);
            max = MathF.Max(max, h);
        }
        return true;
    }

    static bool Fits(List<Block> existing, List<Block> cand, float ox, float oz)
    {
        Vector2 gate = TerrainFn.GatePos;
        foreach (var c in cand)
        {
            if (c.MinX < ox + 0.5f || c.MaxX > ox + S - 0.5f || c.MinZ < oz + 0.5f || c.MaxZ > oz + S - 0.5f) return false;
            float mx = (c.MinX + c.MaxX) * 0.5f, mz = (c.MinZ + c.MaxZ) * 0.5f;
            if (Vector2.Distance(new Vector2(mx, mz), gate) < 18f) return false;
            if (c.MinX < 7f && c.MaxX > -7f && c.MinZ < 7f && c.MaxZ > -7f) return false; // spawn point
            foreach (var e in existing)
                if (c.MinX < e.MaxX + 2f && c.MaxX > e.MinX - 2f && c.MinZ < e.MaxZ + 2f && c.MaxZ > e.MinZ - 2f) return false;
        }
        return true;
    }

    static bool TryStructure(MeshBuilder lit, MeshBuilder glow, List<Block> blocks, float ox, float oz, Random rng)
    {
        float px = ox + Range(rng, 10, S - 10), pz = oz + Range(rng, 10, S - 10);
        float roll = R(rng);
        var cand = new List<Block>();
        if (roll < 0.3f) return Platform(lit, glow, blocks, cand, px, pz, ox, oz, rng);
        if (roll < 0.5f) return Overpass(lit, glow, blocks, cand, px, pz, ox, oz, rng);
        if (roll < 0.7f) return Walls(lit, glow, blocks, cand, px, pz, ox, oz, rng);
        if (roll < 0.85f) return Crates(lit, blocks, cand, px, pz, ox, oz, rng);
        return Bunker(lit, glow, blocks, cand, px, pz, ox, oz, rng);
    }

    /// <summary>Raised steel deck on pillars, reached by a hazard-striped ramp; you can walk underneath.</summary>
    static bool Platform(MeshBuilder lit, MeshBuilder glow, List<Block> blocks, List<Block> cand, float px, float pz, float ox, float oz, Random rng)
    {
        float w = Range(rng, 8, 13), dp = Range(rng, 8, 13), hgt = Range(rng, 3.4f, 5.2f);
        float x0 = px - w / 2, x1 = px + w / 2, z0 = pz - dp / 2, z1 = pz + dp / 2;
        if (!GroundRange(x0, z0, x1, z1, out float gmin, out float gmax) || gmax - gmin > 2.2f) return false;
        float top = gmax + hgt;
        var slab = Block.Box(x0, z0, x1, z1, top - 0.6f, top);
        cand.Add(slab);
        var pillars = new Block[4];
        pillars[0] = Block.Box(x0 + 0.3f, z0 + 0.3f, x0 + 1.1f, z0 + 1.1f, gmin - 1f, top - 0.6f);
        pillars[1] = Block.Box(x1 - 1.1f, z0 + 0.3f, x1 - 0.3f, z0 + 1.1f, gmin - 1f, top - 0.6f);
        pillars[2] = Block.Box(x0 + 0.3f, z1 - 1.1f, x0 + 1.1f, z1 - 0.3f, gmin - 1f, top - 0.6f);
        pillars[3] = Block.Box(x1 - 1.1f, z1 - 1.1f, x1 - 0.3f, z1 - 0.3f, gmin - 1f, top - 0.6f);
        cand.AddRange(pillars);

        int side = rng.Next(4);
        if (!Ramp(cand, side, x0, z0, x1, z1, px, pz, top, out Block ramp)) return false;
        cand.Add(ramp);

        // Server box on the deck (solid, cover up top).
        float sx = R(rng) < 0.5f ? x0 + 1.2f : x1 - 2.4f, sz = R(rng) < 0.5f ? z0 + 1.2f : z1 - 2.4f;
        var server = Block.Box(sx, sz, sx + 1.2f, sz + 1.2f, top, top + 2.1f);
        cand.Add(server);

        if (!Fits(blocks, cand, ox, oz)) return false;
        blocks.AddRange(cand);
        // Chokepoint: the foot of the ramp.
        Choke(side switch { 0 => new Vector2(ramp.MaxX + 2f, pz), 1 => new Vector2(ramp.MinX - 2f, pz), 2 => new Vector2(px, ramp.MaxZ + 2f), _ => new Vector2(px, ramp.MinZ - 2f) });

        DrawBlock(lit, slab, Steel, SteelLight, Floor, bottom: true);
        foreach (var p in pillars) DrawBlock(lit, p, SteelDark, Steel, Steel);
        DrawBlock(lit, ramp, Steel, SteelLight, Floor, hazardRamp: true);
        DrawBlock(lit, server, SteelDark, Steel, SteelDark);
        ServerLeds(glow, server);
        EdgeGlow(glow, slab, GlowDim);
        return true;
    }

    static bool Ramp(List<Block> cand, int side, float x0, float z0, float x1, float z1, float px, float pz, float top, out Block ramp)
    {
        ramp = default;
        const float slope = 0.42f, hw = 1.6f;
        float len = 8f;
        for (int iter = 0; iter < 2; iter++)
        {
            float ex = side == 0 ? x1 + len : side == 1 ? x0 - len : px;
            float ez = side == 2 ? z1 + len : side == 3 ? z0 - len : pz;
            float g = TerrainFn.Height(ex, ez);
            len = MathF.Max(3f, (top - g) / slope);
        }
        float rx0, rx1, rz0, rz1;
        switch (side)
        {
            case 0: rx0 = x1; rx1 = x1 + len; rz0 = pz - hw; rz1 = pz + hw; break;
            case 1: rx0 = x0 - len; rx1 = x0; rz0 = pz - hw; rz1 = pz + hw; break;
            case 2: rx0 = px - hw; rx1 = px + hw; rz0 = z1; rz1 = z1 + len; break;
            default: rx0 = px - hw; rx1 = px + hw; rz0 = z0 - len; rz1 = z0; break;
        }
        if (!GroundRange(rx0, rz0, rx1, rz1, out float gmin, out float gmax) || gmax > top - 0.5f) return false;
        float far = side switch
        {
            0 => TerrainFn.Height(rx1, pz), 1 => TerrainFn.Height(rx0, pz),
            2 => TerrainFn.Height(px, rz1), _ => TerrainFn.Height(px, rz0)
        } + 0.05f;
        ramp = new Block
        {
            MinX = rx0, MaxX = rx1, MinZ = rz0, MaxZ = rz1, Bottom = gmin - 1f,
            Ramp = (byte)(side <= 1 ? 1 : 2),
            TopA = side == 0 || side == 2 ? top : far,
            TopB = side == 0 || side == 2 ? far : top,
        };
        return true;
    }

    /// <summary>Two concrete towers joined by a steel bridge, with stairs up one tower. Walk under the bridge.</summary>
    static bool Overpass(MeshBuilder lit, MeshBuilder glow, List<Block> blocks, List<Block> cand, float px, float pz, float ox, float oz, Random rng)
    {
        bool alongX = rng.Next(2) == 0;
        float span = Range(rng, 12, 18), ts = 4f, hgt = Range(rng, 5f, 7f);
        float off = span / 2 + ts / 2;
        Vector2 a = alongX ? new(px - off, pz) : new(px, pz - off);
        Vector2 c = alongX ? new(px + off, pz) : new(px, pz + off);
        if (!GroundRange(a.X - 2, a.Y - 2, a.X + 2, a.Y + 2, out float amin, out float amax)) return false;
        if (!GroundRange(c.X - 2, c.Y - 2, c.X + 2, c.Y + 2, out float cmin, out float cmax)) return false;
        float top = MathF.Max(amax, cmax) + hgt;
        var ta = Block.Box(a.X - 2, a.Y - 2, a.X + 2, a.Y + 2, amin - 1f, top);
        var tc = Block.Box(c.X - 2, c.Y - 2, c.X + 2, c.Y + 2, cmin - 1f, top);
        Block bridge = alongX
            ? Block.Box(a.X + 2, pz - 1.5f, c.X - 2, pz + 1.5f, top - 0.5f, top)
            : Block.Box(px - 1.5f, a.Y + 2, px + 1.5f, c.Y - 2, top - 0.5f, top);
        if (!GroundRange(bridge.MinX, bridge.MinZ, bridge.MaxX, bridge.MaxZ, out _, out float bmax) || bmax > top - 2.8f) return false;
        cand.Add(ta); cand.Add(tc); cand.Add(bridge);

        // Stairs going outward from tower A (0.5 m rises → walkable and drone-climbable).
        var stairs = new List<Block>();
        float stepTop = top - 0.5f;
        for (int i = 0; i < 30 && stepTop > -1000f; i++)
        {
            float d0 = 2f + i * 0.9f, d1 = d0 + 0.9f;
            Block s = alongX
                ? Block.Box(a.X - d1, a.Y - 1.2f, a.X - d0, a.Y + 1.2f, 0, stepTop)
                : Block.Box(a.X - 1.2f, a.Y - d1, a.X + 1.2f, a.Y - d0, 0, stepTop);
            if (!GroundRange(s.MinX, s.MinZ, s.MaxX, s.MaxZ, out float smin, out float smax)) return false;
            s.Bottom = smin - 1f;
            stairs.Add(s);
            if (stepTop - smax < 0.55f) break;
            stepTop -= 0.5f;
        }
        cand.AddRange(stairs);
        if (!Fits(blocks, cand, ox, oz)) return false;
        blocks.AddRange(cand);
        // Chokepoints: the foot of the stairs and the lane under the bridge.
        var last = stairs[stairs.Count - 1];
        Choke(alongX ? new Vector2(last.MinX - 1.6f, a.Y) : new Vector2(a.X, last.MinZ - 1.6f));
        Choke(new Vector2(px, pz));

        DrawBlock(lit, ta, ConcreteDark, Concrete, ConcreteTop);
        DrawBlock(lit, tc, ConcreteDark, Concrete, ConcreteTop);
        DrawBlock(lit, bridge, Steel, SteelLight, Floor, bottom: true);
        for (int i = 0; i < stairs.Count; i++)
            DrawBlock(lit, stairs[i], ConcreteDark, Concrete, (i & 1) == 0 ? ConcreteTop : Hazard);
        // Rail lights along the bridge and beacons on the towers.
        glow.Xf = Matrix.Identity;
        float ry = top + 0.9f;
        if (alongX)
        {
            glow.Beam(new(bridge.MinX, ry, bridge.MinZ), new(bridge.MaxX, ry, bridge.MinZ), 0.05f, GlowDim);
            glow.Beam(new(bridge.MinX, ry, bridge.MaxZ), new(bridge.MaxX, ry, bridge.MaxZ), 0.05f, GlowDim);
        }
        else
        {
            glow.Beam(new(bridge.MinX, ry, bridge.MinZ), new(bridge.MinX, ry, bridge.MaxZ), 0.05f, GlowDim);
            glow.Beam(new(bridge.MaxX, ry, bridge.MinZ), new(bridge.MaxX, ry, bridge.MaxZ), 0.05f, GlowDim);
        }
        lit.Xf = Matrix.Identity;
        for (int i = 0; i < 2; i++)
        {
            var t = i == 0 ? ta : tc;
            lit.Beam(new(t.MinX + 0.2f, top, t.MinZ + 0.2f), new(t.MinX + 0.2f, top + 1.6f, t.MinZ + 0.2f), 0.06f, Steel);
            glow.Octahedron(new(t.MinX + 0.2f, top + 1.75f, t.MinZ + 0.2f), new(0.18f), GlowRed);
        }
        return true;
    }

    /// <summary>Ruined concrete barricades: tall walls (true cover, chokepoints) and low jumpable cover.</summary>
    static bool Walls(MeshBuilder lit, MeshBuilder glow, List<Block> blocks, List<Block> cand, float px, float pz, float ox, float oz, Random rng)
    {
        int n = 2 + rng.Next(3);
        for (int i = 0; i < n; i++)
        {
            bool alongX = rng.Next(2) == 0;
            float len = Range(rng, 5, 13), th = 0.8f;
            bool low = R(rng) < 0.3f;
            float hgt = low ? 1.1f : Range(rng, 2.6f, 4f);
            float cx = px + Range(rng, -8, 8), cz = pz + Range(rng, -8, 8);
            float x0 = alongX ? cx - len / 2 : cx - th / 2, x1 = alongX ? cx + len / 2 : cx + th / 2;
            float z0 = alongX ? cz - th / 2 : cz - len / 2, z1 = alongX ? cz + th / 2 : cz + len / 2;
            if (!GroundRange(x0, z0, x1, z1, out float gmin, out float gmax) || gmax - gmin > 2.5f) continue;
            var w = Block.Box(x0, z0, x1, z1, gmin - 1f, gmax + hgt);
            bool clash = false;
            foreach (var c in cand)
                if (w.MinX < c.MaxX + 1.5f && w.MaxX > c.MinX - 1.5f && w.MinZ < c.MaxZ + 1.5f && w.MaxZ > c.MinZ - 1.5f) clash = true;
            if (!clash) cand.Add(w);
        }
        if (cand.Count == 0 || !Fits(blocks, cand, ox, oz)) return false;
        blocks.AddRange(cand);
        // Chokepoints: around the ends of tall walls (the gaps paths squeeze through).
        foreach (var w in cand)
        {
            if (w.TopA - w.Bottom < 2.5f) continue;
            bool ax = w.MaxX - w.MinX > w.MaxZ - w.MinZ;
            float mx = (w.MinX + w.MaxX) * 0.5f, mz = (w.MinZ + w.MaxZ) * 0.5f;
            if (ax) { Choke(new Vector2(w.MinX - 1.6f, mz)); Choke(new Vector2(w.MaxX + 1.6f, mz)); }
            else { Choke(new Vector2(mx, w.MinZ - 1.6f)); Choke(new Vector2(mx, w.MaxZ + 1.6f)); }
        }
        foreach (var w in cand)
        {
            DrawBlock(lit, w, ConcreteDark, Concrete, ConcreteTop);
            if (w.TopA - w.Bottom > 3f && R(rng) < 0.6f)
            {
                // AI warning stripe painted on the wall.
                glow.Xf = Matrix.Identity;
                float y = w.TopA - 0.6f;
                bool alongX = w.MaxX - w.MinX > w.MaxZ - w.MinZ;
                if (alongX) glow.Beam(new(w.MinX + 0.5f, y, w.MaxZ + 0.03f), new(w.MaxX - 0.5f, y, w.MaxZ + 0.03f), 0.08f, GlowDim);
                else glow.Beam(new(w.MaxX + 0.03f, y, w.MinZ + 0.5f), new(w.MaxX + 0.03f, y, w.MaxZ - 0.5f), 0.08f, GlowDim);
            }
            // Rebar sticking out of broken tops.
            lit.Xf = Matrix.Identity;
            float rx = MathHelper.Lerp(w.MinX, w.MaxX, R(rng)), rz = MathHelper.Lerp(w.MinZ, w.MaxZ, R(rng));
            lit.Beam(new(rx, w.TopA - 0.2f, rz), new(rx + Range(rng, -0.3f, 0.3f), w.TopA + 0.9f, rz + Range(rng, -0.3f, 0.3f)), 0.04f, Rust);
        }
        return true;
    }

    /// <summary>Climbable crate stacks (each crate is jumpable) next to a big shipping container (not jumpable).</summary>
    static bool Crates(MeshBuilder lit, List<Block> blocks, List<Block> cand, float px, float pz, float ox, float oz, Random rng)
    {
        const float cs = 2f, ch = 1.4f;
        float x0 = px - 3f, z0 = pz - 3f;
        if (!GroundRange(x0, z0, x0 + 6f, z0 + 6f, out float gmin, out float gmax) || gmax - gmin > 1.2f) return false;
        float baseTop = gmax + ch;
        var layer1 = new bool[9];
        for (int i = 0; i < 9; i++)
        {
            layer1[i] = R(rng) < 0.6f;
            if (!layer1[i]) continue;
            float cx = x0 + (i % 3) * cs, cz = z0 + (i / 3) * cs;
            cand.Add(Block.Box(cx + 0.05f, cz + 0.05f, cx + cs - 0.05f, cz + cs - 0.05f, gmin - 1f, baseTop));
        }
        int count1 = cand.Count;
        for (int i = 0; i < 9; i++)
        {
            if (!layer1[i] || R(rng) < 0.55f) continue;
            float cx = x0 + (i % 3) * cs, cz = z0 + (i / 3) * cs;
            cand.Add(Block.Box(cx + 0.1f, cz + 0.1f, cx + cs - 0.1f, cz + cs - 0.1f, baseTop, baseTop + ch));
        }
        if (count1 == 0) return false;

        // Shipping container beside the stack.
        bool alongX = rng.Next(2) == 0;
        float kx = alongX ? px - 3f : px + 4.5f, kz = alongX ? pz + 4.5f : pz - 3f;
        float kx1 = alongX ? kx + 6.5f : kx + 2.6f, kz1 = alongX ? kz + 2.6f : kz + 6.5f;
        if (GroundRange(kx, kz, kx1, kz1, out float kmin, out float kmax))
            cand.Add(Block.Box(kx, kz, kx1, kz1, kmin - 1f, kmax + 2.6f));

        if (!Fits(blocks, cand, ox, oz)) return false;
        blocks.AddRange(cand);
        foreach (var c in cand)
        {
            if (c.TopA - c.Bottom > 3.2f && c.MaxX - c.MinX > 2.3f && (c.MaxX - c.MinX > 3f || c.MaxZ - c.MinZ > 3f))
            {
                DrawBlock(lit, c, ContainerDark, Container, Container);
                // Corrugation ribs.
                lit.Xf = Matrix.Identity;
                bool ax = c.MaxX - c.MinX > c.MaxZ - c.MinZ;
                for (float t = 0.5f; t < (ax ? c.MaxX - c.MinX : c.MaxZ - c.MinZ); t += 1.1f)
                {
                    if (ax)
                    {
                        lit.Box(new(c.MinX + t, c.Bottom + 1f, c.MinZ - 0.06f), new(c.MinX + t + 0.15f, c.TopA - 0.1f, c.MinZ), ContainerDark);
                        lit.Box(new(c.MinX + t, c.Bottom + 1f, c.MaxZ), new(c.MinX + t + 0.15f, c.TopA - 0.1f, c.MaxZ + 0.06f), ContainerDark);
                    }
                    else
                    {
                        lit.Box(new(c.MinX - 0.06f, c.Bottom + 1f, c.MinZ + t), new(c.MinX, c.TopA - 0.1f, c.MinZ + t + 0.15f), ContainerDark);
                        lit.Box(new(c.MaxX, c.Bottom + 1f, c.MinZ + t), new(c.MaxX + 0.06f, c.TopA - 0.1f, c.MinZ + t + 0.15f), ContainerDark);
                    }
                }
            }
            else
            {
                DrawBlock(lit, c, CrateDark, CrateC, CrateTop);
                lit.Xf = Matrix.Identity;
                float my = (MathF.Max(c.Bottom, c.TopA - ch) + c.TopA) * 0.5f;
                lit.Box(new(c.MinX - 0.03f, my - 0.08f, c.MinZ - 0.03f), new(c.MaxX + 0.03f, my + 0.08f, c.MaxZ + 0.03f), CrateDark); // strap
            }
        }
        return true;
    }

    /// <summary>AI server bunker with blinking racks; a crate next to it lets you climb onto the roof.</summary>
    static bool Bunker(MeshBuilder lit, MeshBuilder glow, List<Block> blocks, List<Block> cand, float px, float pz, float ox, float oz, Random rng)
    {
        float w = Range(rng, 5, 8), dp = Range(rng, 4.5f, 7f);
        float x0 = px - w / 2, x1 = px + w / 2, z0 = pz - dp / 2, z1 = pz + dp / 2;
        if (!GroundRange(x0, z0, x1, z1, out float gmin, out float gmax) || gmax - gmin > 1.5f) return false;
        var bunker = Block.Box(x0, z0, x1, z1, gmin - 1f, gmax + 3.2f);
        cand.Add(bunker);
        if (GroundRange(x1 + 0.3f, pz - 1f, x1 + 2.3f, pz + 1f, out float cmin, out float cmax))
            cand.Add(Block.Box(x1 + 0.3f, pz - 1f, x1 + 2.3f, pz + 1f, cmin - 1f, cmax + 1.4f));
        if (!Fits(blocks, cand, ox, oz)) return false;
        blocks.AddRange(cand);

        DrawBlock(lit, bunker, SteelDark, Steel, SteelDark);
        if (cand.Count > 1) DrawBlock(lit, cand[1], CrateDark, CrateC, CrateTop);
        ServerLeds(glow, bunker);
        // Dish on the roof.
        lit.Xf = Matrix.CreateTranslation(px, bunker.TopA, pz);
        lit.Beam(Vector3.Zero, new(0, 1.4f, 0), 0.07f, Steel);
        lit.Xf = Matrix.CreateRotationX(-0.9f) * Matrix.CreateTranslation(px, bunker.TopA + 1.6f, pz);
        lit.Ellipsoid(Vector3.Zero, new(1.1f, 0.4f, 1.1f), 8, 2, SteelLight, Steel, hemisphere: true);
        lit.Xf = Matrix.Identity;
        glow.Xf = Matrix.Identity;
        glow.Octahedron(new(px, bunker.TopA + 1.9f, pz + 0.5f), new(0.12f), GlowRed);
        return true;
    }

    static void ServerLeds(MeshBuilder glow, in Block k)
    {
        glow.Xf = Matrix.Identity;
        float h = k.TopA - MathF.Max(k.Bottom, k.TopA - 3.2f);
        float y0 = k.TopA - h + 0.4f;
        for (float y = y0; y < k.TopA - 0.3f; y += 0.45f)
        {
            for (float x = k.MinX + 0.25f; x < k.MaxX - 0.2f; x += 0.35f)
            {
                if (((int)(x * 7 + y * 13) & 3) == 0) continue;
                Color c = ((int)(x * 3 + y * 5) & 1) == 0 ? GlowRed : GlowAmber;
                glow.Box(new(x, y, k.MaxZ), new(x + 0.12f, y + 0.08f, k.MaxZ + 0.04f), c);
                glow.Box(new(x, y, k.MinZ - 0.04f), new(x + 0.12f, y + 0.08f, k.MinZ), c);
            }
        }
    }

    // ======================= GATE LANDMARK =======================

    static void BuildGate(MeshBuilder lit, MeshBuilder glow, List<Block> blocks, List<Circle> circles)
    {
        Vector2 at = TerrainFn.GatePos;
        float y = TerrainFn.Height(at.X, at.Y) - 0.2f;
        var pl = Block.Box(at.X - 6.2f, at.Y - 1.6f, at.X - 3.2f, at.Y + 1.6f, y - 2f, y + 10f);
        var pr = Block.Box(at.X + 3.2f, at.Y - 1.6f, at.X + 6.2f, at.Y + 1.6f, y - 2f, y + 10f);
        var door = Block.Box(at.X - 3.2f, at.Y - 0.4f, at.X + 3.2f, at.Y + 0.4f, y - 2f, y + 9f);
        var lintel = Block.Box(at.X - 7f, at.Y - 1.9f, at.X + 7f, at.Y + 1.9f, y + 10f, y + 12f);
        blocks.Add(pl); blocks.Add(pr); blocks.Add(door); blocks.Add(lintel);
        DrawBlock(lit, pl, Stone, StoneTop, StoneTop);
        DrawBlock(lit, pr, Stone, StoneTop, StoneTop);
        DrawBlock(lit, door, Door, Door, Door);
        DrawBlock(lit, lintel, Stone, StoneTop, StoneTop, bottom: true);

        Matrix xf = Matrix.CreateTranslation(at.X, y, at.Y);
        lit.Xf = xf;
        for (int i = -3; i <= 3; i++)
            lit.Cone(new(i * 2f, 12f, 0), 0.6f, 2.2f + (3 - Math.Abs(i)) * 0.5f, 5, Bone, BoneTip);
        lit.Ellipsoid(new(0, 11.2f, 1.9f), new(1.1f, 1f, 0.6f), 6, 4, Bone, new Color(150, 140, 120));
        glow.Xf = xf;
        glow.Box(new(-0.55f, 11.1f, 2.35f), new(-0.15f, 11.5f, 2.55f), GlowRed);
        glow.Box(new(0.15f, 11.1f, 2.35f), new(0.55f, 11.5f, 2.55f), GlowRed);
        var c = new Vector3(0, 4.6f, 0.45f);
        Span<Vector3> pts = stackalloc Vector3[5];
        for (int i = 0; i < 5; i++)
        {
            float a = -MathHelper.PiOver2 + i * MathHelper.TwoPi / 5f;
            pts[i] = c + new Vector3(MathF.Cos(a) * 2.4f, MathF.Sin(a) * 2.4f, 0);
        }
        for (int i = 0; i < 5; i++) glow.Beam(pts[i], pts[(i + 2) % 5], 0.09f, GlowRed);
        for (int i = 0; i < 16; i++)
        {
            float a0 = i * MathHelper.TwoPi / 16f, a1 = (i + 1) * MathHelper.TwoPi / 16f;
            glow.Beam(c + new Vector3(MathF.Cos(a0) * 2.7f, MathF.Sin(a0) * 2.7f, 0), c + new Vector3(MathF.Cos(a1) * 2.7f, MathF.Sin(a1) * 2.7f, 0), 0.07f, GlowRed);
        }
        lit.Xf = glow.Xf = Matrix.Identity;
        for (int s = -1; s <= 1; s += 2)
        {
            float fx = at.X + s * 9f, fz = at.Y + 3f;
            FlamePillar(lit, glow, Matrix.CreateTranslation(fx, TerrainFn.Height(fx, fz) - 0.1f, fz));
            circles.Add(new Circle { X = fx, Z = fz, R = 0.75f });
        }
    }

    // ======================= PROPS =======================

    static bool InsideBlocks(List<Block> blocks, float x, float z, float pad)
    {
        foreach (var b in blocks) if (b.Contains(x, z, pad)) return true;
        return false;
    }

    static void BuildProps(MeshBuilder lit, MeshBuilder glow, List<Block> blocks, List<Circle> circles, float ox, float oz, Random rng)
    {
        Vector2 gate = TerrainFn.GatePos;
        for (int j = 0; j < 16; j++)
        for (int i = 0; i < 16; i++)
        {
            float x = ox + i * 4 + Range(rng, 0.4f, 3.6f), z = oz + j * 4 + Range(rng, 0.4f, 3.6f);
            float roll = R(rng), kind = R(rng), s = Range(rng, 0.8f, 1.3f), rot = R(rng) * MathHelper.TwoPi;
            float density = 0.55f + 0.25f * MathF.Sin(x * 0.05f + z * 0.04f);
            if (roll > density) continue;
            if (x * x + z * z < 36f || Vector2.DistanceSquared(new(x, z), gate) < 14f * 14f) continue;
            if (InsideBlocks(blocks, x, z, 1f)) continue;
            if (TerrainFn.StreetKind(x, z) > 0 && R(rng) < 0.8f) continue; // keep streets mostly clear: they're the horde's lanes
            TerrainFn.Sample(x, z, out float h, out float slag, out float pad);
            float steep = MathF.Abs(TerrainFn.Height(x + 1, z) - TerrainFn.Height(x - 1, z)) + MathF.Abs(TerrainFn.Height(x, z + 1) - TerrainFn.Height(x, z - 1));
            if (steep > 1.4f || slag > 0.25f) continue;

            float y = h - 0.05f;
            Matrix xf = Matrix.CreateScale(s) * Matrix.CreateRotationY(rot) * Matrix.CreateTranslation(x, y, z);
            if (pad > 0.5f)
            {
                bool tech = TerrainFn.TechPad(x, z);
                if (tech)
                {
                    if (kind < 0.28f) Cables(lit, x, z, rng);
                    else if (kind < 0.45f) { Console(lit, glow, xf); Col(circles, x, z, 0.7f * s); }
                    else if (kind < 0.62f) { ServerRack(lit, glow, xf); Col(circles, x, z, 0.7f * s); }
                    else if (kind < 0.76f) { Barrels(lit, xf, rng); Col(circles, x, z, 0.9f * s); }
                    else if (kind < 0.9f) Scrap(lit, xf, rng);
                    else Rubble(lit, xf, rng);
                }
                else
                {
                    if (kind < 0.25f) { Barrels(lit, xf, rng); Col(circles, x, z, 0.9f * s); }
                    else if (kind < 0.45f) Scrap(lit, xf, rng);
                    else if (kind < 0.62f) Cables(lit, x, z, rng);
                    else if (kind < 0.78f) Pipes(lit, xf, rng);
                    else if (kind < 0.9f) { SmallCrate(lit, xf); Col(circles, x, z, 0.65f * s); }
                    else { AiTower(lit, glow, xf); Col(circles, x, z, 1.2f * s); }
                }
            }
            else
            {
                if (kind < 0.30f) Tufts(lit, xf, rng);
                else if (kind < 0.44f) Rubble(lit, xf, rng);
                else if (kind < 0.55f) { Rock(lit, xf, rng); Col(circles, x, z, 1.0f * s); }
                else if (kind < 0.64f) Scrap(lit, xf, rng);
                else if (kind < 0.71f) Bones(lit, xf, rng);
                else if (kind < 0.78f) { DeadTree(lit, xf, rng); Col(circles, x, z, 0.45f * s); }
                else if (kind < 0.84f) { Spikes(lit, xf, rng); Col(circles, x, z, 0.8f * s); }
                else if (kind < 0.89f) { DroneHusk(lit, xf, rng); Col(circles, x, z, 1.1f * s); }
                else if (kind < 0.91f) { SatDish(lit, glow, xf); Col(circles, x, z, 0.8f * s); }
                else if (kind < 0.92f) { FlamePillar(lit, glow, xf); Col(circles, x, z, 0.75f * s); }
                else Cables(lit, x, z, rng);
            }
        }
        lit.Xf = glow.Xf = Matrix.Identity;
    }

    static void Col(List<Circle> c, float x, float z, float r) => c.Add(new Circle { X = x, Z = z, R = MathF.Min(r, 2.4f) });

    static void Tufts(MeshBuilder b, Matrix xf, Random rng)
    {
        int n = 3 + rng.Next(4);
        for (int i = 0; i < n; i++)
        {
            float a = R(rng) * MathHelper.TwoPi, d = R(rng) * 0.5f;
            b.Xf = Matrix.CreateRotationZ(Range(rng, -0.5f, 0.5f)) * Matrix.CreateRotationX(Range(rng, -0.5f, 0.5f))
                   * Matrix.CreateTranslation(MathF.Cos(a) * d, 0, MathF.Sin(a) * d) * xf;
            b.Cone(Vector3.Zero, 0.07f, Range(rng, 0.4f, 0.85f), 3, GrassC, GrassTip);
        }
    }

    static void Rubble(MeshBuilder b, Matrix xf, Random rng)
    {
        int n = 2 + rng.Next(3);
        for (int i = 0; i < n; i++)
        {
            float sz = Range(rng, 0.2f, 0.5f);
            b.Xf = Matrix.CreateFromYawPitchRoll(R(rng) * 6f, R(rng) * 0.6f, R(rng) * 0.6f)
                   * Matrix.CreateTranslation(Range(rng, -0.7f, 0.7f), sz * 0.3f, Range(rng, -0.7f, 0.7f)) * xf;
            b.Box(new(-sz), new(sz, sz * 0.7f, sz), R(rng) < 0.5f ? Concrete : ConcreteDark, ConcreteTop);
        }
    }

    static void Scrap(MeshBuilder b, Matrix xf, Random rng)
    {
        int n = 3 + rng.Next(3);
        for (int i = 0; i < n; i++)
        {
            float sx = Range(rng, 0.2f, 0.7f), sy = Range(rng, 0.05f, 0.3f), sz = Range(rng, 0.2f, 0.6f);
            b.Xf = Matrix.CreateFromYawPitchRoll(R(rng) * 6f, Range(rng, -0.6f, 0.6f), Range(rng, -0.6f, 0.6f))
                   * Matrix.CreateTranslation(Range(rng, -0.8f, 0.8f), sy, Range(rng, -0.8f, 0.8f)) * xf;
            Color c = (i % 3) switch { 0 => Steel, 1 => Rust, _ => SteelDark };
            b.Box(new(-sx, -sy, -sz), new(sx, sy, sz), c);
        }
        b.Xf = xf;
        b.Beam(new(0, 0, 0), new(Range(rng, -0.4f, 0.4f), Range(rng, 0.8f, 1.5f), Range(rng, -0.4f, 0.4f)), 0.05f, RustDark, Rust);
    }

    static void Cables(MeshBuilder b, float x, float z, Random rng)
    {
        b.Xf = Matrix.Identity;
        int n = 2 + rng.Next(2);
        for (int c = 0; c < n; c++)
        {
            float a = R(rng) * MathHelper.TwoPi;
            var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
            var p = new Vector2(x, z);
            Vector3 prev = new(p.X, TerrainFn.Height(p.X, p.Y) + 0.08f, p.Y);
            for (int k = 0; k < 5; k++)
            {
                a += Range(rng, -0.6f, 0.6f);
                dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
                p += dir * 0.9f;
                var cur = new Vector3(p.X, TerrainFn.Height(p.X, p.Y) + 0.08f, p.Y);
                b.Beam(prev, cur, 0.06f, Cable, CableHi);
                prev = cur;
            }
        }
    }

    static void Pipes(MeshBuilder b, Matrix xf, Random rng)
    {
        b.Xf = xf;
        float len = Range(rng, 2.5f, 4.5f);
        b.Box(new(-0.15f, 0, -len / 2 + 0.3f), new(0.15f, 0.6f, -len / 2 + 0.6f), SteelDark);
        b.Box(new(-0.15f, 0, len / 2 - 0.6f), new(0.15f, 0.6f, len / 2 - 0.3f), SteelDark);
        b.Beam(new(0, 0.75f, -len / 2), new(0, 0.75f, len / 2), 0.22f, Rust, RustDark);
    }

    static void SmallCrate(MeshBuilder b, Matrix xf)
    {
        b.Xf = xf;
        b.Box(new(-0.45f, 0, -0.45f), new(0.45f, 0.9f, 0.45f), CrateC, CrateTop, CrateDark);
        b.Box(new(-0.47f, 0.38f, -0.47f), new(0.47f, 0.5f, 0.47f), CrateDark);
    }

    static void Barrels(MeshBuilder b, Matrix xf, Random rng)
    {
        int n = 1 + rng.Next(3);
        for (int i = 0; i < n; i++)
        {
            float a = i * 2.1f, d = n == 1 ? 0 : 0.42f;
            b.Xf = Matrix.CreateTranslation(MathF.Cos(a) * d, 0, MathF.Sin(a) * d) * xf;
            bool hazard = R(rng) < 0.4f;
            Color body = hazard ? BarrelYel : (R(rng) < 0.5f ? BarrelRed : Rust);
            b.Cylinder(Vector3.Zero, 0.34f, 1.0f, 7, body, SteelDark);
            b.Cylinder(new(0, 0.42f, 0), 0.355f, 0.16f, 7, hazard ? HazardDark : SteelDark);
        }
    }

    static void Bones(MeshBuilder b, Matrix xf, Random rng)
    {
        b.Xf = xf;
        b.Ellipsoid(new(0, 0.22f, 0), new(0.26f, 0.24f, 0.3f), 6, 3, BoneTip, Bone);
        b.Box(new(-0.14f, 0.18f, 0.24f), new(-0.04f, 0.28f, 0.3f), new Color(20, 16, 16));
        b.Box(new(0.04f, 0.18f, 0.24f), new(0.14f, 0.28f, 0.3f), new Color(20, 16, 16));
        for (int i = 0; i < 3; i++)
        {
            float a = R(rng) * 6f;
            b.Beam(new(MathF.Cos(a) * 0.4f, 0.05f, MathF.Sin(a) * 0.4f), new(MathF.Cos(a) * 1.1f, 0.08f, MathF.Sin(a) * 1.1f), 0.05f, Bone);
        }
    }

    static void DroneHusk(MeshBuilder b, Matrix xf, Random rng)
    {
        b.Xf = Matrix.CreateRotationZ(Range(rng, -0.5f, 0.5f)) * Matrix.CreateTranslation(0, 0.2f, 0) * xf;
        b.Ellipsoid(Vector3.Zero, new(0.9f, 0.6f, 0.9f), 7, 3, new Color(80, 74, 90), new Color(40, 36, 46), hemisphere: true);
        b.Box(new(-0.25f, 0.1f, 0.75f), new(0.25f, 0.35f, 0.95f), new Color(30, 20, 20));
        b.Xf = xf;
        for (int i = 0; i < 2; i++)
        {
            float a = R(rng) * 6f;
            b.Beam(new(MathF.Cos(a) * 0.7f, 0.2f, MathF.Sin(a) * 0.7f), new(MathF.Cos(a) * 1.7f, 0.05f, MathF.Sin(a) * 1.7f), 0.08f, Bone);
        }
    }

    static void SatDish(MeshBuilder b, MeshBuilder glow, Matrix xf)
    {
        b.Xf = xf;
        b.Box(new(-0.5f, 0, -0.5f), new(0.5f, 0.3f, 0.5f), SteelDark);
        b.Beam(new(0, 0.3f, 0), new(0, 2.2f, 0), 0.09f, Steel);
        b.Xf = Matrix.CreateRotationX(-0.8f) * Matrix.CreateTranslation(0, 2.4f, 0) * xf;
        b.Ellipsoid(Vector3.Zero, new(1.2f, 0.4f, 1.2f), 8, 2, SteelLight, Steel, hemisphere: true);
        b.Beam(Vector3.Zero, new(0, 1f, 0), 0.04f, SteelDark);
        glow.Xf = Matrix.CreateRotationX(-0.8f) * Matrix.CreateTranslation(0, 2.4f, 0) * xf;
        glow.Octahedron(new(0, 1.05f, 0), new(0.1f), GlowRed);
        b.Xf = glow.Xf = Matrix.Identity;
    }

    static void Console(MeshBuilder b, MeshBuilder glow, Matrix xf)
    {
        b.Xf = xf;
        b.Box(new(-0.5f, 0, -0.35f), new(0.5f, 0.95f, 0.35f), SteelDark, Steel);
        b.Xf = Matrix.CreateRotationX(-0.35f) * Matrix.CreateTranslation(0, 0.95f, 0.05f) * xf;
        b.Box(new(-0.5f, 0, -0.08f), new(0.5f, 0.75f, 0.08f), SteelDark);
        glow.Xf = b.Xf;
        glow.Quad(new(-0.42f, 0.08f, 0.09f), new(0.42f, 0.08f, 0.09f), new(0.42f, 0.68f, 0.09f), new(-0.42f, 0.68f, 0.09f), new Color(170, 20, 12), Vector3.UnitZ);
        for (int i = 0; i < 4; i++)
            glow.Quad(new(-0.36f, 0.16f + i * 0.13f, 0.1f), new(0.1f + (i % 2) * 0.2f, 0.16f + i * 0.13f, 0.1f),
                      new(0.1f + (i % 2) * 0.2f, 0.2f + i * 0.13f, 0.1f), new(-0.36f, 0.2f + i * 0.13f, 0.1f), GlowAmber, Vector3.UnitZ);
        b.Xf = glow.Xf = Matrix.Identity;
    }

    static void ServerRack(MeshBuilder b, MeshBuilder glow, Matrix xf)
    {
        b.Xf = xf;
        b.Box(new(-0.45f, 0, -0.35f), new(0.45f, 2.2f, 0.35f), new Color(30, 30, 36), SteelDark);
        glow.Xf = xf;
        for (int r = 0; r < 7; r++)
            for (int c = 0; c < 4; c++)
            {
                if (((r * 5 + c * 3) & 3) == 0) continue;
                float x = -0.34f + c * 0.2f, y = 0.3f + r * 0.27f;
                glow.Box(new(x, y, 0.35f), new(x + 0.1f, y + 0.06f, 0.38f), ((r + c) & 1) == 0 ? GlowRed : GlowAmber);
            }
        b.Xf = glow.Xf = Matrix.Identity;
    }

    static void DeadTree(MeshBuilder b, Matrix xf, Random rng)
    {
        b.Xf = xf;
        b.Beam(new(0, -0.3f, 0), new(0.2f, 3.4f, 0.1f), 0.24f, BarkDark, Bark);
        int branches = 3 + rng.Next(3);
        for (int i = 0; i < branches; i++)
        {
            float a = R(rng) * MathHelper.TwoPi, y = 1.6f + R(rng) * 1.6f, len = 1f + R(rng) * 1.1f;
            var start = new Vector3(0.1f, y, 0.05f);
            var end = start + new Vector3(MathF.Cos(a) * len, 0.6f + R(rng) * 0.8f, MathF.Sin(a) * len);
            b.Beam(start, end, 0.09f, Bark);
            b.Beam(end, end + new Vector3(MathF.Cos(a + 0.8f) * 0.5f, 0.45f, MathF.Sin(a + 0.8f) * 0.5f), 0.05f, Bark);
        }
    }

    static void Rock(MeshBuilder b, Matrix xf, Random rng)
    {
        b.Xf = xf;
        b.Ellipsoid(new(0, 0.2f, 0), new(1.2f, 0.85f + R(rng) * 0.4f, 1.0f), 6, 3, RockA, RockB);
        if (R(rng) < 0.5f) b.Ellipsoid(new(0.9f, 0.1f, 0.5f), new(0.5f, 0.4f, 0.5f), 5, 2, RockA, RockB);
    }

    static void Spikes(MeshBuilder b, Matrix xf, Random rng)
    {
        int n = 3 + rng.Next(3);
        for (int i = 0; i < n; i++)
        {
            float a = R(rng) * MathHelper.TwoPi, d = R(rng) * 0.6f;
            b.Xf = Matrix.CreateRotationZ((R(rng) - 0.5f) * 0.7f) * Matrix.CreateRotationX((R(rng) - 0.5f) * 0.7f)
                   * Matrix.CreateTranslation(MathF.Cos(a) * d, 0, MathF.Sin(a) * d) * xf;
            b.Cone(Vector3.Zero, 0.22f + R(rng) * 0.15f, 1.4f + R(rng) * 1.6f, 5, Bone, BoneTip);
        }
    }

    static void FlamePillar(MeshBuilder lit, MeshBuilder glow, Matrix xf)
    {
        lit.Xf = xf;
        lit.Box(new(-0.5f, 0, -0.5f), new(0.5f, 0.4f, 0.5f), Stone, StoneTop);
        lit.Box(new(-0.35f, 0.4f, -0.35f), new(0.35f, 2.6f, 0.35f), Stone, StoneTop);
        lit.Box(new(-0.5f, 2.6f, -0.5f), new(0.5f, 2.9f, 0.5f), Stone, StoneTop);
        glow.Xf = xf;
        glow.Cone(new(0, 2.9f, 0), 0.38f, 1.0f, 5, GlowAmber, GlowYellow);
        glow.Cone(new(0, 2.9f, 0), 0.2f, 1.5f, 4, new Color(200, 60, 10), GlowAmber);
        lit.Xf = glow.Xf = Matrix.Identity;
    }

    static void AiTower(MeshBuilder lit, MeshBuilder glow, Matrix xf)
    {
        lit.Xf = xf;
        var top = new Vector3(0, 6.5f, 0);
        for (int k = 0; k < 3; k++)
        {
            float a = k * MathHelper.TwoPi / 3f;
            lit.Beam(new Vector3(MathF.Cos(a) * 1.1f, 0, MathF.Sin(a) * 1.1f), top, 0.09f, SteelDark, Steel);
        }
        lit.Box(new(-0.25f, 2.0f, -0.25f), new(0.25f, 2.3f, 0.25f), Steel);
        lit.Box(new(-0.2f, 4.0f, -0.2f), new(0.2f, 4.25f, 0.2f), Steel);
        lit.Beam(top, top + new Vector3(0, 1.5f, 0), 0.05f, Steel);
        glow.Xf = xf;
        glow.Octahedron(top + new Vector3(0, 1.6f, 0), new(0.22f, 0.22f, 0.22f), GlowRed);
        glow.Box(new(-0.08f, 4.25f, -0.08f), new(0.08f, 4.4f, 0.08f), GlowRed);
        lit.Xf = glow.Xf = Matrix.Identity;
    }
}
