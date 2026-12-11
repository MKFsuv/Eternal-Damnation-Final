using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

public struct Glitcher
{
    public Vector3 Pos, Vel; // Pos = core centre (floating)
    public float Hp, Anim, Flash, TeleCd, Blink, Charge, Damage;
    public int Seed;
    public bool Alive;
}

/// <summary>
/// Logic Glitchers: erratic, teleporting disruptors. They blink in 6–11 m from the player, charge a
/// zap (0.8 s, crackling core) that hurts and glitches the screen, then drift and blink again.
/// Their cores explode on death and damage nearby AI (the horde handles the blast and chain reactions).
/// </summary>
public sealed class Glitchers
{
    public const int Max = 32;
    public const float HitRadius = 0.75f, FloatHeight = 1.5f, ChargeTime = 0.8f, ZapRange = 10f, BlastRadius = 6.5f;

    public readonly Glitcher[] G = new Glitcher[Max];
    public int Alive { get; private set; }

    public void Reset()
    {
        for (int i = 0; i < Max; i++) G[i].Alive = false;
        Alive = 0;
    }

    public bool IsAlive(int i) => G[i].Alive;
    public Vector3 CenterOf(int i) => G[i].Pos;

    public int Spawn(Vector3 feet, float hp, float dmg, Random rng)
    {
        for (int i = 0; i < Max; i++)
        {
            if (G[i].Alive) continue;
            ref var g = ref G[i];
            g = default;
            g.Pos = feet + new Vector3(0, FloatHeight, 0);
            g.Hp = hp;
            g.Damage = dmg;
            g.TeleCd = 1f + rng.NextSingle() * 2f;
            g.Charge = -1f;
            g.Seed = rng.Next();
            g.Anim = rng.NextSingle() * 10f;
            g.Alive = true;
            Alive++;
            return i;
        }
        return -1;
    }

    public bool Hit(int i, float dmg, Vector3 push)
    {
        ref var g = ref G[i];
        if (!g.Alive) return false;
        g.Hp -= dmg;
        g.Flash = 0.08f;
        g.Vel += push * 0.6f;
        if (g.Hp > 0f) return false;
        g.Alive = false;
        Alive--;
        return true;
    }

