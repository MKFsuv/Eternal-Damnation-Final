using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

public struct Tank
{
    public Vector3 Pos, Anchor, RamDir;
    public float HullYaw, TurretYaw, Hp, HpScale, Flash, Speed, Damage, Vy, Anim;
    public float ArtCd, CanCd, CanCharge, BurstT, FlameT, FlameCd, FlameTick, RamCd, RamWind, RamT;
    public float StuckT, FlowT, NoLosT, LosT, ReanchorT, FxT;
    public int Stage, BurstLeft;
    public bool Alive, HasAnchor, Los;
}

/// <summary>
/// Mech Tanks (owner decisions): slow, heavy, hold lanes by ANCHORING at chokepoints near the player
/// (ramp feet, stair feet, under bridges, wall ends, terrain ramps), relocating when the player gets far away
/// or out of sight. Armour = SIMPLE DAMAGE STAGES: every weapon does reduced damage until a stage breaks
/// (Full Armour 35% → Armour Broken 60% → Core Exposed 100% → destroyed). ALL THREE attacks:
/// artillery shells with a ground marker (long range, over walls), twin cannon bursts + a telegraphed ram
/// (mid range), and a flamethrower that leaves burning ground (close range). Numbers are PROPOSALS to tune.
/// </summary>
public sealed class Tanks
{
    public const int Max = 8;
    public const float HitRadius = 2.1f, Radius = 2.0f, FlameDps = 30f;
    public static readonly float[] StagePool = { 16f, 12f, 10f };
    public static readonly float[] StageMult = { 0.35f, 0.6f, 1f };
    public static readonly string[] StageNames = { "FULL ARMOUR", "ARMOUR BROKEN", "CORE EXPOSED" };
    static readonly Color PlateColor = new(124, 112, 146);

    public readonly Tank[] T = new Tank[Max];
    public int Alive { get; private set; }

    Feedback _fx;
    Sfx _sfx;
    readonly Vector3[] _chokes = new Vector3[256];

    public void Init(Feedback fx, Sfx sfx) { _fx = fx; _sfx = sfx; }

    public void Reset()
    {
        for (int i = 0; i < Max; i++) T[i].Alive = false;
        Alive = 0;
    }

    public bool IsAlive(int i) => T[i].Alive;
    public Vector3 CenterOf(int i) => T[i].Pos + new Vector3(0, 1.3f, 0);

    public int Spawn(Vector3 feet, float hpScale, float dmg, Random rng)
    {
        for (int i = 0; i < Max; i++)
        {
            if (T[i].Alive) continue;
            ref var t = ref T[i];
            t = default;
            t.Pos = feet;
            t.HpScale = hpScale;
            t.Hp = StagePool[0] * hpScale;
            t.Speed = 3.4f;
            t.Damage = dmg;
            t.ArtCd = 2f + rng.NextSingle() * 2f;
            t.CanCd = 1f;
            t.CanCharge = -1f;
            t.RamCd = 5f;
            t.HullYaw = t.TurretYaw = rng.NextSingle() * MathHelper.TwoPi;
            t.Alive = true;
            Alive++;
            return i;
        }
        return -1;
    }

    /// <summary>Applies damage scaled by the current armour stage. Returns true only when destroyed.</summary>
    public bool Hit(int i, float dmg, Vector3 push)
    {
        ref var t = ref T[i];
        if (!t.Alive) return false;
        t.Hp -= dmg * StageMult[t.Stage];
        t.Flash = 0.06f;
        if (t.Hp > 0f) return false;
        if (t.Stage < 2)
        {
            t.Stage++;
            t.Hp = StagePool[t.Stage] * t.HpScale;
            Vector3 c = CenterOf(i) + new Vector3(0, 0.4f, 0);
            _fx.ArmourBreak(c, t.Stage == 1 ? PlateColor : new Color(58, 52, 66));
            _fx.RequestHitStop(0.08f);
            _sfx.Clang(c);
            _sfx.Boom(c);
            return false;
        }
        t.Alive = false;
        Alive--;
        return true;
    }

