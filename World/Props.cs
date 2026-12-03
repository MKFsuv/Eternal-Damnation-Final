using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Eternal_Damnation_Final;

/// <summary>
/// Scenery baked into two static buffers (lit + glow): dead trees, rocks, bone spikes, crystals, flame pillars,
/// AI antenna towers and a demonic gate landmark. Simple circle colliders for the player.
/// </summary>
public sealed class Props
{
    const int MaxColliders = 512;
    readonly float[] _cx = new float[MaxColliders], _cz = new float[MaxColliders], _cr = new float[MaxColliders];
    int _count;

    readonly VertexBuffer _lit, _glow;
    readonly int _litTris, _glowTris;

    static readonly Color Bark = new(72, 46, 30), BarkDark = new(44, 28, 20), Stone = new(70, 52, 56), StoneTop = new(96, 66, 64),
        RockA = new(98, 88, 88), RockB = new(58, 50, 52), Bone = new(214, 204, 180), BoneTip = new(244, 238, 222),
        Crystal = new(190, 22, 32), CrystalTip = new(255, 90, 90), Steel = new(70, 66, 78), SteelDark = new(40, 38, 46),
        Door = new(110, 14, 12), GlowRed = new(255, 40, 20), GlowFire = new(255, 140, 30), GlowYellow = new(255, 220, 90);

    public Props(GraphicsDevice gd)
    {
        var lit = new MeshBuilder();
        var glow = new MeshBuilder();
        var rng = new Random(1337);

        BuildGate(lit, glow, new Vector2(0, -52));

        int placed = 0, guard = 0;
        while (placed < 170 && guard++ < 5000)
        {
            float x = (rng.NextSingle() * 2f - 1f) * 185f, z = (rng.NextSingle() * 2f - 1f) * 185f;
            if (x * x + z * z < 16f * 16f) continue;
            if (Vector2.DistanceSquared(new Vector2(x, z), new Vector2(0, -52)) < 14f * 14f) continue;
            if (TerrainFn.Lava(x, z) > 0.72f) continue;
            float y = TerrainFn.Height(x, z) - 0.1f;
            float rot = rng.NextSingle() * MathHelper.TwoPi;
            float s = 0.8f + rng.NextSingle() * 0.7f;
            Matrix xf = Matrix.CreateScale(s) * Matrix.CreateRotationY(rot) * Matrix.CreateTranslation(x, y, z);
            float roll = rng.NextSingle();
            if (roll < 0.36f) { DeadTree(lit, xf, rng); AddCol(x, z, 0.45f * s); }
            else if (roll < 0.62f) { Rock(lit, xf, rng); AddCol(x, z, 1.0f * s); }
            else if (roll < 0.76f) { Spikes(lit, xf, rng); AddCol(x, z, 0.8f * s); }
            else if (roll < 0.86f) { Crystals(lit, glow, xf, rng); AddCol(x, z, 0.7f * s); }
            else if (roll < 0.94f) { FlamePillar(lit, glow, xf); AddCol(x, z, 0.75f * s); }
            else { AiTower(lit, glow, xf); AddCol(x, z, 1.2f * s); }
            placed++;
        }

        var lv = lit.Build().V;
        var gv = glow.Build().V;
        _lit = new VertexBuffer(gd, VertexPositionColorNormal.Declaration, lv.Length, BufferUsage.WriteOnly);
        _lit.SetData(lv);
        _litTris = lv.Length / 3;
        _glow = new VertexBuffer(gd, VertexPositionColorNormal.Declaration, Math.Max(3, gv.Length), BufferUsage.WriteOnly);
        if (gv.Length > 0) _glow.SetData(gv);
        _glowTris = gv.Length / 3;
    }

    void AddCol(float x, float z, float r)
    {
        if (_count >= MaxColliders) return;
        _cx[_count] = x; _cz[_count] = z; _cr[_count] = r; _count++;
    }

