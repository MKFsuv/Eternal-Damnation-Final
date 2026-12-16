using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

/// <summary>
/// Pooled projectiles:
/// - Hunter-Killer plasma bolts (hurt the player; blocked by walls and the shield)
/// - the player's Fireball (slight arc, explodes on enemies or the world)
/// - Mech Tank cannon shells (direct fire, small blast) and artillery shells (high arc, big blast, with a
///   glowing red ground marker as the telegraph — they fly over walls).
/// Hostile blasts also hurt AI caught in them (no kill credit).
/// </summary>
public sealed class Projectiles
{
    const byte None = 0, Bolt = 1, Fireball = 2, TankShell = 3, Artillery = 4, Rocket = 5, Grenade = 6, StickyBomb = 7, Mine = 8;
    public const float FireballRadius = 4.8f, FireballDamage = 4f;
    public const float ShellRadius = 2.0f, ArtilleryRadius = 4.5f, ArtilleryGravity = 14f;
    // Explosives (PROPOSAL numbers to tune in play): radius, damage.
    public const float RocketRadius = 5.5f, RocketDamage = 6f, RocketSpeed = 42f;
    public const float GrenadeRadius = 5.5f, GrenadeDamage = 6f, GrenadeFuse = 1.6f, GrenadeGravity = 18f;
    public const float StickyRadius = 6.5f, StickyDamage = 10f, StickyFuse = 1.0f;
    public const float MineRadius = 6f, MineDamage = 9f, MineTrigger = 2.2f, MineArm = 0.6f;
    public const int MaxMines = 12;

    struct P
    {
        public Vector3 Pos, Vel, Target, Offset;
        public float Life, MaxLife, Damage, Spin;
        public byte Kind;
        public bool Whistled, Stuck, Detonate;
        public EnemyKind AttachK;
        public int AttachI;
    }
    readonly P[] _p = new P[160];
    int _next;

    public void Reset() => Array.Clear(_p);

    ref P Add(byte kind, Vector3 pos, Vector3 vel, float dmg, float life)
    {
        ref var p = ref _p[_next];
        _next = (_next + 1) % _p.Length;
        p.Kind = kind; p.Pos = pos; p.Vel = vel; p.Damage = dmg; p.Life = p.MaxLife = life; p.Whistled = false;
        p.Stuck = false; p.Detonate = false; p.AttachI = -1; p.Offset = Vector3.Zero; p.Spin = 0f;
        return ref p;
    }

    public void PlayerRocket(Vector3 pos, Vector3 dir) => Add(Rocket, pos, dir * RocketSpeed, RocketDamage, 3f);
    public void PlayerGrenade(Vector3 pos, Vector3 vel) => Add(Grenade, pos, vel, GrenadeDamage, GrenadeFuse);
    public void PlayerSticky(Vector3 pos, Vector3 vel) => Add(StickyBomb, pos, vel, StickyDamage, 4f);

    /// <summary>Lobs a mine; past <see cref="MaxMines"/> live mines the oldest one goes off first.</summary>
    public void PlayerMine(Vector3 pos, Vector3 vel)
    {
        int count = 0, oldest = -1;
        for (int i = 0; i < _p.Length; i++)
        {
            if (_p[i].Kind != Mine) continue;
            count++;
            if (oldest < 0 || _p[i].Life < _p[oldest].Life) oldest = i;
        }
        if (count >= MaxMines && oldest >= 0) _p[oldest].Detonate = true;
        Add(Mine, pos, vel, MineDamage, 600f);
    }

    /// <summary>The player's own blast: kill credit, knockback, screen shake scaled by distance. No self-damage (PROPOSAL).</summary>
    static void PlayerBlast(Vector3 c, float radius, float dmg, Player player, Horde horde, Feedback fx, Sfx sfx)
    {
        horde.Explode(c, radius, dmg, 16f, credit: true);
        fx.FireExplosion(c, radius);
        sfx.Boom(c);
        float d = Vector3.Distance(c, player.Pos);
        fx.AddShake(MathHelper.Clamp(0.45f * (1f - d / 30f), 0f, 0.45f));
    }

    static readonly Color RocketSmoke = new(150, 140, 135);

    public void EnemyBolt(Vector3 pos, Vector3 vel, float dmg) => Add(Bolt, pos, vel, dmg, 3f);
    public void PlayerFireball(Vector3 pos, Vector3 vel) => Add(Fireball, pos, vel, FireballDamage, 3f);
    public void TankCannon(Vector3 pos, Vector3 vel, float dmg) => Add(TankShell, pos, vel, dmg, 2.5f);

