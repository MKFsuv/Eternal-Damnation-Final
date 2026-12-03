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
    public const byte None = 0, Gib = 1, Spark = 2, Droplet = 3, Flash = 4, Dust = 5;
    public const int MaxParticles = 2500, MaxDecals = 1200, EmberCount = 140;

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

    public Feedback(Random rng) { _rng = rng; }

    public void Reset(Vector3 center)
    {
        Array.Clear(_p);
        _dCount = _dNext = 0;
        PendingHurtSound = false;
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
        Color[] cols = { new(226, 160, 118), new(96, 99, 112), new(98, 108, 40), new(98, 56, 26), new(205, 22, 20), Blood };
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
            }
        }
        ActiveParticles = count;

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
            }
        }

        var emberCol = new Color(255, 105, 30);
        for (int i = 0; i < EmberCount; i++)
        {
            Matrix w = Matrix.CreateScale(0.07f);
            w.Translation = _ember[i];
            glow.Add(m.Cube, ref w, emberCol);
        }
    }
}
