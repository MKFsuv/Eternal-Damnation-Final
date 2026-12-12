using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

public struct Particle
{
    public Vector3 Pos, Vel, Rot, RotVel, Size;
    public float Life, MaxLife;
    public Color Col;
    public byte Kind;
}

/// <summary>
/// Kill feel: hit-stop, camera trauma, chunky low-poly gibs, sparks, flashes, blood/oil droplets and ground
/// decals that stay. Ring-buffer pools only. Also drifting ash embers for atmosphere.
/// </summary>
public sealed class Feedback
{
    public const byte None = 0, Gib = 1, Spark = 2, Droplet = 3, Flash = 4, Dust = 5, Fire = 6, Smoke = 7;
    public const int MaxParticles = 4000, MaxDecals = 1200, EmberCount = 140;

    readonly Particle[] _p = new Particle[MaxParticles];
    int _pNext;
    readonly Vector3[] _decalPts = new Vector3[MaxDecals * 9];
    readonly Color[] _decalCol = new Color[MaxDecals];
    int _dNext, _dCount;
    readonly Vector3[] _ember = new Vector3[EmberCount];
    readonly float[] _emberPhase = new float[EmberCount];
    readonly Random _rng;
    float _hitStopCd, _time;

    public float Trauma, HitStop, HurtFlash;
    public bool PendingHurtSound;
    public int ActiveParticles { get; private set; }
    public World World; // ground queries (gibs land on decks, decals hug the surface they hit)

    float Ground(float x, float z, float y) => World != null ? World.GroundHeight(x, z, y) : TerrainFn.Height(x, z);

    static readonly Color Blood = new(185, 10, 8), BloodDark = new(120, 6, 6), Oil = new(20, 14, 22),
        DomeA = new(130, 116, 146), DomeB = new(70, 62, 84), ClawC = new(206, 198, 190), Hot = new(255, 200, 60), Hot2 = new(255, 110, 20);

    // Step 3: lightning arcs (jagged glowing polylines) and expanding rings (shockwaves, teleports, shield pops).
    struct Arc { public Vector3 A, B; public float Life, MaxLife; public Color Col; public int Seed; }
    struct RingFx { public Vector3 C; public float R0, R1, Life, MaxLife; public Color Col; }
    const int MaxArcs = 64, MaxRings = 32;
    readonly Arc[] _arcs = new Arc[MaxArcs];
    readonly RingFx[] _rings = new RingFx[MaxRings];
    int _arcNext, _ringNext;

    /// <summary>0..1 screen-glitch intensity (Logic Glitcher zaps). Drawn by the HUD.</summary>
    public float Glitch;

    static readonly Color HunterA = new(122, 122, 134), HunterB = new(94, 100, 64), HunterC = new(36, 36, 42),
        Magenta = new(230, 40, 255), Violet = new(120, 40, 220), FireA = new(255, 150, 30), FireB = new(255, 230, 120);

    public Feedback(Random rng) { _rng = rng; }

    public void Reset(Vector3 center)
    {
        Array.Clear(_p);
        Array.Clear(_arcs);
        Array.Clear(_rings);
        _dCount = _dNext = 0;
        PendingHurtSound = false;
        Glitch = 0f;
        Trauma = HitStop = HurtFlash = _hitStopCd = 0f;
        for (int i = 0; i < EmberCount; i++)
        {
            _ember[i] = center + new Vector3(RS() * 30f, R() * 16f - 2f, RS() * 30f);
            _emberPhase[i] = R() * 10f;
        }
    }

    float R() => _rng.NextSingle();
    float RS() => _rng.NextSingle() * 2f - 1f;

    Vector3 RandDir()
    {
        var v = new Vector3(RS(), RS(), RS());
        return v.LengthSquared() < 1e-4f ? Vector3.UnitY : Vector3.Normalize(v);
    }

    public void AddShake(float t) => Trauma = MathF.Min(1f, Trauma + t);

