using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

/// <summary>
/// Doom-style first-person camera at the knight's eyes: free mouse/stick look, a stepped view bob while running,
/// a dip on landing, smoothed step-ups (stairs/ledges), trauma shake, and a fall-to-the-floor tilt on death.
/// The weapon/hands are drawn separately as a view model (see <see cref="Player.UpdateViewModel"/>).
/// </summary>
public sealed class FirstPersonCamera
{
    public float Yaw, Pitch;
    public Vector3 Position, Forward;
    public Matrix View, Projection, ViewModelProjection;
    public float Fov = MathHelper.ToRadians(72f);

    public const float EyeHeight = 1.66f;
    const float MinPitch = -1.45f, MaxPitch = 1.45f;

    float _eyeY, _landDip, _deathT, _deathRoll;
    bool _wasGrounded = true;

    public Vector3 FlatForward => new(MathF.Sin(Yaw), 0, MathF.Cos(Yaw));
    public Vector3 Right => new(-MathF.Cos(Yaw), 0, MathF.Sin(Yaw));
    /// <summary>World-space camera transform (inverse of <see cref="View"/>).</summary>
    public Matrix World => Matrix.Invert(View);
    /// <summary>Shots/spell rays start this far in front of the eye.</summary>
    public float Boom => 0.3f;

    public void Reset(Player p)
    {
        Yaw = p.Yaw;
        Pitch = 0.05f;
        _eyeY = p.Pos.Y + EyeHeight;
        _landDip = _deathT = 0f;
        _deathRoll = 0f;
        _wasGrounded = true;
    }

    public void Update(float dt, InputMap input, Player p, float trauma, float aspect, Random rng, bool dead)
    {
        if (!dead)
        {
            Yaw -= input.Look.X;
            Pitch = MathHelper.Clamp(Pitch + input.Look.Y, MinPitch, MaxPitch);
            _deathT = 0f;
        }
        else
        {
            _deathT += dt;
            if (_deathRoll == 0f) _deathRoll = rng.NextSingle() < 0.5f ? -1f : 1f;
        }

        // Eye height: step-ups ease in (no snapping on stairs), falls/jumps follow directly; landing dips the view.
        float target = p.Pos.Y + EyeHeight;
        if (target > _eyeY && p.Grounded) _eyeY += (target - _eyeY) * (1f - MathF.Exp(-18f * dt));
        else _eyeY = target;
        if (p.Grounded && !_wasGrounded) _landDip = 0.14f;
        _wasGrounded = p.Grounded;
        _landDip = MathF.Max(0f, _landDip - dt * 0.7f);

        // Stepped view bob (matches the body's stiff run cadence).
        float speed = new Vector2(p.Vel.X, p.Vel.Z).Length();
        float run = p.Grounded ? MathHelper.Clamp(speed / Player.RunSpeed, 0f, 1f) : 0f;
        float bob = MathF.Abs(MathF.Sin(p.RunPhase)) * 0.055f * run;

        float eye = _eyeY - _landDip + bob;
        float roll = 0f, pitch = Pitch;
        if (dead)
        {
            float f = MathHelper.Clamp(_deathT / 0.7f, 0f, 1f);
            f = 1f - (1f - f) * (1f - f);
            eye = MathHelper.Lerp(eye, p.Pos.Y + 0.3f, f);   // collapse to the floor
            roll = _deathRoll * 0.6f * f;                    // and tip over
            pitch = MathHelper.Lerp(Pitch, -0.25f, f);
        }
        Position = new Vector3(p.Pos.X, eye, p.Pos.Z);

        Forward = new Vector3(MathF.Sin(Yaw) * MathF.Cos(pitch), -MathF.Sin(pitch), MathF.Cos(Yaw) * MathF.Cos(pitch));

        Vector3 shake = Vector3.Zero;
        if (trauma > 0f)
        {
            float s = trauma * trauma;
            shake = new Vector3(rng.NextSingle() * 2 - 1, rng.NextSingle() * 2 - 1, rng.NextSingle() * 2 - 1) * 0.12f * s;
            roll += (rng.NextSingle() * 2 - 1) * 0.04f * s;
        }
        Vector3 up = Vector3.Transform(Vector3.Up, Matrix.CreateFromAxisAngle(Forward, roll));
        View = Matrix.CreateLookAt(Position + shake, Position + shake + Forward, up);
        Projection = Matrix.CreatePerspectiveFieldOfView(Fov, aspect, 0.08f, 600f);
        // The hands/weapon use a narrower lens and a tiny near plane so they never distort or clip.
        ViewModelProjection = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(58f), aspect, 0.02f, 20f);
    }

    /// <summary>Dev model viewer: look at <paramref name="target"/> from a fixed orbit (stops at walls). Call after Update.</summary>
    public void Inspect(World w, Vector3 target, float yaw, float dist, float height)
    {
        const float margin = 0.45f;
        Vector3 off = new(MathF.Sin(yaw) * dist, height, MathF.Cos(yaw) * dist);
        float len = off.Length();
        float hit = w.Raycast(target, off / len, 0f, len + margin);
        if (hit < len + margin) off *= MathF.Max(0.5f, hit - margin) / len;
        Position = target + off;
        Forward = Vector3.Normalize(target - Position);
        View = Matrix.CreateLookAt(Position, target, Vector3.Up);
    }
}