    /// <summary>Nearest tank within range (for the HUD armour bar).</summary>
    public bool Nearest(Vector3 from, float maxDist, out int stage, out float frac)
    {
        stage = 0; frac = 0f;
        float best = maxDist * maxDist;
        int bi = -1;
        for (int i = 0; i < Max; i++)
        {
            if (!T[i].Alive) continue;
            float d2 = Vector3.DistanceSquared(T[i].Pos, from);
            if (d2 < best) { best = d2; bi = i; }
        }
        if (bi < 0) return false;
        stage = T[bi].Stage;
        frac = MathHelper.Clamp(T[bi].Hp / (StagePool[stage] * T[bi].HpScale), 0f, 1f);
        return true;
    }

    /// <summary>Tanks are solid: push a body (player) out of their hulls.</summary>
    public void PushOut(ref Vector3 pos, float radius)
    {
        for (int i = 0; i < Max; i++)
        {
            ref var t = ref T[i];
            if (!t.Alive || MathF.Abs(pos.Y - t.Pos.Y) > 2.6f) continue;
            float dx = pos.X - t.Pos.X, dz = pos.Z - t.Pos.Z, min = Radius + radius, d2 = dx * dx + dz * dz;
            if (d2 >= min * min || d2 < 1e-6f) continue;
            float d = MathF.Sqrt(d2);
            pos.X = t.Pos.X + dx / d * min;
            pos.Z = t.Pos.Z + dz / d * min;
        }
    }

    // ---------------------------------------------------------------- AI

    void PickAnchor(ref Tank t, int self, Player p, World world, FlowField flow)
    {
        int n = world.CollectChokes(p.Pos, 36f, _chokes);
        float best = float.MaxValue;
        bool found = false;
        Vector3 bestP = t.Pos;
        for (int k = 0; k < n; k++)
        {
            Vector3 c = _chokes[k];
            float dp = Flat(c, p.Pos);
            if (dp < 10f || dp > 36f || !flow.Reachable(c.X, c.Z, out _)) continue;
            bool taken = false;
            for (int j = 0; j < Max; j++)
                if (j != self && T[j].Alive && T[j].HasAnchor && Flat(T[j].Anchor, c) < 8f) { taken = true; break; }
            if (taken) continue;
            float score = MathF.Abs(dp - 20f) + 0.35f * Flat(c, t.Pos);
            if (score < best) { best = score; bestP = c; found = true; }
        }
        if (!found)
        {
            // Open-ground fallback: hold ~20 m from the player on the tank's side.
            Vector3 away = t.Pos - p.Pos; away.Y = 0;
            float len = away.Length();
            Vector3 dir = len > 0.1f ? away / len : Vector3.UnitX;
            for (int a = 0; a < 6 && !found; a++)
            {
                float ang = (a % 2 == 0 ? 1 : -1) * (a / 2) * 0.45f;
                Vector3 d = Vector3.Transform(dir, Matrix.CreateRotationY(ang));
                Vector3 c = p.Pos + d * 20f;
                if (flow.Reachable(c.X, c.Z, out float h)) { bestP = new Vector3(c.X, h, c.Z); found = true; }
            }
        }
        t.Anchor = bestP;
        t.HasAnchor = true;
    }

