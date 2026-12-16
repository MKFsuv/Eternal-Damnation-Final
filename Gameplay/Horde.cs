using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

public enum EnemyKind : byte { Drone, Hunter, Glitcher, Tank }

/// <summary>
/// All AI enemies behind one combat interface: ray hits, sphere/arc damage, soft auto-aim targeting,
/// chain lightning, kill feedback and Logic Glitcher core detonations (with chain reactions).
/// </summary>
public sealed class Horde
{
    public readonly Drones Drones = new();
    public readonly Hunters Hunters = new();
    public readonly Glitchers Glitchers = new();
    public readonly Tanks Tanks = new();
    public int Kills;

    World _world;
    Feedback _fx;
    Sfx _sfx;
    readonly Vector3[] _blasts = new Vector3[64];
    int _blastCount;
    bool _settling;

    // Scratch for chain lightning (no allocations).
    readonly EnemyKind[] _chainK = new EnemyKind[12];
    readonly int[] _chainI = new int[12];

    public int Alive => Drones.Alive + Hunters.Alive + Glitchers.Alive + Tanks.Alive;

    public void Init(World world, Feedback fx, Sfx sfx)
    {
        _world = world; _fx = fx; _sfx = sfx;
        Tanks.Init(fx, sfx);
    }

    public void Reset()
    {
        Drones.Reset();
        Hunters.Reset();
        Glitchers.Reset();
        Tanks.Reset();
        Kills = 0;
        _blastCount = 0;
    }

    public void Update(float dt, Player p, FlowField flow, Projectiles proj, FireZones fires, Vector3 shieldC, float shieldR, Random rng)
    {
        Drones.Update(dt, p, _world, flow, _fx, shieldC, shieldR);
        Hunters.Update(dt, p, _world, flow, proj, _fx, _sfx, shieldC, shieldR, rng);
        Glitchers.Update(dt, p, _world, flow, _fx, _sfx, shieldC, shieldR, rng);
        Tanks.Update(dt, p, _world, flow, proj, fires, this, shieldC, shieldR, rng);
        Settle();
    }

    // ---------------------------------------------------------------- per-kind access

    static float HitR(EnemyKind k) => k switch
    {
        EnemyKind.Drone => Drones.HitRadius,
        EnemyKind.Hunter => Hunters.HitRadius,
        EnemyKind.Glitcher => Glitchers.HitRadius,
        _ => Tanks.HitRadius,
    };

    int MaxOf(EnemyKind k) => k switch { EnemyKind.Drone => Drones.Max, EnemyKind.Hunter => Hunters.Max, EnemyKind.Glitcher => Glitchers.Max, _ => Tanks.Max };

    bool IsAlive(EnemyKind k, int i) => k switch
    {
        EnemyKind.Drone => Drones.IsAlive(i),
        EnemyKind.Hunter => Hunters.IsAlive(i),
        EnemyKind.Glitcher => Glitchers.IsAlive(i),
        _ => Tanks.IsAlive(i),
    };

    public Vector3 Center(EnemyKind k, int i) => k switch
    {
        EnemyKind.Drone => Drones.CenterOf(i),
        EnemyKind.Hunter => Hunters.CenterOf(i),
        EnemyKind.Glitcher => Glitchers.CenterOf(i),
        _ => Tanks.CenterOf(i),
    };

    // ---------------------------------------------------------------- damage

    /// <summary>Damage one enemy. Returns true if it died (kill feedback handled here).</summary>
    public bool Damage(EnemyKind k, int i, float dmg, Vector3 push, bool credit = true)
    {
        if (!IsAlive(k, i)) return false;
        Vector3 c = Center(k, i);
        bool died = k switch
        {
            EnemyKind.Drone => Drones.Hit(i, dmg, push),
            EnemyKind.Hunter => Hunters.Hit(i, dmg, push),
            EnemyKind.Glitcher => Glitchers.Hit(i, dmg, push),
            _ => Tanks.Hit(i, dmg, push),
        };
        if (died) OnKilled(k, c, push, credit);
        Settle();
        return died;
    }

