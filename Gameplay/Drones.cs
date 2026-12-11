using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

public struct Drone
{
    public Vector3 Pos, Vel; // Pos.Y = feet (ground contact); body hovers above
    public float Hp, Yaw, Anim, Flash, AttackCd, Swirl, Speed, Damage, Vy;
    public bool Alive;
}

/// <summary>
/// Swarm Drones: fast, fragile, attack in numbers, surround the player and force movement.
/// Follow the shared flow field over the multi-level world (ramps, stairs, ledge drops), collide with solids,
/// burn in slag. Pooled struct array + spatial-grid separation; sphere hit colliders.
/// </summary>
public sealed class Drones
{
    public const int Max = 600;
    public const float HitRadius = 0.75f, BodyHeight = 0.15f, Hover = 0.45f, Radius = 0.45f;
    const float SepRadius = 1.3f, ContactRange = 1.25f, FarLod = 45f, MaxSlope = 1.0f;

    public readonly Drone[] D = new Drone[Max];
    readonly int[] _free = new int[Max];
    int _freeCount;
    readonly SpatialGrid _grid = new(Max);
    public int Alive { get; private set; }

    public void Reset()
    {
        for (int i = 0; i < Max; i++) D[i].Alive = false;
        _freeCount = 0;
        for (int i = Max - 1; i >= 0; i--) _free[_freeCount++] = i;
        Alive = 0;
    }

    public int Spawn(Vector3 feet, float hp, float speed, float dmg, Random rng)
    {
        if (_freeCount == 0) return -1;
        int i = _free[--_freeCount];
        ref var d = ref D[i];
        d.Pos = feet;
        d.Vel = Vector3.Zero;
        d.Vy = 0f;
        d.Hp = hp;
        d.Speed = speed * (0.9f + rng.NextSingle() * 0.25f);
        d.Damage = dmg;
        d.Anim = rng.NextSingle() * 10f;
        d.Flash = 0f;
        d.AttackCd = 0.5f;
        d.Swirl = (rng.NextSingle() * 2f - 1f) * 0.6f;
        d.Yaw = 0f;
        d.Alive = true;
        Alive++;
        return i;
    }

    void Remove(int i)
    {
        D[i].Alive = false;
        _free[_freeCount++] = i;
        Alive--;
    }

    /// <summary>Centre of the hit sphere.</summary>
    public static Vector3 Center(in Drone d) => d.Pos + new Vector3(0, Hover + BodyHeight, 0);
    public bool IsAlive(int i) => D[i].Alive;
    public Vector3 CenterOf(int i) => Center(D[i]);

