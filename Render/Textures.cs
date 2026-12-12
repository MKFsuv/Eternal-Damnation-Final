using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Eternal_Damnation_Final;

/// <summary>Material ids. Each mesh triangle carries one; the renderer draws each material with its own texture.</summary>
public static class Mat
{
    public const byte None = 0, Ground = 1, Rock = 2, Metal = 3, Concrete = 4, Wood = 5, Bark = 6, Cloth = 7, Mail = 8,
        Shell = 9, Slag = 10, Brick = 11, Asphalt = 12;
    public const int Count = 13;

    /// <summary>World units covered by one texture repeat (scaled per builder by <see cref="MeshBuilder.TileScale"/>).</summary>
    public static readonly float[] Tile = { 1f, 4f, 3f, 2f, 3f, 1.5f, 1.5f, 1.2f, 0.7f, 2f, 5f, 2.4f, 6f };
}

/// <summary>
/// Procedural, tileable detail textures generated at startup (no image files). Values are multipliers around ~0.85
/// so they add surface detail to the vertex colours without changing hue: grit, cracks, strata, brushed plate with
/// seams and rivets, concrete stains, wood planks, bark, cloth weave, chainmail rings, carapace pores, slag crust.
/// </summary>
public static class Textures
{
    const int N = 256;

    public static Texture2D[] Build(GraphicsDevice gd)
    {
        var t = new Texture2D[Mat.Count];
        var white = new Texture2D(gd, 1, 1);
        white.SetData(new[] { Color.White });
        t[Mat.None] = white;
        t[Mat.Ground] = Make(gd, Ground);
        t[Mat.Rock] = Make(gd, Rock);
        t[Mat.Metal] = Make(gd, Metal);
        t[Mat.Concrete] = Make(gd, Concrete);
        t[Mat.Wood] = Make(gd, Wood);
        t[Mat.Bark] = Make(gd, Bark);
        t[Mat.Cloth] = Make(gd, Cloth);
        t[Mat.Mail] = Make(gd, Mail);
        t[Mat.Shell] = Make(gd, Shell);
        t[Mat.Slag] = Make(gd, Slag);
        t[Mat.Brick] = Make(gd, Brick);
        t[Mat.Asphalt] = Make(gd, Asphalt);
        return t;
    }

    // ------------------------------------------------------------------ generation + mips

