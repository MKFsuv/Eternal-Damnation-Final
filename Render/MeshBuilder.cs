using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

/// <summary>
/// An immutable triangle list kept on the CPU (so it can be batched/transformed each frame).
/// Vertices are grouped by material: material m occupies V[Start[m] .. Start[m] + Count[m]).
/// </summary>
public sealed class CpuMesh
{
    public readonly VertexPositionColorNormal[] V;
    public readonly int[] Start, Count;
    public CpuMesh(VertexPositionColorNormal[] v, int[] start, int[] count) { V = v; Start = start; Count = count; }
}

/// <summary>
/// Builds low-poly, vertex-coloured triangle lists in code. Every primitive is emitted through <see cref="Xf"/>,
/// so parts can be positioned/rotated while building. Normals are forced to face an "outward" hint so lighting is
/// correct regardless of winding (we render with culling off).
/// Texturing: each triangle gets the current <see cref="Mat"/> (or <see cref="Auto"/>(colour) if set) and box-projected
/// UVs from its mesh-space position, so every primitive is textured without hand-made UVs.
/// </summary>
public sealed class MeshBuilder
{
    readonly List<VertexPositionColorNormal>[] _v = new List<VertexPositionColorNormal>[Eternal_Damnation_Final.Mat.Count];
    public Matrix Xf = Matrix.Identity;
    /// <summary>Material for following triangles (ignored while <see cref="Auto"/> is set).</summary>
    public byte Mat = Eternal_Damnation_Final.Mat.None;
    /// <summary>Optional colour → material mapping (lets a whole palette-coloured model texture itself).</summary>
    public Func<Color, byte> Auto;
    /// <summary>Multiplies the material's tile size (small models use &lt; 1 so detail is to scale).</summary>
    public float TileScale = 1f;

    public MeshBuilder()
    {
        for (int i = 0; i < _v.Length; i++) _v[i] = new List<VertexPositionColorNormal>(i == 0 ? 4096 : 256);
    }

    public int Count
    {
        get { int n = 0; foreach (var l in _v) n += l.Count; return n; }
    }

    public CpuMesh Build()
    {
        int total = Count;
        var v = new VertexPositionColorNormal[total];
        var start = new int[Eternal_Damnation_Final.Mat.Count];
        var count = new int[Eternal_Damnation_Final.Mat.Count];
        int o = 0;
        for (int m = 0; m < _v.Length; m++)
        {
            start[m] = o;
            count[m] = _v[m].Count;
            _v[m].CopyTo(v, o);
            o += _v[m].Count;
            _v[m].Clear();
        }
        Xf = Matrix.Identity; // material settings (Mat / Auto / TileScale) carry over to the next mesh
        return new CpuMesh(v, start, count);
    }

    /// <summary>Appends a triangle with box-projected UVs (projection axis = the face normal's dominant axis).</summary>
    void Emit(Vector3 a, Vector3 na, Color ca, Vector3 b, Vector3 nb, Color cb, Vector3 c, Vector3 nc, Color cc, Vector3 face)
    {
        byte m = Auto != null ? Auto(ca) : Mat;
        float inv = 1f / (Eternal_Damnation_Final.Mat.Tile[m] * TileScale);
        float ax = MathF.Abs(face.X), ay = MathF.Abs(face.Y), az = MathF.Abs(face.Z);
        int axis = ay >= ax && ay >= az ? 1 : (ax >= az ? 0 : 2);
        var list = _v[m];
        list.Add(new VertexPositionColorNormal(a, ca, na, Uv(a, axis, inv)));
        list.Add(new VertexPositionColorNormal(b, cb, nb, Uv(b, axis, inv)));
        list.Add(new VertexPositionColorNormal(c, cc, nc, Uv(c, axis, inv)));
    }

