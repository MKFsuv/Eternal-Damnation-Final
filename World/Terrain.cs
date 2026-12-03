using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Eternal_Damnation_Final;

/// <summary>
/// Pure height/colour functions for the wasteland. Gameplay queries these directly (no mesh lookups),
/// which is what later lets the world be streamed endlessly in chunks.
/// </summary>
public static class TerrainFn
{
    public const float WorldHalf = 200f, PlayBounds = 188f;

    public static float Lava(float x, float z)
    {
        float l = MathF.Sin(x * 0.031f + 2.4f) * MathF.Sin(z * 0.027f + 0.2f) + 0.35f * MathF.Sin((x + z) * 0.045f + 2f);
        float r = MathF.Sqrt(x * x + z * z);
        if (r < 24f) l -= (24f - r) * 0.08f; // keep the spawn area safe
        return l;
    }

    public static float Height(float x, float z)
    {
        float h = 1.3f * MathF.Sin(x * 0.05f) * MathF.Cos(z * 0.06f)
                + 0.6f * MathF.Sin(x * 0.13f + z * 0.07f)
                + 0.4f * MathF.Cos(z * 0.17f - x * 0.05f)
                + 2.2f * MathF.Sin(x * 0.017f + 1f) * MathF.Sin(z * 0.021f);
        float r = MathF.Sqrt(x * x + z * z);
        h *= MathHelper.SmoothStep(0.15f, 1f, MathHelper.Clamp((r - 6f) / 20f, 0f, 1f));
        float l = Lava(x, z);
        if (l > 0.82f) h -= MathF.Min((l - 0.82f) * 8f, 1.3f);
        return h;
    }

    public static Color ColorAt(float x, float z, float h)
    {
        float l = Lava(x, z);
        if (l > 0.9f) return new Color(255, 96, 18);
        float jitter = Hash(x, z) * 22f - 11f;
        float p = MathF.Sin(x * 0.09f) * MathF.Cos(z * 0.11f) + 0.5f * MathF.Sin(x * 0.23f + z * 0.19f);
        Vector3 c;
        if (l > 0.78f) c = new Vector3(40, 22, 20);           // charred lava rim
        else if (p > 0.6f) c = new Vector3(78, 82, 30);        // dead grass
        else if (p < -0.7f) c = new Vector3(88, 82, 84);       // rock
        else c = new Vector3(96, 60, 40);                      // ash dirt
        c += new Vector3(jitter);
        return new Color((int)c.X, (int)c.Y, (int)c.Z);
    }

    static float Hash(float x, float z)
    {
        float s = MathF.Sin(x * 12.9898f + z * 78.233f) * 43758.5453f;
        return s - MathF.Floor(s);
    }

    /// <summary>March a ray against the heightfield; returns hit distance or tMax.</summary>
    public static float RayMarch(Vector3 o, Vector3 d, float tMin, float tMax)
    {
        float prev = tMin;
        for (float t = tMin; t <= tMax; t += 0.8f)
        {
            Vector3 p = o + d * t;
            if (p.Y < Height(p.X, p.Z))
            {
                float a = prev, b = t;
                for (int i = 0; i < 6; i++)
                {
                    float m = (a + b) * 0.5f;
                    Vector3 pm = o + d * m;
                    if (pm.Y < Height(pm.X, pm.Z)) b = m; else a = m;
                }
                return b;
            }
            prev = t;
        }
        return tMax;
    }
}

/// <summary>Static ground mesh (indexed, 16-bit indices, smooth normals).</summary>
public sealed class Terrain
{
    const int N = 201;
    const float Step = 2f;
    readonly VertexBuffer _vb;
    readonly IndexBuffer _ib;
    readonly int _tris;

    public Terrain(GraphicsDevice gd)
    {
        var v = new VertexPositionColorNormal[N * N];
        float start = -TerrainFn.WorldHalf;
        for (int i = 0; i < N; i++)
        for (int j = 0; j < N; j++)
        {
            float x = start + j * Step, z = start + i * Step;
            float h = TerrainFn.Height(x, z);
            const float e = 0.5f;
            float dx = TerrainFn.Height(x + e, z) - TerrainFn.Height(x - e, z);
            float dz = TerrainFn.Height(x, z + e) - TerrainFn.Height(x, z - e);
            var n = Vector3.Normalize(new Vector3(-dx, 2f * e, -dz));
            v[i * N + j] = new VertexPositionColorNormal(new Vector3(x, h, z), TerrainFn.ColorAt(x, z, h), n);
        }
        var idx = new short[(N - 1) * (N - 1) * 6];
        int k = 0;
        for (int i = 0; i < N - 1; i++)
        for (int j = 0; j < N - 1; j++)
        {
            int a = i * N + j, b = a + 1, c = a + N, d = c + 1;
            idx[k++] = (short)a; idx[k++] = (short)c; idx[k++] = (short)b;
            idx[k++] = (short)b; idx[k++] = (short)c; idx[k++] = (short)d;
        }
        _vb = new VertexBuffer(gd, VertexPositionColorNormal.Declaration, v.Length, BufferUsage.WriteOnly);
        _vb.SetData(v);
        _ib = new IndexBuffer(gd, IndexElementSize.SixteenBits, idx.Length, BufferUsage.WriteOnly);
        _ib.SetData(idx);
        _tris = idx.Length / 3;
    }

    public void Draw(Renderer3D r) => r.Draw(_vb, _ib, _tris);
}