    public void Update(float dt, Player p, World world, FlowField flow, Feedback fx, Vector3 shieldC, float shieldR)
    {
        Vector3 pp = p.Pos;
        _grid.Clear(pp.X, pp.Z);
        for (int i = 0; i < Max; i++)
            if (D[i].Alive) _grid.Insert(i, D[i].Pos.X, D[i].Pos.Z);

        float k = MathF.Min(1f, 7f * dt);
        for (int i = 0; i < Max; i++)
        {
            ref var d = ref D[i];
            if (!d.Alive) continue;
            d.Flash -= dt;
            d.AttackCd -= dt;
            d.Anim += dt;

            float dx = pp.X - d.Pos.X, dz = pp.Z - d.Pos.Z;
            float dist = MathF.Sqrt(dx * dx + dz * dz);
            if (dist > 100f) { Remove(i); continue; } // outran: the spawner refills ahead of the player
            float nx = dist > 1e-4f ? dx / dist : 0f, nz = dist > 1e-4f ? dz / dist : 1f;

            // Steering: flow field around obstacles; straight in (with swirl) when close or off-field.
            float tx, tz;
            bool sameLevel = MathF.Abs(pp.Y - d.Pos.Y) < 1.5f;
            if ((dist > 6f || !sameLevel) && flow.Sample(d.Pos, out Vector2 fdir, out _))
            {
                tx = fdir.X; tz = fdir.Y;
            }
            else
            {
                float sw = dist > 5f ? d.Swirl : 0f;
                tx = nx - nz * sw; tz = nz + nx * sw;
                float tl = MathF.Sqrt(tx * tx + tz * tz);
                tx /= tl; tz /= tl;
            }
            float spd = d.Speed * (dist < 3.5f ? 1.35f : 1f) * (p.Dead ? 0.15f : 1f);
            tx *= spd; tz *= spd;

            // Separation from neighbours on the same level.
            float sx = 0f, sz = 0f;
            int cx = _grid.CellX(d.Pos.X), cz = _grid.CellZ(d.Pos.Z);
            for (int gz = cz - 1; gz <= cz + 1; gz++)
            {
                if ((uint)gz >= SpatialGrid.Dim) continue;
                for (int gx = cx - 1; gx <= cx + 1; gx++)
                {
                    if ((uint)gx >= SpatialGrid.Dim) continue;
                    for (int j = _grid.Head[gz * SpatialGrid.Dim + gx]; j != -1; j = _grid.Next[j])
                    {
                        if (j == i) continue;
                        float ox = d.Pos.X - D[j].Pos.X, oz = d.Pos.Z - D[j].Pos.Z;
                        float o2 = ox * ox + oz * oz;
                        if (o2 >= SepRadius * SepRadius || o2 < 1e-6f) continue;
                        if (MathF.Abs(d.Pos.Y - D[j].Pos.Y) > 1.5f) continue;
                        float o = MathF.Sqrt(o2);
                        float push = (SepRadius - o) / o;
                        sx += ox * push; sz += oz * push;
                    }
                }
            }
            tx += sx * 7f; tz += sz * 7f;

            d.Vel.X += (tx - d.Vel.X) * k;
            d.Vel.Z += (tz - d.Vel.Z) * k;
            world.Move(ref d.Pos, new Vector2(d.Vel.X, d.Vel.Z) * dt, Radius, 1.0f, MaxSlope);

            // Never overlap the player (same level).
            float qx = d.Pos.X - pp.X, qz = d.Pos.Z - pp.Z;
            float q2 = qx * qx + qz * qz;
            const float minD = 0.95f;
            if (q2 < minD * minD && q2 > 1e-6f && MathF.Abs(d.Pos.Y - pp.Y) < 1.5f)
            {
                float q = MathF.Sqrt(q2);
                d.Pos.X = pp.X + qx / q * minD;
                d.Pos.Z = pp.Z + qz / q * minD;
            }

            // Shield bubble keeps them out.
            if (shieldR > 0f)
            {
                float sx2 = d.Pos.X - shieldC.X, sz2 = d.Pos.Z - shieldC.Z;
                float s2 = sx2 * sx2 + sz2 * sz2, sr = shieldR + Radius;
                if (s2 < sr * sr && MathF.Abs(d.Pos.Y - shieldC.Y) < shieldR && s2 > 1e-6f)
                {
                    float s = MathF.Sqrt(s2);
                    d.Pos.X = shieldC.X + sx2 / s * sr;
                    d.Pos.Z = shieldC.Z + sz2 / s * sr;
                    d.Vel.X = sx2 / s * 4f; d.Vel.Z = sz2 / s * 4f;
                }
            }

            // Vertical: stick to ground / fall off ledges.
            float g = world.GroundHeight(d.Pos.X, d.Pos.Z, d.Pos.Y);
            if (d.Pos.Y > g + 0.3f)
            {
                d.Vy -= 30f * dt;
                d.Pos.Y += d.Vy * dt;
                if (d.Pos.Y <= g) { d.Pos.Y = g; d.Vy = 0f; }
            }
            else { d.Pos.Y = g; d.Vy = 0f; }

            d.Yaw = MathF.Atan2(nx, nz);

            // Slag burns AI too.
            if (World.OnSlag(d.Pos))
            {
                d.Hp -= 4f * dt;
                d.Flash = 0.05f;
                if (d.Hp <= 0f)
                {
                    fx.DroneDeath(d.Pos + new Vector3(0, Hover, 0), Vector3.UnitY);
                    Remove(i);
                    continue;
                }
            }

            if (dist < ContactRange && shieldR <= 0f && MathF.Abs(pp.Y - d.Pos.Y) < 1.6f && d.AttackCd <= 0f && !p.Dead)
            {
                d.AttackCd = 0.9f;
                d.Vel.X -= nx * 5f; d.Vel.Z -= nz * 5f; // bounce off after the bite
                if (p.Damage(d.Damage))
                {
                    fx.AddShake(0.35f);
                    fx.HurtFlash = 1f;
                    fx.PendingHurtSound = true;
                }
            }
        }
    }

