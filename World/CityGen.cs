using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

/// <summary>
/// Ruined industrial city. Every 64 m chunk is a city block: 8 m streets on the chunk edges and through the middle
/// (painted into the terrain by <see cref="TerrainFn.StreetKind"/>) and four 22 m lots. Each lot gets a roofless
/// factory hall (doorways, jump-through windows, a mezzanine with stairs), a solid warehouse with stairs to its roof,
/// twin blocks split by an alley with a rooftop bridge, a server tower, a smokestack yard, or an open plaza.
/// Everything is built from the same collision blocks as before, so the player, enemies and the flow field
/// already understand it: walls block, 4 m doorways and alleys are lanes, stairs are 0.5 m steps.
/// </summary>
public static partial class WorldGen
{
    const float LotA = 5f, LotB = 37f, LotSize = 22f, WallTh = 0.6f;

    static void BuildCity(MeshBuilder lit, MeshBuilder glow, List<Block> blocks, List<Circle> circles, float ox, float oz, Random rng)
    {
        for (int lz = 0; lz < 2; lz++)
        for (int lx = 0; lx < 2; lx++)
        {
            float x0 = ox + (lx == 0 ? LotA : LotB), z0 = oz + (lz == 0 ? LotA : LotB);
            float x1 = x0 + LotSize, z1 = z0 + LotSize, cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
            if (cx * cx + cz * cz < 32f * 32f) continue;                               // spawn plaza stays open
            if (Vector2.Distance(new(cx, cz), TerrainFn.GatePos) < 26f) continue;      // so does the gate
            var cand = new List<Block>();
            float roll = R(rng);
            bool ok =
                roll < 0.27f ? Factory(lit, glow, blocks, cand, x0, z0, x1, z1, ox, oz, rng) :
                roll < 0.45f ? Warehouse(lit, glow, blocks, cand, x0, z0, x1, z1, ox, oz, rng) :
                roll < 0.60f ? TwinBlocks(lit, glow, blocks, cand, x0, z0, x1, z1, ox, oz, rng) :
                roll < 0.70f ? Tower(lit, glow, blocks, cand, x0, z0, x1, z1, ox, oz, rng) :
                roll < 0.82f && Smokestacks(lit, glow, blocks, circles, cand, x0, z0, x1, z1, ox, oz, rng);
            if (!ok) PlazaLot(lit, glow, blocks, cx, cz, ox, oz, rng);
        }
        StreetDressing(lit, glow, blocks, circles, ox, oz, rng);
    }

