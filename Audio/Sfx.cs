using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;

namespace Eternal_Damnation_Final;

/// <summary>
/// Placeholder SFX synthesised at startup (no audio files, nothing to license yet). Heavy, punchy and distorted.
/// Kill sounds are positioned by distance + stereo pan relative to the camera, so you can hear where the horde dies.
/// Replace with produced audio later.
/// </summary>
public sealed class Sfx
{
    const int Rate = 22050;
    readonly SoundEffect _shot, _kill, _hurt, _dash, _jump, _death;
    readonly Random _rng = new(7);
    int _killsThisFrame;

    public float Master = 0.8f;

    public Sfx()
    {
        uint seed = 0x9E3779B9;
        float Noise() { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return (seed / (float)uint.MaxValue) * 2f - 1f; }

        float ph = 0f, lp = 0f;
        _shot = Gen(0.2f, t =>
        {
            float f = 140f * MathF.Exp(-t * 22f) + 50f;
            ph += MathHelper.TwoPi * f / Rate;
            lp += (Noise() - lp) * 0.55f;
            float x = lp * MathF.Exp(-t * 32f) * 1.1f + MathF.Sin(ph) * MathF.Exp(-t * 16f) * 0.9f;
            return MathF.Tanh(x * 2.2f) * 0.9f;
        });

        ph = 0f; lp = 0f; float ph2 = 0f;
        _kill = Gen(0.38f, t =>
        {
            float f = 170f * MathF.Exp(-t * 9f) + 34f;
            ph += MathHelper.TwoPi * f / Rate;
            ph2 += MathHelper.TwoPi * 1150f / Rate;
            lp += (Noise() - lp) * 0.35f;
            float x = MathF.Sin(ph) * MathF.Exp(-t * 6f) * 1.2f + lp * 0.7f * MathF.Exp(-t * 12f) + MathF.Sin(ph2) * 0.25f * MathF.Exp(-t * 28f);
            return MathF.Tanh(x * 2.6f) * 0.95f;
        });

        ph = 0f;
        _hurt = Gen(0.22f, t =>
        {
            float f = 230f - t * 500f;
            ph += MathHelper.TwoPi * f / Rate;
            float sq = MathF.Sin(ph) > 0 ? 1f : -1f;
            return (sq * 0.35f + Noise() * 0.2f) * MathF.Exp(-t * 9f);
        });

        lp = 0f;
        _dash = Gen(0.2f, t =>
        {
            float a = 0.08f + t * 2.5f;
            lp += (Noise() - lp) * MathF.Min(a, 0.9f);
            return lp * MathF.Sin(MathF.PI * t / 0.2f) * 0.5f;
        });

        ph = 0f;
        _jump = Gen(0.12f, t =>
        {
            ph += MathHelper.TwoPi * (180f + t * 2200f) / Rate;
            return MathF.Sin(ph) * MathF.Sin(MathF.PI * t / 0.12f) * 0.22f;
        });

        ph = 0f; lp = 0f;
        _death = Gen(1.1f, t =>
        {
            float f = 95f * MathF.Exp(-t * 3f) + 28f;
            ph += MathHelper.TwoPi * f / Rate;
            lp += (Noise() - lp) * 0.25f;
            float x = MathF.Sin(ph) * MathF.Exp(-t * 2.5f) * 1.3f + lp * MathF.Exp(-t * 4f);
            return MathF.Tanh(x * 3f) * 0.95f;
        });

        BuildStep3();
        BuildStep4();
    }

    // ------------------------------------------------------------------ step 4 sounds (Mech Tank)

    SoundEffect _tankCannon, _whistle, _flame, _clang, _rev;

