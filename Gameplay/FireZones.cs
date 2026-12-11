using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

/// <summary>
/// Burning ground left by the Mech Tank flamethrower. Hurts the player (unless inside the shield bubble)
/// and burns AI caught in it too. Visuals are flickering fire particles plus a dim glowing rim.
/// </summary>
public sealed class FireZones
{
    struct Zone { public Vector3 Pos; public float Radius, Life, MaxLife, Tick; }
    const int Max = 40;
    public const float PlayerDps = 14f, AiDamagePerTick = 1.2f;

    readonly Zone[] _z = new Zone[Max];
    readonly Random _rng = new(99);
    int _next;

    public bool PlayerBurning { get; private set; }

    public void Reset() => Array.Clear(_z);

    public void Add(Vector3 pos, float radius, float life)
    {
        // Merge with a nearby live zone instead of stacking many on one spot.
        for (int i = 0; i < Max; i++)
        {
            ref var e = ref _z[i];
            if (e.Life > 0f && Vector3.DistanceSquared(e.Pos, pos) < radius * radius * 0.5f)
            {
                e.Life = MathF.Max(e.Life, life);
                e.MaxLife = MathF.Max(e.MaxLife, life);
                return;
            }
        }
        ref var z = ref _z[_next];
        _next = (_next + 1) % Max;
        z.Pos = pos; z.Radius = radius; z.Life = z.MaxLife = life; z.Tick = 0f;
    }

    public void Update(float dt, Player p, Horde horde, Feedback fx, Vector3 shieldC, float shieldR)
    {
        PlayerBurning = false;
        bool shielded = shieldR > 0f && Vector3.Distance(p.Pos + new Vector3(0, 1f, 0), shieldC) < shieldR;
        for (int i = 0; i < Max; i++)
        {
            ref var z = ref _z[i];
            if (z.Life <= 0f) continue;
            z.Life -= dt;
            z.Tick -= dt;
            float strength = MathF.Min(1f, z.Life / 1f);
            if (_rng.NextSingle() < 0.45f * strength) fx.Burning(z.Pos, z.Radius * 0.75f);

            float dx = p.Pos.X - z.Pos.X, dz = p.Pos.Z - z.Pos.Z;
            if (!p.Dead && !shielded && dx * dx + dz * dz < z.Radius * z.Radius && MathF.Abs(p.Pos.Y - z.Pos.Y) < 1.3f)
            {
                p.Burn(PlayerDps * dt);
                PlayerBurning = true;
            }
            if (z.Tick <= 0f)
            {
                z.Tick = 0.25f;
                horde.DamageSphere(z.Pos + new Vector3(0, 0.6f, 0), z.Radius, AiDamagePerTick, 0f, 0f, credit: false);
            }
        }
    }

    public void Draw(DynamicBatch glow, Models m, float time)
    {
        for (int i = 0; i < Max; i++)
        {
            ref var z = ref _z[i];
            if (z.Life <= 0f) continue;
            float f = MathF.Min(1f, z.Life / 1f) * (0.75f + 0.25f * MathF.Sin(time * 13f + i));
            Matrix w = Matrix.CreateScale(z.Radius, 1f, z.Radius);
            w.Translation = z.Pos + new Vector3(0, 0.08f, 0);
            glow.Add(m.Ring, ref w, new Color(255, 90, 20) * (0.6f * f));
        }
    }
}
