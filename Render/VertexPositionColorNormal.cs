using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Eternal_Damnation_Final;

/// <summary>
/// Position + vertex colour + normal + texture coordinate. Feeds BasicEffect with vertex colours multiplied by a
/// procedural material texture (see <see cref="Textures"/>), with per-pixel lighting.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct VertexPositionColorNormal : IVertexType
{
    public Vector3 Position;
    public Color Color;
    public Vector3 Normal;
    public Vector2 Uv;

    public static readonly VertexDeclaration Declaration = new VertexDeclaration(
        new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
        new VertexElement(12, VertexElementFormat.Color, VertexElementUsage.Color, 0),
        new VertexElement(16, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
        new VertexElement(28, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0));

    VertexDeclaration IVertexType.VertexDeclaration => Declaration;

    public VertexPositionColorNormal(Vector3 position, Color color, Vector3 normal, Vector2 uv = default)
    {
        Position = position;
        Color = color;
        Normal = normal;
        Uv = uv;
    }
}