    /// <summary>Ballistic shell that lands on `target` after `flight` seconds.</summary>
    public void TankArtillery(Vector3 pos, Vector3 target, float flight, float dmg)
    {
        Vector3 v = (target - pos) / flight;
        v.Y += 0.5f * ArtilleryGravity * flight;
        ref var p = ref Add(Artillery, pos, v, dmg, flight + 0.6f);
        p.Target = target;
    }

    public void Update(float dt, World world, Player player, Horde horde, Feedback fx, Sfx sfx, Vector3 shieldC, float shieldR)
    {
        Vector3 chest = player.Pos + new Vector3(0, 1.1f, 0);
        for (int i = 0; i < _p.Length; i++)
        {
            ref var p = ref _p[i];
            if (p.Kind == None) continue;
            p.Life -= dt;
            if (p.Kind >= Rocket) { UpdateExplosive(ref p, dt, world, player, horde, fx, sfx); continue; }
            if (p.Life <= 0f) { p.Kind = None; continue; }

            if (p.Kind == Fireball) p.Vel.Y -= 7f * dt;
            else if (p.Kind == Artillery) p.Vel.Y -= ArtilleryGravity * dt;
            Vector3 step = p.Vel * dt;
            float len = step.Length();
            Vector3 dir = step / MathF.Max(len, 1e-5f);
            float hitT = world.Raycast(p.Pos, dir, 0f, len);
            Vector3 next = p.Pos + dir * hitT;
            bool inShield = shieldR > 0f && Vector3.Distance(next, shieldC) < shieldR;

            switch (p.Kind)
            {
                case Bolt:
                    if (inShield)
                    {
                        fx.Burst(next, new Color(255, 210, 120), 8, 5f);
                        sfx.BoltHit(next);
                        p.Kind = None;
                        break;
                    }
                    if (!player.Dead && Vector3.DistanceSquared(next, chest) < 0.8f * 0.8f)
                    {
                        if (player.Damage(p.Damage)) { fx.HurtFlash = 1f; fx.AddShake(0.35f); fx.PendingHurtSound = true; }
                        fx.Burst(next, new Color(255, 60, 40), 10, 6f);
                        p.Kind = None;
                        break;
                    }
                    if (hitT < len) { fx.Burst(next, new Color(255, 60, 40), 6, 4f); sfx.BoltHit(next); p.Kind = None; break; }
                    p.Pos = next;
                    break;

                case Fireball:
                    fx.Trail(p.Pos, new Color(255, 140, 30));
                    if (horde.AnyWithin(next, 1.0f) || hitT < len)
                    {
                        horde.Explode(next, FireballRadius, p.Damage, 14f, credit: true);
                        fx.FireExplosion(next, FireballRadius);
                        sfx.Boom(next);
                        p.Kind = None;
                        break;
                    }
                    p.Pos = next;
                    break;

                case TankShell:
                    if (inShield || hitT < len || (!player.Dead && Vector3.DistanceSquared(next, chest) < 1.0f))
                    {
                        Hostile(next, ShellRadius, p.Damage, 2f, player, horde, fx, sfx, shieldC, shieldR);
                        p.Kind = None;
                        break;
                    }
                    p.Pos = next;
                    break;

                case Artillery:
                    if (!p.Whistled && p.Life < 0.6f + 0.75f) { p.Whistled = true; sfx.Whistle(p.Target); }
                    if (((i + (int)(p.Life * 60f)) & 7) == 0) fx.SmokePuff(p.Pos);
                    if (inShield || hitT < len)
                    {
                        Hostile(next, ArtilleryRadius, p.Damage, 5f, player, horde, fx, sfx, shieldC, shieldR);
                        p.Kind = None;
                        break;
                    }
                    p.Pos = next;
                    break;
            }
        }
    }