    void BuildStep4()
    {
        uint seed = 0x7A3C11D5;
        float Noise() { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return (seed / (float)uint.MaxValue) * 2f - 1f; }
        float ph = 0f, lp = 0f;

        _tankCannon = Gen(0.6f, t =>
        {
            ph += MathHelper.TwoPi * (70f * MathF.Exp(-t * 6f) + 28f) / Rate;
            lp += (Noise() - lp) * 0.45f;
            return MathF.Tanh((MathF.Sin(ph) * 1.4f + lp * 1.1f) * MathF.Exp(-t * 6f) * 3f) * 0.95f;
        });

        ph = 0f;
        _whistle = Gen(0.9f, t =>
        {
            ph += MathHelper.TwoPi * (1500f - t * 1100f) / Rate;
            return MathF.Sin(ph) * 0.22f * MathF.Min(1f, t * 6f);
        });

        lp = 0f;
        float lp2 = 0f;
        _flame = Gen(0.3f, t =>
        {
            lp += (Noise() - lp) * 0.2f;
            lp2 += (lp - lp2) * 0.3f;
            return MathF.Tanh(lp2 * 4f) * 0.6f * MathF.Sin(MathF.PI * t / 0.3f);
        });

        ph = 0f;
        float ph2 = 0f;
        _clang = Gen(0.5f, t =>
        {
            ph += MathHelper.TwoPi * 520f / Rate;
            ph2 += MathHelper.TwoPi * 1370f / Rate;
            return (MathF.Sin(ph) * 0.6f + MathF.Sin(ph2) * 0.4f + Noise() * 0.3f * MathF.Exp(-t * 40f)) * MathF.Exp(-t * 7f) * 0.8f;
        });

        ph = 0f;
        _rev = Gen(0.75f, t =>
        {
            ph += MathHelper.TwoPi * (40f + t * 90f) / Rate;
            float sq = MathF.Sin(ph) > 0f ? 1f : -1f;
            return MathF.Tanh(sq * 0.8f + Noise() * 0.3f) * 0.5f * MathF.Min(1f, t * 4f);
        });
    }

    public void TankCannon(Vector3 pos) => Play3D(_tankCannon, pos, 1f, 0.06f);
    public void Whistle(Vector3 pos) => Play3D(_whistle, pos, 0.9f, 0.05f);
    public void Flame(Vector3 pos) => Play3D(_flame, pos, 0.8f, 0.15f);
    public void Clang(Vector3 pos) => Play3D(_clang, pos, 0.9f, 0.1f);
    public void Rev(Vector3 pos) => Play3D(_rev, pos, 0.9f, 0f);

    // ------------------------------------------------------------------ step 3 sounds

    SoundEffect _swish, _punch, _sawLoop, _mowLoop, _cast, _boom, _crack, _void, _shield, _hkCharge, _hkShot,
                _glitchTele, _glitchZap, _glitchBoom, _click, _bolt;
    SoundEffectInstance _sawInst, _mowInst;
    Vector3 _listener, _listenerRight;

