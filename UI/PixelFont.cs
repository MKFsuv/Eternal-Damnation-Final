using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Eternal_Damnation_Final;

/// <summary>
/// Built-in 5x7 bitmap font drawn with a 1x1 texture. No SpriteFont/content pipeline and no system fonts,
/// so text renders identically on Windows and macOS. Number drawing is allocation-free.
/// </summary>
public sealed class PixelFont
{
    readonly byte[][] _g = new byte[128][];
    readonly Texture2D _px;
    readonly char[] _buf = new char[24];

    public PixelFont(Texture2D px)
    {
        _px = px;
        Def('0', "01110 10001 10011 10101 11001 10001 01110");
        Def('1', "00100 01100 00100 00100 00100 00100 01110");
        Def('2', "01110 10001 00001 00010 00100 01000 11111");
        Def('3', "11111 00010 00100 00010 00001 10001 01110");
        Def('4', "00010 00110 01010 10010 11111 00010 00010");
        Def('5', "11111 10000 11110 00001 00001 10001 01110");
        Def('6', "00110 01000 10000 11110 10001 10001 01110");
        Def('7', "11111 00001 00010 00100 01000 01000 01000");
        Def('8', "01110 10001 10001 01110 10001 10001 01110");
        Def('9', "01110 10001 10001 01111 00001 00010 01100");
        Def('A', "01110 10001 10001 11111 10001 10001 10001");
        Def('B', "11110 10001 10001 11110 10001 10001 11110");
        Def('C', "01110 10001 10000 10000 10000 10001 01110");
        Def('D', "11100 10010 10001 10001 10001 10010 11100");
        Def('E', "11111 10000 10000 11110 10000 10000 11111");
        Def('F', "11111 10000 10000 11110 10000 10000 10000");
        Def('G', "01110 10001 10000 10111 10001 10001 01111");
        Def('H', "10001 10001 10001 11111 10001 10001 10001");
        Def('I', "01110 00100 00100 00100 00100 00100 01110");
        Def('J', "00111 00010 00010 00010 00010 10010 01100");
        Def('K', "10001 10010 10100 11000 10100 10010 10001");
        Def('L', "10000 10000 10000 10000 10000 10000 11111");
        Def('M', "10001 11011 10101 10101 10001 10001 10001");
        Def('N', "10001 10001 11001 10101 10011 10001 10001");
        Def('O', "01110 10001 10001 10001 10001 10001 01110");
        Def('P', "11110 10001 10001 11110 10000 10000 10000");
        Def('Q', "01110 10001 10001 10001 10101 10010 01101");
        Def('R', "11110 10001 10001 11110 10100 10010 10001");
        Def('S', "01111 10000 10000 01110 00001 00001 11110");
        Def('T', "11111 00100 00100 00100 00100 00100 00100");
        Def('U', "10001 10001 10001 10001 10001 10001 01110");
        Def('V', "10001 10001 10001 10001 10001 01010 00100");
        Def('W', "10001 10001 10001 10101 10101 10101 01010");
        Def('X', "10001 10001 01010 00100 01010 10001 10001");
        Def('Y', "10001 10001 10001 01010 00100 00100 00100");
        Def('Z', "11111 00001 00010 00100 01000 10000 11111");
        Def(':', "00000 01100 01100 00000 01100 01100 00000");
        Def('/', "00001 00010 00010 00100 01000 01000 10000");
        Def('.', "00000 00000 00000 00000 00000 01100 01100");
        Def('-', "00000 00000 00000 11111 00000 00000 00000");
        Def('!', "00100 00100 00100 00100 00100 00000 00100");
        Def('+', "00000 00100 00100 11111 00100 00100 00000");
        Def('(', "00010 00100 01000 01000 01000 00100 00010");
        Def(')', "01000 00100 00010 00010 00010 00100 01000");
        Def('>', "01000 00100 00010 00001 00010 00100 01000");
    }

    void Def(char c, string rows)
    {
        var parts = rows.Split(' ');
        var g = new byte[7];
        for (int r = 0; r < 7; r++)
            for (int col = 0; col < 5; col++)
                if (parts[r][col] == '1') g[r] |= (byte)(1 << (4 - col));
        _g[c] = g;
    }

    public static int Width(int chars, int scale) => chars <= 0 ? 0 : chars * 6 * scale - scale;

    public void Draw(SpriteBatch sb, string s, int x, int y, int scale, Color c, bool shadow = true)
    {
        if (shadow) DrawRaw(sb, s, x + scale, y + scale, scale, new Color(0, 0, 0, 200));
        DrawRaw(sb, s, x, y, scale, c);
    }

    public void DrawCentered(SpriteBatch sb, string s, int cx, int y, int scale, Color c)
        => Draw(sb, s, cx - Width(s.Length, scale) / 2, y, scale, c);

    void DrawRaw(SpriteBatch sb, string s, int x, int y, int scale, Color c)
    {
        for (int i = 0; i < s.Length; i++) DrawChar(sb, s[i], x + i * 6 * scale, y, scale, c);
    }

    void DrawChar(SpriteBatch sb, char ch, int x, int y, int scale, Color c)
    {
        if (ch >= 'a' && ch <= 'z') ch = (char)(ch - 32);
        if (ch >= 128) return;
        var g = _g[ch];
        if (g == null) return;
        for (int r = 0; r < 7; r++)
        {
            int bits = g[r], col = 0;
            while (col < 5)
            {
                if ((bits & (1 << (4 - col))) == 0) { col++; continue; }
                int start = col;
                while (col < 5 && (bits & (1 << (4 - col))) != 0) col++;
                sb.Draw(_px, new Rectangle(x + start * scale, y + r * scale, (col - start) * scale, scale), c);
            }
        }
    }

    /// <summary>Writes an int (zero-padded) into the scratch buffer; returns its length.</summary>
    int FormatInt(int v, int minDigits, int offset)
    {
        if (v < 0) v = 0;
        int len = 0;
        Span<char> tmp = stackalloc char[12];
        do { tmp[len++] = (char)('0' + v % 10); v /= 10; } while (v > 0);
        while (len < minDigits) tmp[len++] = '0';
        for (int i = 0; i < len; i++) _buf[offset + i] = tmp[len - 1 - i];
        return len;
    }

    public int DrawInt(SpriteBatch sb, int v, int minDigits, int x, int y, int scale, Color c)
    {
        int len = FormatInt(v, minDigits, 0);
        DrawBuf(sb, len, x, y, scale, c);
        return Width(len, scale);
    }

    /// <summary>mm:ss (minutes grow past 99 if a run lasts that long).</summary>
    public int DrawTime(SpriteBatch sb, float seconds, int x, int y, int scale, Color c)
    {
        int total = (int)seconds;
        int len = FormatInt(total / 60, 2, 0);
        _buf[len++] = ':';
        len += FormatInt(total % 60, 2, len);
        DrawBuf(sb, len, x, y, scale, c);
        return Width(len, scale);
    }

    void DrawBuf(SpriteBatch sb, int len, int x, int y, int scale, Color c)
    {
        for (int i = 0; i < len; i++) DrawChar(sb, _buf[i], x + scale + i * 6 * scale, y + scale, scale, new Color(0, 0, 0, 200));
        for (int i = 0; i < len; i++) DrawChar(sb, _buf[i], x + i * 6 * scale, y, scale, c);
    }
}