    /// <summary>Short freeze on impact. Cooldown stops rapid kills from stuttering the game.</summary>
    public void RequestHitStop(float dur)
    {
        if (_hitStopCd > 0f) return;
        HitStop = MathF.Max(HitStop, dur);
        _hitStopCd = 0.1f;
    }

    /// <summary>Runs on real time, even during hit-stop.</summary>
    public void UpdateRealtime(float dt)
    {
        HitStop -= dt;
        _hitStopCd -= dt;
        Trauma = MathF.Max(0f, Trauma - dt * 1.7f);
        HurtFlash = MathF.Max(0f, HurtFlash - dt * 3f);
        Glitch = MathF.Max(0f, Glitch - dt * 1.6f);
    }

    // ---------------------------------------------------------------- step 3 effects

    public void AddArc(Vector3 a, Vector3 b, Color col, float life = 0.16f)
    {
        ref var r = ref _arcs[_arcNext];
        _arcNext = (_arcNext + 1) % MaxArcs;
        r.A = a; r.B = b; r.Col = col; r.Life = r.MaxLife = life; r.Seed = _rng.Next();
    }

    public void AddRing(Vector3 c, float r0, float r1, float life, Color col)
    {
        ref var r = ref _rings[_ringNext];
        _ringNext = (_ringNext + 1) % MaxRings;
        r.C = c; r.R0 = r0; r.R1 = r1; r.Col = col; r.Life = r.MaxLife = life;
    }

    public void HunterDeath(Vector3 pos, Vector3 dir)
    {
        Vector3 c = pos + new Vector3(0, 1.3f, 0);
        Splat(pos, 1.6f + R() * 0.6f, Oil);
        Splat(pos + new Vector3(RS(), 0, RS()), 1.0f, Blood);
        for (int i = 0; i < 14; i++)
        {
            float s = 0.16f + R() * 0.3f;
            Color col = (i % 3) switch { 0 => HunterA, 1 => HunterB, _ => HunterC };
            Emit(Gib, c + RandDir() * 0.4f, dir * 5f + RandDir() * 7f + new Vector3(0, 6f + R() * 6f, 0), new Vector3(s, s * (0.6f + R()), s), 4.5f + R() * 2f, col);
        }
        for (int i = 0; i < 20; i++)
            Emit(Spark, c, RandDir() * (7f + R() * 12f) + new Vector3(0, 3f, 0), new Vector3(0.1f, 0.1f, 0.26f), 0.3f + R() * 0.3f, R() < 0.5f ? Hot : Hot2);
        for (int i = 0; i < 12; i++)
            Emit(Droplet, c, RandDir() * 6f + new Vector3(0, 5f, 0), new Vector3(0.13f), 2f, R() < 0.6f ? Oil : Blood);
        Emit(Flash, c, Vector3.Zero, new Vector3(1.8f), 0.16f, new Color(255, 140, 50));
    }

    /// <summary>Logic Glitcher core detonation (purple). Damage is applied by the horde.</summary>
    public void GlitchExplosion(Vector3 c, float radius)
    {
        for (int i = 0; i < 26; i++)
            Emit(Spark, c, RandDir() * (8f + R() * 14f), new Vector3(0.12f, 0.12f, 0.3f), 0.35f + R() * 0.3f, R() < 0.5f ? Magenta : Violet);
        for (int i = 0; i < 6; i++)
            Emit(Gib, c, RandDir() * 9f + new Vector3(0, 5f, 0), new Vector3(0.14f + R() * 0.14f), 3f, new Color(54, 22, 72));
        Emit(Flash, c, Vector3.Zero, new Vector3(radius * 0.55f), 0.22f, Magenta);
        AddRing(c, 0.5f, radius, 0.3f, Magenta);
        AddRing(c - new Vector3(0, 1.2f, 0), 0.5f, radius * 1.1f, 0.4f, Violet);
        Splat(c - new Vector3(0, 1.5f, 0), radius * 0.4f, new Color(40, 12, 52));
        AddShake(0.35f);
    }