    void BuildStep3()
    {
        uint seed = 0x51ED270B;
        float Noise() { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return (seed / (float)uint.MaxValue) * 2f - 1f; }
        float ph = 0f, ph2 = 0f, lp = 0f, hold = 0f;

        lp = 0f;
        _swish = Gen(0.22f, t => { lp += (Noise() - lp) * MathHelper.Clamp(0.05f + t * 3f, 0f, 0.7f); return lp * MathF.Sin(MathF.PI * t / 0.22f) * 0.8f; });

        ph = 0f; lp = 0f;
        _punch = Gen(0.18f, t =>
        {
            ph += MathHelper.TwoPi * (110f * MathF.Exp(-t * 25f) + 45f) / Rate;
            lp += (Noise() - lp) * 0.5f;
            return MathF.Tanh((MathF.Sin(ph) * 1.2f + lp * 0.6f) * MathF.Exp(-t * 18f) * 2.5f) * 0.9f;
        });

        // Two-stroke engine loops (seamless: whole number of cycles).
        ph = 0f; lp = 0f;
        _sawLoop = Gen(0.5f, t =>
        {
            ph += MathHelper.TwoPi * 90f / Rate;
            lp += (Noise() - lp) * 0.6f;
            float buzz = MathF.Sin(ph) > 0.3f ? 1f : -1f;
            return MathF.Tanh((buzz * 0.5f + lp * 0.5f) * 1.8f) * 0.45f;
        }, fade: false);
        ph = 0f; lp = 0f;
        _mowLoop = Gen(0.5f, t =>
        {
            ph += MathHelper.TwoPi * 46f / Rate;
            lp += (Noise() - lp) * 0.3f;
            float pulse = MathF.Sin(ph) > 0.6f ? 1f : -0.3f;
            return MathF.Tanh((pulse * 0.6f + lp * 0.5f) * 1.6f) * 0.45f;
        }, fade: false);

        ph = 0f; lp = 0f;
        _cast = Gen(0.35f, t =>
        {
            lp += (Noise() - lp) * 0.25f;
            ph += MathHelper.TwoPi * (200f + t * 600f) / Rate;
            return (lp * 0.8f + MathF.Sin(ph) * 0.25f) * MathF.Sin(MathF.PI * t / 0.35f) * 0.8f;
        });

        ph = 0f; lp = 0f;
        _boom = Gen(0.9f, t =>
        {
            ph += MathHelper.TwoPi * (80f * MathF.Exp(-t * 4f) + 30f) / Rate;
            lp += (Noise() - lp) * 0.3f;
            return MathF.Tanh((MathF.Sin(ph) * 1.2f + lp) * MathF.Exp(-t * 3.5f) * 3f) * 0.95f;
        });

        hold = 0f;
        _crack = Gen(0.4f, t =>
        {
            if (((int)(t * Rate)) % 3 == 0) hold = Noise(); // bit-crushed crackle
            float env = MathF.Exp(-t * 9f) * (0.6f + 0.4f * MathF.Sin(t * 180f));
            return MathF.Tanh(hold * env * 2.5f) * 0.85f;
        });

        ph = 0f; lp = 0f;
        _void = Gen(0.8f, t =>
        {
            ph += MathHelper.TwoPi * (40f + 160f * MathF.Exp(-t * 6f)) / Rate;
            lp += (Noise() - lp) * 0.15f;
            return MathF.Tanh((MathF.Sin(ph) + lp * 0.8f) * MathF.Exp(-t * 3f) * 2.5f) * 0.9f;
        });

        ph = 0f; ph2 = 0f;
        _shield = Gen(0.6f, t =>
        {
            ph += MathHelper.TwoPi * (220f + t * 300f) / Rate;
            ph2 += MathHelper.TwoPi * (330f + t * 450f) / Rate;
            return (MathF.Sin(ph) + MathF.Sin(ph2) * 0.6f) * MathF.Sin(MathF.PI * t / 0.6f) * 0.35f;
        });

        ph = 0f;
        _hkCharge = Gen(0.65f, t =>
        {
            ph += MathHelper.TwoPi * (300f + t * 1400f) / Rate;
            return (MathF.Sin(ph) > 0 ? 1f : -1f) * 0.18f * (t / 0.65f);
        });

        ph = 0f; lp = 0f;
        _hkShot = Gen(0.3f, t =>
        {
            ph += MathHelper.TwoPi * (900f * MathF.Exp(-t * 14f) + 80f) / Rate;
            lp += (Noise() - lp) * 0.4f;
            return MathF.Tanh((MathF.Sin(ph) + lp * 0.5f) * MathF.Exp(-t * 10f) * 2f) * 0.8f;
        });

        hold = 0f; ph = 0f;
        _glitchTele = Gen(0.25f, t =>
        {
            if (((int)(t * Rate)) % 40 == 0) hold = Noise();
            ph += MathHelper.TwoPi * (1200f - t * 3000f) / Rate;
            return ((MathF.Sin(ph) > 0 ? 0.4f : -0.4f) + hold * 0.4f) * MathF.Exp(-t * 6f) * 0.7f;
        });

        hold = 0f;
        _glitchZap = Gen(0.35f, t =>
        {
            if (((int)(t * Rate)) % 6 == 0) hold = Noise();
            return hold * MathF.Exp(-t * 6f) * 0.7f * (0.5f + 0.5f * MathF.Sin(t * 400f));
        });

        ph = 0f; lp = 0f; hold = 0f;
        _glitchBoom = Gen(0.8f, t =>
        {
            if (((int)(t * Rate)) % 12 == 0) hold = Noise();
            ph += MathHelper.TwoPi * (120f * MathF.Exp(-t * 5f) + 35f) / Rate;
            return MathF.Tanh((MathF.Sin(ph) + hold * 0.7f) * MathF.Exp(-t * 3.5f) * 2.8f) * 0.95f;
        });

        ph = 0f;
        _click = Gen(0.06f, t => { ph += MathHelper.TwoPi * 1800f / Rate; return MathF.Sin(ph) * MathF.Exp(-t * 60f) * 0.4f; });

        ph = 0f; lp = 0f;
        _bolt = Gen(0.25f, t =>
        {
            lp += (Noise() - lp) * 0.6f;
            return (lp * 0.5f) * MathF.Exp(-t * 14f) * 0.6f;
        });

        _sawInst = _sawLoop.CreateInstance();
        _sawInst.IsLooped = true;
        _mowInst = _mowLoop.CreateInstance();
        _mowInst.IsLooped = true;
    }

    public void SetListener(Vector3 pos, Vector3 right)
    {
        _listener = pos;
        _listenerRight = right;
    }

