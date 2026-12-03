using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

/// <summary>
/// Spawns drones on a ring just beyond the fog, only where they can actually path to the player
/// (not inside walls, on unreachable decks or in slag). Density, stats and periodic swarm bursts scale with time.
/// PROPOSAL / placeholder curves: tune after the stress-test step measures the real 60 FPS cap.
/// </summary>
public sealed class Spawner
{
    public const int SoftCap = 320, HardCap = 420;
    float _acc, _burstTimer;

    public void Reset()
    {
        _acc = 0f;
        _burstTimer = 35f;
    }

    public void Update(float dt, float runTime, Drones drones, Player p, FlowField flow, Random rng)
    {
        float tm = runTime / 60f;
        int target = Math.Min(SoftCap, 14 + (int)(tm * 12f));
        float rate = 3f + tm * 1.5f;
        float hp = 1f + tm * 0.12f;
        float speed = MathF.Min(6.4f + tm * 0.12f, 10.5f);
        float dmg = 6f + tm * 0.5f;

        _acc = MathF.Min(_acc + dt * rate, 6f);
        while (_acc >= 1f)
        {
            _acc -= 1f;
            if (drones.Alive >= target) break;
            TrySpawn(drones, flow, p.Pos, rng.NextSingle() * MathHelper.TwoPi, 0.6f, 70f, 80f, hp, speed, dmg, rng);
        }

        _burstTimer -= dt;
        if (_burstTimer <= 0f)
        {
            // Swarm burst from one direction: forces the player to move.
            _burstTimer = MathF.Max(18f, 40f - tm);
            int n = 16 + (int)(tm * 5f);
            float baseAng = rng.NextSingle() * MathHelper.TwoPi;
            for (int i = 0; i < n && drones.Alive < HardCap; i++)
                TrySpawn(drones, flow, p.Pos, baseAng, 0.35f, 64f, 80f, hp, speed * 1.08f, dmg, rng);
        }
    }

    /// <summary>Tries a few points around an angle on a ring; spawns on the first reachable one.</summary>
    public static bool TrySpawn(Drones drones, FlowField flow, Vector3 center, float angle, float spread,
                                float minR, float maxR, float hp, float speed, float dmg, Random rng)
    {
        for (int attempt = 0; attempt < 6; attempt++)
        {
            float a = angle + (rng.NextSingle() * 2f - 1f) * spread * (1 + attempt);
            float r = minR + rng.NextSingle() * (maxR - minR);
            float x = center.X + MathF.Cos(a) * r, z = center.Z + MathF.Sin(a) * r;
            if (!flow.Reachable(x, z, out float h)) continue;
            return drones.Spawn(new Vector3(x, h, z), hp, speed, dmg, rng) >= 0;
        }
        return false;
    }
}
