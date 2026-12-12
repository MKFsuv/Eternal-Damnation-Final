using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

/// <summary>
/// Spawns AI on a ring just beyond the fog, only where they can path to the player.
/// Confirmed schedule: 0–10 min mostly drones · 10–30 min Hunter-Killers and Logic Glitchers join · 30+ (Mech Tanks, later).
/// PROPOSAL detail: a single "preview" Hunter (from 4 min) and Glitcher (from 5 min) appear before the 10-min wave.
/// Density, stats and swarm bursts scale with time. All curves are placeholders to tune.
/// </summary>
public sealed class Spawner
{
    public const int SoftCap = 320, HardCap = 420;
    float _acc, _burstTimer, _hunterTimer, _glitchTimer;

    public void Reset()
    {
        _acc = 0f;
        _burstTimer = 20f;
        _hunterTimer = _glitchTimer = _tankTimer = 0f;
    }

    public static int HunterTarget(float tm) => tm < 4f ? 0 : tm < 10f ? 1 : Math.Min(24, 2 + (int)((tm - 10f) * 1.0f));
    public static int GlitchTarget(float tm) => tm < 5f ? 0 : tm < 10f ? 1 : Math.Min(16, 1 + (int)((tm - 10f) * 0.7f));

    public void Update(float dt, float runTime, Horde horde, Player p, FlowField flow, Random rng)
    {
        float tm = runTime / 60f;
        var drones = horde.Drones;
        // Owner feedback: "not enough enemies spawn at once" → a real crowd from the start (60), filling toward the
        // soft cap within ~10 minutes, spawned fast enough that kills are replaced quickly.
        int target = Math.Min(SoftCap, 60 + (int)(tm * 26f));
        float rate = 8f + tm * 2f;
        float hp = 1f + tm * 0.12f;
        float speed = MathF.Min(6.4f + tm * 0.12f, 10.5f);
        float dmg = 6f + tm * 0.5f;

        _acc = MathF.Min(_acc + dt * rate, 12f);
        while (_acc >= 1f)
        {
            _acc -= 1f;
            if (drones.Alive >= target) break;
            TrySpawn(horde, EnemyKind.Drone, flow, p.Pos, rng.NextSingle() * MathHelper.TwoPi, 0.6f, 70f, 80f, tm, rng);
        }

        _burstTimer -= dt;
        if (_burstTimer <= 0f)
        {
            // Swarm burst from one direction: forces the player to move.
            _burstTimer = MathF.Max(15f, 32f - tm);
            int n = 30 + (int)(tm * 6f);
            float baseAng = rng.NextSingle() * MathHelper.TwoPi;
            for (int i = 0; i < n && drones.Alive < HardCap; i++)
                TrySpawn(horde, EnemyKind.Drone, flow, p.Pos, baseAng, 0.35f, 64f, 80f, tm, rng, speedMul: 1.08f);
        }

        _hunterTimer -= dt;
        if (_hunterTimer <= 0f && horde.Hunters.Alive < HunterTarget(tm))
        {
            _hunterTimer = 4f;
            TrySpawn(horde, EnemyKind.Hunter, flow, p.Pos, rng.NextSingle() * MathHelper.TwoPi, 0.6f, 55f, 70f, tm, rng);
        }
        _glitchTimer -= dt;
        if (_glitchTimer <= 0f && horde.Glitchers.Alive < GlitchTarget(tm))
        {
            _glitchTimer = 5f;
            TrySpawn(horde, EnemyKind.Glitcher, flow, p.Pos, rng.NextSingle() * MathHelper.TwoPi, 0.6f, 40f, 60f, tm, rng);
        }
        _tankTimer -= dt;
        if (_tankTimer <= 0f && horde.Tanks.Alive < TankTarget(tm))
        {
            _tankTimer = 10f;
            TrySpawn(horde, EnemyKind.Tank, flow, p.Pos, rng.NextSingle() * MathHelper.TwoPi, 0.6f, 55f, 72f, tm, rng);
        }
    }

    float _tankTimer;
    /// <summary>Confirmed: Mech Tanks from 30 min. PROPOSAL: one preview tank from 20 min.</summary>
    public static int TankTarget(float tm) => tm < 20f ? 0 : tm < 30f ? 1 : Math.Min(6, 1 + (int)((tm - 30f) / 5f));

    /// <summary>Tries a few points around an angle on a ring; spawns on the first reachable one.</summary>
    public static bool TrySpawn(Horde horde, EnemyKind kind, FlowField flow, Vector3 center, float angle, float spread,
                                float minR, float maxR, float tm, Random rng, float speedMul = 1f)
    {
        for (int attempt = 0; attempt < 6; attempt++)
        {
            float a = angle + (rng.NextSingle() * 2f - 1f) * spread * (1 + attempt);
            float r = minR + rng.NextSingle() * (maxR - minR);
            float x = center.X + MathF.Cos(a) * r, z = center.Z + MathF.Sin(a) * r;
            if (!flow.Reachable(x, z, out float h)) continue;
            var feet = new Vector3(x, h, z);
            switch (kind)
            {
                case EnemyKind.Drone:
                    return horde.Drones.Spawn(feet, 1f + tm * 0.12f, MathF.Min(6.4f + tm * 0.12f, 10.5f) * speedMul, 6f + tm * 0.5f, rng) >= 0;
                case EnemyKind.Hunter:
                    return horde.Hunters.Spawn(feet, 5f * (1f + tm * 0.05f), 4.8f, 9f + tm * 0.3f, rng) >= 0;
                case EnemyKind.Glitcher:
                    return horde.Glitchers.Spawn(feet, 3f * (1f + tm * 0.05f), 7f + tm * 0.25f, rng) >= 0;
                default:
                    return horde.Tanks.Spawn(feet, 1f + MathF.Max(0f, tm - 20f) * 0.03f, 10f + tm * 0.2f, rng) >= 0;
            }
        }
        return false;
    }
}