    void Play3D(SoundEffect s, Vector3 pos, float vol, float pitchRange)
    {
        Vector3 to = pos - _listener;
        float dist = to.Length();
        float pan = dist > 0.01f ? MathHelper.Clamp(Vector3.Dot(to / dist, _listenerRight), -1f, 1f) * 0.8f : 0f;
        float v = MathHelper.Clamp(1f / (1f + dist * 0.05f), 0.1f, 1f);
        s.Play(MathHelper.Clamp(vol * v * Master, 0f, 1f), Pitch(pitchRange), pan);
    }

    public void Swish() => _swish.Play(0.55f * Master, Pitch(0.12f), 0f);
    public void Punch() => _punch.Play(0.7f * Master, Pitch(0.1f), 0f);
    public void Cast() => _cast.Play(0.55f * Master, Pitch(0.08f), 0f);
    public void Lightning() => _crack.Play(0.8f * Master, Pitch(0.1f), 0f);
    public void VoidBlast() => _void.Play(0.9f * Master, 0f, 0f);
    public void Shield() => _shield.Play(0.6f * Master, 0f, 0f);
    public void Click() => _click.Play(0.5f * Master, 0f, 0f);
    public void Boom(Vector3 pos) => Play3D(_boom, pos, 1f, 0.08f);
    public void HunterCharge(Vector3 pos) => Play3D(_hkCharge, pos, 0.55f, 0.05f);
    public void HunterShot(Vector3 pos) => Play3D(_hkShot, pos, 0.75f, 0.08f);
    public void BoltHit(Vector3 pos) => Play3D(_bolt, pos, 0.6f, 0.1f);
    public void GlitchTeleport(Vector3 pos) => Play3D(_glitchTele, pos, 0.6f, 0.15f);
    public void GlitchZap(Vector3 pos) => Play3D(_glitchZap, pos, 0.7f, 0.1f);
    public void GlitchBoom(Vector3 pos) => Play3D(_glitchBoom, pos, 1f, 0.06f);
    public void KillAt(Vector3 pos)
    {
        if (++_killsThisFrame > 3) return;
        Play3D(_kill, pos, 0.75f, 0.12f);
    }

    /// <summary>Engine loops for the chainsaw / mower. Call every frame with whether they're running.</summary>
    public void Engines(bool saw, bool mower, bool cutting)
    {
        SetLoop(_sawInst, saw, cutting ? 0.25f : 0f, 0.55f);
        SetLoop(_mowInst, mower, cutting ? 0.2f : -0.1f, 0.6f);
    }

    void SetLoop(SoundEffectInstance inst, bool on, float pitch, float vol)
    {
        if (on)
        {
            inst.Pitch = pitch;
            inst.Volume = vol * Master;
            if (inst.State != SoundState.Playing) inst.Play();
        }
        else if (inst.State == SoundState.Playing) inst.Stop();
    }

    static SoundEffect Gen(float seconds, Func<float, float> f, bool fade = true)
    {
        int n = (int)(seconds * Rate);
        var buf = new byte[n * 2];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float edge = fade ? MathF.Min(1f, (n - i) / 200f) : 1f; // de-click tail (not for loops)
            short v = (short)(MathHelper.Clamp(f(t) * edge, -1f, 1f) * 32000f);
            buf[i * 2] = (byte)(v & 0xFF);
            buf[i * 2 + 1] = (byte)((v >> 8) & 0xFF);
        }
        return new SoundEffect(buf, Rate, AudioChannels.Mono);
    }

    float Pitch(float range) => (_rng.NextSingle() * 2f - 1f) * range;

    public void BeginFrame() => _killsThisFrame = 0;

    public void Shot() => _shot.Play(0.32f * Master, Pitch(0.06f), 0f);
    public void Hurt() => _hurt.Play(0.6f * Master, Pitch(0.05f), 0f);
    public void Dash() => _dash.Play(0.5f * Master, Pitch(0.1f), 0f);
    public void Jump() => _jump.Play(0.4f * Master, 0f, 0f);
    public void Death() => _death.Play(1f * Master, 0f, 0f);

    public void Kill(Vector3 pos, Vector3 listener, Vector3 right)
    {
        if (++_killsThisFrame > 3) return; // don't stack dozens in one frame
        Vector3 to = pos - listener;
        float dist = to.Length();
        float pan = dist > 0.01f ? MathHelper.Clamp(Vector3.Dot(to / dist, right), -1f, 1f) * 0.8f : 0f;
        float vol = MathHelper.Clamp(1f / (1f + dist * 0.05f), 0.15f, 1f);
        _kill.Play(0.75f * vol * Master, Pitch(0.12f), pan);
    }
}
