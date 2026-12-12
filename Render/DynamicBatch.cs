using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Eternal_Damnation_Final;

/// <summary>
/// CPU-side batcher: transforms many small meshes into preallocated arrays and submits them in one draw call per
/// material (each material has its own texture). Arrays/buffers only grow during warm-up, so steady-state frames
/// allocate nothing. Stand-in for GPU instancing (planned for the horde stress-test step).
/// A batch built with <c>materials: 1</c> (the glow pass) puts every material into slot 0 and draws untextured.
/// </summary>
public sealed class DynamicBatch
{
    readonly GraphicsDevice _gd;
    readonly VertexPositionColorNormal[][] _v;
    readonly DynamicVertexBuffer[] _vb;
    readonly int[] _n;
    readonly int _cap;

    public int Count { get { int s = 0; foreach (int n in _n) s += n; return s; } }

    /// <param name="capacity">Hard cap on vertices per material (overflow is dropped, like before).</param>
    public DynamicBatch(GraphicsDevice gd, int capacity, int materials)
    {
        _gd = gd;
        _cap = capacity;
        _v = new VertexPositionColorNormal[materials][];
        _vb = new DynamicVertexBuffer[materials];
        _n = new int[materials];
        for (int i = 0; i < materials; i++) _v[i] = new VertexPositionColorNormal[materials == 1 ? capacity : 8192];
    }

    public void Clear() => Array.Clear(_n);

    bool Reserve(int m, int extra)
    {
        int need = _n[m] + extra;
        if (need <= _v[m].Length) return true;
        if (need > _cap) return false;
        int size = _v[m].Length;
        while (size < need) size *= 2;
        Array.Resize(ref _v[m], Math.Min(size, _cap));
        return true;
    }

    /// <param name="tint">Multiplied with vertex colour.</param>
    /// <param name="flash">0..1 lerp toward white (hit flash).</param>
    public void Add(CpuMesh mesh, ref Matrix world, Color tint, float flash = 0f)
    {
        bool plain = tint.PackedValue == 0xFFFFFFFF && flash <= 0f;
        float tr = tint.R / 255f, tg = tint.G / 255f, tb = tint.B / 255f;
        var src = mesh.V;
        for (int mat = 0; mat < Mat.Count; mat++)
        {
            int c = mesh.Count[mat];
            if (c == 0) continue;
            int slot = _v.Length == 1 ? 0 : mat;
            if (!Reserve(slot, c)) continue;
            var dst = _v[slot];
            int o = _n[slot], s0 = mesh.Start[mat];
            for (int i = 0; i < c; i++)
            {
                ref var s = ref src[s0 + i];
                ref var d = ref dst[o + i];
                Vector3.Transform(ref s.Position, ref world, out d.Position);
                Vector3.TransformNormal(ref s.Normal, ref world, out d.Normal);
                d.Uv = s.Uv;
                if (plain)
                {
                    d.Color = s.Color;
                }
                else
                {
                    float r = s.Color.R * tr, g = s.Color.G * tg, b = s.Color.B * tb;
                    if (flash > 0f)
                    {
                        r += (255f - r) * flash;
                        g += (255f - g) * flash;
                        b += (255f - b) * flash;
                    }
                    d.Color = new Color((int)r, (int)g, (int)b, 255);
                }
            }
            _n[slot] += c;
        }
    }

    public void AddTri(Vector3 a, Vector3 b, Vector3 c, Color col, Vector3 normal)
    {
        if (!Reserve(0, 3)) return;
        var v = _v[0];
        v[_n[0]++] = new VertexPositionColorNormal(a, col, normal);
        v[_n[0]++] = new VertexPositionColorNormal(b, col, normal);
        v[_n[0]++] = new VertexPositionColorNormal(c, col, normal);
    }

    /// <param name="textures">One texture per material, or null for an untextured pass.</param>
    public void Flush(BasicEffect fx, Texture2D[] textures)
    {
        for (int m = 0; m < _v.Length; m++)
        {
            int n = _n[m];
            if (n < 3) continue;
            if (_vb[m] == null || _vb[m].VertexCount < n)
            {
                _vb[m]?.Dispose();
                _vb[m] = new DynamicVertexBuffer(_gd, VertexPositionColorNormal.Declaration, _v[m].Length, BufferUsage.WriteOnly);
            }
            _vb[m].SetData(_v[m], 0, n, SetDataOptions.Discard);
            _gd.SetVertexBuffer(_vb[m]);
            if (textures != null) fx.Texture = textures[m];
            fx.CurrentTechnique.Passes[0].Apply();
            _gd.DrawPrimitives(PrimitiveType.TriangleList, 0, n / 3);
        }
    }
}