    void OnKilled(EnemyKind k, Vector3 c, Vector3 push, bool credit)
    {
        if (credit) Kills++;
        Vector3 dir = new(push.X, 0, push.Z);
        dir = dir.LengthSquared() > 1e-4f ? Vector3.Normalize(dir) : Vector3.UnitY;
        switch (k)
        {
            case EnemyKind.Drone:
                _fx.DroneDeath(c - new Vector3(0, Drones.BodyHeight, 0), dir);
                _sfx.KillAt(c);
                _fx.RequestHitStop(0.04f);
                _fx.AddShake(0.22f);
                break;
            case EnemyKind.Hunter:
                _fx.HunterDeath(c - new Vector3(0, 1.45f, 0), dir);
                _sfx.KillAt(c);
                _sfx.Boom(c);
                _fx.RequestHitStop(0.07f);
                _fx.AddShake(0.4f);
                break;
            case EnemyKind.Glitcher:
                if (_blastCount < _blasts.Length) { _blasts[_blastCount] = c; _blastKind[_blastCount++] = 0; }
                _sfx.GlitchBoom(c);
                _fx.RequestHitStop(0.06f);
                break;
            default: // Mech Tank: huge detonation that also wrecks nearby AI
                if (_blastCount < _blasts.Length) { _blasts[_blastCount] = c; _blastKind[_blastCount++] = 1; }
                _fx.TankDeath(c - new Vector3(0, 1.3f, 0));
                _sfx.KillAt(c);
                _sfx.Boom(c);
                _sfx.Clang(c);
                _fx.RequestHitStop(0.12f);
                break;
        }
    }

    readonly byte[] _blastKind = new byte[64];

    /// <summary>Process queued core blasts (Glitchers, tanks); they can chain into each other.</summary>
    void Settle()
    {
        if (_settling) return;
        _settling = true;
        int guard = 0;
        while (_blastCount > 0 && guard++ < 64)
        {
            _blastCount--;
            Vector3 c = _blasts[_blastCount];
            if (_blastKind[_blastCount] == 0)
            {
                _fx.GlitchExplosion(c, Glitchers.BlastRadius);
                DamageSphereCore(c, Glitchers.BlastRadius, 8f, 12f, 6f, true);
            }
            else DamageSphereCore(c, 7f, 6f, 16f, 8f, true);
        }
        _settling = false;
    }

    /// <summary>Sphere damage to all AI, with falloff and radial knockback. Returns enemies hit.</summary>
    public int Explode(Vector3 c, float radius, float dmg, float knock, bool credit = true)
    {
        int n = DamageSphereCore(c, radius, dmg, knock, knock * 0.5f, credit);
        Settle();
        return n;
    }

    public int DamageSphere(Vector3 c, float radius, float dmg, float knock, float upKnock, bool credit = true)
    {
        int n = DamageSphereCore(c, radius, dmg, knock, upKnock, credit);
        Settle();
        return n;
    }

    int DamageSphereCore(Vector3 c, float radius, float dmg, float knock, float upKnock, bool credit)
    {
        int hits = 0;
        for (int kk = 0; kk < 4; kk++)
        {
            var k = (EnemyKind)kk;
            int max = MaxOf(k);
            float hr = HitR(k);
            for (int i = 0; i < max; i++)
            {
                if (!IsAlive(k, i)) continue;
                Vector3 d = Center(k, i) - c;
                float dist = d.Length();
                if (dist > radius + hr) continue;
                float fall = 1f - 0.5f * MathHelper.Clamp(dist / radius, 0f, 1f);
                Vector3 flat = new(d.X, 0, d.Z);
                flat = flat.LengthSquared() > 1e-4f ? Vector3.Normalize(flat) : Vector3.UnitX;
                hits++;
                bool died = k switch
                {
                    EnemyKind.Drone => Drones.Hit(i, dmg * fall, flat * knock * fall + new Vector3(0, upKnock * fall, 0)),
                    EnemyKind.Hunter => Hunters.Hit(i, dmg * fall, flat * knock * fall + new Vector3(0, upKnock * fall, 0)),
                    EnemyKind.Glitcher => Glitchers.Hit(i, dmg * fall, flat * knock * fall),
                    _ => Tanks.Hit(i, dmg * fall, Vector3.Zero),
                };
                if (died) OnKilled(k, c + d, flat * knock, credit);
            }
        }
        return hits;
    }