    public void Update(float dt, Player p, World world, FlowField flow, Feedback fx, Sfx sfx,
                       Vector3 shieldC, float shieldR, Random rng)
    {
        Vector3 chest = p.Pos + new Vector3(0, 1.2f, 0);
        for (int i = 0; i < Max; i++)
        {
            ref var g = ref G[i];
            if (!g.Alive) continue;
            g.Flash -= dt;
            g.Anim += dt;
            g.Blink -= dt;
            g.TeleCd -= dt;

            Vector3 to = chest - g.Pos;
            float dist = to.Length();
            if (dist > 110f) { g.Alive = false; Alive--; continue; }

            // Teleport near the player (only onto reachable ground, never inside the shield).
            if (g.TeleCd <= 0f && g.Charge < 0f && !p.Dead)
            {
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    float a = rng.NextSingle() * MathHelper.TwoPi, r = 6f + rng.NextSingle() * 5f;
                    float x = p.Pos.X + MathF.Cos(a) * r, z = p.Pos.Z + MathF.Sin(a) * r;
                    if (!flow.Reachable(x, z, out float hgt)) continue;
                    if (shieldR > 0f && Vector2.Distance(new Vector2(x, z), new Vector2(shieldC.X, shieldC.Z)) < shieldR + 1.5f) continue;
                    fx.Burst(g.Pos, new Color(230, 40, 255), 10, 5f);
                    fx.AddRing(g.Pos, 1.2f, 0.1f, 0.15f, new Color(230, 40, 255));
                    g.Pos = new Vector3(x, hgt + FloatHeight, z);
                    fx.AddRing(g.Pos, 0.1f, 1.4f, 0.2f, new Color(230, 40, 255));
                    sfx.GlitchTeleport(g.Pos);
                    g.Blink = 0.15f;
                    g.Charge = 0f; // arrive and immediately start charging a zap
                    break;
                }
                g.TeleCd = 2.6f + rng.NextSingle() * 2f;
            }

            // Drift toward the player between blinks.
            if (g.Charge < 0f && !p.Dead && dist > 4f)
            {
                Vector3 d = to / dist;
                g.Vel += new Vector3(d.X, 0, d.Z) * 6f * dt;
            }
            g.Vel *= 1f - 2.5f * dt;
            Vector3 feet = g.Pos - new Vector3(0, FloatHeight, 0);
            world.Move(ref feet, new Vector2(g.Vel.X, g.Vel.Z) * dt, 0.5f, 1.8f, 2f);
            float ground = world.GroundHeight(feet.X, feet.Z, feet.Y + 1f);
            float bob = 0.18f * MathF.Sin(g.Anim * 3.1f);
            g.Pos = new Vector3(feet.X, MathHelper.Lerp(g.Pos.Y, ground + FloatHeight + bob, MathF.Min(1f, 5f * dt)), feet.Z);
            if (shieldR > 0f)
            {
                Vector3 s = g.Pos - shieldC;
                float sl = s.Length(), sr = shieldR + 0.6f;
                if (sl < sr && sl > 1e-3f) g.Pos = shieldC + s / sl * sr;
            }

            // Zap.
            if (g.Charge >= 0f)
            {
                g.Charge += dt;
                if (g.Charge >= ChargeTime)
                {
                    g.Charge = -1f;
                    Vector3 d = chest - g.Pos;
                    float len = d.Length();
                    bool shielded = shieldR > 0f && Vector3.Distance(chest, shieldC) < shieldR + 0.5f;
                    if (!p.Dead && len < ZapRange && world.Raycast(g.Pos, d / len, 0.2f, len) >= len - 0.3f)
                    {
                        sfx.GlitchZap(g.Pos);
                        if (shielded)
                        {
                            Vector3 hitPt = shieldC + Vector3.Normalize(g.Pos - shieldC) * shieldR;
                            fx.AddArc(g.Pos, hitPt, new Color(230, 40, 255));
                            fx.Burst(hitPt, new Color(255, 210, 120), 8, 5f);
                        }
                        else
                        {
                            fx.AddArc(g.Pos, chest, new Color(230, 40, 255), 0.22f);
                            if (p.Damage(g.Damage))
                            {
                                fx.HurtFlash = 1f;
                                fx.Glitch = 1f;
                                fx.AddShake(0.3f);
                                fx.PendingHurtSound = true;
                            }
                        }
                    }
                    else fx.AddArc(g.Pos, g.Pos + new Vector3(0, -FloatHeight, 0), new Color(230, 40, 255), 0.12f);
                }
            }
        }
    }

    public void Draw(DynamicBatch lit, DynamicBatch glow, Models m, Vector3 camPos)
    {
        for (int i = 0; i < Max; i++)
        {
            ref var g = ref G[i];
            if (!g.Alive) continue;
            float cdx = g.Pos.X - camPos.X, cdz = g.Pos.Z - camPos.Z;
            if (cdx * cdx + cdz * cdz > (Renderer3D.FogEnd + 8f) * (Renderer3D.FogEnd + 8f)) continue;

            // Erratic glitch jitter: snaps to random offsets a few times per second.
            int tick = (int)(g.Anim * 12f);
            float j1 = Jit(g.Seed, tick), j2 = Jit(g.Seed + 3, tick), j3 = Jit(g.Seed + 9, tick);
            Vector3 jitter = ((tick % 5) == 0) ? new Vector3(j1, j2 * 0.5f, j3) * 0.35f : Vector3.Zero;
            float blink = g.Blink > 0f ? 1f - g.Blink / 0.15f : 1f;
            float c = g.Charge >= 0f ? g.Charge / ChargeTime : 0f;

            Matrix rot = Matrix.CreateFromYawPitchRoll(g.Anim * 1.7f, g.Anim * 0.9f, 0f);
            Matrix w = Matrix.CreateScale(blink * (1f + c * 0.15f)) * rot;
            w.Translation = g.Pos + jitter;
            lit.Add(m.GlitchShell, ref w, Color.White, g.Flash > 0f ? 0.9f : 0f);

            Matrix cw = Matrix.CreateScale(blink * (0.8f + 0.35f * MathF.Sin(g.Anim * 20f) * c + c * 0.5f)) * rot;
            cw.Translation = g.Pos + jitter;
            glow.Add(m.GlitchCore, ref cw, new Color(230, (int)(40 + 160 * c), 255));

            Matrix r1 = Matrix.CreateScale(0.95f * blink) * Matrix.CreateRotationX(g.Anim * 2.3f) * Matrix.CreateRotationY(g.Anim);
            r1.Translation = g.Pos + jitter;
            glow.Add(m.Ring, ref r1, new Color(150, 30, 220));
            Matrix r2 = Matrix.CreateScale(0.75f * blink) * Matrix.CreateRotationZ(g.Anim * 3.1f + 1f);
            r2.Translation = g.Pos + jitter;
            glow.Add(m.Ring, ref r2, new Color(230, 40, 255));

            // Ghost duplicate on glitch frames.
            if ((tick % 7) == 0)
            {
                Matrix gw = cw;
                gw.Translation = g.Pos + new Vector3(j3, 0, j1) * 0.9f;
                glow.Add(m.GlitchCore, ref gw, new Color(40, 200, 255) * 0.6f);
            }
        }
    }

    static float Jit(int seed, int tick)
    {
        unchecked
        {
            uint h = (uint)(seed * 747796405 + tick * 2891336453u);
            h = (h ^ (h >> 15)) * 2654435769u;
            return ((h & 0xFFFF) / 65535f) * 2f - 1f;
        }
    }
}
