using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Eternal_Damnation_Final;

/// <summary>
/// Forward renderer built only on BasicEffect (no custom shaders → nothing to compile per platform):
/// vertex colours × procedural material textures (one draw per material), per-pixel lighting, and linear
/// distance fog that matches the dusk sky horizon.
/// </summary>
public sealed class Renderer3D
{
    // Dusk palette: dusty-rose horizon/fog, plum mid-sky, deep indigo zenith. Warm key light + cool ambient
    // keeps the infernal mood without washing the whole frame in saturated red.
    public static readonly Color FogColor = new(128, 92, 96);
    static readonly Color SkyMid = new(88, 56, 80), SkyTop = new(34, 30, 62);
    public const float FogStart = 28f, FogEnd = 74f;

    readonly GraphicsDevice _gd;
    public readonly BasicEffect Fx;
    public readonly DynamicBatch Lit, Glow;
    /// <summary>Procedural material textures, indexed by <see cref="Mat"/>.</summary>
    public readonly Texture2D[] Tex;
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
            PreferPerPixelLighting = true, // smooth per-pixel lighting to go with the detail textures
            AmbientLightColor = new Vector3(0.44f, 0.42f, 0.50f), // cool shadows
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
        Fx.DirectionalLight0.DiffuseColor = new Vector3(1.0f, 0.9f, 0.76f); // warm, but not orange
        Fx.DirectionalLight0.SpecularColor = Vector3.Zero;
        // Soft ember under-glow, as if lit by distant lava.
        Fx.DirectionalLight1.Enabled = true;
        Fx.DirectionalLight1.Direction = Vector3.Normalize(new Vector3(0.4f, 0.6f, 0.5f));
        Fx.DirectionalLight1.DiffuseColor = new Vector3(0.22f, 0.09f, 0.06f);
        Fx.DirectionalLight1.SpecularColor = Vector3.Zero;
        Fx.DirectionalLight2.Enabled = false;

        Lit = new DynamicBatch(gd, 300_000, Mat.Count);
        Glow = new DynamicBatch(gd, 180_000, 1);
        Tex = Textures.Build(gd);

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

    /// <summary>Dusk sky gradient: fog-matched horizon → plum → deep indigo zenith.</summary>
    static Color SkyCol(float y)
    {
        if (y <= 0.02f) return FogColor;
        if (y < 0.3f) return Color.Lerp(FogColor, SkyMid, (y - 0.02f) / 0.28f);
        return Color.Lerp(SkyMid, SkyTop, MathHelper.Clamp((y - 0.3f) / 0.7f, 0f, 1f));
    }

    public void Begin(Matrix view, Matrix projection, Vector3 camPos)
    {
        Fx.View = view;
        Fx.Projection = projection;
        _camPos = camPos;
        _gd.RasterizerState = RasterizerState.CullNone;
        _gd.SamplerStates[0] = SamplerState.AnisotropicWrap;
        Lit.Clear();
        Glow.Clear();
    }

    public void DrawSky()
    {
        _gd.DepthStencilState = DepthStencilState.None;
        _gd.BlendState = BlendState.Opaque;
        Fx.LightingEnabled = false;
        Fx.TextureEnabled = false;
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
        _gd.SamplerStates[0] = SamplerState.AnisotropicWrap;
        Fx.LightingEnabled = true;
        Fx.TextureEnabled = true;
        Fx.Texture = Tex[Mat.None];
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
        Fx.TextureEnabled = false;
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

    /// <summary>Draws a static buffer grouped by material (see <see cref="CpuMesh"/>), one call per material.</summary>
    public void Draw(VertexBuffer vb, int[] start, int[] count)
    {
        if (vb == null) return;
        _gd.SetVertexBuffer(vb);
        for (int m = 0; m < count.Length; m++)
        {
            if (count[m] < 3) continue;
            Fx.Texture = Tex[m];
            Fx.CurrentTechnique.Passes[0].Apply();
            _gd.DrawPrimitives(PrimitiveType.TriangleList, start[m], count[m] / 3);
        }
    }

    /// <summary>
    /// Starts the first-person hands/weapon pass: clears depth (so the weapon never clips into walls), empties the
    /// batches (the world was already flushed) and switches to the view-model lens. Restore with <see cref="EndViewModel"/>.
    /// </summary>
    public void BeginViewModel(Matrix viewModelProjection)
    {
        _gd.Clear(ClearOptions.DepthBuffer, Color.Transparent, 1f, 0);
        Lit.Clear();
        Glow.Clear();
        _worldProjection = Fx.Projection;
        Fx.Projection = viewModelProjection;
    }

    public void EndViewModel() => Fx.Projection = _worldProjection;
    Matrix _worldProjection;

    public void FlushLit() => Lit.Flush(Fx, Tex);
    public void FlushGlow() => Glow.Flush(Fx, null);
}