    void UpdateExplosive(ref P p, float dt, World world, Player player, Horde horde, Feedback fx, Sfx sfx)
    {
        void Blast(ref P q, float radius)
        {
            PlayerBlast(q.Pos, radius, q.Damage, player, horde, fx, sfx);
            q.Kind = None;
        }

        // Stuck/landed explosives don't fly.
        if (p.Stuck)
        {
            if (p.Kind == StickyBomb)
            {
                if (p.AttachI >= 0)
                {
                    if (horde.IsAliveAt(p.AttachK, p.AttachI)) p.Pos = horde.Center(p.AttachK, p.AttachI) + p.Offset;
                    else p.AttachI = -1; // host died: stays where it was
                }
                if (p.Life <= 0f) Blast(ref p, StickyRadius);
            }
            else if (p.Kind == Mine)
            {
                p.Spin += dt; // time since landing
                if (p.Detonate || (p.Spin > MineArm && horde.AnyWithin(p.Pos, MineTrigger))) Blast(ref p, MineRadius);
                else if (p.Life <= 0f) p.Kind = None; // fizzles after 10 minutes
            }
            return;
        }
        if (p.Detonate) { Blast(ref p, MineRadius); return; }

        float g = p.Kind switch { Rocket => 0f, Grenade => GrenadeGravity, StickyBomb => 14f, _ => 16f };
        p.Vel.Y -= g * dt;
        Vector3 step = p.Vel * dt;
        float len = step.Length();
        Vector3 dir = step / MathF.Max(len, 1e-5f);
        float hitT = world.Raycast(p.Pos, dir, 0f, len);
        Vector3 next = p.Pos + dir * hitT;
        bool hitWorld = hitT < len;

        switch (p.Kind)
        {
            case Rocket:
                fx.Trail(p.Pos, RocketSmoke);
                p.Pos = next;
                if (hitWorld || horde.AnyWithin(next, 0.8f) || p.Life <= 0f) Blast(ref p, RocketRadius);
                break;

            case Grenade:
                p.Spin += dt * 12f;
                if (horde.AnyWithin(next, 0.5f) || p.Life <= 0f) { p.Pos = next; Blast(ref p, GrenadeRadius); break; }
                if (hitWorld)
                {
                    // Bounce: back off the surface, kill most of the speed. Downward hits are floors, the rest walls.
                    p.Pos = next - dir * 0.08f;
                    if (dir.Y < -0.5f) { p.Vel.Y = -p.Vel.Y * 0.35f; p.Vel.X *= 0.6f; p.Vel.Z *= 0.6f; }
                    else { p.Vel.X = -p.Vel.X * 0.45f; p.Vel.Z = -p.Vel.Z * 0.45f; p.Vel.Y *= 0.6f; }
                }
                else p.Pos = next;
                break;

            case StickyBomb:
                p.Spin += dt * 8f;
                if (horde.FindWithin(next, 0.55f, out EnemyKind k, out int idx))
                {
                    p.Stuck = true; p.AttachK = k; p.AttachI = idx;
                    p.Offset = next - horde.Center(k, idx);
                    p.Life = StickyFuse; p.Pos = next;
                    sfx.Click();
                    break;
                }
                if (hitWorld) { p.Stuck = true; p.Pos = next - dir * 0.05f; p.Life = StickyFuse; sfx.Click(); break; }
                p.Pos = next;
                if (p.Life <= 0f) Blast(ref p, StickyRadius);
                break;

            case Mine:
                if (hitWorld)
                {
                    // Settle flat on whatever it hit (walls drop it to the ground below).
                    p.Pos = next - dir * 0.05f;
                    p.Pos.Y = world.GroundHeight(p.Pos.X, p.Pos.Z, p.Pos.Y + 0.3f) + 0.02f;
                    p.Stuck = true; p.Spin = 0f;
                    sfx.Click();
                }
                else p.Pos = next;
                break;
        }
    }

    /// <summary>Enemy explosion: hurts the player (with falloff; the shield blocks blasts from outside it) and nearby AI.</summary>
    static void Hostile(Vector3 c, float radius, float playerDmg, float aiDmg, Player player, Horde horde, Feedback fx, Sfx sfx,
                        Vector3 shieldC, float shieldR)
    {
        Vector3 chest = player.Pos + new Vector3(0, 1.0f, 0);
        float d = Vector3.Distance(c, chest);
        bool blocked = shieldR > 0f && Vector3.Distance(chest, shieldC) < shieldR && Vector3.Distance(c, shieldC) > shieldR - 0.4f;
        if (!player.Dead && !blocked && d < radius + 0.5f)
        {
            float fall = 1f - 0.6f * MathHelper.Clamp(d / radius, 0f, 1f);
            if (player.Damage(playerDmg * fall)) { fx.HurtFlash = 1f; fx.PendingHurtSound = true; }
            Vector3 away = chest - c; away.Y = 0;
            if (away.LengthSquared() > 1e-3f) player.Lunge(Vector3.Normalize(away), 16f, 0.12f * fall);
        }
        horde.DamageSphere(c, radius, aiDmg, 10f, 4f, credit: false);
        fx.FireExplosion(c, radius);
        sfx.Boom(c);
    }