    static Vector2 Uv(Vector3 p, int axis, float inv) => axis switch
    {
        1 => new Vector2(p.X, p.Z) * inv,
        0 => new Vector2(p.Z, -p.Y) * inv,
        _ => new Vector2(p.X, -p.Y) * inv,
    };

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
        Emit(a, n, ca, b, n, cb, c, n, cc, n);
    }

    public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col, Vector3 outward) => Tri(a, b, c, col, col, col, outward);

    public void TriSmooth(Vector3 a, Vector3 na, Color ca, Vector3 b, Vector3 nb, Color cb, Vector3 c, Vector3 nc, Color cc)
    {
        a = Vector3.Transform(a, Xf); b = Vector3.Transform(b, Xf); c = Vector3.Transform(c, Xf);
        na = SafeNorm(Vector3.TransformNormal(na, Xf)); nb = SafeNorm(Vector3.TransformNormal(nb, Xf)); nc = SafeNorm(Vector3.TransformNormal(nc, Xf));
        Vector3 face = Vector3.Cross(b - a, c - a);
        if (face.LengthSquared() < 1e-12f) face = na + nb + nc;
        Emit(a, na, ca, b, nb, cb, c, nc, cc, face);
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
        if (Round > 0f) { RoundBox(min, max, Round, side, t, bo, null); return; }
        float x0 = min.X, y0 = min.Y, z0 = min.Z, x1 = max.X, y1 = max.Y, z1 = max.Z;
        Quad(new(x0, y1, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y1, z1), t, Vector3.UnitY);
        Quad(new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), new(x0, y0, z1), bo, -Vector3.UnitY);
        Quad(new(x1, y0, z0), new(x1, y1, z0), new(x1, y1, z1), new(x1, y0, z1), side, Vector3.UnitX);
        Quad(new(x0, y0, z0), new(x0, y1, z0), new(x0, y1, z1), new(x0, y0, z1), side, -Vector3.UnitX);
        Quad(new(x0, y0, z1), new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1), side, Vector3.UnitZ);
        Quad(new(x0, y0, z0), new(x1, y0, z0), new(x1, y1, z0), new(x0, y1, z0), side, -Vector3.UnitZ);
    }

    static float Axis(Vector3 v, int a) => a == 0 ? v.X : a == 1 ? v.Y : v.Z;
    static void SetAxis(ref Vector3 v, int a, float x) { if (a == 0) v.X = x; else if (a == 1) v.Y = x; else v.Z = x; }

    /// <summary>
    /// Box with rounded edges and corners: each face is a 3×3 grid whose border rows are pushed onto a quarter-round
    /// of the given radius (two smooth-shaded segments per edge, ~108 triangles). Radius is capped to 30% of the
    /// smallest side. sideTop (optional) blends the side faces from <paramref name="side"/> at the bottom to it at the top.
    /// </summary>
    public void RoundBox(Vector3 min, Vector3 max, float radius, Color side, Color top, Color bottom, Color? sideTop)
    {
        Vector3 c = (min + max) * 0.5f, h = (max - min) * 0.5f;
        float r = MathF.Min(radius, 0.6f * MathF.Min(h.X, MathF.Min(h.Y, h.Z)));
        Vector3 inner = h - new Vector3(r);
        Span<float> vu = stackalloc float[4], vv = stackalloc float[4];
        Span<Vector3> p = stackalloc Vector3[16], n = stackalloc Vector3[16];
        Span<Color> col = stackalloc Color[16];
        for (int a = 0; a < 3; a++)
        for (int s = -1; s <= 1; s += 2)
        {
            int ua = (a + 1) % 3, va = (a + 2) % 3;
            float hu = Axis(h, ua), hv = Axis(h, va);
            vu[0] = -hu; vu[1] = -hu + r; vu[2] = hu - r; vu[3] = hu;
            vv[0] = -hv; vv[1] = -hv + r; vv[2] = hv - r; vv[3] = hv;
            for (int j = 0; j < 4; j++)
            for (int i = 0; i < 4; i++)
            {
                Vector3 q = Vector3.Zero;
                SetAxis(ref q, a, s * Axis(h, a));
                SetAxis(ref q, ua, vu[i]);
                SetAxis(ref q, va, vv[j]);
                Vector3 k = Vector3.Clamp(q, -inner, inner), d = q - k;
                Vector3 nn = d.LengthSquared() > 1e-12f ? Vector3.Normalize(d) : Vector3.Zero;
                if (nn == Vector3.Zero) SetAxis(ref nn, a, s);
                int idx = j * 4 + i;
                p[idx] = c + k + nn * r;
                n[idx] = nn;
                if (a == 1) col[idx] = s > 0 ? top : bottom;
                else col[idx] = sideTop.HasValue ? Color.Lerp(side, sideTop.Value, MathHelper.Clamp((p[idx].Y - min.Y) / (max.Y - min.Y), 0f, 1f)) : side;
            }
            for (int j = 0; j < 3; j++)
            for (int i = 0; i < 3; i++)
            {
                int i00 = j * 4 + i, i10 = i00 + 1, i01 = i00 + 4, i11 = i00 + 5;
                TriSmooth(p[i00], n[i00], col[i00], p[i10], n[i10], col[i10], p[i11], n[i11], col[i11]);
                TriSmooth(p[i00], n[i00], col[i00], p[i11], n[i11], col[i11], p[i01], n[i01], col[i01]);
            }
        }
    }

    /// <summary>Max edge radius for <see cref="Box"/> (0 = sharp). Carries over between meshes like Mat.</summary>
    public float Round;
    /// <summary>Sides for <see cref="Beam"/>: 4 = square bar (cheap), 6+ = round smooth-shaded tube.</summary>
    public int BeamSides = 4;

    /// <summary>A bar from a to b (limbs, claws, branches, girders, pipes): square, or a round tube if BeamSides &gt; 4.</summary>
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
        if (BeamSides > 4)
        {
            int ns = BeamSides;
            float rad = halfW * 1.12f; // same visual mass as the square bar
            for (int k = 0; k < ns; k++)
            {
                float t0 = MathHelper.TwoPi * k / ns, t1 = MathHelper.TwoPi * (k + 1) / ns;
                Vector3 d0 = r * MathF.Cos(t0) + u * MathF.Sin(t0), d1 = r * MathF.Cos(t1) + u * MathF.Sin(t1);
                Vector3 pa0 = a + d0 * rad, pa1 = a + d1 * rad, pb0 = b + d0 * rad, pb1 = b + d1 * rad;
                TriSmooth(pa0, d0, col, pa1, d1, col, pb1, d1, cb);
                TriSmooth(pa0, d0, col, pb1, d1, cb, pb0, d0, cb);
                Tri(a, pa0, pa1, col, -f);
                Tri(b, pb0, pb1, cb, f);
            }
            return;
        }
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
