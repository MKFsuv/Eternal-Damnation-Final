using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Eternal_Damnation_Final;

/// <summary>
/// CPU-side batcher: transforms many small meshes into one preallocated array and submits them in ONE draw call.
/// No allocations per frame. Step-1 stand-in for GPU instancing (planned for the horde stress-test step).
/// </summary>
public sealed class DynamicBatch
{
    readonly VertexPositionColorNormal[] _v;
    readonly DynamicVertexBuffer _vb;
    int _n;

    public int Count => _n;
    public int Capacity => _v.Length;

    public DynamicBatch(GraphicsDevice gd, int capacity)
    {
        _v = new VertexPositionColorNormal[capacity];
        _vb = new DynamicVertexBuffer(gd, VertexPositionColorNormal.Declaration, capacity, BufferUsage.WriteOnly);
    }

    public void Clear() => _n = 0;

    /// <param name="tint">Multiplied with vertex colour.</param>
    /// <param name="flash">0..1 lerp toward white (hit flash).</param>
    public void Add(CpuMesh mesh, ref Matrix world, Color tint, float flash = 0f)
    {
        var src = mesh.V;
        int c = src.Length;
        if (_n + c > _v.Length) return;
        bool plain = tint.PackedValue == 0xFFFFFFFF && flash <= 0f;
        float tr = tint.R / 255f, tg = tint.G / 255f, tb = tint.B / 255f;
        for (int i = 0; i < c; i++)
        {
            ref var s = ref src[i];
            ref var d = ref _v[_n + i];
            Vector3.Transform(ref s.Position, ref world, out d.Position);
            Vector3.TransformNormal(ref s.Normal, ref world, out d.Normal);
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
        _n += c;
    }

    public void AddTri(Vector3 a, Vector3 b, Vector3 c, Color col, Vector3 normal)
    {
        if (_n + 3 > _v.Length) return;
        _v[_n++] = new VertexPositionColorNormal(a, col, normal);
        _v[_n++] = new VertexPositionColorNormal(b, col, normal);
        _v[_n++] = new VertexPositionColorNormal(c, col, normal);
    }

    public void Flush(GraphicsDevice gd, BasicEffect fx)
    {
        if (_n < 3) return;
        _vb.SetData(_v, 0, _n, SetDataOptions.Discard);
        gd.SetVertexBuffer(_vb);
        fx.CurrentTechnique.Passes[0].Apply();
        gd.DrawPrimitives(PrimitiveType.TriangleList, 0, _n / 3);
    }
}