    /// <summary>Melee arc in front of the player (flat direction), within a vertical band. Returns enemies hit.</summary>
    public int DamageArc(Vector3 origin, Vector3 dirFlat, float range, float minCos, float dmg, float knock, float upKnock, bool credit = true)
    {
        int hits = 0;
        for (int kk = 0; kk < 4; kk++)
        {
            var k = (EnemyKind)kk;
            int max = MaxOf(k);
            float hr = HitR(k);
            for (int i = 0; i < max; i++)
            {
                if (!IsAlive(k, i)) continue;
                Vector3 d = Center(k, i) - origin;
                if (MathF.Abs(d.Y) > 2.4f) continue;
                Vector3 flat = new(d.X, 0, d.Z);
                float dist = flat.Length();
                if (dist > range + hr) continue;
                if (dist > 1.0f && Vector3.Dot(flat / dist, dirFlat) < minCos) continue;
                hits++;
                Vector3 push = dirFlat * knock + new Vector3(0, upKnock, 0);
                bool died = k switch
                {
                    EnemyKind.Drone => Drones.Hit(i, dmg, push),
                    EnemyKind.Hunter => Hunters.Hit(i, dmg, push),
                    EnemyKind.Glitcher => Glitchers.Hit(i, dmg, push),
                    _ => Tanks.Hit(i, dmg, push),
                };
                if (died) OnKilled(k, origin + d, push, credit);
            }
        }
        Settle();
        return hits;
    }

    public bool IsAliveAt(EnemyKind k, int i) => IsAlive(k, i);

    /// <summary>First enemy whose body is within r of p (sticky bombs attach to it).</summary>
    public bool FindWithin(Vector3 p, float r, out EnemyKind kind, out int idx)
    {
        for (int kk = 0; kk < 4; kk++)
        {
            var k = (EnemyKind)kk;
            int max = MaxOf(k);
            float rr = r + HitR(k);
            for (int i = 0; i < max; i++)
                if (IsAlive(k, i) && Vector3.DistanceSquared(Center(k, i), p) < rr * rr) { kind = k; idx = i; return true; }
        }
        kind = EnemyKind.Drone; idx = -1;
        return false;
    }

