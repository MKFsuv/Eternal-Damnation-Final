using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

/// <summary>
/// AI Wasteland terrain as pure functions of world position (thread-safe, seam-free across chunks, endless).
/// Terraced plateaus: most terrace edges are cliffs (impassable walls), and in "ramp" regions the
/// edges stretch into walkable slopes. Flat industrial pads (metal plates / tech grid) and molten slag pools
/// in the lowest canyons add variety.
/// </summary>
public static class TerrainFn
{
    public const float LevelHeight = 4.5f;
    public static readonly Vector2 GatePos = new(18f, -16f);

    public static float Smooth(float e0, float e1, float x)
    {
        float t = MathHelper.Clamp((x - e0) / (e1 - e0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    static float Macro(float x, float z) =>
          0.55f * MathF.Sin(x * 0.011f + 0.3f) * MathF.Cos(z * 0.013f + 1.1f)
        + 0.30f * MathF.Sin((x * 0.7f + z) * 0.017f + 2.0f)
        + 0.25f * MathF.Cos((x - z * 0.6f) * 0.023f)
        + 0.12f * MathF.Sin(x * 0.041f + z * 0.037f)
        + 0.16f * MathF.Sin(x * 0.063f + 1.7f) * MathF.Cos(z * 0.057f + 0.4f);

    const float TerraceScale = 2.0f; // terraces per unit of Macro: higher = more cliffs (≈ one every 70 m)

    // ---- Ruined city street grid (per 64 m chunk): 8 m streets along chunk edges and through the middle,
    // a 1 m sidewalk, and two 22 m building lots per axis: [5, 27] and [37, 59].
    public const float Block = 64f;
    static float Local(float v) => v - MathF.Floor(v / Block) * Block;
    static bool StreetAxis(float l) => l < 4f || l >= 60f || (l >= 28f && l < 36f);
    static bool SidewalkAxis(float l) => (l >= 4f && l < 5f) || (l >= 59f && l < 60f) || (l >= 27f && l < 28f) || (l >= 36f && l < 37f);
    /// <summary>0 = lot, 1 = sidewalk, 2 = street.</summary>
    public static int StreetKind(float x, float z)
    {
        float lx = Local(x), lz = Local(z);
        if (StreetAxis(lx) || StreetAxis(lz)) return 2;
        if (SidewalkAxis(lx) || SidewalkAxis(lz)) return 1;
        return 0;
    }

    // Spawn plaza: the terrace value at the origin, nudged onto the flat part of its level.
    static readonly float OriginT = MathF.Floor((Macro(0, 0) + 1.3f) * TerraceScale) + 0.3f;

    public static float RampMask(float x, float z) =>
        Smooth(0.25f, 0.6f, 0.5f + 0.5f * MathF.Sin(x * 0.019f + 4.1f) * MathF.Sin(z * 0.023f + 0.6f));

    public static float PadMask(float x, float z) =>
        Smooth(0.42f, 0.58f, MathF.Sin(x * 0.031f + 0.5f) * MathF.Cos(z * 0.029f + 1.7f) + 0.25f * MathF.Sin(z * 0.07f + x * 0.02f));

    public static bool TechPad(float x, float z) => MathF.Sin(x * 0.013f - z * 0.011f + 0.9f) > 0f;

    static float SlagNoise(float x, float z) =>
        MathF.Sin(x * 0.05f + 1f) * MathF.Sin(z * 0.043f + 2f) + 0.4f * MathF.Sin((x + z) * 0.09f);

    /// <summary>Full terrain sample. slag: 0..1 molten pool weight. pad: 0..1 industrial pad weight.</summary>
    public static void Sample(float x, float z, out float h, out float slag, out float pad)
    {
        float r = MathF.Sqrt(x * x + z * z);
        float plaza = Smooth(26f, 40f, r); // 0 at spawn plaza → 1 outside
        float t = MathHelper.Lerp(OriginT, (Macro(x, z) + 1.3f) * TerraceScale, plaza);
        float level = MathF.Floor(t);
        float f = t - level;
        float w = MathHelper.Lerp(0.07f, 0.55f, RampMask(x, z));
        float s = Smooth(1f - w, 1f, f);

        pad = PadMask(x, z);
        slag = level <= 1f ? Smooth(0.55f, 0.8f, SlagNoise(x, z)) * (1f - s) * plaza * (1f - pad) : 0f;

        float detail = 0.35f * MathF.Sin(x * 0.13f + z * 0.07f)
                     + 0.25f * MathF.Cos(z * 0.17f - x * 0.05f)
                     + 0.15f * MathF.Sin(x * 0.31f) * MathF.Sin(z * 0.27f);
        detail *= (1f - pad) * (1f - slag) * 0.3f; // a paved city: mostly flat between the terraces

        h = (level + s) * LevelHeight + detail - slag * 1.1f;
    }

    public static float Height(float x, float z)
    {
        Sample(x, z, out float h, out _, out _);
        return h;
    }

    public static bool IsSlag(float x, float z)
    {
        Sample(x, z, out _, out float slag, out _);
        return slag > 0.5f;
    }

    static float Hash(float x, float z)
    {
        float s = MathF.Sin(x * 12.9898f + z * 78.233f) * 43758.5453f;
        return s - MathF.Floor(s);
    }

    /// <summary>Texture material for a terrain vertex (mirrors the regions in <see cref="ColorAt"/>).</summary>
    public static byte MatAt(float x, float z, float normalY, float slag, float pad)
    {
        if (slag > 0.5f) return Mat.Slag;
        if (slag > 0.08f) return Mat.Ground;
        if (normalY < 0.62f) return Mat.Rock;
        int street = StreetKind(x, z);
        if (street == 2) return Mat.Asphalt;
        if (street == 1) return Mat.Concrete;
        if (pad > 0.5f) return Mat.Metal;
        return Mat.Ground;
    }

    public static Color ColorAt(float x, float z, float h, float normalY, float slag, float pad)
    {
        if (slag > 0.5f) return new Color(236, 112, 40);
        int jit = (int)(Hash(x, z) * 20f) - 10;
        Vector3 c;
        if (slag > 0.08f) c = new Vector3(36, 24, 22); // charred rim
        else if (normalY < 0.62f)
        {
            // Cliff faces: banded dark strata with rust streaks.
            int band = (int)MathF.Floor(h / 1.5f) & 1;
            c = band == 0 ? new Vector3(74, 56, 58) : new Vector3(54, 41, 45);
            if (Hash(MathF.Floor(x), 3.1f) > 0.85f) c = new Vector3(110, 60, 38);
        }
        else if (StreetKind(x, z) == 2)
        {
            // Cracked asphalt, with faded lane paint down the middle of each street.
            float lx = Local(x), lz = Local(z);
            bool centreX = MathF.Abs(lx - 32f) < 0.35f || MathF.Abs(lx) < 0.35f || MathF.Abs(lx - 64f) < 0.35f;
            bool centreZ = MathF.Abs(lz - 32f) < 0.35f || MathF.Abs(lz) < 0.35f || MathF.Abs(lz - 64f) < 0.35f;
            bool dash = ((int)MathF.Floor((centreX ? z : x) / 3f) & 1) == 0;
            c = (centreX ^ centreZ) && dash ? new Vector3(150, 128, 70) : new Vector3(64, 62, 66);
            jit /= 2;
        }
        else if (StreetKind(x, z) == 1) c = new Vector3(104, 98, 96);  // sidewalk / kerb
        else if (pad > 0.5f)
        {
            int xi = (int)MathF.Round(x), zi = (int)MathF.Round(z);
            bool seam = ((xi % 4) + 4) % 4 == 0 || ((zi % 4) + 4) % 4 == 0;
            if (TechPad(x, z)) c = seam ? new Vector3(60, 22, 26) : new Vector3(30, 28, 36);
            else
            {
                c = seam ? new Vector3(50, 50, 58) : new Vector3(92, 94, 104);
                if (!seam && Hash(MathF.Floor(x / 4f), MathF.Floor(z / 4f)) > 0.8f) c = new Vector3(112, 70, 48); // rusted plate
            }
            jit /= 3;
        }
        else
        {
            float p = MathF.Sin(x * 0.09f) * MathF.Cos(z * 0.11f) + 0.5f * MathF.Sin(x * 0.23f + z * 0.19f);
            if (p > 0.75f) c = new Vector3(112, 66, 42);      // rust dirt
            else if (p > 0.2f) c = new Vector3(88, 72, 64);   // ash
            else if (p > -0.6f) c = new Vector3(70, 58, 54);  // grey grit
            else c = new Vector3(38, 32, 36);                 // scorched / oil-soaked
        }
        c += new Vector3(jit);
        return new Color((int)c.X, (int)c.Y, (int)c.Z);
    }

    /// <summary>March a ray against the heightfield only; returns hit distance or tMax.</summary>
    public static float RayMarch(Vector3 o, Vector3 d, float tMin, float tMax)
    {
        float prev = tMin;
        for (float t = tMin; t <= tMax; t += 0.5f)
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
