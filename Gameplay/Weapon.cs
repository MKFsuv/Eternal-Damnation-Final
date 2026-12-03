using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

/// <summary>Hitscan assault rifle: fixed cadence, small spread, pooled tracers and muzzle flash.</summary>
public sealed class Weapon
{
    public float Interval = 0.085f, Damage = 1f, Spread = 0.012f, Range = 95f;

    struct Tracer { public Vector3 A, B; public float Life; }
    const float TracerLife = 0.06f;
    readonly Tracer[] _tr = new Tracer[32];
    int _trNext;
    float _cd, _flash;
    Vector3 _flashPos, _flashDir;
    float _flashRoll;

    public bool Ready => _cd <= 0f;

    public void Reset()
    {
        _cd = _flash = 0f;
        for (int i = 0; i < _tr.Length; i++) _tr[i].Life = 0f;
    }

    public void Update(float dt)
    {
        _cd = MathF.Max(_cd - dt, -Interval);
        _flash -= dt;
        for (int i = 0; i < _tr.Length; i++) _tr[i].Life -= dt;
    }

    public void OnFired(Vector3 muzzle, Vector3 end, Vector3 dir, Random rng)
    {
        _cd += Interval;
        if (_cd < 0f) _cd = 0f;
        _flash = 0.05f;
        _flashPos = muzzle;
        _flashDir = dir;
        _flashRoll = rng.NextSingle() * MathHelper.TwoPi;
        ref var t = ref _tr[_trNext];
        _trNext = (_trNext + 1) % _tr.Length;
        t.A = muzzle; t.B = end; t.Life = TracerLife;
    }

    public void Draw(DynamicBatch glow, Models m)
    {
        for (int i = 0; i < _tr.Length; i++)
        {
            ref var t = ref _tr[i];
            if (t.Life <= 0f) continue;
            Vector3 d = t.B - t.A;
            float len = d.Length();
            if (len < 0.1f) continue;
            d /= len;
            float f = t.Life / TracerLife;
            Matrix w = Matrix.CreateScale(0.05f, 0.05f, len) * World((t.A + t.B) * 0.5f, d);
            glow.Add(m.Cube, ref w, new Color(255, 210, 120) * f);
        }
        if (_flash > 0f)
        {
            Matrix rot = Matrix.CreateRotationZ(_flashRoll) * World(_flashPos + _flashDir * 0.25f, _flashDir);
            Matrix w1 = Matrix.CreateScale(0.55f, 0.55f, 0.9f) * rot;
            glow.Add(m.Shard, ref w1, new Color(255, 190, 70));
            Matrix w2 = Matrix.CreateScale(0.9f, 0.18f, 0.3f) * rot;
            glow.Add(m.Shard, ref w2, new Color(255, 120, 30));
        }
    }

    static Matrix World(Vector3 pos, Vector3 forward)
    {
        Vector3 up = MathF.Abs(forward.Y) > 0.98f ? Vector3.UnitX : Vector3.UnitY;
        return Matrix.CreateWorld(pos, forward, up);
    }
}