    /// <summary>Open lot: one of the older set pieces (deck, barricades, crate stacks, bunker, overpass).</summary>
    static void PlazaLot(MeshBuilder lit, MeshBuilder glow, List<Block> blocks, float cx, float cz, float ox, float oz, Random rng)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            var cand = new List<Block>();
            float px = cx + Range(rng, -3f, 3f), pz = cz + Range(rng, -3f, 3f), roll = R(rng);
            bool ok = roll < 0.25f ? Platform(lit, glow, blocks, cand, px, pz, ox, oz, rng)
                    : roll < 0.5f ? Walls(lit, glow, blocks, cand, px, pz, ox, oz, rng)
                    : roll < 0.75f ? Crates(lit, blocks, cand, px, pz, ox, oz, rng)
                    : Bunker(lit, glow, blocks, cand, px, pz, ox, oz, rng);
            if (ok) return;
        }
    }

    // ======================= WALLS WITH OPENINGS =======================

    enum Bay : byte { Solid, Window, Door, Broken }

    /// <summary>An arched head for a wall opening: springs at springY at both jambs, rises to crownY (the lintel's underside).</summary>
    readonly record struct Arch(bool AlongX, float S0, float S1, float C0, float C1, float SpringY, float CrownY);

    /// <summary>
    /// Fills the top corners of an opening with a semi-elliptical arch (both wall faces plus the curved underside),
    /// so doorways and windows read as arches. Visual only: collision stays the rectangular opening.
    /// </summary>
    static void DrawArch(MeshBuilder b, in Arch a, Color face, Color under)
    {
        const int N = 10;
        b.Xf = Matrix.Identity;
        bool ax = a.AlongX;
        Vector3 P(float s, float y, float c) => ax ? new Vector3(s, y, c) : new Vector3(c, y, s);
        Vector3 faceN0 = ax ? -Vector3.UnitZ : -Vector3.UnitX;
        float mid = (a.S0 + a.S1) * 0.5f, hw = (a.S1 - a.S0) * 0.5f, rise = a.CrownY - a.SpringY;
        for (int k = 0; k < N; k++)
        {
            float t0 = MathHelper.Pi * k / N, t1 = MathHelper.Pi * (k + 1) / N;
            float s0 = mid - hw * MathF.Cos(t0), y0 = a.SpringY + rise * MathF.Sin(t0);
            float s1 = mid - hw * MathF.Cos(t1), y1 = a.SpringY + rise * MathF.Sin(t1);
            // Spandrel strip from the curve up to the crown line, on both faces.
            b.Quad(P(s0, y0, a.C0), P(s1, y1, a.C0), P(s1, a.CrownY, a.C0), P(s0, a.CrownY, a.C0), face, faceN0);
            b.Quad(P(s0, y0, a.C1), P(s1, y1, a.C1), P(s1, a.CrownY, a.C1), P(s0, a.CrownY, a.C1), face, -faceN0);
            // Curved underside (intrados), smooth-shaded toward the arch centre.
            Vector3 n0 = Vector3.Normalize(P(MathF.Cos(t0) / hw, -MathF.Sin(t0) / MathF.Max(rise, 0.01f), 0) - P(0, 0, 0));
            Vector3 n1 = Vector3.Normalize(P(MathF.Cos(t1) / hw, -MathF.Sin(t1) / MathF.Max(rise, 0.01f), 0) - P(0, 0, 0));
            b.TriSmooth(P(s0, y0, a.C0), n0, under, P(s1, y1, a.C0), n1, under, P(s1, y1, a.C1), n1, under);
            b.TriSmooth(P(s0, y0, a.C0), n0, under, P(s1, y1, a.C1), n1, under, P(s0, y0, a.C1), n0, under);
        }
        // Keystone at the crown.
        b.Box(P(mid - 0.22f, a.CrownY - 0.32f, a.C0 - 0.05f) , P(mid + 0.22f, a.CrownY + 0.05f, a.C1 + 0.05f), ConcreteTop);
    }

    /// <summary>
    /// A wall from a0 to a1 along X (alongX) or Z, occupying [c0, c1] across. Split into pillars and ~4 m bays:
    /// doors (open to 4.6 m), windows (1 m sill you can jump onto and through; lintel from 3 m), solid bays and
    /// broken-down stretches. Ruin makes the top ragged. Adds collision blocks to cand and to the draw list.
    /// </summary>
    static void WallRun(List<Block> cand, List<Block> draw, bool alongX, float c0, float c1, float a0, float a1,
                        float baseY, float floorY, float height, bool door, float ruin, Random rng, List<Vector2> doorsOut, List<Arch> arches = null)
    {
        const float P = 0.9f, BayW = 4.3f;
        float len = a1 - a0;
        int n = Math.Max(1, (int)MathF.Round((len - P) / (BayW + P)));
        float bay = (len - (n + 1) * P) / n;
        int doorBay = door ? n / 2 : -1;
        if (door && bay < 4.1f) { n = 1; bay = len - 2 * P; doorBay = 0; } // short wall: one wide doorway

        Block Box(float s0, float s1, float y0, float y1) => alongX
            ? Block.Box(s0, c0, s1, c1, y0, y1)
            : Block.Box(c0, s0, c1, s1, y0, y1);
        void Add(Block b) { cand.Add(b); draw.Add(b); }

        float top = floorY + height;
        float s = a0;
        for (int i = 0; i <= n; i++)
        {
            float pt = top - R(rng) * ruin * 2.2f;
            Add(Box(s, s + P, baseY, pt));
            s += P;
            if (i == n) break;
            float bt = top - R(rng) * ruin * 3f;
            Bay kind = i == doorBay ? Bay.Door : R(rng) switch { < 0.45f => Bay.Window, < 0.8f => Bay.Solid, _ => Bay.Broken };
            if (ruin <= 0f && kind == Bay.Broken) kind = Bay.Solid;
            switch (kind)
            {
                case Bay.Solid: Add(Box(s, s + bay, baseY, bt)); break;
                case Bay.Window:
                    Add(Box(s, s + bay, baseY, floorY + 1.0f));
                    if (bt > floorY + 3.4f)
                    {
                        Add(Box(s, s + bay, floorY + 3.0f, bt));
                        arches?.Add(new Arch(alongX, s, s + bay, c0, c1, floorY + 2.35f, floorY + 3.0f));
                    }
                    break;
                case Bay.Door:
                    if (bt > floorY + 5.1f)
                    {
                        Add(Box(s, s + bay, floorY + 4.6f, bt));
                        arches?.Add(new Arch(alongX, s, s + bay, c0, c1, floorY + 3.7f, floorY + 4.6f));
                    }
                    float mid = s + bay * 0.5f, cm = (c0 + c1) * 0.5f;
                    doorsOut?.Add(alongX ? new Vector2(mid, cm) : new Vector2(cm, mid));
                    break;
                case Bay.Broken: Add(Box(s, s + bay, baseY, floorY + Range(rng, 0.7f, 1.6f))); break;
            }
            s += bay;
        }
    }

    /// <summary>Dark window recesses (with the odd AI-lit pane) on a block's outer faces, one row per 3.2 m storey.</summary>
    static void FacadeWindows(MeshBuilder lit, MeshBuilder glow, in Block k, float fromY, Random rng, float litChance = 0.08f)
    {
        lit.Xf = glow.Xf = Matrix.Identity;
        for (float y = fromY; y + 1.6f < k.TopA - 0.6f; y += 3.2f)
        {
            for (int side = 0; side < 4; side++)
            {
                bool ax = side < 2;
                float a0 = ax ? k.MinX : k.MinZ, a1 = ax ? k.MaxX : k.MaxZ;
                float face = side switch { 0 => k.MinZ, 1 => k.MaxZ, 2 => k.MinX, _ => k.MaxX };
                float o = side == 0 || side == 2 ? -0.04f : 0.04f;
                for (float a = a0 + 1.0f; a + 1.3f < a1 - 0.6f; a += 2.6f)
                {
                    if (R(rng) < 0.12f) continue; // bricked up
                    Vector3 lo = ax ? new(a, y, face) : new(face, y, a);
                    Vector3 hi = ax ? new(a + 1.3f, y + 1.6f, face + o) : new(face + o, y + 1.6f, a + 1.3f);
                    lit.Box(Vector3.Min(lo, hi), Vector3.Max(lo, hi), Glass);
                    if (R(rng) < litChance)
                    {
                        Vector3 g0 = ax ? new(a + 0.15f, y + 0.15f, face + o * 1.5f) : new(face + o * 1.5f, y + 0.15f, a + 0.15f);
                        Vector3 g1 = ax ? new(a + 1.15f, y + 1.45f, face + o * 1.6f) : new(face + o * 1.6f, y + 1.45f, a + 1.15f);
                        glow.Box(Vector3.Min(g0, g1), Vector3.Max(g0, g1), R(rng) < 0.5f ? GlowDim : new Color(120, 60, 16));
                    }
                }
            }
        }
    }

    /// <summary>Stairs of 0.5 m rises and 0.9 m treads climbing from floorY to topY along +X or +Z from 'start'.</summary>
    static List<Block> Stairs(float start, float c0, float c1, bool alongX, int dir, float baseY, float floorY, float topY)
    {
        var steps = new List<Block>();
        int count = Math.Max(1, (int)MathF.Ceiling((topY - floorY) / 0.5f));
        for (int i = 0; i < count; i++)
        {
            float t = MathF.Min(topY, floorY + 0.5f * (i + 1));
            // Step i is the (count - i)-th tread from the top end, so the top step meets the target.
            float d0 = start + dir * (count - 1 - i) * 0.9f, d1 = d0 + dir * 0.9f;
            float s0 = MathF.Min(d0, d1), s1 = MathF.Max(d0, d1);
            steps.Add(alongX ? Block.Box(s0, c0, s1, c1, baseY, t) : Block.Box(c0, s0, c1, s1, baseY, t));
        }
        return steps;
    }

    // ======================= FACTORY HALL (roofless ruin) =======================

    static bool Factory(MeshBuilder lit, MeshBuilder glow, List<Block> blocks, List<Block> cand,
                        float x0, float z0, float x1, float z1, float ox, float oz, Random rng)
    {
        float w = Range(rng, 17f, 22f), d = Range(rng, 17f, 22f);
        float fx0 = x0 + R(rng) * (LotSize - w), fz0 = z0 + R(rng) * (LotSize - d), fx1 = fx0 + w, fz1 = fz0 + d;
        if (!GroundRange(fx0, fz0, fx1, fz1, out float gmin, out float gmax) || gmax - gmin > 2.4f) return false;
        float baseY = gmin - 1f, floorY = gmax + 0.1f, H = Range(rng, 7f, 9.5f);
        bool brick = R(rng) < 0.6f;
        var walls = new List<Block>();
        var doors = new List<Vector2>();
        var arches = new List<Arch>();

        // Mezzanine along the south or north wall, stairs along the west or east wall.
        bool deckSouth = rng.Next(2) == 0, stairsWest = rng.Next(2) == 0;
        // Doors on the two walls the stairs don't run along (plus maybe the deck wall).
        bool doorS = deckSouth ? R(rng) < 0.4f : true, doorN = deckSouth ? true : R(rng) < 0.4f;
        bool doorW = !stairsWest, doorE = stairsWest;

        cand.Add(Block.Box(fx0 + WallTh, fz0 + WallTh, fx1 - WallTh, fz1 - WallTh, baseY, floorY)); // poured floor
        WallRun(cand, walls, true, fz0, fz0 + WallTh, fx0, fx1, baseY, floorY, H, doorS, 1f, rng, doors, arches);
        WallRun(cand, walls, true, fz1 - WallTh, fz1, fx0, fx1, baseY, floorY, H, doorN, 1f, rng, doors, arches);
        WallRun(cand, walls, false, fx0, fx0 + WallTh, fz0 + WallTh, fz1 - WallTh, baseY, floorY, H, doorW, 1f, rng, doors, arches);
        WallRun(cand, walls, false, fx1 - WallTh, fx1, fz0 + WallTh, fz1 - WallTh, baseY, floorY, H, doorE, 1f, rng, doors, arches);

        float deckY = floorY + 4.2f, deckD = 3.2f;
        float dz0 = deckSouth ? fz0 + WallTh : fz1 - WallTh - deckD, dz1 = dz0 + deckD;
        var deck = Block.Box(fx0 + WallTh, dz0, fx1 - WallTh, dz1, deckY - 0.35f, deckY);
        cand.Add(deck);
        var deckLegs = new List<Block>();
        for (float x = fx0 + 3f; x < fx1 - 2f; x += 5f)
        {
            float lz = deckSouth ? dz1 - 0.5f : dz0 + 0.1f;
            deckLegs.Add(Block.Box(x, lz, x + 0.4f, lz + 0.4f, baseY, deckY - 0.35f));
        }
        cand.AddRange(deckLegs);
        // Stairs along the side wall, rising toward the deck.
        float sc0 = stairsWest ? fx0 + WallTh : fx1 - WallTh - 2.2f, sc1 = sc0 + 2.2f;
        float sStart = deckSouth ? dz1 : dz0;
        var stairs = Stairs(sStart, sc0, sc1, false, deckSouth ? 1 : -1, baseY, floorY, deckY);
        cand.AddRange(stairs);

        // Machinery: a press or two in the open middle.
        var machines = new List<Block>();
        int nm = 1 + rng.Next(2);
        for (int i = 0; i < nm; i++)
        {
            float mx = Range(rng, fx0 + 5f, fx1 - 7f), mz = deckSouth ? Range(rng, dz1 + 2.5f, fz1 - 5f) : Range(rng, fz0 + 2.5f, dz0 - 5f);
            var m = Block.Box(mx, mz, mx + Range(rng, 2f, 3f), mz + Range(rng, 1.8f, 2.6f), baseY, floorY + Range(rng, 1.4f, 2.8f));
            bool clash = false;
            foreach (var s in stairs) if (m.MinX < s.MaxX + 1.5f && m.MaxX > s.MinX - 1.5f && m.MinZ < s.MaxZ + 1.5f && m.MaxZ > s.MinZ - 1.5f) clash = true;
            if (!clash) machines.Add(m);
        }
        cand.AddRange(machines);

        if (!Fits(blocks, cand, ox, oz)) return false;
        blocks.AddRange(cand);
        foreach (var p in doors)
        {
            // Chokepoints just outside each doorway.
            Vector2 c = new((fx0 + fx1) * 0.5f, (fz0 + fz1) * 0.5f), dir = Vector2.Normalize(p - c);
            Choke(p + dir * 2.2f);
        }
        Choke(new Vector2((sc0 + sc1) * 0.5f, deckSouth ? stairs[0].MaxZ + 1.2f : stairs[0].MinZ - 1.2f));

        Color side = brick ? BrickDark : ConcreteDark, sideTop = brick ? Brick : Concrete, topC = brick ? BrickTop : ConcreteTop;
        DrawBlock(lit, cand[0], Soot, ConcreteDark, ConcreteDark);
        foreach (var b in walls) DrawBlock(lit, b, side, sideTop, topC);
        foreach (var a in arches) DrawArch(lit, a, sideTop, side);
        DrawBlock(lit, deck, Steel, SteelLight, Floor, bottom: true);
        foreach (var b in deckLegs) DrawBlock(lit, b, SteelDark, Steel, Steel);
        for (int i = 0; i < stairs.Count; i++) DrawBlock(lit, stairs[i], SteelDark, Steel, (i & 1) == 0 ? Floor : Hazard);
        foreach (var m in machines)
        {
            DrawBlock(lit, m, SteelDark, Steel, SteelDark);
            lit.Xf = Matrix.Identity;
            lit.Beam(new(m.MinX + 0.4f, m.TopA, (m.MinZ + m.MaxZ) * 0.5f), new(m.MinX + 0.4f, floorY + H - 0.6f, (m.MinZ + m.MaxZ) * 0.5f), 0.12f, Rust, RustDark); // flue
        }
        // Deck railing.
        lit.Xf = Matrix.Identity;
        float rz = deckSouth ? dz1 - 0.05f : dz0 + 0.05f;
        lit.Beam(new(fx0 + WallTh, deckY + 1.05f, rz), new(fx1 - WallTh, deckY + 1.05f, rz), 0.04f, SteelLight);
        for (float x = fx0 + 1.5f; x < fx1 - 1f; x += 2f) lit.Beam(new(x, deckY, rz), new(x, deckY + 1.05f, rz), 0.03f, SteelLight);
        // Roof trusses: some still spanning, some gone, one fallen into the hall.
        float ty = floorY + H - 0.5f;
        bool fallen = false;
        for (float x = fx0 + 2.5f; x < fx1 - 2f; x += 3.5f)
        {
            float roll = R(rng);
            if (roll < 0.3f) continue;
            if (roll < 0.42f && !fallen)
            {
                fallen = true;
                lit.Beam(new(x, ty, fz0 + 0.3f), new(x + 1.2f, floorY + 0.3f, fz1 - 3f), 0.16f, Rust, RustDark);
                continue;
            }
            lit.Beam(new(x, ty, fz0 + 0.3f), new(x, ty, fz1 - 0.3f), 0.16f, Rust, RustDark);
            lit.Beam(new(x, ty - 1.4f, fz0 + 0.3f), new(x, ty - 1.4f, fz1 - 0.3f), 0.08f, RustDark);
            for (float z = fz0 + 1.5f; z < fz1 - 1f; z += 2.4f) lit.Beam(new(x, ty - 1.4f, z), new(x, ty, z + 1.2f), 0.05f, RustDark);
        }
        // Hanging work lamps under the deck and an AI terminal glow.
        glow.Xf = Matrix.Identity;
        for (float x = fx0 + 4f; x < fx1 - 3f; x += 6f)
            glow.Box(new(x, deckY - 0.55f, (dz0 + dz1) * 0.5f - 0.1f), new(x + 0.5f, deckY - 0.45f, (dz0 + dz1) * 0.5f + 0.1f), new Color(150, 90, 40));
        return true;
    }

    // ======================= WAREHOUSE (solid, rooftop access) =======================

    static bool Warehouse(MeshBuilder lit, MeshBuilder glow, List<Block> blocks, List<Block> cand,
                          float x0, float z0, float x1, float z1, float ox, float oz, Random rng)
    {
        float w = Range(rng, 15f, 21f), d = Range(rng, 11f, 16f);
        float fx0 = x0 + R(rng) * (LotSize - w), fz0 = z0 + R(rng) * (LotSize - d - 2.6f), fx1 = fx0 + w, fz1 = fz0 + d;
        if (!GroundRange(fx0, fz0, fx1, fz1 + 2.6f, out float gmin, out float gmax) || gmax - gmin > 2f) return false;
        float baseY = gmin - 1f, floorY = gmax, roofY = gmax + Range(rng, 6f, 8.5f);
        var hall = Block.Box(fx0, fz0, fx1, fz1, baseY, roofY);
        cand.Add(hall);
        var stairs = Stairs(fx0 + 0.5f, fz1, fz1 + 2.4f, true, 1, baseY, floorY, roofY);
        if (stairs[^1].MaxX > fx1) return false;
        cand.AddRange(stairs);
        // Rooftop vents / AC units (cover up top).
        var units = new List<Block>();
        for (int i = 0; i < 2 + rng.Next(3); i++)
        {
            float ux = Range(rng, fx0 + 1f, fx1 - 3f), uz = Range(rng, fz0 + 1f, fz1 - 3f);
            units.Add(Block.Box(ux, uz, ux + Range(rng, 1.2f, 2.2f), uz + Range(rng, 1.2f, 2f), roofY, roofY + Range(rng, 0.9f, 1.6f)));
        }
        cand.AddRange(units);
        if (!Fits(blocks, cand, ox, oz)) return false;
        blocks.AddRange(cand);
        Choke(new Vector2(fx0 - 1.2f, fz1 + 1.2f));

        bool metal = R(rng) < 0.5f;
        DrawBlock(lit, hall, metal ? SteelDark : BrickDark, metal ? Steel : Brick, Floor);
        lit.Xf = glow.Xf = Matrix.Identity;
        if (metal)
        {
            // Corrugated cladding ribs.
            for (float x = fx0 + 0.4f; x < fx1 - 0.2f; x += 0.9f)
            {
                lit.Box(new(x, floorY, fz0 - 0.07f), new(x + 0.18f, roofY - 0.2f, fz0), SteelDark);
                lit.Box(new(x, floorY, fz1), new(x + 0.18f, roofY - 0.2f, fz1 + 0.07f), SteelDark);
            }
        }
        else FacadeWindows(lit, glow, hall, floorY + 4.2f, rng);
        // Roller doors with hazard frames on the long south face.
        for (int i = 0; i < 2; i++)
        {
            float dx = MathHelper.Lerp(fx0 + 2f, fx1 - 6f, i == 0 ? 0.15f : 0.85f);
            lit.Box(new(dx - 0.25f, floorY, fz0 - 0.12f), new(dx + 4.25f, floorY + 4.6f, fz0 - 0.02f), Hazard);
            lit.Box(new(dx, floorY, fz0 - 0.16f), new(dx + 4f, floorY + 4.3f, fz0 - 0.1f), Steel);
            for (float y = floorY + 0.3f; y < floorY + 4.3f; y += 0.35f)
                lit.Box(new(dx, y, fz0 - 0.19f), new(dx + 4f, y + 0.06f, fz0 - 0.15f), SteelDark);
        }
        // Parapet lip and stair rail.
        lit.Box(new(fx0, roofY, fz0), new(fx1, roofY + 0.25f, fz0 + 0.3f), metal ? Steel : BrickTop);
        lit.Box(new(fx1 - 0.3f, roofY, fz0), new(fx1, roofY + 0.25f, fz1), metal ? Steel : BrickTop);
        lit.Beam(new(stairs[0].MinX, floorY + 1.4f, fz1 + 2.4f), new(stairs[^1].MaxX, roofY + 1f, fz1 + 2.4f), 0.04f, SteelLight);
        for (int i = 0; i < stairs.Count; i++) DrawBlock(lit, stairs[i], SteelDark, Steel, (i & 1) == 0 ? Floor : Hazard);
        foreach (var u in units)
        {
            DrawBlock(lit, u, Steel, SteelLight, SteelLight);
            glow.Box(new(u.MinX + 0.2f, u.TopA - 0.3f, u.MaxZ), new(u.MinX + 0.4f, u.TopA - 0.2f, u.MaxZ + 0.03f), GlowRed);
        }
        return true;
    }

    // ======================= TWIN BLOCKS + ALLEY =======================

    static bool TwinBlocks(MeshBuilder lit, MeshBuilder glow, List<Block> blocks, List<Block> cand,
                           float x0, float z0, float x1, float z1, float ox, float oz, Random rng)
    {
        if (!GroundRange(x0, z0, x1, z1, out float gmin, out float gmax) || gmax - gmin > 2.2f) return false;
        bool alongX = rng.Next(2) == 0; // alley runs along X (buildings stacked in Z) or along Z
        const float bw = 7.5f, alley = 4f, stairsW = 2.4f;
        float baseY = gmin - 1f, floorY = gmax;
        float hA = Range(rng, 9f, 14f), hB = R(rng) < 0.45f ? hA : Range(rng, 8f, 15f);
        float len = Range(rng, 16f, LotSize - 0.5f), l0 = (alongX ? x0 : z0) + R(rng) * (LotSize - len), l1 = l0 + len;
        float c0 = (alongX ? z0 : x0) + stairsW + 0.3f;           // stairs strip outside building A
        Block Span(float a0, float a1, float b0, float b1, float y0, float y1) =>
            alongX ? Block.Box(a0, b0, a1, b1, y0, y1) : Block.Box(b0, a0, b1, a1, y0, y1);
        var a = Span(l0, l1, c0, c0 + bw, baseY, floorY + hA);
        var b = Span(l0, l1, c0 + bw + alley, c0 + 2 * bw + alley, baseY, floorY + hB);
        cand.Add(a); cand.Add(b);
        var stairs = Stairs(l0 + 0.3f, c0 - stairsW - 0.05f, c0 - 0.05f, alongX, 1, baseY, floorY, floorY + hA);
        if ((alongX ? stairs[^1].MaxX : stairs[^1].MaxZ) > l1)
        {
            // Too tall for one straight flight: lower building A to fit.
            hA = MathF.Floor((len - 0.6f) / 0.9f) * 0.5f;
            a = Span(l0, l1, c0, c0 + bw, baseY, floorY + hA);
            cand[0] = a;
            stairs = Stairs(l0 + 0.3f, c0 - stairsW - 0.05f, c0 - 0.05f, alongX, 1, baseY, floorY, floorY + hA);
        }
        cand.AddRange(stairs);
        Block? bridge = null;
        if (MathF.Abs(hA - hB) < 0.6f)
        {
            float bm = (l0 + l1) * 0.5f, top = floorY + MathF.Min(hA, hB);
            bridge = Span(bm - 1.2f, bm + 1.2f, c0 + bw, c0 + bw + alley, top - 0.3f, top);
            cand.Add(bridge.Value);
        }
        if (!Fits(blocks, cand, ox, oz)) return false;
        blocks.AddRange(cand);
        // Alley mouths are lanes.
        float am = c0 + bw + alley * 0.5f;
        Choke(alongX ? new Vector2(l0 - 1.5f, am) : new Vector2(am, l0 - 1.5f));
        Choke(alongX ? new Vector2(l1 + 1.5f, am) : new Vector2(am, l1 + 1.5f));

        DrawBlock(lit, a, BrickDark, Brick, BrickTop);
        DrawBlock(lit, b, R(rng) < 0.5f ? BrickDark : ConcreteDark, R(rng) < 0.5f ? Brick : Concrete, ConcreteTop);
        FacadeWindows(lit, glow, a, floorY + 1.2f, rng);
        FacadeWindows(lit, glow, b, floorY + 1.2f, rng);
        for (int i = 0; i < stairs.Count; i++) DrawBlock(lit, stairs[i], SteelDark, Steel, (i & 1) == 0 ? Floor : Hazard);
        if (bridge.HasValue) DrawBlock(lit, bridge.Value, Steel, SteelLight, Floor, bottom: true);
        // Cables and pipes strung across the alley.
        lit.Xf = Matrix.Identity;
        for (int i = 0; i < 3; i++)
        {
            float t = Range(rng, l0 + 1f, l1 - 1f), y = floorY + Range(rng, 3.5f, MathF.Min(hA, hB) - 0.5f);
            Vector3 p0 = alongX ? new(t, y, c0 + bw) : new(c0 + bw, y, t);
            Vector3 p1 = alongX ? new(t + Range(rng, -2f, 2f), y - 0.6f, c0 + bw + alley) : new(c0 + bw + alley, y - 0.6f, t + Range(rng, -2f, 2f));
            lit.Beam(p0, p1, 0.04f, Cable);
        }
        return true;
    }

    // ======================= SERVER TOWER =======================

    static bool Tower(MeshBuilder lit, MeshBuilder glow, List<Block> blocks, List<Block> cand,
                      float x0, float z0, float x1, float z1, float ox, float oz, Random rng)
    {
        float s = Range(rng, 7f, 9f), cx = (x0 + x1) * 0.5f + Range(rng, -3f, 3f), cz = (z0 + z1) * 0.5f + Range(rng, -3f, 3f);
        if (!GroundRange(cx - s / 2, cz - s / 2, cx + s / 2, cz + s / 2, out float gmin, out float gmax) || gmax - gmin > 2f) return false;
        float top = gmax + Range(rng, 18f, 30f);
        var t = Block.Box(cx - s / 2, cz - s / 2, cx + s / 2, cz + s / 2, gmin - 1f, top);
        var plinth = Block.Box(cx - s / 2 - 1.5f, cz - s / 2 - 1.5f, cx + s / 2 + 1.5f, cz + s / 2 + 1.5f, gmin - 1f, gmax + 0.5f);
        cand.Add(plinth); cand.Add(t);
        if (!Fits(blocks, cand, ox, oz)) return false;
        blocks.AddRange(cand);
        DrawBlock(lit, plinth, ConcreteDark, Concrete, ConcreteTop);
        DrawBlock(lit, t, SteelDark, Steel, SteelDark);
        lit.Xf = glow.Xf = Matrix.Identity;
        // Floor bands and vertical LED strips on each face.
        for (float y = gmax + 3f; y < top - 1f; y += 3f)
            lit.Box(new(t.MinX - 0.08f, y, t.MinZ - 0.08f), new(t.MaxX + 0.08f, y + 0.25f, t.MaxZ + 0.08f), SteelLight);
        for (int i = 0; i < 4; i++)
        {
            float f = -s / 2 + 1.2f + i * (s - 2.4f) / 3f;
            Color c = i % 2 == 0 ? GlowDim : new Color(120, 60, 16);
            glow.Box(new(cx + f, gmax + 2f, t.MinZ - 0.06f), new(cx + f + 0.12f, top - 1.5f, t.MinZ - 0.02f), c);
            glow.Box(new(cx + f, gmax + 2f, t.MaxZ + 0.02f), new(cx + f + 0.12f, top - 1.5f, t.MaxZ + 0.06f), c);
            glow.Box(new(t.MinX - 0.06f, gmax + 2f, cz + f), new(t.MinX - 0.02f, top - 1.5f, cz + f + 0.12f), c);
            glow.Box(new(t.MaxX + 0.02f, gmax + 2f, cz + f), new(t.MaxX + 0.06f, top - 1.5f, cz + f + 0.12f), c);
        }
        lit.Beam(new(cx, top, cz), new(cx, top + 6f, cz), 0.12f, Steel, SteelLight);
        lit.Beam(new(cx - 1.5f, top, cz - 1.5f), new(cx - 1.5f, top + 3f, cz - 1.5f), 0.07f, Steel);
        glow.Octahedron(new(cx, top + 6.3f, cz), new(0.3f), GlowRed);
        glow.Octahedron(new(cx - 1.5f, top + 3.2f, cz - 1.5f), new(0.15f), GlowRed);
        return true;
    }

    // ======================= SMOKESTACK YARD =======================

    static bool Smokestacks(MeshBuilder lit, MeshBuilder glow, List<Block> blocks, List<Circle> circles, List<Block> cand,
                            float x0, float z0, float x1, float z1, float ox, float oz, Random rng)
    {
        if (!GroundRange(x0 + 1, z0 + 1, x1 - 1, z1 - 1, out float gmin, out float gmax) || gmax - gmin > 2.5f) return false;
        // Furnace house on one side, one or two chimneys, and storage tanks.
        bool furnaceWest = rng.Next(2) == 0;
        float fw = 8f, fx0 = furnaceWest ? x0 + 1f : x1 - 1f - fw;
        var furnace = Block.Box(fx0, z0 + 3f, fx0 + fw, z0 + 13f, gmin - 1f, gmax + Range(rng, 5f, 7f));
        cand.Add(furnace);
        int n = 1 + rng.Next(2);
        var stacks = new List<(Vector2 p, float r, float h)>();
        for (int i = 0; i < n; i++)
        {
            float r = Range(rng, 1.3f, 1.8f), h = Range(rng, 24f, 34f);
            float sx = furnaceWest ? x1 - 4f - i * 5f : x0 + 4f + i * 5f, sz = z0 + 6f + i * 2f;
            var plinth = Block.Box(sx - r - 0.8f, sz - r - 0.8f, sx + r + 0.8f, sz + r + 0.8f, gmin - 1f, TerrainFn.Height(sx, sz) + 1.6f);
            cand.Add(plinth);
            stacks.Add((new Vector2(sx, sz), r, h));
        }
        if (!Fits(blocks, cand, ox, oz)) return false;
        blocks.AddRange(cand);
        DrawBlock(lit, furnace, BrickDark, Brick, Soot);
        FacadeWindows(lit, glow, furnace, gmax + 1.4f, rng, 0.3f);
        lit.Xf = glow.Xf = Matrix.Identity;
        for (int i = 0; i < stacks.Count; i++)
        {
            var (p, r, h) = stacks[i];
            float gy = TerrainFn.Height(p.X, p.Y);
            DrawBlock(lit, cand[1 + i], ConcreteDark, Concrete, ConcreteTop);
            // Brick chimney: slightly tapering ring segments, soot toward the top, steel bands, ember glow at the lip.
            int segs = 6;
            for (int k = 0; k < segs; k++)
            {
                float y0 = gy + 1.6f + k * (h - 1.6f) / segs, y1 = y0 + (h - 1.6f) / segs;
                float rr = r * (1f - 0.12f * k / segs);
                Color c = Color.Lerp(Brick, Soot, k / (float)(segs - 1));
                lit.Cylinder(new(p.X, y0, p.Y), rr, y1 - y0, 14, c, c);
                lit.Cylinder(new(p.X, y1 - 0.25f, p.Y), rr + 0.12f, 0.25f, 14, SteelDark, SteelDark);
            }
            glow.Cylinder(new(p.X, gy + h - 0.05f, p.Y), r * 0.86f, 0.12f, 14, new Color(150, 60, 20), new Color(200, 90, 30));
            circles.Add(new Circle { X = p.X, Z = p.Y, R = MathF.Min(r + 0.1f, 2.4f) });
            // Flue pipe from the furnace to the chimney.
            Vector3 from = new(furnaceWest ? furnace.MaxX : furnace.MinX, furnace.TopA - 1.2f, (furnace.MinZ + furnace.MaxZ) * 0.5f);
            lit.Beam(from, new(p.X, from.Y + 1f, p.Y), 0.45f, Rust, RustDark);
        }
        // Storage tanks (round, solid).
        for (int i = 0; i < 2; i++)
        {
            float tx = MathHelper.Lerp(x0 + 5f, x1 - 5f, i == 0 ? 0.25f : 0.75f), tz = z1 - 4.5f, tr = Range(rng, 1.8f, 2.4f);
            if (InsideBlocks(blocks, tx, tz, tr + 0.5f)) continue;
            float ty = TerrainFn.Height(tx, tz);
            lit.Cylinder(new(tx, ty - 0.5f, tz), tr, Range(rng, 4f, 6f), 16, i == 0 ? Rust : Steel, SteelLight);
            circles.Add(new Circle { X = tx, Z = tz, R = MathF.Min(tr, 2.4f) });
        }
        return true;
    }

    // ======================= STREETS =======================

    /// <summary>Wrecked cars, barricades and broken street lamps along the streets.</summary>
    static void StreetDressing(MeshBuilder lit, MeshBuilder glow, List<Block> blocks, List<Circle> circles, float ox, float oz, Random rng)
    {
        // Lamps along the sidewalks.
        for (float t = 8f; t < S; t += 16f)
        {
            for (int k = 0; k < 4; k++)
            {
                float x = k < 2 ? ox + t : ox + (k == 2 ? 4.5f : 36.5f);
                float z = k < 2 ? oz + (k == 0 ? 4.5f : 36.5f) : oz + t;
                if (TerrainFn.StreetKind(x, z) == 2 || InsideBlocks(blocks, x, z, 0.6f) || x * x + z * z < 30f * 30f) continue;
                float y = TerrainFn.Height(x, z);
                bool broken = R(rng) < 0.35f;
                lit.Xf = Matrix.Identity;
                lit.Beam(new(x, y, z), new(x, y + 5.5f, z), 0.07f, SteelDark, Steel);
                Vector3 arm = k < 2 ? new(0, 0, k == 0 ? -1.4f : 1.4f) : new(k == 2 ? -1.4f : 1.4f, 0, 0);
                if (broken) arm = new Vector3(arm.X * 0.6f, -1.2f, arm.Z * 0.6f);
                lit.Beam(new(x, y + 5.4f, z), new Vector3(x, y + 5.4f, z) + arm, 0.05f, Steel);
                if (!broken)
                {
                    glow.Xf = Matrix.Identity;
                    Vector3 h = new Vector3(x, y + 5.25f, z) + arm;
                    glow.Box(h - new Vector3(0.25f, 0.05f, 0.25f), h + new Vector3(0.25f, 0.05f, 0.25f), new Color(150, 110, 60));
                }
            }
        }
        // Wrecks in the street bands.
        int wrecks = 3 + rng.Next(4);
        for (int i = 0; i < wrecks; i++)
        {
            float x = ox + Range(rng, 2f, S - 2f), z = oz + Range(rng, 2f, S - 2f);
            if (TerrainFn.StreetKind(x, z) != 2 || x * x + z * z < 30f * 30f || InsideBlocks(blocks, x, z, 2.5f)) continue;
            if (TerrainFn.IsSlag(x, z)) continue;
            float y = TerrainFn.Height(x, z);
            float rot = R(rng) * MathHelper.TwoPi, tilt = R(rng) < 0.25f ? Range(rng, 0.2f, 0.5f) : 0f;
            Matrix xf = Matrix.CreateRotationZ(tilt) * Matrix.CreateRotationY(rot) * Matrix.CreateTranslation(x, y, z);
            Car(lit, xf, rng);
            circles.Add(new Circle { X = x, Z = z, R = 1.5f });
        }
        lit.Xf = glow.Xf = Matrix.Identity;
    }

    static void Car(MeshBuilder b, Matrix xf, Random rng)
    {
        Color body = R(rng) < 0.5f ? CarBody : CarRust;
        b.Xf = xf;
        b.Box(new(-0.95f, 0.35f, -2.1f), new(0.95f, 1.0f, 2.1f), body, body, Rubber);
        b.Box(new(-0.85f, 1.0f, -1.0f), new(0.85f, 1.55f, 0.8f), body);
        b.Box(new(-0.87f, 1.08f, -0.9f), new(0.87f, 1.45f, 0.7f), Glass);   // blown-out windows
        b.Box(new(-0.96f, 0.55f, 2.1f), new(0.96f, 0.75f, 2.2f), SteelDark); // bumper
        for (int i = 0; i < 4; i++)
        {
            float wx = i < 2 ? -0.95f : 0.95f, wz = (i & 1) == 0 ? -1.35f : 1.35f;
            b.Xf = Matrix.CreateRotationZ(MathHelper.PiOver2) * Matrix.CreateTranslation(wx + (wx < 0 ? 0.1f : -0.1f), 0.38f, wz) * xf;
            b.Cylinder(Vector3.Zero, 0.36f, 0.22f, 10, Rubber, SteelDark);
        }
        b.Xf = Matrix.Identity;
    }
}
