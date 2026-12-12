using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Eternal_Damnation_Final;

public enum GameState { Playing, Paused, Dead }

public struct HudInfo
{
    public GameState State;
    public float Hp, MaxHp, RunTime, HurtFlash, DashReady, StateTime;
    public int Kills, Enemies, Particles, Verts, Chunks, Gc;
    public bool AimOnEnemy, Captured, Debug, Gamepad;
    public float Fps, UpdMs, DrawMs;
    public int Equipped;
    public float[] Cooldowns;
    public float ShieldTime, Glitch;
    public int Hunters, Glitchers, Tanks;
    public int TankStage; // nearest Mech Tank: 0 = none near, 1..3 = armour stage + 1
    public float TankFrac;
    public bool Burning;
}

/// <summary>HUD laid out after the asset sheet: portrait + HP bar top-left, KILLS/TIME top-right, weapon slot bottom-left.</summary>
public sealed class Hud
{
    readonly Texture2D _px;
    readonly PixelFont _font;

    // Muted frame (dark bronze-maroon) and a slightly softer red/yellow, so the HUD reads without glaring.
    static readonly Color Frame = new(112, 58, 48), Panel = new(14, 10, 14, 200), Yellow = new(240, 202, 96), Red = new(200, 44, 36);

    static readonly string[] Face =
    {
        "h......h",
        "h.sSSs.h",
        ".hsgSsh.",
        ".ggggggs",
        ".svvvvs.",
        ".ssgsds.",
        ".ssgsds.",
        "..dddd..",
    };

    public Hud(Texture2D px, PixelFont font) { _px = px; _font = font; }

    void Rect(SpriteBatch sb, int x, int y, int w, int h, Color c) => sb.Draw(_px, new Rectangle(x, y, w, h), c);

    void Box(SpriteBatch sb, int x, int y, int w, int h, int s)
    {
        Rect(sb, x, y, w, h, Panel);
        Rect(sb, x, y, w, s, Frame);
        Rect(sb, x, y + h - s, w, s, Frame);
        Rect(sb, x, y, s, h, Frame);
        Rect(sb, x + w - s, y, s, h, Frame);
    }

