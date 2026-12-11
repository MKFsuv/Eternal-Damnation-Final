using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

public struct Hunter
{
    public Vector3 Pos, Vel, AimPoint; // Pos = feet
    public float Hp, Yaw, Anim, Flash, FireCd, Charge, Strafe, StrafeT, Speed, Damage, Vy;
    public bool Alive;
}

/// <summary>
/// Hunter-Killers: persistent ranged trackers that punish standing still.
/// They follow the flow field until in range, then hold 12–26 m, strafe, and fire telegraphed plasma bolts:
/// a red targeting laser during a 0.65 s charge, then a bolt aimed where you are (with only a slight lead).
/// Keep moving and you dodge it; stand still and you eat it. They need line of sight to shoot.
/// </summary>
public sealed class Hunters
{
    public const int Max = 48;
    public const float HitRadius = 0.85f, Radius = 0.6f, ChargeTime = 0.65f, BoltSpeed = 30f;
    const float MinRange = 12f, MaxRange = 26f, ShootRange = 42f;

    public readonly Hunter[] H = new Hunter[Max];
    public int Alive { get; private set; }

    public void Reset()
    {
        for (int i = 0; i < Max; i++) H[i].Alive = false;
        Alive = 0;
    }

    public bool IsAlive(int i) => H[i].Alive;
    public Vector3 CenterOf(int i) => H[i].Pos + new Vector3(0, 1.45f, 0);

    public int Spawn(Vector3 feet, float hp, float speed, float dmg, Random rng)
    {
        for (int i = 0; i < Max; i++)
        {
            if (H[i].Alive) continue;
            ref var h = ref H[i];
            h = default;
            h.Pos = feet;
            h.Hp = hp;
            h.Speed = speed * (0.9f + rng.NextSingle() * 0.2f);
            h.Damage = dmg;
            h.FireCd = 1.5f + rng.NextSingle() * 1.5f;
            h.Charge = -1f;
            h.Strafe = rng.NextSingle() < 0.5f ? -1f : 1f;
            h.StrafeT = 2f + rng.NextSingle() * 2f;
            h.Anim = rng.NextSingle() * 5f;
            h.Alive = true;
            Alive++;
            return i;
        }
        return -1;
    }

    public bool Hit(int i, float dmg, Vector3 push)
    {
        ref var h = ref H[i];
        if (!h.Alive) return false;
        h.Hp -= dmg;
        h.Flash = 0.08f;
        h.Vel.X += push.X * 0.4f; // heavy: shrugs off most knockback
        h.Vel.Z += push.Z * 0.4f;
        if (push.Y > 6f) { h.Vy = push.Y * 0.4f; h.Pos.Y += 0.2f; }
        if (h.Hp > 0f) return false;
        h.Alive = false;
        Alive--;
        return true;
    }