    /// <summary>Nearest drone hit by the ray within [tMin, tMax], or -1.</summary>
    public int Raycast(Vector3 o, Vector3 dir, float tMin, float tMax, out float tHit)
    {
        int best = -1;
        tHit = tMax;
        const float r2 = HitRadius * HitRadius;
        for (int i = 0; i < Max; i++)
        {
            ref var d = ref D[i];
            if (!d.Alive) continue;
            Vector3 l = Center(d) - o;
            float tc = Vector3.Dot(l, dir);
            if (tc < tMin - HitRadius || tc > tHit + HitRadius) continue;
            float d2 = l.LengthSquared() - tc * tc;
            if (d2 > r2) continue;
            float t0 = tc - MathF.Sqrt(r2 - d2);
            if (t0 < tMin) t0 = tc;
            if (t0 < tMin || t0 >= tHit) continue;
            best = i;
            tHit = t0;
        }
        return best;
    }

    /// <summary>Returns true if the drone died. Caller handles kill feedback.</summary>
    public bool Hit(int i, float dmg, Vector3 push)
    {
        ref var d = ref D[i];
        if (!d.Alive) return false;
        d.Hp -= dmg;
        d.Flash = 0.07f;
        d.Vel.X += push.X;
        d.Vel.Z += push.Z;
        if (push.Y > 0f) { d.Vy = MathF.Max(d.Vy, push.Y); d.Pos.Y += 0.35f; } // launched (uppercuts, blasts)
        if (d.Hp > 0f) return false;
        Remove(i);
        return true;
    }

    public void Draw(DynamicBatch lit, DynamicBatch glow, Models m, Vector3 camPos)
    {
        for (int i = 0; i < Max; i++)
        {
            ref var d = ref D[i];
            if (!d.Alive) continue;
            float cdx = d.Pos.X - camPos.X, cdz = d.Pos.Z - camPos.Z;
            float dist = MathF.Sqrt(cdx * cdx + cdz * cdz);
            if (dist > Renderer3D.FogEnd + 6f) continue; // fully fogged: skip
            Vector3 body = d.Pos + new Vector3(0, Hover + 0.08f * MathF.Sin(d.Anim * 9f + i), 0);
            if (dist < 3.2f && MathF.Abs(body.Y - camPos.Y) < 4f) continue; // hugging the lens: hide so the horde stays readable
            Matrix w = Matrix.CreateRotationY(d.Yaw);
            w.Translation = body;
            CpuMesh mesh = dist > FarLod ? m.DroneLow : (((int)(d.Anim * 10f) & 1) == 0 ? m.DroneA : m.DroneB);
            lit.Add(mesh, ref w, Color.White, d.Flash > 0f ? 0.85f : 0f);
            float fade = MathHelper.Clamp(1f - (dist - 40f) / 34f, 0f, 1f);
            if (fade > 0f) glow.Add(m.DroneEye, ref w, new Color((int)(255 * fade), (int)(30 * fade), (int)(18 * fade)));
        }
    }
}