    static float Flat(Vector3 a, Vector3 b)
    {
        float dx = a.X - b.X, dz = a.Z - b.Z;
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    public void Update(float dt, Player p, World world, FlowField flow, Projectiles proj, FireZones fires, Horde horde,
                       Vector3 shieldC, float shieldR, Random rng)
    {
        Vector3 chest = p.Pos + new Vector3(0, 1.1f, 0);
        bool playerShielded = shieldR > 0f;
        for (int i = 0; i < Max; i++)
        {
            ref var t = ref T[i];
            if (!t.Alive) continue;
            t.Flash -= dt; t.ArtCd -= dt; t.CanCd -= dt; t.FlameCd -= dt; t.RamCd -= dt; t.ReanchorT -= dt;
            t.FlowT -= dt; t.LosT -= dt; t.FxT -= dt; t.BurstT -= dt;

            float dx = p.Pos.X - t.Pos.X, dz = p.Pos.Z - t.Pos.Z;
            float dist = MathF.Sqrt(dx * dx + dz * dz);
            if (dist > 120f) { t.Alive = false; Alive--; continue; }
            Vector3 toP = dist > 1e-3f ? new Vector3(dx / dist, 0, dz / dist) : Vector3.UnitZ;
            Vector3 turretBase = t.Pos + new Vector3(0, Models.TankTurretHeight, 0);

            // Line of sight (throttled).
            if (t.LosT <= 0f)
            {
                t.LosT = 0.25f;
                Vector3 eye = turretBase + new Vector3(0, 0.9f, 0);
                Vector3 to = chest - eye;
                float len = to.Length();
                t.Los = len < 0.1f || world.Raycast(eye, to / len, 1.2f, len) >= len - 0.5f;
            }
            t.NoLosT = t.Los ? 0f : t.NoLosT + dt;

            // Anchor management: hold a chokepoint near the player; relocate when it stops being useful.
            float anchorToPlayer = t.HasAnchor ? Flat(t.Anchor, p.Pos) : 0f;
            if (t.ReanchorT <= 0f && (!t.HasAnchor || anchorToPlayer > 42f || anchorToPlayer < 7f || t.NoLosT > 6f))
            {
                PickAnchor(ref t, i, p, world, flow);
                t.ReanchorT = 3f;
            }

            Vector3 hullFwd = new(MathF.Sin(t.HullYaw), 0, MathF.Cos(t.HullYaw));
            bool busy = t.RamWind > 0f || t.RamT > 0f;

            if (t.RamWind > 0f)
            {
                // Ram wind-up: engine revs, exhaust flares, lights pulse (the telegraph).
                t.RamWind -= dt;
                if (t.FxT <= 0f) { t.FxT = 0.05f; _fx.Flame(t.Pos - hullFwd * 2.2f + new Vector3(0, 1.2f, 0), -hullFwd + Vector3.Up * 0.4f, 6f); }
                if (t.RamWind <= 0f) t.RamT = 1.6f;
            }
            else if (t.RamT > 0f)
            {
                t.RamT -= dt;
                Vector3 before = t.Pos;
                world.Move(ref t.Pos, new Vector2(t.RamDir.X, t.RamDir.Z) * 13f * dt, Radius, 2.6f, 0.7f);
                float moved = Flat(before, t.Pos);
                t.Anim += moved;
                Vector3 front = t.Pos + t.RamDir * 2.1f + new Vector3(0, 0.8f, 0);
                horde.DamageSphere(front, 2.3f, 6f, 14f, 6f, credit: false); // crushes AI in the lane
                bool end = moved < 13f * dt * 0.4f || t.RamT <= 0f;
                if (playerShielded && Vector3.Distance(front, shieldC) < shieldR + 1.2f)
                {
                    _fx.Burst(front, new Color(255, 210, 120), 16, 8f);
                    end = true;
                }
                else if (!p.Dead && Vector3.Distance(front, chest) < 2.7f)
                {
                    if (p.Damage(t.Damage * 2.2f)) { _fx.HurtFlash = 1f; _fx.PendingHurtSound = true; }
                    p.Lunge(Vector3.Normalize(t.RamDir + toP * 0.5f), 22f, 0.22f);
                    _fx.AddShake(0.7f);
                    end = true;
                }
                if (end)
                {
                    if (moved < 13f * dt * 0.4f) { _fx.Burst(front, new Color(255, 200, 80), 12, 7f); _sfx.Clang(front); _fx.AddShake(0.25f); }
                    t.RamT = 0f;
                    t.RamCd = 9f + rng.NextSingle() * 3f;
                    t.ReanchorT = 0f;
                    t.HasAnchor = false;
                }
            }
            else
            {
                // Drive toward the anchor (tank steering: turn, then roll); park and face the player when there.
                Vector3 toA = t.Anchor - t.Pos; toA.Y = 0;
                float dA = toA.Length();
                float desiredYaw = t.HullYaw, throttle = 0f;
                if (t.HasAnchor && dA > 2.5f)
                {
                    Vector2 dir = new(toA.X / dA, toA.Z / dA);
                    if (t.FlowT > 0f && flow.Sample(t.Pos, out Vector2 f, out _)) dir = f;
                    desiredYaw = MathF.Atan2(dir.X, dir.Y);
                    throttle = 1f;
                }
                else desiredYaw = MathF.Atan2(toP.X, toP.Z);
                float diff = MathHelper.WrapAngle(desiredYaw - t.HullYaw);
                t.HullYaw += MathHelper.Clamp(diff, -1.1f * dt, 1.1f * dt);
                float align = MathF.Cos(diff);
                float speed = throttle * t.Speed * MathF.Max(0f, align) * (t.FlameT > 0f ? 0.4f : 1f);
                hullFwd = new Vector3(MathF.Sin(t.HullYaw), 0, MathF.Cos(t.HullYaw));
                Vector3 before = t.Pos;
                world.Move(ref t.Pos, new Vector2(hullFwd.X, hullFwd.Z) * speed * dt, Radius, 2.6f, 0.7f);
                float moved = Flat(before, t.Pos);
                t.Anim += moved;
                if (throttle > 0f && align > 0.7f && moved < speed * dt * 0.3f) t.StuckT += dt;
                else t.StuckT = MathF.Max(0f, t.StuckT - dt);
                if (t.StuckT > 1.2f) { t.FlowT = 3f; t.StuckT = 0f; }
            }

            // Shield pushes the hull away; tanks shove drones out of their way.
            if (playerShielded)
            {
                float sx = t.Pos.X - shieldC.X, sz = t.Pos.Z - shieldC.Z, s2 = sx * sx + sz * sz, sr = shieldR + Radius;
                if (s2 < sr * sr && s2 > 1e-6f) { float s = MathF.Sqrt(s2); t.Pos.X = shieldC.X + sx / s * sr; t.Pos.Z = shieldC.Z + sz / s * sr; }
            }
            var drones = horde.Drones.D;
            for (int j = 0; j < Drones.Max; j++)
            {
                ref var d = ref drones[j];
                if (!d.Alive) continue;
                float ox = d.Pos.X - t.Pos.X, oz = d.Pos.Z - t.Pos.Z, o2 = ox * ox + oz * oz, mr = Radius + 0.45f;
                if (o2 >= mr * mr || o2 < 1e-6f || MathF.Abs(d.Pos.Y - t.Pos.Y) > 2.5f) continue;
                float o = MathF.Sqrt(o2);
                d.Pos.X = t.Pos.X + ox / o * mr;
                d.Pos.Z = t.Pos.Z + oz / o * mr;
            }

            // Ground / gravity.
            float g = world.GroundHeight(t.Pos.X, t.Pos.Z, t.Pos.Y);
            if (t.Pos.Y > g + 0.3f) { t.Vy -= 30f * dt; t.Pos.Y += t.Vy * dt; if (t.Pos.Y <= g) { t.Pos.Y = g; t.Vy = 0f; } }
            else { t.Pos.Y = g; t.Vy = 0f; }

            // Turret tracks the player.
            float tdiff = MathHelper.WrapAngle(MathF.Atan2(toP.X, toP.Z) - t.TurretYaw);
            t.TurretYaw += MathHelper.Clamp(tdiff, -2.0f * dt, 2.0f * dt);
            Matrix trot = Matrix.CreateRotationY(t.TurretYaw);
            Vector3 turretFwd = new(MathF.Sin(t.TurretYaw), 0, MathF.Cos(t.TurretYaw));
            bool aimed = MathF.Abs(tdiff) < 0.25f;

            // Damage-stage smoke and fire.
            if (t.FxT <= 0f && !busy)
            {
                t.FxT = t.Stage == 2 ? 0.12f : 0.3f;
                if (t.Stage >= 1) _fx.SmokePuff(t.Pos + Vector3.Transform(new Vector3(0, 1.5f, -1.9f), Matrix.CreateRotationY(t.HullYaw)));
                if (t.Stage == 2) _fx.Burning(t.Pos + Vector3.Transform(Models.TankCoreLocal, Matrix.CreateRotationY(t.HullYaw)), 0.4f);
            }

            if (World.OnSlag(t.Pos) && Hit(i, 2f * dt, Vector3.Zero))
            {
                _fx.TankDeath(t.Pos);
                _sfx.Boom(t.Pos);
                continue;
            }

            if (p.Dead || busy) { t.CanCharge = -1f; t.FlameT = 0f; continue; }

            // ---- Flamethrower (close) ----
            if (t.FlameT > 0f)
            {
                t.FlameT -= dt;
                Vector3 nozzle = turretBase + Vector3.Transform(Models.TankNozzle, trot);
                Vector3 to = chest - nozzle;
                float dl = to.Length();
                Vector3 fdir = Vector3.Normalize(Vector3.Lerp(turretFwd, to / MathF.Max(dl, 0.01f), 0.6f));
                _fx.Flame(nozzle, fdir, 16f);
                t.FlameTick -= dt;
                if (t.FlameTick <= 0f)
                {
                    t.FlameTick = 0.25f;
                    _sfx.Flame(nozzle);
                    if (!playerShielded && dl < 9.5f && Vector3.Dot(to / dl, fdir) > 0.85f)
                    {
                        p.Burn(FlameDps * 0.25f);
                        _fx.HurtFlash = MathF.Max(_fx.HurtFlash, 0.8f);
                    }
                    Vector3 end = nozzle + fdir * MathF.Min(MathF.Max(dl, 3f), 8.5f);
                    fires.Add(new Vector3(end.X, world.GroundHeight(end.X, end.Z, end.Y + 0.5f), end.Z), 1.8f, 4.5f);
                    horde.DamageArc(nozzle, new Vector3(fdir.X, 0, fdir.Z), 8.5f, 0.85f, 1f, 2f, 0f, credit: false);
                }
                if (t.FlameT <= 0f) t.FlameCd = 3.5f;
                continue;
            }
            if (dist < 9f && t.Los && t.FlameCd <= 0f && aimed)
            {
                t.FlameT = 2.2f;
                t.FlameTick = 0f;
                continue;
            }

            // ---- Ram (mid range, when lined up) ----
            if (t.RamCd <= 0f && t.CanCharge < 0f && dist > 6f && dist < 16f && MathF.Abs(p.Pos.Y - t.Pos.Y) < 2f && t.Los
                && Vector3.Dot(hullFwd, toP) > 0.85f)
            {
                t.RamWind = 0.7f;
                t.RamDir = hullFwd;
                _sfx.Rev(t.Pos);
                continue;
            }

            // ---- Twin cannon burst (mid range, needs line of sight; barrels glow first) ----
            if (t.CanCharge >= 0f)
            {
                t.CanCharge += dt;
                if (t.CanCharge >= 0.45f && t.BurstT <= 0f)
                {
                    Vector3 muzzle = turretBase + Vector3.Transform(t.BurstLeft == 2 ? Models.TankCannonL : Models.TankCannonR, trot);
                    Vector3 to = chest - muzzle;
                    float travel = to.Length() / 36f;
                    Vector3 target = chest + new Vector3(p.Vel.X, 0, p.Vel.Z) * travel * 0.3f;
                    proj.TankCannon(muzzle, Vector3.Normalize(target - muzzle) * 36f, t.Damage * 1.3f);
                    _sfx.TankCannon(muzzle);
                    _fx.Burst(muzzle, new Color(255, 160, 60), 10, 6f);
                    _fx.SmokePuff(muzzle);
                    t.BurstLeft--;
                    t.BurstT = 0.22f;
                    if (t.BurstLeft <= 0) { t.CanCharge = -1f; t.CanCd = 3.2f + rng.NextSingle(); }
                }
            }
            else if (dist > 8f && dist < 34f && t.Los && t.CanCd <= 0f && aimed)
            {
                t.CanCharge = 0f;
                t.BurstLeft = 2;
                t.BurstT = 0f;
            }

            // ---- Artillery (long range; lobbed over walls, landing spot marked on the ground) ----
            if (t.ArtCd <= 0f && dist > 11f && dist < 60f)
            {
                Vector3 target = p.Pos + new Vector3(p.Vel.X, 0, p.Vel.Z) * 0.6f;
                target.Y = world.GroundHeight(target.X, target.Z, p.Pos.Y + 1f);
                Vector3 mortar = turretBase + Vector3.Transform(Models.TankMortar, trot);
                proj.TankArtillery(mortar, target, 1.8f, t.Damage * 1.8f);
                _sfx.TankCannon(mortar);
                _fx.SmokePuff(mortar); _fx.SmokePuff(mortar);
                _fx.Burst(mortar, new Color(255, 140, 50), 8, 5f);
                t.ArtCd = 4.5f + rng.NextSingle() * 1.5f;
            }
        }
    }

    public void Draw(DynamicBatch lit, DynamicBatch glow, Models m, Vector3 camPos, float time)
    {
        for (int i = 0; i < Max; i++)
        {
            ref var t = ref T[i];
            if (!t.Alive) continue;
            float cdx = t.Pos.X - camPos.X, cdz = t.Pos.Z - camPos.Z;
            if (cdx * cdx + cdz * cdz > (Renderer3D.FogEnd + 10f) * (Renderer3D.FogEnd + 10f)) continue;

            float shake = t.RamWind > 0f ? 0.06f * MathF.Sin(time * 80f) : 0f;
            Vector3 bob = new(shake, 0.03f * MathF.Sin(t.Anim * 6f), 0);
            Color tint = t.Stage == 0 ? Color.White : t.Stage == 1 ? new Color(200, 190, 200) : new Color(160, 140, 150);
            float flash = t.Flash > 0f ? 0.7f : 0f;

            Matrix hull = Matrix.CreateRotationY(t.HullYaw);
            hull.Translation = t.Pos + bob;
            lit.Add(m.TankHull, ref hull, tint, flash);
            if (t.Stage == 0) lit.Add(m.TankPlates, ref hull, Color.White, flash);

            Matrix tur = Matrix.CreateRotationY(t.TurretYaw);
            tur.Translation = t.Pos + bob + new Vector3(0, Models.TankTurretHeight, 0);
            lit.Add(m.TankTurret, ref tur, tint, flash);
            if (t.Stage == 0) lit.Add(m.TankTurretPlates, ref tur, Color.White, flash);

            float warn = t.RamWind > 0f || t.CanCharge >= 0f ? 0.5f + 0.5f * MathF.Sin(time * 30f) : 0f;
            glow.Add(m.TankLights, ref tur, new Color(255, (int)(30 + 150 * warn), (int)(20 + 60 * warn)));

            if (t.Stage >= 1)
            {
                float pulse = t.Stage == 2 ? 0.8f + 0.35f * MathF.Sin(time * 9f) : 0.7f;
                Matrix core = Matrix.CreateScale(pulse) * Matrix.CreateRotationY(time * 2f);
                core.Translation = t.Pos + bob + Vector3.Transform(Models.TankCoreLocal, Matrix.CreateRotationY(t.HullYaw));
                glow.Add(m.TankCore, ref core, t.Stage == 2 ? new Color(255, 50, 90) : new Color(120, 20, 40));
            }

            if (t.CanCharge >= 0f)
            {
                float c = MathF.Min(1f, t.CanCharge / 0.45f);
                for (int s = 0; s < 2; s++)
                {
                    Matrix mw = Matrix.CreateScale(0.3f + 0.5f * c);
                    mw.Translation = t.Pos + bob + new Vector3(0, Models.TankTurretHeight, 0)
                                     + Vector3.Transform(s == 0 ? Models.TankCannonL : Models.TankCannonR, Matrix.CreateRotationY(t.TurretYaw));
                    glow.Add(m.HunterMuzzle, ref mw, new Color(255, 140, 40) * c);
                }
            }
            // Flamethrower pilot light.
            Matrix pl = Matrix.CreateScale(0.12f + 0.04f * MathF.Sin(time * 25f));
            pl.Translation = t.Pos + bob + new Vector3(0, Models.TankTurretHeight, 0) + Vector3.Transform(Models.TankNozzle, Matrix.CreateRotationY(t.TurretYaw));
            glow.Add(m.Shard, ref pl, new Color(80, 140, 255));
        }
    }
}
