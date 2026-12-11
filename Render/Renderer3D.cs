using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Eternal_Damnation_Final;

/// <summary>
/// N64-style forward renderer built only on BasicEffect (no custom shaders → nothing to compile per platform):
/// vertex colours + per-vertex (Gouraud) lighting + linear distance fog that matches the infernal sky horizon.
/// </summary>
public sealed class Renderer3D
{
    public static readonly Color FogColor = new(92, 20, 12);
    public const float FogStart = 22f, FogEnd = 74f;

    readonly GraphicsDevice _gd;
    public readonly BasicEffect Fx;
    public readonly DynamicBatch Lit, Glow;
    readonly VertexBuffer _sky;
    readonly int _skyTris;
    Vector3 _camPos;

    public Renderer3D(GraphicsDevice gd)
    {
        _gd = gd;
        Fx = new BasicEffect(gd)
        {
            VertexColorEnabled = true,
            TextureEnabled = false,
            LightingEnabled = true,
            PreferPerPixelLighting = false, // Gouraud, like the N64
            AmbientLightColor = new Vector3(0.40f, 0.27f, 0.26f),
            DiffuseColor = Vector3.One,
            SpecularColor = Vector3.Zero,
            EmissiveColor = Vector3.Zero,
            FogEnabled = true,
            FogColor = FogColor.ToVector3(),
            FogStart = FogStart,
            FogEnd = FogEnd,
        };
        Fx.DirectionalLight0.Enabled = true;
        Fx.DirectionalLight0.Direction = Vector3.Normalize(new Vector3(-0.35f, -1f, -0.45f));
        Fx.DirectionalLight0.DiffuseColor = new Vector3(1.0f, 0.74f, 0.58f);
        Fx.DirectionalLight0.SpecularColor = Vector3.Zero;
        // Red under-glow, as if lit by lava.
        Fx.DirectionalLight1.Enabled = true;
        Fx.DirectionalLight1.Direction = Vector3.Normalize(new Vector3(0.4f, 0.6f, 0.5f));
        Fx.DirectionalLight1.DiffuseColor = new Vector3(0.38f, 0.08f, 0.03f);
        Fx.DirectionalLight1.SpecularColor = Vector3.Zero;
        Fx.DirectionalLight2.Enabled = false;

        Lit = new DynamicBatch(gd, 300_000);
        Glow = new DynamicBatch(gd, 180_000);

        var verts = BuildSky();
        _sky = new VertexBuffer(gd, VertexPositionColorNormal.Declaration, verts.Length, BufferUsage.WriteOnly);
        _sky.SetData(verts);
        _skyTris = verts.Length / 3;
    }

    static VertexPositionColorNormal[] BuildSky()
    {
        var b = new MeshBuilder();
        const int slices = 16, stacks = 10;
        const float r = 450f;
        for (int i = 0; i < stacks; i++)
        {
            float p0 = MathHelper.Pi * i / stacks, p1 = MathHelper.Pi * (i + 1) / stacks;
            for (int j = 0; j < slices; j++)
            {
                float t0 = MathHelper.TwoPi * j / slices, t1 = MathHelper.TwoPi * (j + 1) / slices;
                Vector3 d00 = D(p0, t0), d01 = D(p0, t1), d10 = D(p1, t0), d11 = D(p1, t1);
                b.TriSmooth(d00 * r, -d00, SkyCol(d00.Y), d10 * r, -d10, SkyCol(d10.Y), d11 * r, -d11, SkyCol(d11.Y));
                b.TriSmooth(d00 * r, -d00, SkyCol(d00.Y), d11 * r, -d11, SkyCol(d11.Y), d01 * r, -d01, SkyCol(d01.Y));
            }
        }
        return b.Build().V;

        static Vector3 D(float phi, float th) => new(MathF.Sin(phi) * MathF.Cos(th), MathF.Cos(phi), MathF.Sin(phi) * MathF.Sin(th));
    }

    /// <summary>Infernal sky gradient: fog-matched horizon → blood red → near-black zenith.</summary>
    static Color SkyCol(float y)
    {
        if (y <= 0.02f) return FogColor;
        if (y < 0.3f) return Color.Lerp(FogColor, new Color(55, 8, 6), (y - 0.02f) / 0.28f);
        return Color.Lerp(new Color(55, 8, 6), new Color(14, 2, 4), MathHelper.Clamp((y - 0.3f) / 0.7f, 0f, 1f));
    }

    public void Begin(Matrix view, Matrix projection, Vector3 camPos)
    {
        Fx.View = view;
        Fx.Projection = projection;
        _camPos = camPos;
        _gd.RasterizerState = RasterizerState.CullNone;
        _gd.SamplerStates[0] = SamplerState.LinearClamp;
        Lit.Clear();
        Glow.Clear();
    }

    public void DrawSky()
    {
        _gd.DepthStencilState = DepthStencilState.None;
        _gd.BlendState = BlendState.Opaque;
        Fx.LightingEnabled = false;
        Fx.FogEnabled = false;
        Fx.World = Matrix.CreateTranslation(_camPos);
        _gd.SetVertexBuffer(_sky);
        Fx.CurrentTechnique.Passes[0].Apply();
        _gd.DrawPrimitives(PrimitiveType.TriangleList, 0, _skyTris);
    }

    public void SetLit()
    {
        _gd.DepthStencilState = DepthStencilState.Default;
        _gd.BlendState = BlendState.Opaque;
        Fx.LightingEnabled = true;
        Fx.FogEnabled = true;
        Fx.FogColor = FogColor.ToVector3();
        Fx.World = Matrix.Identity;
    }

    /// <summary>Unlit, additive, depth-tested but not depth-writing: eyes, muzzle flashes, sparks, embers.</summary>
    public void SetGlow()
    {
        _gd.DepthStencilState = DepthStencilState.DepthRead;
        _gd.BlendState = BlendState.Additive;
        Fx.LightingEnabled = false;
        Fx.FogEnabled = true;
        Fx.FogColor = Vector3.Zero; // additive glow fogs toward black = fades out with distance, so it never shows through fog
        Fx.World = Matrix.Identity;
    }

    public void Draw(VertexBuffer vb, int tris)
    {
        if (vb == null || tris == 0) return;
        _gd.SetVertexBuffer(vb);
        Fx.CurrentTechnique.Passes[0].Apply();
        _gd.DrawPrimitives(PrimitiveType.TriangleList, 0, tris);
    }

    public void Draw(VertexBuffer vb, IndexBuffer ib, int tris)
    {
        _gd.SetVertexBuffer(vb);
        _gd.Indices = ib;
        Fx.CurrentTechnique.Passes[0].Apply();
        _gd.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, tris);
    }

    public void FlushLit() => Lit.Flush(_gd, Fx);
    public void FlushGlow() => Glow.Flush(_gd, Fx);
}