    public void FireExplosion(Vector3 c, float radius)
    {
        for (int i = 0; i < 30; i++)
            Emit(Spark, c, RandDir() * (6f + R() * 12f) + new Vector3(0, 4f, 0), new Vector3(0.14f, 0.14f, 0.32f), 0.35f + R() * 0.35f, R() < 0.5f ? FireA : FireB);
        for (int i = 0; i < 8; i++)
            Emit(Dust, c + RandDir(), RandDir() * 3f + new Vector3(0, 3f, 0), new Vector3(0.5f + R() * 0.4f), 0.9f, new Color(40, 34, 34));
        Emit(Flash, c, Vector3.Zero, new Vector3(radius * 0.6f), 0.25f, FireA);
        AddRing(c, 0.5f, radius, 0.28f, FireA);
        Splat(c, radius * 0.5f, new Color(26, 20, 20)); // scorch mark
        AddShake(0.4f);
    }

    /// <summary>Continuous gore spray (chainsaw, mower chute).</summary>
    public void Spray(Vector3 pos, Vector3 dir, int amount)
    {
        for (int i = 0; i < amount; i++)
        {
            Emit(Droplet, pos, dir * (5f + R() * 5f) + RandDir() * 2.5f + new Vector3(0, 2.5f, 0), new Vector3(0.1f), 1.5f, R() < 0.65f ? Blood : Oil);
            if (R() < 0.35f)
                Emit(Gib, pos, dir * (4f + R() * 4f) + RandDir() * 2f + new Vector3(0, 3f, 0), new Vector3(0.08f + R() * 0.1f), 2.5f, R() < 0.5f ? DomeB : BloodDark);
        }
        if (R() < 0.5f) Emit(Spark, pos, RandDir() * 6f, new Vector3(0.06f, 0.06f, 0.14f), 0.15f, Hot);
    }

    public void Trail(Vector3 pos, Color col)
    {
        Emit(Spark, pos + RandDir() * 0.15f, RandDir() * 1.5f + new Vector3(0, 1f, 0), new Vector3(0.12f, 0.12f, 0.2f), 0.3f, col);
    }

    public void Burst(Vector3 pos, Color col, int n, float speed)
    {
        for (int i = 0; i < n; i++)
            Emit(Spark, pos, RandDir() * (speed * (0.5f + R())), new Vector3(0.08f, 0.08f, 0.2f), 0.2f + R() * 0.2f, col);
    }

    // ---------------------------------------------------------------- step 4 effects (Mech Tank)

    /// <summary>Flamethrower stream: fat fire blobs that grow, slow and darken.</summary>
    public void Flame(Vector3 nozzle, Vector3 dir, float speed)
    {
        for (int i = 0; i < 3; i++)
            Emit(Fire, nozzle + dir * (R() * 0.4f), dir * speed * (0.8f + R() * 0.4f) + RandDir() * 1.6f + new Vector3(0, 0.6f, 0),
                 new Vector3(0.35f), 0.4f + R() * 0.2f, R() < 0.5f ? FireB : FireA);
    }

    /// <summary>Flickering flames standing on a burning patch.</summary>
    public void Burning(Vector3 pos, float radius)
    {
        Vector3 p = pos + new Vector3(RS() * radius, 0.1f, RS() * radius);
        Emit(Fire, p, new Vector3(RS() * 0.4f, 2.2f + R() * 1.5f, RS() * 0.4f), new Vector3(0.28f + R() * 0.2f), 0.5f + R() * 0.3f, R() < 0.5f ? FireA : new Color(255, 80, 20));
    }

    public void SmokePuff(Vector3 pos)
    {
        Emit(Smoke, pos + RandDir() * 0.2f, new Vector3(RS() * 0.5f, 1.6f + R(), RS() * 0.5f), new Vector3(0.18f + R() * 0.12f), 1.1f + R() * 0.5f, new Color(70, 64, 66));
    }