    public void Draw(DynamicBatch lit, DynamicBatch glow, Models m, float time)
    {
        for (int i = 0; i < _p.Length; i++)
        {
            ref var p = ref _p[i];
            if (p.Kind == None) continue;
            Vector3 d = p.Vel.LengthSquared() > 1e-6f ? Vector3.Normalize(p.Vel) : Vector3.UnitZ;
            switch (p.Kind)
            {
                case Rocket:
                {
                    Vector3 up = MathF.Abs(d.Y) > 0.95f ? Vector3.UnitX : Vector3.UnitY;
                    Matrix w = Matrix.CreateWorld(p.Pos, d, up);
                    // CreateWorld faces -Z along 'forward'; the rocket mesh points +Z, so flip it.
                    w = Matrix.CreateRotationY(MathHelper.Pi) * w;
                    lit.Add(m.Rocket, ref w, Color.White);
                    Feedback.Beam(glow, m, p.Pos - d * 0.9f, p.Pos - d * 0.3f, 0.12f, new Color(255, 150, 50));
                    break;
                }
                case Grenade:
                {
                    Matrix w = Matrix.CreateFromYawPitchRoll(p.Spin * 0.7f, p.Spin, 0f);
                    w.Translation = p.Pos;
                    lit.Add(m.Grenade, ref w, Color.White);
                    break;
                }
                case StickyBomb:
                {
                    Matrix w = p.Stuck ? Matrix.Identity : Matrix.CreateFromYawPitchRoll(p.Spin, p.Spin * 0.5f, 0f);
                    w.Translation = p.Pos;
                    lit.Add(m.Sticky, ref w, Color.White);
                    // Blinks faster as the fuse runs out.
                    float rate = p.Stuck ? 10f + 30f * (1f - p.Life / StickyFuse) : 4f;
                    if (MathF.Sin(time * rate) > 0f) glow.Add(m.StickyLight, ref w, Color.White);
                    break;
                }
                case Mine:
                {
                    Matrix w = Matrix.CreateRotationY(i * 1.3f);
                    w.Translation = p.Pos;
                    lit.Add(m.Mine, ref w, Color.White);
                    bool armed = p.Stuck && p.Spin > MineArm;
                    if (!armed || MathF.Sin(time * 6f + i) > 0.3f) glow.Add(m.MineLight, ref w, armed ? Color.White : new Color(255, 200, 80));
                    break;
                }
                case Bolt:
                    Feedback.Beam(glow, m, p.Pos - d * 1.1f, p.Pos, 0.22f, new Color(255, 40, 20));
                    Feedback.Beam(glow, m, p.Pos - d * 0.8f, p.Pos, 0.08f, new Color(255, 220, 200));
                    break;
                case Fireball:
                {
                    float pulse = 1f + 0.15f * MathF.Sin(time * 40f + i);
                    Matrix w = Matrix.CreateScale(0.75f * pulse) * Matrix.CreateFromYawPitchRoll(time * 9f, time * 7f, 0f);
                    w.Translation = p.Pos;
                    glow.Add(m.Shard, ref w, new Color(255, 120, 20));
                    Matrix c = Matrix.CreateScale(0.42f * pulse) * Matrix.CreateFromYawPitchRoll(-time * 11f, 0f, time * 5f);
                    c.Translation = p.Pos;
                    glow.Add(m.Shard, ref c, new Color(255, 240, 160));
                    break;
                }
                case TankShell:
                    Feedback.Beam(glow, m, p.Pos - d * 1.4f, p.Pos, 0.28f, new Color(255, 120, 30));
                    Feedback.Beam(glow, m, p.Pos - d * 0.9f, p.Pos, 0.1f, new Color(255, 230, 170));
                    break;
                case Artillery:
                {
                    Matrix w = Matrix.CreateScale(0.5f) * Matrix.CreateFromYawPitchRoll(time * 6f, time * 4f, 0f);
                    w.Translation = p.Pos;
                    glow.Add(m.Shard, ref w, new Color(255, 110, 30));
                    // Telegraph: pulsing red ring on the landing spot, inner ring closing in as impact nears.
                    float left = MathHelper.Clamp((p.Life - 0.6f) / (p.MaxLife - 0.6f), 0f, 1f);
                    float pulse = 0.65f + 0.35f * MathF.Sin(time * 18f);
                    Matrix r = Matrix.CreateScale(ArtilleryRadius, 1f, ArtilleryRadius);
                    r.Translation = p.Target + new Vector3(0, 0.12f, 0);
                    glow.Add(m.Ring, ref r, new Color(255, 30, 10) * pulse);
                    Matrix r2 = Matrix.CreateScale(ArtilleryRadius * left + 0.3f, 1f, ArtilleryRadius * left + 0.3f);
                    r2.Translation = p.Target + new Vector3(0, 0.14f, 0);
                    glow.Add(m.Ring, ref r2, new Color(255, 120, 40));
                    Feedback.Beam(glow, m, p.Target + new Vector3(-0.8f, 0.12f, 0), p.Target + new Vector3(0.8f, 0.12f, 0), 0.06f, new Color(255, 30, 10) * pulse);
                    Feedback.Beam(glow, m, p.Target + new Vector3(0, 0.12f, -0.8f), p.Target + new Vector3(0, 0.12f, 0.8f), 0.06f, new Color(255, 30, 10) * pulse);
                    break;
                }
            }
        }
    }
}
