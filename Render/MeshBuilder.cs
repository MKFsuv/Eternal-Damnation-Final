using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

/// <summary>An immutable triangle list kept on the CPU (so it can be batched/transformed each frame).</summary>
public sealed class CpuMesh
{
    public readonly VertexPositionColorNormal[] V;
    public CpuMesh(VertexPositionColorNormal[] v) { V = v; }
}

/// <summary>
/// Builds low-poly, vertex-coloured triangle lists in code. Every primitive is emitted through <see cref="Xf"/>,
/// so parts can be positioned/rotated while building. Normals are forced to face an "outward" hint so lighting is
/// correct regardless of winding (we render with culling off).
/// </summary>
public sealed class MeshBuilder
{
    readonly List<VertexPositionColorNormal> _v = new(4096);
    public Matrix Xf = Matrix.Identity;

    public int Count => _v.Count;

    public CpuMesh Build()
    {
        var m = new CpuMesh(_v.ToArray());
        _v.Clear();
        Xf = Matrix.Identity;
        return m;
    }

    public void Tri(Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc, Vector3 outward)
    {
        a = Vector3.Transform(a, Xf);
        b = Vector3.Transform(b, Xf);
        c = Vector3.Transform(c, Xf);
        Vector3 hint = Vector3.TransformNormal(outward, Xf);
        Vector3 n = Vector3.Cross(b - a, c - a);
        if (n.LengthSquared() < 1e-12f) n = hint;
        if (n.LengthSquared() < 1e-12f) n = Vector3.UnitY;
        n.Normalize();
        if (Vector3.Dot(n, hint) < 0f) n = -n;
        _v.Add(new VertexPositionColorNormal(a, ca, n));
        _v.Add(new VertexPositionColorNormal(b, cb, n));
        _v.Add(new VertexPositionColorNormal(c, cc, n));
    }