    /// <summary>Armour stage break: plates blow off with sparks and a flash.</summary>
    public void ArmourBreak(Vector3 center, Color plate)
    {
        for (int i = 0; i < 14; i++)
        {
            float s = 0.3f + R() * 0.45f;
            Emit(Gib, center + RandDir() * 0.8f, RandDir() * 9f + new Vector3(0, 9f + R() * 5f, 0), new Vector3(s, s * 0.25f, s * (0.6f + R() * 0.8f)), 6f + R() * 3f, plate);
        }
        for (int i = 0; i < 24; i++)
            Emit(Spark, center, RandDir() * (8f + R() * 12f) + new Vector3(0, 4f, 0), new Vector3(0.12f, 0.12f, 0.3f), 0.35f + R() * 0.3f, R() < 0.5f ? Hot : Hot2);
        Emit(Flash, center, Vector3.Zero, new Vector3(2.6f), 0.18f, new Color(255, 200, 120));
        AddRing(center, 0.5f, 5f, 0.25f, new Color(255, 180, 80));
        AddShake(0.5f);
    }

    public void TankDeath(Vector3 feet)
    {
        Vector3 c = feet + new Vector3(0, 1.4f, 0);
        FireExplosion(c, 7f);
        Splat(feet, 3.2f, Oil);
        Splat(feet + new Vector3(RS() * 2f, 0, RS() * 2f), 2f, new Color(26, 20, 20));
        Color[] cols = { new(106, 96, 124), new(58, 52, 66), new(36, 34, 40), new(84, 84, 92) };
        for (int i = 0; i < 30; i++)
        {
            float s = 0.25f + R() * 0.5f;
            Emit(Gib, c + RandDir(), RandDir() * 12f + new Vector3(0, 10f + R() * 8f, 0), new Vector3(s, s * (0.4f + R()), s), 7f + R() * 3f, cols[i % cols.Length]);
        }
        for (int i = 0; i < 20; i++)
            Emit(Droplet, c, RandDir() * 9f + new Vector3(0, 7f, 0), new Vector3(0.16f), 2.5f, Oil);
        Emit(Flash, c, Vector3.Zero, new Vector3(4.5f), 0.3f, new Color(255, 150, 60));
        AddShake(0.8f);
    }

    public void SwordSweep(Vector3 origin, Vector3 dir, float range)
    {
        // White-hot arc trail across the slash.
        var right = new Vector3(-dir.Z, 0, dir.X);
        for (int i = 0; i < 9; i++)
        {
            float a = (i / 8f - 0.5f) * 2.4f;
            Vector3 p = origin + (dir * MathF.Cos(a) + right * MathF.Sin(a)) * range * 0.8f + new Vector3(0, 0.2f - i * 0.05f, 0);
            // Small and dim: in first person this arc sits right in front of your eyes.
            Emit(Flash, p, Vector3.Zero, new Vector3(0.12f, 0.05f, 0.12f), 0.08f, new Color(120, 100, 90));
        }
    }

    void Emit(byte kind, Vector3 pos, Vector3 vel, Vector3 size, float life, Color col)
    {
        ref var p = ref _p[_pNext];
        _pNext = (_pNext + 1) % MaxParticles;
        p.Kind = kind; p.Pos = pos; p.Vel = vel; p.Size = size; p.Life = p.MaxLife = life; p.Col = col;
        p.Rot = new Vector3(R(), R(), R()) * MathHelper.TwoPi;
        p.RotVel = RandDir() * (6f + R() * 10f);
    }