    public bool AnyWithin(Vector3 p, float r)
    {
        for (int kk = 0; kk < 4; kk++)
        {
            var k = (EnemyKind)kk;
            int max = MaxOf(k);
            float rr = r + HitR(k);
            for (int i = 0; i < max; i++)
                if (IsAlive(k, i) && Vector3.DistanceSquared(Center(k, i), p) < rr * rr) return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- targeting

    /// <summary>Nearest enemy hit by a ray (all kinds).</summary>
    public bool Raycast(Vector3 o, Vector3 dir, float tMin, float tMax, out float tHit, out EnemyKind kind, out int idx)
    {
        tHit = tMax; kind = EnemyKind.Drone; idx = -1;
        int di = Drones.Raycast(o, dir, tMin, tMax, out float dt);
        if (di >= 0) { tHit = dt; idx = di; }
        for (int kk = 1; kk < 4; kk++)
        {
            var k = (EnemyKind)kk;
            int max = MaxOf(k);
            float r = HitR(k), r2 = r * r;
            for (int i = 0; i < max; i++)
            {
                if (!IsAlive(k, i)) continue;
                Vector3 l = Center(k, i) - o;
                float tc = Vector3.Dot(l, dir);
                if (tc < tMin - r || tc > tHit + r) continue;
                float d2 = l.LengthSquared() - tc * tc;
                if (d2 > r2) continue;
                float t0 = tc - MathF.Sqrt(r2 - d2);
                if (t0 < tMin) t0 = tc;
                if (t0 < tMin || t0 >= tHit) continue;
                tHit = t0; kind = k; idx = i;
            }
        }
        return idx >= 0;
    }

    /// <summary>
    /// Soft auto-aim: best enemy within maxRange whose direction is within the cone (minCos) of dir,
    /// preferring those closest to the aim line, then nearer ones. Optional line-of-sight check.
    /// </summary>
    public bool FindTarget(Vector3 origin, Vector3 dir, float maxRange, float minCos, bool needLos,
                           out Vector3 point, out EnemyKind kind, out int idx)
    {
        point = default; kind = EnemyKind.Drone; idx = -1;
        float ceiling = float.MaxValue;
        for (int pass = 0; pass < 4; pass++)
        {
            float best = -1e9f;
            int bi = -1; EnemyKind bk = EnemyKind.Drone; Vector3 bp = default; float bd = 0f;
            for (int kk = 0; kk < 4; kk++)
            {
                var k = (EnemyKind)kk;
                int max = MaxOf(k);
                for (int i = 0; i < max; i++)
                {
                    if (!IsAlive(k, i)) continue;
                    Vector3 c = Center(k, i);
                    Vector3 d = c - origin;
                    float dist = d.Length();
                    if (dist > maxRange || dist < 0.01f) continue;
                    float cos = Vector3.Dot(d / dist, dir);
                    if (cos < minCos) continue;
                    float score = cos * 2f - dist / maxRange;
                    if (score >= ceiling || score <= best) continue;
                    best = score; bi = i; bk = k; bp = c; bd = dist;
                }
            }
            if (bi < 0) return false;
            if (!needLos || _world.Raycast(origin, (bp - origin) / bd, 0.2f, bd) >= bd - 0.5f)
            {
                point = bp; kind = bk; idx = bi;
                return true;
            }
            ceiling = best; // blocked: try the next best
        }
        return false;
    }

    /// <summary>Chain lightning from a point through the target and up to `jumps` nearby enemies.</summary>
    public int Lightning(Vector3 from, EnemyKind k, int i, int jumps, float jumpRange, float dmg, Color col)
    {
        int n = 0;
        Vector3 prev = from;
        EnemyKind ck = k; int ci = i;
        while (ci >= 0 && n < _chainK.Length && n <= jumps)
        {
            Vector3 c = Center(ck, ci);
            _fx.AddArc(prev, c, col, 0.18f);
            _fx.Burst(c, col, 5, 5f);
            _chainK[n] = ck; _chainI[n] = ci; n++;
            Vector3 push = c - prev; push.Y = 0;
            push = push.LengthSquared() > 1e-4f ? Vector3.Normalize(push) * 4f : Vector3.Zero;
            bool died = ck switch
            {
                EnemyKind.Drone => Drones.Hit(ci, dmg, push),
                EnemyKind.Hunter => Hunters.Hit(ci, dmg, push),
                EnemyKind.Glitcher => Glitchers.Hit(ci, dmg, push),
                _ => Tanks.Hit(ci, dmg, push),
            };
            if (died) OnKilled(ck, c, push, true);
            prev = c;

            // Next: nearest unvisited enemy within range.
            float best = jumpRange * jumpRange;
            int ni = -1; EnemyKind nk = EnemyKind.Drone;
            for (int kk = 0; kk < 4; kk++)
            {
                var kind = (EnemyKind)kk;
                int max = MaxOf(kind);
                for (int j = 0; j < max; j++)
                {
                    if (!IsAlive(kind, j) || Visited(kind, j, n)) continue;
                    float d2 = Vector3.DistanceSquared(Center(kind, j), c);
                    if (d2 < best) { best = d2; ni = j; nk = kind; }
                }
            }
            ck = nk; ci = ni;
        }
        Settle();
        return n;
    }

    bool Visited(EnemyKind k, int i, int n)
    {
        for (int a = 0; a < n; a++) if (_chainK[a] == k && _chainI[a] == i) return true;
        return false;
    }

    public void Draw(DynamicBatch lit, DynamicBatch glow, Models m, Vector3 camPos, float time)
    {
        Drones.Draw(lit, glow, m, camPos);
        Hunters.Draw(lit, glow, m, camPos);
        Glitchers.Draw(lit, glow, m, camPos);
        Tanks.Draw(lit, glow, m, camPos, time);
    }
}
