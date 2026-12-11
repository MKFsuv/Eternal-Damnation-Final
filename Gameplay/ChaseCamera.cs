using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

/// <summary>
/// Third-person chase camera in the spirit of late-90s 3D platformers: a lagging follow point, free orbit,
/// pulled back and raised so the surrounding horde stays readable, with a slight over-the-shoulder offset
/// so the crosshair never sits on the player. Trauma-based shake.
/// Collision: the follow point is kept out of walls/decks, and the boom snaps in instantly when geometry blocks it
/// (so fast movement never clips through walls), then eases back out.
/// </summary>
public sealed class ChaseCamera
{
    public float Yaw, Pitch, Distance;
    public Vector3 Focus, Position, Forward;
    public Matrix View, Projection;
    public float Fov = MathHelper.ToRadians(68f);
    float _boom; // current (collided) distance

    const float MinPitch = -0.3f, MaxPitch = 1.15f, MinDist = 5.5f, MaxDist = 16f, Margin = 0.45f;

    public Vector3 FlatForward => new(MathF.Sin(Yaw), 0, MathF.Cos(Yaw));
    public Vector3 Right => new(-MathF.Cos(Yaw), 0, MathF.Sin(Yaw));

    public void Reset(Player p, World w)
    {
        Yaw = p.Yaw;
        Pitch = 0.4f;   // a bit more top-down than a platformer camera, so the 360° horde stays readable
        Distance = 10.5f;
        _boom = Distance;
        Focus = Target(p, w);
    }

    // Focus sits above and right of the head so the crosshair ray clears the player and lands ahead of them.
    // It's pulled back toward the head if that spot is inside geometry (under a deck, against a wall).
    Vector3 Target(Player p, World w)
    {
        Vector3 head = p.Pos + new Vector3(0, 1.7f, 0);
        Vector3 desired = p.Pos + new Vector3(0, 3.4f, 0) + Right * 1.1f;
        Vector3 off = desired - head;
        float len = off.Length();
        off /= len;
        float t = w.Raycast(head, off, 0f, len + Margin);
        return t < len + Margin ? head + off * MathF.Max(0f, t - Margin) : desired;
    }

    public void Update(float dt, InputMap input, Player p, World w, float trauma, float aspect, Random rng, bool deathOrbit)
    {
        if (deathOrbit) Yaw += 0.35f * dt;
        else
        {
            Yaw -= input.Look.X;
            Pitch = MathHelper.Clamp(Pitch + input.Look.Y, MinPitch, MaxPitch);
        }
        Distance = MathHelper.Clamp(Distance + input.Zoom, MinDist, MaxDist);

        // Lag-follow: tight horizontally, softer vertically (jumps don't yank the view).
        Vector3 t = Target(p, w);
        float kxz = 1f - MathF.Exp(-16f * dt), ky = 1f - MathF.Exp(-7f * dt);
        Focus.X += (t.X - Focus.X) * kxz;
        Focus.Z += (t.Z - Focus.Z) * kxz;
        Focus.Y += (t.Y - Focus.Y) * ky;

        // The lagging follow point must never end up behind geometry (e.g. above a deck the player just ran under).
        Vector3 head = p.Pos + new Vector3(0, 1.7f, 0);
        Vector3 off = Focus - head;
        float olen = off.Length();
        if (olen > 0.01f)
        {
            off /= olen;
            float ft = w.Raycast(head, off, 0f, olen + Margin);
            if (ft < olen + Margin) Focus = head + off * MathF.Max(0f, ft - Margin);
        }

        var dir = new Vector3(MathF.Sin(Yaw) * MathF.Cos(Pitch), -MathF.Sin(Pitch), MathF.Cos(Yaw) * MathF.Cos(Pitch));

        // Boom collision: snap in immediately, ease out slowly.
        float hit = w.Raycast(Focus, -dir, 0f, Distance + Margin);
        float allowed = hit < Distance + Margin ? MathF.Max(0.6f, hit - Margin) : Distance;
        _boom = allowed < _boom ? allowed : _boom + (allowed - _boom) * (1f - MathF.Exp(-4f * dt));

        Position = Focus - dir * _boom;
        float ground = TerrainFn.Height(Position.X, Position.Z) + 0.5f;
        if (Position.Y < ground) Position.Y = ground;
        Forward = Vector3.Normalize(Focus - Position);

        Vector3 shake = Vector3.Zero;
        float roll = 0f;
        if (trauma > 0f)
        {
            float s = trauma * trauma;
            shake = new Vector3(rng.NextSingle() * 2 - 1, rng.NextSingle() * 2 - 1, rng.NextSingle() * 2 - 1) * 0.45f * s;
            roll = (rng.NextSingle() * 2 - 1) * 0.05f * s;
        }
        Vector3 up = Vector3.Transform(Vector3.Up, Matrix.CreateFromAxisAngle(Forward, roll));
        View = Matrix.CreateLookAt(Position + shake, Position + shake + Forward, up);
        Projection = Matrix.CreatePerspectiveFieldOfView(Fov, aspect, 0.1f, 600f);
    }

    /// <summary>Dev model viewer: look at <paramref name="target"/> from a fixed orbit (no collision, no lag). Call after Update.</summary>
    public void Inspect(World w, Vector3 target, float yaw, float dist, float height)
    {
        Vector3 off = new(MathF.Sin(yaw) * dist, height, MathF.Cos(yaw) * dist);
        float len = off.Length();
        float hit = w.Raycast(target, off / len, 0f, len + Margin);
        if (hit < len + Margin) off *= MathF.Max(0.5f, hit - Margin) / len;
        Position = target + off;
        Forward = Vector3.Normalize(target - Position);
        View = Matrix.CreateLookAt(Position, target, Vector3.Up);
    }

    /// <summary>Distance from the camera to the follow point (shots start past it so they never hit the player).</summary>
    public float Boom => _boom;
}