    /// <summary>Pushes a circle (xz) out of every prop collider.</summary>
    public void Collide(ref Vector3 pos, float radius)
    {
        for (int i = 0; i < _count; i++)
        {
            float dx = pos.X - _cx[i], dz = pos.Z - _cz[i];
            float min = _cr[i] + radius;
            float d2 = dx * dx + dz * dz;
            if (d2 >= min * min || d2 < 1e-6f) continue;
            float d = MathF.Sqrt(d2);
            float push = (min - d) / d;
            pos.X += dx * push;
            pos.Z += dz * push;
        }
    }

    public void DrawLit(Renderer3D r) => r.Draw(_lit, _litTris);
    public void DrawGlow(Renderer3D r) => r.Draw(_glow, _glowTris);

    // ---------------- prop builders ----------------

    static void DeadTree(MeshBuilder b, Matrix xf, Random rng)
    {
        b.Xf = xf;
        b.Beam(new(0, -0.3f, 0), new(0.2f, 3.4f, 0.1f), 0.24f, BarkDark, Bark);
        int branches = 3 + rng.Next(3);
        for (int i = 0; i < branches; i++)
        {
            float a = rng.NextSingle() * MathHelper.TwoPi, y = 1.6f + rng.NextSingle() * 1.6f, len = 1f + rng.NextSingle() * 1.1f;
            var start = new Vector3(0.1f, y, 0.05f);
            var end = start + new Vector3(MathF.Cos(a) * len, 0.6f + rng.NextSingle() * 0.8f, MathF.Sin(a) * len);
            b.Beam(start, end, 0.09f, Bark);
            b.Beam(end, end + new Vector3(MathF.Cos(a + 0.8f) * 0.5f, 0.45f, MathF.Sin(a + 0.8f) * 0.5f), 0.05f, Bark);
        }
        b.Xf = Matrix.Identity;
    }

    static void Rock(MeshBuilder b, Matrix xf, Random rng)
    {
        b.Xf = xf;
        b.Ellipsoid(new(0, 0.2f, 0), new(1.2f, 0.85f + rng.NextSingle() * 0.4f, 1.0f), 6, 3, RockA, RockB);
        if (rng.NextSingle() < 0.5f) b.Ellipsoid(new(0.9f, 0.1f, 0.5f), new(0.5f, 0.4f, 0.5f), 5, 2, RockA, RockB);
        b.Xf = Matrix.Identity;
    }

    static void Spikes(MeshBuilder b, Matrix xf, Random rng)
    {
        int n = 3 + rng.Next(3);
        for (int i = 0; i < n; i++)
        {
            float a = rng.NextSingle() * MathHelper.TwoPi, d = rng.NextSingle() * 0.6f;
            Matrix local = Matrix.CreateRotationZ((rng.NextSingle() - 0.5f) * 0.7f) * Matrix.CreateRotationX((rng.NextSingle() - 0.5f) * 0.7f)
                           * Matrix.CreateTranslation(MathF.Cos(a) * d, 0, MathF.Sin(a) * d);
            b.Xf = local * xf;
            b.Cone(Vector3.Zero, 0.22f + rng.NextSingle() * 0.15f, 1.4f + rng.NextSingle() * 1.6f, 5, Bone, BoneTip);
        }
        b.Xf = Matrix.Identity;
    }

    static void Crystals(MeshBuilder lit, MeshBuilder glow, Matrix xf, Random rng)
    {
        int n = 2 + rng.Next(3);
        for (int i = 0; i < n; i++)
        {
            float a = rng.NextSingle() * MathHelper.TwoPi, d = rng.NextSingle() * 0.5f;
            Matrix local = Matrix.CreateRotationZ((rng.NextSingle() - 0.5f) * 0.6f) * Matrix.CreateTranslation(MathF.Cos(a) * d, 0, MathF.Sin(a) * d);
            lit.Xf = local * xf;
            float h = 1f + rng.NextSingle() * 1.4f;
            lit.Cone(Vector3.Zero, 0.3f, h, 5, Crystal, CrystalTip);
            glow.Xf = local * xf;
            glow.Octahedron(new(0, h * 0.35f, 0), new(0.12f, h * 0.3f, 0.12f), new Color(120, 10, 10));
        }
        lit.Xf = glow.Xf = Matrix.Identity;
    }