    public void DroneDeath(Vector3 pos, Vector3 dir)
    {
        Vector3 c = pos + new Vector3(0, 0.25f, 0);
        Splat(pos + new Vector3(RS() * 0.3f, 0, RS() * 0.3f), 1.0f + R() * 0.6f, Blood);
        Splat(pos + new Vector3(RS() * 0.5f, 0, RS() * 0.5f), 0.55f + R() * 0.35f, Oil);
        for (int i = 0; i < 8; i++)
        {
            float s = 0.12f + R() * 0.22f;
            Color col = (i % 4) switch { 0 => DomeA, 1 => DomeB, 2 => ClawC, _ => BloodDark };
            Emit(Gib, c, dir * 4f + RandDir() * 6f + new Vector3(0, 5f + R() * 5f, 0), new Vector3(s, s * (0.6f + R() * 0.8f), s), 3.5f + R() * 2f, col);
        }
        for (int i = 0; i < 12; i++)
            Emit(Spark, c, RandDir() * (6f + R() * 10f) + new Vector3(0, 3f, 0), new Vector3(0.09f, 0.09f, 0.22f), 0.25f + R() * 0.25f, R() < 0.5f ? Hot : Hot2);
        for (int i = 0; i < 8; i++)
            Emit(Droplet, c, RandDir() * 5f + new Vector3(0, 4f + R() * 3f, 0) + dir * 2f, new Vector3(0.11f), 2f, R() < 0.7f ? Blood : Oil);
        Emit(Flash, c, Vector3.Zero, new Vector3(1.0f), 0.12f, new Color(255, 160, 60));
    }

    public void PlayerDeath(Vector3 pos)
    {
        Vector3 c = pos + new Vector3(0, 1f, 0);
        Splat(pos, 2.6f, Blood);
        Splat(pos + new Vector3(1f, 0, 0.5f), 1.4f, BloodDark);
        Color[] cols = { Models.Steel, Models.SteelDark, Models.Gold, Models.CapeRed, Models.HornDark, Models.SteelHi, Blood };
        for (int i = 0; i < 26; i++)
        {
            float s = 0.15f + R() * 0.25f;
            Emit(Gib, c, RandDir() * 9f + new Vector3(0, 8f + R() * 6f, 0), new Vector3(s, s * (0.6f + R() * 0.8f), s), 6f + R() * 3f, cols[i % cols.Length]);
        }
        for (int i = 0; i < 36; i++)
            Emit(Droplet, c, RandDir() * 8f + new Vector3(0, 6f + R() * 4f, 0), new Vector3(0.13f), 2.5f, Blood);
        Emit(Flash, c, Vector3.Zero, new Vector3(2.2f), 0.2f, new Color(255, 80, 40));
    }

    public void Impact(Vector3 pos, bool enemy)
    {
        for (int i = 0; i < (enemy ? 4 : 2); i++)
            Emit(Spark, pos, RandDir() * (5f + R() * 6f), new Vector3(0.07f, 0.07f, 0.16f), 0.15f + R() * 0.12f, Hot);
        if (!enemy)
            for (int i = 0; i < 3; i++)
                Emit(Dust, pos, RandDir() * 2f + new Vector3(0, 1.5f, 0), new Vector3(0.22f + R() * 0.15f), 0.45f, new Color(110, 80, 60));
    }

    public void Splat(Vector3 c, float radius, Color col)
    {
        int i = _dNext;
        _dNext = (_dNext + 1) % MaxDecals;
        if (_dCount < MaxDecals) _dCount++;
        _decalCol[i] = col;
        float rot = R() * MathHelper.TwoPi;
        float cy = Ground(c.X, c.Z, c.Y + 0.3f);
        _decalPts[i * 9] = new Vector3(c.X, cy + 0.05f, c.Z);
        for (int k = 0; k < 8; k++)
        {
            float a = rot + k * MathHelper.PiOver4;
            float rr = radius * (0.55f + R() * 0.7f);
            float x = c.X + MathF.Cos(a) * rr, z = c.Z + MathF.Sin(a) * rr;
            float y = Ground(x, z, cy + 0.3f);
            if (MathF.Abs(y - cy) > 0.5f) y = cy; // over a ledge: keep the splat flat instead of draping down the cliff
            _decalPts[i * 9 + 1 + k] = new Vector3(x, y + 0.05f, z);
        }
    }