    public void Draw(SpriteBatch sb, int w, int h, in HudInfo info)
    {
        int s = Math.Max(2, h / 240);
        int m = 4 * s;

        // Damage vignette
        if (info.HurtFlash > 0f)
        {
            // Soft edge: stacked bands fading inward.
            const int bands = 6;
            int band = h / 40;
            for (int i = 0; i < bands; i++)
            {
                var vc = new Color(200, 0, 0) * (info.HurtFlash * 0.16f * (1f - i / (float)bands));
                int o = i * band;
                Rect(sb, o, o, w - 2 * o, band, vc);
                Rect(sb, o, h - o - band, w - 2 * o, band, vc);
                Rect(sb, o, o + band, band, h - 2 * o - 2 * band, vc);
                Rect(sb, w - o - band, o + band, band, h - 2 * o - 2 * band, vc);
            }
        }
        // Logic Glitcher zap: torn scanlines in magenta/cyan (no flashes to white, no jump-scare).
        if (info.Glitch > 0f)
        {
            int frame = (int)(info.RunTime * 24f);
            for (int i = 0; i < 9; i++)
            {
                uint hsh = (uint)(frame * 2654435761u + (uint)i * 40503u);
                hsh ^= hsh >> 13;
                int y = (int)(hsh % (uint)h);
                int barH = 2 * s + (int)((hsh >> 8) % (uint)(10 * s));
                int off = (int)((hsh >> 4) % (uint)(30 * s)) - 15 * s;
                Color gc = (i & 1) == 0 ? new Color(230, 40, 255) : new Color(40, 220, 255);
                Rect(sb, off, y, w, barH, gc * (0.22f * info.Glitch));
            }
        }
        if (info.State == GameState.Playing && info.Hp / info.MaxHp < 0.3f)
        {
            float pulse = 0.12f + 0.1f * MathF.Sin(info.RunTime * 8f);
            Rect(sb, 0, 0, w, h, new Color(120, 0, 0) * pulse);
        }

        // ---- Portrait + HP ----
        int pw = 20 * s;
        Box(sb, m, m, pw, pw, s);
        int cell = 2 * s, ox = m + 2 * s, oy = m + 2 * s;
        for (int r = 0; r < 8; r++)
            for (int c = 0; c < 8; c++)
            {
                Color col = Face[r][c] switch
                {
                    'h' => new Color(150, 120, 90), 's' => Models.Steel, 'S' => Models.SteelHi, 'd' => Models.SteelDark,
                    'g' => Models.Gold, 'v' => new Color(255, 140, 40), _ => Color.Transparent
                };
                if (col.A > 0) Rect(sb, ox + c * cell, oy + r * cell, cell, cell, col);
            }

        int hx = m + pw + 3 * s, hy = m + 2 * s;
        _font.Draw(sb, "HP", hx, hy, s, Color.White);
        int bx = hx + PixelFont.Width(2, s) + 3 * s, bw = 72 * s, bh = 7 * s;
        Rect(sb, bx - s, hy - s, bw + 2 * s, bh + 2 * s, Frame);
        Rect(sb, bx, hy, bw, bh, new Color(30, 6, 6));
        float hpf = MathHelper.Clamp(info.Hp / info.MaxHp, 0f, 1f);
        const int segs = 12;
        int segW = bw / segs;
        for (int i = 0; i < segs; i++)
        {
            float segFill = MathHelper.Clamp(hpf * segs - i, 0f, 1f);
            if (segFill <= 0f) break;
            Rect(sb, bx + i * segW + s / 2, hy + s / 2, (int)((segW - s) * segFill), bh - s, i % 2 == 0 ? Red : new Color(240, 50, 30));
        }
        // Dash meter (yellow bar under HP, as on the sheet)
        int dy = hy + bh + 3 * s;
        Rect(sb, bx, dy, bw, 2 * s, new Color(40, 30, 6));
        Rect(sb, bx, dy, (int)(bw * info.DashReady), 2 * s, info.DashReady >= 1f ? Yellow : new Color(150, 120, 30));

        // ---- Nearest Mech Tank: armour stages (top centre) ----
        if (info.TankStage > 0 && info.State == GameState.Playing)
        {
            int stage = info.TankStage - 1;
            int tw = 96 * s, tx = w / 2 - tw / 2, ty = m;
            _font.DrawCentered(sb, "MECH TANK", w / 2, ty, s, new Color(200, 180, 230));
            int sy = ty + 10 * s, tSeg = (tw - 2 * s) / 3;
            for (int i = 0; i < 3; i++)
            {
                int sx = tx + i * (tSeg + s);
                Rect(sb, sx, sy, tSeg, 5 * s, new Color(20, 10, 24, 220));
                float fill = i < stage ? 0f : i > stage ? 1f : info.TankFrac;
                Color c = i == 0 ? new Color(160, 150, 190) : i == 1 ? new Color(200, 120, 60) : new Color(255, 50, 90);
                Rect(sb, sx + s / 2, sy + s / 2, (int)((tSeg - s) * fill), 4 * s, c);
            }
            _font.DrawCentered(sb, Tanks.StageNames[Math.Clamp(stage, 0, 2)], w / 2, sy + 7 * s, Math.Max(1, s - 1), Color.White);
        }

        // ---- Kills / time ----
        int kw = PixelFont.Width(12, s) + 9 * s, kh = 24 * s, kx = w - m - kw;
        Box(sb, kx, m, kw, kh, s);
        _font.Draw(sb, "KILLS:", kx + 4 * s, m + 4 * s, s, Yellow);
        _font.DrawInt(sb, info.Kills, 5, kx + 4 * s + PixelFont.Width(7, s), m + 4 * s, s, Color.White);
        _font.Draw(sb, "TIME:", kx + 4 * s, m + 14 * s, s, Yellow);
        _font.DrawTime(sb, info.RunTime, kx + 4 * s + PixelFont.Width(7, s), m + 14 * s, s, Color.White);

        // ---- Weapon hotbar (9 slots: number, label, cooldown fill, equipped highlight) ----
        int slot = 15 * s, gap = 2 * s, hy0 = h - m - slot;
        for (int i = 0; i < Arsenal.Count; i++)
        {
            int x = m + i * (slot + gap);
            bool eq = i == info.Equipped;
            Rect(sb, x, hy0, slot, slot, eq ? new Color(60, 20, 10, 235) : Panel);
            Color frame = eq ? Yellow : (Arsenal.IsSpellSlot(i) ? new Color(110, 40, 150) : (i == 0 ? Frame : new Color(120, 70, 30)));
            Rect(sb, x, hy0, slot, s, frame); Rect(sb, x, hy0 + slot - s, slot, s, frame);
            Rect(sb, x, hy0, s, slot, frame); Rect(sb, x + slot - s, hy0, s, slot, frame);
            float cd = info.Cooldowns != null && Arsenal.Cooldown[i] > 0f ? info.Cooldowns[i] / Arsenal.Cooldown[i] : 0f;
            if (cd > 0f) Rect(sb, x + s, hy0 + s, slot - 2 * s, (int)((slot - 2 * s) * cd), new Color(0, 0, 0, 170));
            _font.DrawInt(sb, i + 1, 1, x + 2 * s, hy0 + 2 * s, Math.Max(1, s / 2), new Color(200, 200, 200));
            _font.Draw(sb, Arsenal.Labels[i], x + slot / 2 - PixelFont.Width(2, s) / 2, hy0 + slot - 9 * s, s, eq ? Color.White : new Color(170, 170, 170));
        }
        _font.Draw(sb, Arsenal.Names[info.Equipped], m, hy0 - 10 * s, s * 2 > 4 ? s + 1 : s, Color.White);
        if (info.ShieldTime > 0f)
        {
            int bw2 = 9 * (slot + gap) - gap;
            Rect(sb, m, hy0 - 13 * s, bw2, 2 * s, new Color(60, 45, 10));
            Rect(sb, m, hy0 - 13 * s, (int)(bw2 * info.ShieldTime / Arsenal.ShieldDuration), 2 * s, new Color(255, 200, 80));
        }

        // ---- Crosshair ----
        if (info.State == GameState.Playing)
        {
            int cx = w / 2, cy = h / 2;
            Color cc = info.AimOnEnemy ? new Color(255, 50, 40) : new Color(255, 255, 255, 220);
            int g = 3 * s, l = 4 * s;
            Rect(sb, cx - s / 2, cy - s / 2, s, s, cc);
            Rect(sb, cx - g - l, cy - s / 2, l, s, cc);
            Rect(sb, cx + g, cy - s / 2, l, s, cc);
            Rect(sb, cx - s / 2, cy - g - l, s, l, cc);
            Rect(sb, cx - s / 2, cy + g, s, l, cc);
        }

        // ---- Hints / overlays ----
        int big = s * 3;
        if (info.State == GameState.Playing)
        {
            if (!info.Captured && !info.Gamepad)
                _font.DrawCentered(sb, "CLICK TO FIGHT", w / 2, h / 2 + 12 * s, s * 2, Yellow);
            if (info.RunTime < 10f)
            {
                // Controls hint near the top, under the tank banner (not over the action or the weapon bar), fading out over the last 2 s.
                float a = MathHelper.Clamp((10f - info.RunTime) / 2f, 0f, 1f);
                _font.DrawCentered(sb, info.Gamepad
                        ? "LS MOVE  RS AIM  RT ATTACK  DPAD WEAPON  A JUMP  B DASH  START PAUSE"
                        : "WASD MOVE  MOUSE LOOK  LMB ATTACK  1-9 / WHEEL WEAPON  SPACE JUMP  SHIFT DASH",
                    w / 2, 30 * s, Math.Max(1, s - 1), new Color(230, 224, 220) * (0.75f * a));
            }
        }
        else if (info.State == GameState.Paused)
        {
            Rect(sb, 0, 0, w, h, new Color(0, 0, 0, 150));
            _font.DrawCentered(sb, "PAUSED", w / 2, h / 2 - 30 * s, big, Red);
            _font.DrawCentered(sb, "ESC / START  RESUME", w / 2, h / 2, s, Color.White);
            _font.DrawCentered(sb, "R / Y  RESTART", w / 2, h / 2 + 10 * s, s, Color.White);
            _font.DrawCentered(sb, "Q / BACK  QUIT", w / 2, h / 2 + 20 * s, s, Color.White);
            _font.DrawCentered(sb, "F11  FULLSCREEN    F3  PERF", w / 2, h / 2 + 34 * s, s, new Color(200, 200, 200));
        }
        else
        {
            Rect(sb, 0, 0, w, h, new Color(40, 0, 0, (int)(150 * MathHelper.Clamp(info.StateTime, 0f, 1f))));
            _font.DrawCentered(sb, "YOU DIED", w / 2, h / 2 - 34 * s, big * 2, Red);
            int lineW = PixelFont.Width(6, s * 2) + PixelFont.Width(5, s * 2);
            int lx = w / 2 - lineW / 2;
            _font.Draw(sb, "KILLS ", lx, h / 2, s * 2, Yellow);
            _font.DrawInt(sb, info.Kills, 5, lx + PixelFont.Width(6, s * 2) + 2 * s, h / 2, s * 2, Color.White);
            _font.Draw(sb, "TIME  ", lx, h / 2 + 18 * s, s * 2, Yellow);
            _font.DrawTime(sb, info.RunTime, lx + PixelFont.Width(6, s * 2) + 2 * s, h / 2 + 18 * s, s * 2, Color.White);
            if (info.StateTime > 1f)
                _font.DrawCentered(sb, "R / START  RISE AGAIN", w / 2, h / 2 + 42 * s, s, Color.White);
        }

        // ---- Perf overlay (F3) ----
        if (info.Debug)
        {
            int x = m, y = m + pw + 6 * s, lh = 9 * s;
            Rect(sb, x - s, y - s, 70 * s, 7 * lh + s, new Color(0, 0, 0, 170));
            Line(sb, "CHUNKS", info.Chunks, x, y + 6 * lh, s, Color.White);
            Rect(sb, x - s, y + 7 * lh, 70 * s, 3 * lh, new Color(0, 0, 0, 170));
            Line(sb, "HUNTER", info.Hunters, x, y + 7 * lh, s, Color.White);
            Line(sb, "GLITCH", info.Glitchers, x, y + 8 * lh, s, Color.White);
            _font.Draw(sb, "F5 +5MIN F6 HK F7 GL F8 TANK", x, y + 9 * lh, Math.Max(1, s - 1), new Color(200, 200, 200));
            Line(sb, "FPS", (int)MathF.Round(info.Fps), x, y, s, info.Fps >= 59f ? Color.LightGreen : Color.OrangeRed);
            Line(sb, "UPD US", (int)(info.UpdMs * 1000), x, y + lh, s, Color.White);
            Line(sb, "DRW US", (int)(info.DrawMs * 1000), x, y + 2 * lh, s, Color.White);
            Line(sb, "ENEMY", info.Enemies, x, y + 3 * lh, s, Color.White);
            Line(sb, "VERTS", info.Verts, x, y + 4 * lh, s, Color.White);
            Line(sb, "GC0", info.Gc, x, y + 5 * lh, s, Color.White);
        }
    }

    void Line(SpriteBatch sb, string label, int value, int x, int y, int s, Color c)
    {
        _font.Draw(sb, label, x, y, s, Yellow);
        _font.DrawInt(sb, value, 1, x + PixelFont.Width(8, s), y, s, c);
    }
}