    static void FlamePillar(MeshBuilder lit, MeshBuilder glow, Matrix xf)
    {
        lit.Xf = xf;
        lit.Box(new(-0.5f, 0, -0.5f), new(0.5f, 0.4f, 0.5f), Stone, StoneTop);
        lit.Box(new(-0.35f, 0.4f, -0.35f), new(0.35f, 2.6f, 0.35f), Stone, StoneTop);
        lit.Box(new(-0.5f, 2.6f, -0.5f), new(0.5f, 2.9f, 0.5f), Stone, StoneTop);
        glow.Xf = xf;
        glow.Cone(new(0, 2.9f, 0), 0.38f, 1.0f, 5, GlowFire, GlowYellow);
        glow.Cone(new(0, 2.9f, 0), 0.2f, 1.5f, 4, new Color(200, 60, 10), GlowFire);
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

    void BuildGate(MeshBuilder lit, MeshBuilder glow, Vector2 at)
    {
        float y = TerrainFn.Height(at.X, at.Y) - 0.2f;
        Matrix xf = Matrix.CreateTranslation(at.X, y, at.Y);
        lit.Xf = xf;
        lit.Box(new(-6.2f, 0, -1.6f), new(-3.2f, 10f, 1.6f), Stone, StoneTop);
        lit.Box(new(3.2f, 0, -1.6f), new(6.2f, 10f, 1.6f), Stone, StoneTop);
        lit.Box(new(-7f, 10f, -1.9f), new(7f, 12f, 1.9f), Stone, StoneTop);
        lit.Box(new(-3.2f, 0, -0.4f), new(3.2f, 9f, 0.4f), Door);
        for (int i = -3; i <= 3; i++)
            lit.Cone(new(i * 2f, 12f, 0), 0.6f, 2.2f + (3 - Math.Abs(i)) * 0.5f, 5, Bone, BoneTip);
        lit.Ellipsoid(new(0, 11.2f, 1.9f), new(1.1f, 1f, 0.6f), 6, 4, Bone, new Color(150, 140, 120)); // skull keystone
        glow.Xf = xf;
        glow.Box(new(-0.55f, 11.1f, 2.35f), new(-0.15f, 11.5f, 2.55f), GlowRed);
        glow.Box(new(0.15f, 11.1f, 2.35f), new(0.55f, 11.5f, 2.55f), GlowRed);
        // Pentagram on the door
        var c = new Vector3(0, 4.6f, 0.45f);
        Span<Vector3> pts = stackalloc Vector3[5];
        for (int i = 0; i < 5; i++)
        {
            float a = -MathHelper.PiOver2 + i * MathHelper.TwoPi / 5f; // point-down (demonic) star
            pts[i] = c + new Vector3(MathF.Cos(a) * 2.4f, MathF.Sin(a) * 2.4f, 0);
        }
        for (int i = 0; i < 5; i++) glow.Beam(pts[i], pts[(i + 2) % 5], 0.09f, GlowRed);
        for (int i = 0; i < 16; i++)
        {
            float a0 = i * MathHelper.TwoPi / 16f, a1 = (i + 1) * MathHelper.TwoPi / 16f;
            glow.Beam(c + new Vector3(MathF.Cos(a0) * 2.7f, MathF.Sin(a0) * 2.7f, 0), c + new Vector3(MathF.Cos(a1) * 2.7f, MathF.Sin(a1) * 2.7f, 0), 0.07f, GlowRed);
        }
        lit.Xf = glow.Xf = Matrix.Identity;
        FlamePillar(lit, glow, Matrix.CreateTranslation(at.X - 9f, TerrainFn.Height(at.X - 9f, at.Y + 3f) - 0.1f, at.Y + 3f));
        FlamePillar(lit, glow, Matrix.CreateTranslation(at.X + 9f, TerrainFn.Height(at.X + 9f, at.Y + 3f) - 0.1f, at.Y + 3f));

        AddCol(at.X - 4.7f, at.Y, 1.9f);
        AddCol(at.X + 4.7f, at.Y, 1.9f);
        for (int i = -2; i <= 2; i++) AddCol(at.X + i * 1.3f, at.Y, 0.8f);
        AddCol(at.X - 9f, at.Y + 3f, 0.75f);
        AddCol(at.X + 9f, at.Y + 3f, 0.75f);
    }
}