    public void Update(float dt, Vector3 focus)
    {
        _time += dt;
        int count = 0;
        for (int i = 0; i < MaxParticles; i++)
        {
            ref var p = ref _p[i];
            if (p.Kind == None) continue;
            p.Life -= dt;
            if (p.Life <= 0f) { p.Kind = None; continue; }
            count++;
            switch (p.Kind)
            {
                case Gib:
                case Droplet:
                    p.Vel.Y -= 28f * dt;
                    p.Pos += p.Vel * dt;
                    p.Rot += p.RotVel * dt;
                    float g = Ground(p.Pos.X, p.Pos.Z, p.Pos.Y) + p.Size.Y * 0.5f;
                    if (p.Pos.Y < g)
                    {
                        if (p.Kind == Droplet)
                        {
                            if (R() < 0.5f) Splat(p.Pos, 0.18f + R() * 0.25f, p.Col);
                            p.Kind = None;
                            continue;
                        }
                        p.Pos.Y = g;
                        p.Vel.Y = p.Vel.Y < -2f ? -p.Vel.Y * 0.35f : 0f;
                        p.Vel.X *= 0.55f; p.Vel.Z *= 0.55f;
                        p.RotVel *= 0.5f;
                    }
                    break;
                case Spark:
                    p.Vel.Y -= 12f * dt;
                    p.Pos += p.Vel * dt;
                    p.Vel *= 1f - 3f * dt;
                    break;
                case Dust:
                    p.Pos += p.Vel * dt;
                    p.Vel *= 1f - 4f * dt;
                    break;
                case Fire:
                    p.Pos += p.Vel * dt;
                    p.Vel *= 1f - 3.2f * dt;
                    p.Vel.Y += 3f * dt;
                    p.Rot += p.RotVel * dt * 0.3f;
                    break;
                case Smoke:
                    p.Pos += p.Vel * dt;
                    p.Vel *= 1f - 1.2f * dt;
                    p.Rot += p.RotVel * dt * 0.1f;
                    break;
            }
        }
        ActiveParticles = count;

        for (int i = 0; i < MaxArcs; i++) _arcs[i].Life -= dt;
        for (int i = 0; i < MaxRings; i++) _rings[i].Life -= dt;

        for (int i = 0; i < EmberCount; i++)
        {
            ref var e = ref _ember[i];
            e.Y += 0.7f * dt;
            e.X += MathF.Sin(_time * 0.8f + _emberPhase[i]) * 0.5f * dt;
            e.Z += MathF.Cos(_time * 0.6f + _emberPhase[i]) * 0.5f * dt;
            if (MathF.Abs(e.X - focus.X) > 30f || MathF.Abs(e.Z - focus.Z) > 30f || e.Y - focus.Y > 16f)
                e = focus + new Vector3(RS() * 30f, -3f + R() * 3f, RS() * 30f);
        }
    }