    public void Update(float dt, Player p, World world, FlowField flow, Projectiles proj, Feedback fx, Sfx sfx,
                       Vector3 shieldC, float shieldR, Random rng)
    {
        Vector3 chest = p.Pos + new Vector3(0, 1.2f, 0);
        float k = MathF.Min(1f, 6f * dt);
        for (int i = 0; i < Max; i++)
        {
            ref var h = ref H[i];
            if (!h.Alive) continue;
            h.Flash -= dt;
            h.FireCd -= dt;
            h.StrafeT -= dt;
            if (h.StrafeT <= 0f) { h.Strafe = -h.Strafe; h.StrafeT = 2f + rng.NextSingle() * 2.5f; }

            float dx = p.Pos.X - h.Pos.X, dz = p.Pos.Z - h.Pos.Z;
            float dist = MathF.Sqrt(dx * dx + dz * dz);
            if (dist > 110f) { h.Alive = false; Alive--; continue; }
            float nx = dist > 1e-4f ? dx / dist : 0f, nz = dist > 1e-4f ? dz / dist : 1f;

            // Movement: approach via flow field / back off / strafe. Planted while charging.
            float tx = 0f, tz = 0f;
            bool charging = h.Charge >= 0f;
            if (!charging && !p.Dead)
            {
                if (dist > MaxRange || MathF.Abs(p.Pos.Y - h.Pos.Y) > 4f)
                {
                    if (flow.Sample(h.Pos, out Vector2 f, out _)) { tx = f.X; tz = f.Y; }
                    else { tx = nx; tz = nz; }
                }
                else if (dist < MinRange) { tx = -nx; tz = -nz; }
                else { tx = -nz * h.Strafe; tz = nx * h.Strafe; }
                // Keep spacing from other hunters.
                for (int j = 0; j < Max; j++)
                {
                    if (j == i || !H[j].Alive) continue;
                    float ox = h.Pos.X - H[j].Pos.X, oz = h.Pos.Z - H[j].Pos.Z, o2 = ox * ox + oz * oz;
                    if (o2 < 9f && o2 > 1e-4f) { float o = MathF.Sqrt(o2); tx += ox / o * (3f - o); tz += oz / o * (3f - o); }
                }
                float tl = MathF.Sqrt(tx * tx + tz * tz);
                if (tl > 1e-4f) { tx = tx / tl * h.Speed; tz = tz / tl * h.Speed; }
            }
            h.Vel.X += (tx - h.Vel.X) * k;
            h.Vel.Z += (tz - h.Vel.Z) * k;
            Vector3 before = h.Pos;
            bool blocked = world.Move(ref h.Pos, new Vector2(h.Vel.X, h.Vel.Z) * dt, Radius, 2.2f, 1.0f);
            if (blocked && dist >= MinRange && dist <= MaxRange) h.StrafeT = 0f; // hit a wall while strafing: turn around
            if (shieldR > 0f)
            {
                float sx = h.Pos.X - shieldC.X, sz = h.Pos.Z - shieldC.Z, s2 = sx * sx + sz * sz, sr = shieldR + Radius;
                if (s2 < sr * sr && s2 > 1e-6f) { float s = MathF.Sqrt(s2); h.Pos.X = shieldC.X + sx / s * sr; h.Pos.Z = shieldC.Z + sz / s * sr; }
            }

            float g = world.GroundHeight(h.Pos.X, h.Pos.Z, h.Pos.Y);
            if (h.Pos.Y > g + 0.3f) { h.Vy -= 30f * dt; h.Pos.Y += h.Vy * dt; if (h.Pos.Y <= g) { h.Pos.Y = g; h.Vy = 0f; } }
            else { h.Pos.Y = g; h.Vy = 0f; }
            float moved = new Vector2(h.Pos.X - before.X, h.Pos.Z - before.Z).Length();
            h.Anim += moved * 1.4f;

            float targetYaw = MathF.Atan2(nx, nz);
            h.Yaw += MathHelper.WrapAngle(targetYaw - h.Yaw) * MathF.Min(1f, 8f * dt);

            if (World.OnSlag(h.Pos))
            {
                h.Hp -= 3f * dt;
                h.Flash = 0.05f;
                if (h.Hp <= 0f) { fx.HunterDeath(h.Pos, Vector3.UnitY); h.Alive = false; Alive--; continue; }
            }

            // Fire control.
            if (p.Dead) { h.Charge = -1f; continue; }
            Matrix rot = Matrix.CreateRotationY(h.Yaw);
            Vector3 eye = h.Pos + Vector3.Transform(Models.HunterEyeLocal, rot);
            if (!charging && h.FireCd <= 0f && dist < ShootRange)
            {
                Vector3 to = chest - eye;
                float len = to.Length();
                if (world.Raycast(eye, to / len, 0.3f, len) >= len - 0.3f)
                {
                    h.Charge = 0f;
                    sfx.HunterCharge(h.Pos);
                }
                else h.FireCd = 0.5f; // no line of sight: re-check soon
            }
            if (h.Charge >= 0f)
            {
                h.Charge += dt;
                h.AimPoint = chest;
                if (h.Charge >= ChargeTime)
                {
                    Vector3 muzzle = h.Pos + Vector3.Transform(Models.HunterMuzzleLocal, rot);
                    Vector3 to = chest - muzzle;
                    float travel = to.Length() / BoltSpeed;
                    Vector3 target = chest + new Vector3(p.Vel.X, 0, p.Vel.Z) * travel * 0.3f; // slight lead only
                    Vector3 dir = Vector3.Normalize(target - muzzle);
                    proj.EnemyBolt(muzzle, dir * BoltSpeed, h.Damage);
                    fx.Burst(muzzle, new Color(255, 60, 40), 6, 6f);
                    sfx.HunterShot(h.Pos);
                    h.Charge = -1f;
                    h.FireCd = 1.9f + rng.NextSingle() * 1.0f;
                }
            }
        }
    }

    public void Draw(DynamicBatch lit, DynamicBatch glow, Models m, Vector3 camPos)
    {
        for (int i = 0; i < Max; i++)
        {
            ref var h = ref H[i];
            if (!h.Alive) continue;
            float cdx = h.Pos.X - camPos.X, cdz = h.Pos.Z - camPos.Z;
            if (cdx * cdx + cdz * cdz > (Renderer3D.FogEnd + 8f) * (Renderer3D.FogEnd + 8f)) continue;
            Matrix w = Matrix.CreateRotationY(h.Yaw);
            w.Translation = h.Pos;
            CpuMesh mesh = (((int)h.Anim) & 1) == 0 ? m.HunterA : m.HunterB;
            lit.Add(mesh, ref w, Color.White, h.Flash > 0f ? 0.85f : 0f);
            float c = h.Charge >= 0f ? h.Charge / ChargeTime : 0f;
            glow.Add(m.HunterEye, ref w, new Color(255, (int)(40 + 120 * c), (int)(20 + 60 * c)));
            if (c > 0f)
            {
                Matrix rot = Matrix.CreateRotationY(h.Yaw);
                Vector3 muzzle = h.Pos + Vector3.Transform(Models.HunterMuzzleLocal, rot);
                Matrix mw = Matrix.CreateScale(0.4f + c * 0.9f);
                mw.Translation = muzzle;
                glow.Add(m.HunterMuzzle, ref mw, new Color(255, 60, 30) * c);
                // Targeting laser: the telegraph.
                Vector3 eye = h.Pos + Vector3.Transform(Models.HunterEyeLocal, rot);
                Feedback.Beam(glow, m, eye, h.AimPoint, 0.025f + 0.02f * c, new Color(255, 20, 10) * (0.35f + 0.65f * c));
            }
        }
    }
}