    public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col, Vector3 outward) => Tri(a, b, c, col, col, col, outward);

    public void TriSmooth(Vector3 a, Vector3 na, Color ca, Vector3 b, Vector3 nb, Color cb, Vector3 c, Vector3 nc, Color cc)
    {
        _v.Add(new VertexPositionColorNormal(Vector3.Transform(a, Xf), ca, SafeNorm(Vector3.TransformNormal(na, Xf))));
        _v.Add(new VertexPositionColorNormal(Vector3.Transform(b, Xf), cb, SafeNorm(Vector3.TransformNormal(nb, Xf))));
        _v.Add(new VertexPositionColorNormal(Vector3.Transform(c, Xf), cc, SafeNorm(Vector3.TransformNormal(nc, Xf))));
    }

    static Vector3 SafeNorm(Vector3 v) => v.LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(v);

    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col, Vector3 outward)
    {
        Tri(a, b, c, col, outward);
        Tri(a, c, d, col, outward);
    }

    public void Box(Vector3 min, Vector3 max, Color side, Color? top = null, Color? bottom = null)
    {
        Color t = top ?? side, bo = bottom ?? side;
        float x0 = min.X, y0 = min.Y, z0 = min.Z, x1 = max.X, y1 = max.Y, z1 = max.Z;
        Quad(new(x0, y1, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y1, z1), t, Vector3.UnitY);
        Quad(new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), new(x0, y0, z1), bo, -Vector3.UnitY);
        Quad(new(x1, y0, z0), new(x1, y1, z0), new(x1, y1, z1), new(x1, y0, z1), side, Vector3.UnitX);
        Quad(new(x0, y0, z0), new(x0, y1, z0), new(x0, y1, z1), new(x0, y0, z1), side, -Vector3.UnitX);
        Quad(new(x0, y0, z1), new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1), side, Vector3.UnitZ);
        Quad(new(x0, y0, z0), new(x1, y0, z0), new(x1, y1, z0), new(x0, y1, z0), side, -Vector3.UnitZ);
    }

    /// <summary>A square-section bar from a to b (limbs, claws, branches, girders).</summary>
    public void Beam(Vector3 a, Vector3 b, float halfW, Color col, Color? colB = null)
    {
        Color cb = colB ?? col;
        Vector3 f = b - a;
        float len = f.Length();
        if (len < 1e-5f) return;
        f /= len;
        Vector3 up = MathF.Abs(f.Y) > 0.95f ? Vector3.UnitX : Vector3.UnitY;
        Vector3 r = Vector3.Normalize(Vector3.Cross(f, up));
        Vector3 u = Vector3.Cross(r, f);
        r *= halfW; u *= halfW;
        Vector3 a0 = a - r - u, a1 = a + r - u, a2 = a + r + u, a3 = a - r + u;
        Vector3 b0 = b - r - u, b1 = b + r - u, b2 = b + r + u, b3 = b - r + u;
        Side(a0, a1, b1, b0, col, cb, -u);
        Side(a1, a2, b2, b1, col, cb, r);
        Side(a2, a3, b3, b2, col, cb, u);
        Side(a3, a0, b0, b3, col, cb, -r);
        Quad(a0, a1, a2, a3, col, -f);
        Quad(b0, b1, b2, b3, cb, f);
    }

    void Side(Vector3 a0, Vector3 a1, Vector3 b1, Vector3 b0, Color ca, Color cb, Vector3 outward)
    {
        Tri(a0, a1, b1, ca, ca, cb, outward);
        Tri(a0, b1, b0, ca, cb, cb, outward);
    }

    static Vector3 Dir(float phi, float th) =>
        new(MathF.Sin(phi) * MathF.Cos(th), MathF.Cos(phi), MathF.Sin(phi) * MathF.Sin(th));

    /// <summary>Smooth-shaded (Gouraud) low-poly ellipsoid or dome. Colour blends bottom→top.</summary>
    public void Ellipsoid(Vector3 c, Vector3 rad, int slices, int stacks, Color top, Color bottom, bool hemisphere = false)
    {
        float phiMax = hemisphere ? MathHelper.PiOver2 : MathHelper.Pi;
        for (int i = 0; i < stacks; i++)
        {
            float p0 = phiMax * i / stacks, p1 = phiMax * (i + 1) / stacks;
            for (int j = 0; j < slices; j++)
            {
                float t0 = MathHelper.TwoPi * j / slices, t1 = MathHelper.TwoPi * (j + 1) / slices;
                Vector3 n00 = Dir(p0, t0), n01 = Dir(p0, t1), n10 = Dir(p1, t0), n11 = Dir(p1, t1);
                Vector3 v00 = c + n00 * rad, v01 = c + n01 * rad, v10 = c + n10 * rad, v11 = c + n11 * rad;
                Color c00 = Grad(bottom, top, n00.Y), c01 = Grad(bottom, top, n01.Y), c10 = Grad(bottom, top, n10.Y), c11 = Grad(bottom, top, n11.Y);
                if (i > 0) TriSmooth(v00, n00, c00, v10, n10, c10, v11, n11, c11);
                else TriSmooth(v00, n00, c00, v10, n10, c10, v11, n11, c11);
                TriSmooth(v00, n00, c00, v11, n11, c11, v01, n01, c01);
            }
        }
        if (hemisphere)
        {
            for (int j = 0; j < slices; j++)
            {
                float t0 = MathHelper.TwoPi * j / slices, t1 = MathHelper.TwoPi * (j + 1) / slices;
                Tri(c, c + Dir(MathHelper.PiOver2, t0) * rad, c + Dir(MathHelper.PiOver2, t1) * rad, bottom, -Vector3.UnitY);
            }
        }
    }

    static Color Grad(Color bottom, Color top, float y) => Color.Lerp(bottom, top, MathHelper.Clamp((y + 1f) * 0.5f, 0f, 1f));

    public void Cone(Vector3 baseC, float r, float h, int slices, Color baseCol, Color tipCol)
    {
        Vector3 apex = baseC + new Vector3(0, h, 0);
        for (int j = 0; j < slices; j++)
        {
            float t0 = MathHelper.TwoPi * j / slices, t1 = MathHelper.TwoPi * (j + 1) / slices;
            Vector3 b0 = baseC + new Vector3(MathF.Cos(t0) * r, 0, MathF.Sin(t0) * r);
            Vector3 b1 = baseC + new Vector3(MathF.Cos(t1) * r, 0, MathF.Sin(t1) * r);
            Vector3 outward = (b0 + b1) * 0.5f - baseC;
            outward.Y = r * 0.5f;
            Tri(apex, b0, b1, tipCol, baseCol, baseCol, outward);
            Tri(baseC, b0, b1, baseCol, -Vector3.UnitY);
        }
    }

    public void Cylinder(Vector3 baseC, float r, float h, int slices, Color col, Color? topCol = null)
    {
        Color tc = topCol ?? col;
        Vector3 top = baseC + new Vector3(0, h, 0);
        for (int j = 0; j < slices; j++)
        {
            float t0 = MathHelper.TwoPi * j / slices, t1 = MathHelper.TwoPi * (j + 1) / slices;
            Vector3 o0 = new(MathF.Cos(t0) * r, 0, MathF.Sin(t0) * r);
            Vector3 o1 = new(MathF.Cos(t1) * r, 0, MathF.Sin(t1) * r);
            Vector3 outward = (o0 + o1) * 0.5f;
            Quad(baseC + o0, baseC + o1, top + o1, top + o0, col, outward);
            Tri(top, top + o0, top + o1, tc, Vector3.UnitY);
            Tri(baseC, baseC + o0, baseC + o1, col, -Vector3.UnitY);
        }
    }

    /// <summary>Double pyramid, used for sparks, flashes and crystals.</summary>
    public void Octahedron(Vector3 c, Vector3 rad, Color col)
    {
        Vector3 top = c + new Vector3(0, rad.Y, 0), bot = c - new Vector3(0, rad.Y, 0);
        Vector3[] ring =
        {
            c + new Vector3(rad.X, 0, 0), c + new Vector3(0, 0, rad.Z),
            c - new Vector3(rad.X, 0, 0), c - new Vector3(0, 0, rad.Z),
        };
        for (int i = 0; i < 4; i++)
        {
            Vector3 a = ring[i], b = ring[(i + 1) % 4];
            Vector3 mid = (a + b) * 0.5f - c;
            Tri(top, a, b, col, mid + Vector3.UnitY * 0.1f);
            Tri(bot, a, b, col, mid - Vector3.UnitY * 0.1f);
        }
    }
}