    static Texture2D Make(GraphicsDevice gd, Func<float, float, Vector3> f)
    {
        var px = new Vector3[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
                px[y * N + x] = f((x + 0.5f) / N, (y + 0.5f) / N);

        var tex = new Texture2D(gd, N, N, true, SurfaceFormat.Color);
        int size = N, level = 0;
        while (true)
        {
            var data = new Color[size * size];
            for (int i = 0; i < data.Length; i++)
                data[i] = new Color(Vector3.Clamp(px[i], Vector3.Zero, Vector3.One));
            tex.SetData(level, null, data, 0, data.Length);
            if (size == 1) break;
            int h = size / 2;
            var next = new Vector3[h * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < h; x++)
                    next[y * h + x] = (px[(2 * y) * size + 2 * x] + px[(2 * y) * size + 2 * x + 1] +
                                       px[(2 * y + 1) * size + 2 * x] + px[(2 * y + 1) * size + 2 * x + 1]) * 0.25f;
            px = next; size = h; level++;
        }
        return tex;
    }

    // ------------------------------------------------------------------ tileable noise

    static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }
    }

    static int Wrap(int i, int p) => ((i % p) + p) % p;
    static float Smooth(float t) => t * t * (3f - 2f * t);
    static float Sstep(float e0, float e1, float x) => Smooth(MathHelper.Clamp((x - e0) / (e1 - e0), 0f, 1f));
    static float Frac(float x) => x - MathF.Floor(x);

    /// <summary>Value noise on a px × py lattice over the unit square (tiles seamlessly).</summary>
    static float VNoise(float u, float v, int px, int py, int seed)
    {
        float x = u * px, y = v * py;
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
        float fx = Smooth(x - x0), fy = Smooth(y - y0);
        int xa = Wrap(x0, px), xb = Wrap(x0 + 1, px), ya = Wrap(y0, py), yb = Wrap(y0 + 1, py);
        float a = Hash(xa, ya, seed), b = Hash(xb, ya, seed), c = Hash(xa, yb, seed), d = Hash(xb, yb, seed);
        return MathHelper.Lerp(MathHelper.Lerp(a, b, fx), MathHelper.Lerp(c, d, fx), fy);
    }

    static float Fbm(float u, float v, int period, int octaves, int seed)
    {
        float sum = 0f, amp = 0.5f, norm = 0f;
        for (int i = 0; i < octaves; i++)
        {
            sum += VNoise(u, v, period << i, period << i, seed + i * 31) * amp;
            norm += amp;
            amp *= 0.5f;
        }
        return sum / norm;
    }

    /// <summary>Tileable cellular noise on a cx × cy grid. f1/f2 = nearest/second distances in cell units.</summary>
    static void Worley(float u, float v, int cx, int cy, int seed, out float f1, out float f2, out float id)
    {
        float x = u * cx, y = v * cy;
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        f1 = f2 = 9f; id = 0f;
        for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                int gx = ix + i, gy = iy + j, wx = Wrap(gx, cx), wy = Wrap(gy, cy);
                float pxp = gx + Hash(wx, wy, seed), pyp = gy + Hash(wx, wy, seed + 7);
                float dx = pxp - x, dy = pyp - y, d = MathF.Sqrt(dx * dx + dy * dy);
                if (d < f1) { f2 = f1; f1 = d; id = Hash(wx, wy, seed + 13); }
                else if (d < f2) f2 = d;
            }
    }

    static float Grain(float u, float v, int seed) => Hash((int)(u * N), (int)(v * N), seed) - 0.5f;

    // ------------------------------------------------------------------ materials

    static Vector3 Ground(float u, float v)
    {
        float b = 0.7f + 0.3f * Fbm(u, v, 4, 5, 1);
        Worley(u, v, 22, 22, 2, out float p1, out _, out float pid);
        float pebble = Sstep(0.32f, 0.18f, p1);
        b *= 1f + pebble * (0.1f + 0.12f * pid) - Sstep(0.36f, 0.3f, p1) * (1f - pebble) * 0.12f; // pebble + its shadow rim
        // Sparse, broken hairline cracks: a domain-warped cell network, shown only where a noise mask allows,
        // so it never reads as a regular tile grid.
        float wu = u + (Fbm(u, v, 4, 3, 9) - 0.5f) * 0.12f, wv = v + (Fbm(u, v, 4, 3, 10) - 0.5f) * 0.12f;
        Worley(Frac(wu), Frac(wv), 4, 4, 3, out float c1, out float c2, out _);
        float crack = 1f - Sstep(0f, 0.03f, c2 - c1);
        b *= 1f - 0.3f * crack * Sstep(0.5f, 0.62f, Fbm(u, v, 6, 3, 4));
        b += Grain(u, v, 5) * 0.08f;
        return new Vector3(b, b * 0.97f, b * 0.95f);
    }

    static Vector3 Rock(float u, float v)
    {
        float warp = Fbm(u, v, 4, 3, 5);
        float strata = 0.5f + 0.5f * MathF.Sin((v * 7f + warp * 1.6f) * MathHelper.TwoPi);
        float b = 0.62f + 0.14f * strata + 0.22f * Fbm(u, v, 8, 4, 6);
        Worley(u, v, 4, 4, 7, out float c1, out float c2, out _);
        b *= 1f - 0.45f * (1f - Sstep(0f, 0.045f, c2 - c1));
        b += Grain(u, v, 8) * 0.07f;
        return new Vector3(b);
    }

    static readonly Vector4[] Scratches = MakeScratches();
    static Vector4[] MakeScratches()
    {
        var s = new Vector4[16];
        for (int i = 0; i < s.Length; i++)
        {
            float x = Hash(i, 1, 90), y = Hash(i, 2, 90), a = Hash(i, 3, 90) * MathHelper.Pi, l = 0.05f + Hash(i, 4, 90) * 0.14f;
            s[i] = new Vector4(x, y, x + MathF.Cos(a) * l, y + MathF.Sin(a) * l);
        }
        return s;
    }

    static float SegDist(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = MathHelper.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0f, 1f);
        return Vector2.Distance(p, a + ab * t);
    }

    static Vector3 Metal(float u, float v)
    {
        // One riveted panel per tile: brushed streaks, grime, bevelled seams, scratches.
        float brushed = VNoise(u, v, 3, 110, 30);
        float b = 0.8f + 0.1f * brushed + 0.1f * Fbm(u, v, 4, 4, 31);
        b *= 0.86f + 0.14f * Sstep(0.25f, 0.7f, Fbm(u, v, 3, 4, 32));
        float e = MathF.Min(MathF.Min(u, 1f - u), MathF.Min(v, 1f - v));
        if (e < 0.008f) b *= 0.35f;
        else if (e < 0.018f) b *= 1.1f;
        else if (e < 0.05f) b *= 0.93f + 0.07f * Sstep(0.018f, 0.05f, e); // grime gathers at the seam
        // Rivets along the edges.
        for (int side = 0; side < 4; side++)
        {
            float along = side < 2 ? u : v, across = side switch { 0 => v, 1 => 1f - v, 2 => u, _ => 1f - u };
            float k = MathF.Round((along - 1f / 12f) * 6f) / 6f + 1f / 12f;
            float d = MathF.Sqrt((along - k) * (along - k) + (across - 0.045f) * (across - 0.045f));
            if (d < 0.011f) b = 0.92f + 0.08f * (1f - d / 0.011f);
            else if (d < 0.016f) b *= 0.55f;
        }
        var p = new Vector2(u, v);
        foreach (var s in Scratches)
            if (SegDist(p, new(s.X, s.Y), new(s.Z, s.W)) < 0.0022f) b = MathF.Min(1f, b * 1.18f);
        b += Grain(u, v, 33) * 0.04f;
        return new Vector3(b, b, b * 1.02f);
    }

    static Vector3 Concrete(float u, float v)
    {
        float b = 0.74f + 0.2f * Fbm(u, v, 6, 5, 40);
        float g = Hash((int)(u * N), (int)(v * N), 41);
        if (g < 0.05f) b *= 0.8f; else if (g > 0.97f) b *= 1.08f;
        b *= 1f - 0.22f * Sstep(0.55f, 0.75f, Fbm(u, v, 2, 3, 42));             // damp blotches
        b *= 1f - 0.16f * Sstep(0.6f, 0.85f, VNoise(u, v, 18, 2, 43));         // rain streaks
        float lift = Frac(v * 2f);
        if (lift < 0.012f) b *= 0.6f;                                            // formwork seam
        Worley(u, v, 3, 3, 44, out float c1, out float c2, out _);
        b *= 1f - 0.4f * (1f - Sstep(0f, 0.025f, c2 - c1)) * Sstep(0.4f, 0.6f, Fbm(u, v, 6, 2, 45));
        b += Grain(u, v, 46) * 0.06f;
        return new Vector3(b);
    }

    static Vector3 Wood(float u, float v)
    {
        float p = v * 4f;
        int idx = (int)MathF.Floor(p);
        float f = p - idx;
        float tone = 0.86f + 0.14f * Hash(idx, 0, 50);
        float warp = Fbm(u, v + idx * 0.37f, 4, 3, 51);
        float grain = 0.5f + 0.5f * MathF.Sin((f * 5f + warp * 3.5f + idx * 1.7f) * MathHelper.TwoPi);
        float b = (0.66f + 0.18f * grain + 0.12f * VNoise(u, v, 4, 96, 52)) * tone;
        Worley(u + idx * 0.21f, v, 4, 4, 53, out float k1, out _, out _);         // knots
        b *= 1f - 0.3f * Sstep(0.12f, 0.03f, k1);
        if (f < 0.04f || f > 0.97f) b *= 0.35f;                                 // plank gaps
        float nu = MathF.Min(Frac(u * 2f), 1f - Frac(u * 2f));
        if (nu < 0.03f && MathF.Abs(f - 0.5f) < 0.08f) b *= 0.45f;              // nails
        b += Grain(u, v, 54) * 0.05f;
        return new Vector3(b);
    }

    static Vector3 Bark(float u, float v)
    {
        Worley(u, v, 12, 2, 60, out float f1, out float f2, out _); // tall narrow cells → vertical bark plates
        float ridge = Sstep(0f, 0.4f, f2 - f1);
        float b = 0.45f + 0.42f * ridge + 0.13f * Fbm(u, v, 4, 4, 61);
        b *= 0.9f + 0.1f * VNoise(u, v, 32, 4, 62);
        b += Grain(u, v, 63) * 0.06f;
        return new Vector3(b);
    }

    static Vector3 Cloth(float u, float v)
    {
        const int T = 64;
        int cx = (int)MathF.Floor(u * T), cy = (int)MathF.Floor(v * T);
        bool over = ((cx + cy) & 1) == 0;
        float thread = over ? MathF.Sin(Frac(v * T) * MathHelper.Pi) : MathF.Sin(Frac(u * T) * MathHelper.Pi);
        float b = 0.66f + 0.24f * thread + 0.1f * Fbm(u, v, 4, 4, 70);
        b *= 1f - 0.2f * Sstep(0.6f, 0.8f, Fbm(u, v, 3, 3, 71));                // grime / scorch patches
        return new Vector3(b);
    }

    static Vector3 Mail(float u, float v)
    {
        const int R = 16;
        float best = 0.22f; // dark gap between rings
        float y = v * R;
        int row = (int)MathF.Floor(y);
        for (int dr = -1; dr <= 1; dr++)
        {
            int r = row + dr;
            float off = (r & 1) == 0 ? 0f : 0.5f;
            float x = u * R - off;
            int col = (int)MathF.Floor(x);
            for (int dc = -1; dc <= 1; dc++)
            {
                float cxp = col + dc + 0.5f, cyp = r + 0.5f;
                float dx = x - cxp, dy = y - cyp, d = MathF.Sqrt(dx * dx + dy * dy);
                float ring = 1f - MathF.Abs(d - 0.5f) / 0.14f;
                if (ring > 0f)
                {
                    float hl = 0.6f + 0.4f * (-dy / MathF.Max(d, 0.01f) * 0.5f + 0.5f); // lit from above
                    best = MathF.Max(best, 0.4f + 0.6f * ring * hl);
                }
            }
        }
        return new Vector3(best);
    }

    static Vector3 Shell(float u, float v)
    {
        float b = 0.82f + 0.14f * Fbm(u, v, 4, 4, 80);
        Worley(u, v, 36, 36, 81, out float f1, out _, out _);
        b *= 1f - 0.16f * Sstep(0.14f, 0.05f, f1);                               // pores
        Worley(u, v, 5, 5, 82, out float c1, out float c2, out _);
        b *= 1f - 0.2f * (1f - Sstep(0f, 0.03f, c2 - c1));                       // plate lines
        return new Vector3(b);
    }

    static Vector3 Brick(float u, float v)
    {
        // 16 courses × 8 bricks per tile, running bond, recessed mortar, per-brick tone, soot and chips.
        const int rows = 16, cols = 8;
        float y = v * rows;
        int row = (int)MathF.Floor(y);
        float x = u * cols + ((row & 1) == 0 ? 0f : 0.5f);
        int col = (int)MathF.Floor(x);
        float fx = x - col, fy = y - row;
        float edge = MathF.Min(MathF.Min(fx, 1f - fx) * 2f, MathF.Min(fy, 1f - fy)); // mortar is thinner along the long side
        float tone = 0.78f + 0.22f * Hash(Wrap(col, cols), Wrap(row, rows), 100);
        float b = tone * (0.86f + 0.14f * Fbm(u, v, 8, 3, 101));
        if (edge < 0.07f) b = 0.5f + 0.1f * Fbm(u, v, 16, 2, 102);                 // mortar
        else if (edge < 0.12f) b *= 0.85f;                                          // bevel
        b *= 1f - 0.3f * Sstep(0.55f, 0.8f, Fbm(u, v, 2, 4, 103));                  // soot
        b += Grain(u, v, 104) * 0.05f;
        return new Vector3(b, b * 0.96f, b * 0.94f);
    }

    static Vector3 Asphalt(float u, float v)
    {
        float b = 0.72f + 0.16f * Fbm(u, v, 8, 4, 110);
        float g = Hash((int)(u * N), (int)(v * N), 111);
        if (g < 0.08f) b *= 0.8f; else if (g > 0.95f) b *= 1.12f;                   // aggregate
        b *= 1f - 0.25f * Sstep(0.6f, 0.8f, Fbm(u, v, 3, 3, 112));                 // oil stains
        float wu = u + (Fbm(u, v, 4, 3, 113) - 0.5f) * 0.1f;
        Worley(Frac(wu), v, 3, 3, 114, out float c1, out float c2, out _);
        b *= 1f - 0.4f * (1f - Sstep(0f, 0.02f, c2 - c1)) * Sstep(0.5f, 0.6f, Fbm(u, v, 5, 2, 115)); // cracks
        return new Vector3(b);
    }

    static Vector3 Slag(float u, float v)
    {
        Worley(u, v, 7, 7, 90, out float f1, out float f2, out _);
        float vein = 1f - Sstep(0.02f, 0.13f, f2 - f1);
        float crust = 0.3f + 0.22f * Fbm(u, v, 8, 4, 91);
        float b = MathHelper.Lerp(crust, 1f, vein);
        return new Vector3(b, b * (0.82f + 0.18f * vein), b * (0.72f + 0.28f * vein));
    }
}