    public void Draw(DynamicBatch lit, DynamicBatch glow, Models m)
    {
        for (int i = 0; i < _dCount; i++)
        {
            int b = i * 9;
            Color col = _decalCol[i];
            Vector3 c = _decalPts[b];
            for (int k = 0; k < 8; k++)
                lit.AddTri(c, _decalPts[b + 1 + k], _decalPts[b + 1 + ((k + 1) & 7)], col, Vector3.Up);
        }

        for (int i = 0; i < MaxParticles; i++)
        {
            ref var p = ref _p[i];
            if (p.Kind == None) continue;
            float f = p.Life / p.MaxLife;
            Matrix rot = Matrix.CreateFromYawPitchRoll(p.Rot.Y, p.Rot.X, p.Rot.Z);
            Matrix w;
            switch (p.Kind)
            {
                case Gib:
                case Droplet:
                    w = Matrix.CreateScale(p.Size * MathF.Min(1f, p.Life / 0.5f)) * rot;
                    w.Translation = p.Pos;
                    lit.Add(m.Cube, ref w, p.Col);
                    break;
                case Dust:
                    w = Matrix.CreateScale(p.Size * (0.4f + f)) * rot;
                    w.Translation = p.Pos;
                    lit.Add(m.Cube, ref w, p.Col);
                    break;
                case Spark:
                    w = Matrix.CreateScale(p.Size * (0.5f + f)) * rot;
                    w.Translation = p.Pos;
                    glow.Add(m.Shard, ref w, p.Col * f);
                    break;
                case Flash:
                    w = Matrix.CreateScale(p.Size * (1f + (1f - f) * 2.5f)) * rot;
                    w.Translation = p.Pos;
                    glow.Add(m.Shard, ref w, p.Col * f);
                    break;
                case Fire:
                    w = Matrix.CreateScale(p.Size * (0.6f + (1f - f) * 2.2f)) * rot;
                    w.Translation = p.Pos;
                    glow.Add(m.Shard, ref w, Color.Lerp(new Color(110, 18, 4), p.Col, f) * (0.35f + 0.65f * f));
                    break;
                case Smoke:
                    w = Matrix.CreateScale(p.Size * (0.7f + (1f - f) * 1.3f) * MathF.Min(1f, f * 3f)) * rot; // grows, then shrinks away
                    w.Translation = p.Pos;
                    lit.Add(m.Cube, ref w, p.Col);
                    break;
            }
        }

        var emberCol = new Color(200, 96, 44); // softer ash embers (additive)
        for (int i = 0; i < EmberCount; i++)
        {
            Matrix w = Matrix.CreateScale(0.07f);
            w.Translation = _ember[i];
            glow.Add(m.Cube, ref w, emberCol);
        }

        // Lightning: jagged polyline, re-jittered ~30x per second.
        int frame = (int)(_time * 30f);
        for (int i = 0; i < MaxArcs; i++)
        {
            ref var a = ref _arcs[i];
            if (a.Life <= 0f) continue;
            float f = a.Life / a.MaxLife;
            Vector3 d = a.B - a.A;
            float len = d.Length();
            if (len < 0.05f) continue;
            Vector3 dn = d / len;
            Vector3 side = Vector3.Normalize(Vector3.Cross(dn, MathF.Abs(dn.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY));
            Vector3 up = Vector3.Cross(side, dn);
            const int segs = 7;
            Vector3 prev = a.A;
            for (int k = 1; k <= segs; k++)
            {
                Vector3 p = a.A + d * (k / (float)segs);
                if (k < segs)
                {
                    float h1 = Hash(a.Seed, k, frame), h2 = Hash(a.Seed + 7, k, frame);
                    float amp = MathF.Min(1.2f, len * 0.12f);
                    p += side * (h1 * 2f - 1f) * amp + up * (h2 * 2f - 1f) * amp;
                }
                Beam(glow, m, prev, p, 0.07f, a.Col * f);
                Beam(glow, m, prev, p, 0.025f, Color.White * f);
                prev = p;
            }
        }

        for (int i = 0; i < MaxRings; i++)
        {
            ref var r = ref _rings[i];
            if (r.Life <= 0f) continue;
            float f = r.Life / r.MaxLife;
            float rad = MathHelper.Lerp(r.R1, r.R0, f);
            Matrix w = Matrix.CreateScale(rad, 1f + (1f - f) * 2f, rad);
            w.Translation = r.C;
            glow.Add(m.Ring, ref w, r.Col * f);
        }
    }

    static float Hash(int seed, int k, int frame)
    {
        unchecked
        {
            uint h = (uint)(seed * 374761393 + k * 668265263 + frame * 2246822519u);
            h = (h ^ (h >> 13)) * 1274126177u;
            return (h & 0xFFFF) / 65535f;
        }
    }

    public static void Beam(DynamicBatch batch, Models m, Vector3 a, Vector3 b, float thick, Color col)
    {
        Vector3 d = b - a;
        float len = d.Length();
        if (len < 1e-3f) return;
        d /= len;
        Vector3 up = MathF.Abs(d.Y) > 0.98f ? Vector3.UnitX : Vector3.UnitY;
        Matrix w = Matrix.CreateScale(thick, thick, len) * Matrix.CreateWorld((a + b) * 0.5f, d, up);
        batch.Add(m.Cube, ref w, col);
    }
}
