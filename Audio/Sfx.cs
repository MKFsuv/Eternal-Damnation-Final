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
    }

    static SoundEffect Gen(float seconds, Func<float, float> f)
    {
        int n = (int)(seconds * Rate);
        var buf = new byte[n * 2];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float edge = MathF.Min(1f, (n - i) / 200f); // de-click tail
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
