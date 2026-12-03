using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

/// <summary>
/// The human soldier. Fast, DOOM-style movement (instant accel, dash, jump) over a multi-level world
/// (terrain, decks, ramps, crates), with a rigid-part pose quantised for stiff, punchy N64-style animation.
/// </summary>
public sealed class Player
{
    public Vector3 Pos, Vel;
    public float Yaw;
    public float Hp;
    public const float MaxHp = 100f, Radius = 0.45f, BodyHeight = 1.9f, RunSpeed = 9.5f, DashSpeed = 26f;
    public const float DashCooldown = 0.65f, MaxSlope = 1.1f, SlagDps = 22f;
    public bool Grounded, Dead, OnSlag;
    public float ShootTimer, HurtTimer, Invuln, DashTimer, DashCd, RunPhase, DeathT, Recoil;
    public Vector3 MuzzleWorld;

    Vector3 _dashDir;
    Matrix _torso, _head, _armL, _armR, _legL, _legR;

    public void Reset(World world)
    {
        Pos = new Vector3(0, world.SurfaceTop(0, 0), 0);
        Vel = Vector3.Zero;
        Yaw = MathF.Atan2(TerrainFn.GatePos.X, TerrainFn.GatePos.Y); // face the gate
        Hp = MaxHp;
        Dead = false;
        Grounded = true;
        OnSlag = false;
        ShootTimer = HurtTimer = Invuln = DashTimer = DashCd = RunPhase = DeathT = Recoil = 0f;
    }

    public bool Damage(float amount)
    {
        if (Dead || Invuln > 0f) return false;
        Hp -= amount;
        Invuln = 0.22f;
        HurtTimer = 0.3f;
        return true;
    }

    public void OnShot()
    {
        ShootTimer = 0.4f;
        Recoil = 1f;
    }

    public void Update(float dt, InputMap input, ChaseCamera cam, World world, Sfx sfx)
    {
        ShootTimer -= dt; HurtTimer -= dt; Invuln -= dt; DashTimer -= dt; DashCd -= dt;
        Recoil = MathF.Max(0f, Recoil - dt * 9f);

        if (Dead)
        {
            DeathT += dt;
            Pose(cam, 0f);
            return;
        }

        Vector3 fwd = cam.FlatForward, right = cam.Right;
        Vector2 mv = input.Move;
        Vector3 wish = fwd * mv.Y + right * mv.X;

        var hv = new Vector2(Vel.X, Vel.Z);
        var target = new Vector2(wish.X, wish.Z) * RunSpeed;
        float accel = Grounded ? 85f : 32f;
        Vector2 diff = target - hv;
        float dl = diff.Length();
        hv = dl <= accel * dt || dl < 1e-5f ? target : hv + diff / dl * accel * dt;

        if (input.Dash && DashCd <= 0f)
        {
            _dashDir = wish.LengthSquared() > 0.01f ? Vector3.Normalize(wish) : new Vector3(MathF.Sin(Yaw), 0, MathF.Cos(Yaw));
            DashTimer = 0.16f;
            DashCd = DashCooldown;
            sfx.Dash();
        }
        if (DashTimer > 0f) hv = new Vector2(_dashDir.X, _dashDir.Z) * DashSpeed;

        if (input.Jump && Grounded)
        {
            Vel.Y = 10.5f;
            Grounded = false;
            sfx.Jump();
        }

        // Horizontal: collide with cliffs, decks, walls, crates, props (slides along them).
        Vector3 before = Pos;
        world.Move(ref Pos, hv * dt, Radius, BodyHeight, MaxSlope);
        if (dt > 0f)
        {
            Vel.X = (Pos.X - before.X) / dt;
            Vel.Z = (Pos.Z - before.Z) / dt;
        }

        // Vertical: gravity, head bumps under decks, landing on the highest surface within reach.
        Vel.Y -= 30f * dt;
        float newY = Pos.Y + Vel.Y * dt;
        if (Vel.Y > 0f)
        {
            float ceil = world.Ceiling(Pos.X, Pos.Z, Pos.Y + BodyHeight - 0.1f);
            if (newY + BodyHeight > ceil) { newY = ceil - BodyHeight; Vel.Y = 0f; }
        }
        float g = world.GroundHeight(Pos.X, Pos.Z, Pos.Y);
        if (newY <= g || (Grounded && Vel.Y <= 0f && newY - g < 0.45f))
        {
            Pos.Y = g;
            if (Vel.Y < 0f) Vel.Y = 0f;
            Grounded = true;
        }
        else
        {
            Pos.Y = newY;
            Grounded = false;
        }

        // Molten slag burns.
        OnSlag = Grounded && World.OnSlag(Pos);
        if (OnSlag)
        {
            Hp -= SlagDps * dt;
            HurtTimer = MathF.Max(HurtTimer, 0.1f);
        }

        float speed = new Vector2(Vel.X, Vel.Z).Length();
        float targetYaw = Yaw;
        if (ShootTimer > 0f) targetYaw = cam.Yaw;
        else if (speed > 0.5f) targetYaw = MathF.Atan2(Vel.X, Vel.Z);
        Yaw += MathHelper.WrapAngle(targetYaw - Yaw) * (1f - MathF.Exp(-22f * dt));

        RunPhase += speed * dt * 1.35f;
        Pose(cam, speed);
    }

    void Pose(ChaseCamera cam, float speed)
    {
        float run = Grounded ? MathHelper.Clamp(speed / RunSpeed, 0f, 1f) : 0f;
        float s = MathF.Sin(RunPhase);
        float stepped = MathF.Round(s * 2f) / 2f; // 5 discrete poses = stiff N64 cadence
        float swing = stepped * 0.85f * run;
        float bob = Grounded ? MathF.Abs(stepped) * 0.08f * run : 0f;

        float legL = swing, legR = -swing, armL = -swing * 0.8f, armR = -0.65f + swing * 0.4f;
        float lean = run * 0.18f + (DashTimer > 0f ? 0.4f : 0f);
        if (!Grounded) { legL = -0.7f; legR = 0.35f; armL = -2.3f; }
        if (ShootTimer > 0f)
        {
            float ap = -MathHelper.PiOver2 + cam.Pitch * 0.6f - Recoil * 0.25f;
            armR = ap;
            armL = ap + 0.18f;
        }

        Matrix root = Matrix.CreateRotationY(Yaw);
        root.Translation = Pos;
        _torso = Matrix.CreateRotationX(lean) * Matrix.CreateTranslation(0, 0.95f + bob, 0) * root;
        _head = Matrix.CreateTranslation(0, 0.62f, 0) * _torso;
        _armR = Matrix.CreateRotationX(armR) * Matrix.CreateTranslation(-0.46f, 0.55f, 0) * _torso; // right = -X
        _armL = Matrix.CreateRotationX(armL) * Matrix.CreateTranslation(0.46f, 0.55f, 0) * _torso;
        _legR = Matrix.CreateRotationX(legR) * Matrix.CreateTranslation(-0.17f, 0.95f + bob, 0) * root;
        _legL = Matrix.CreateRotationX(legL) * Matrix.CreateTranslation(0.17f, 0.95f + bob, 0) * root;
        MuzzleWorld = Vector3.Transform(Models.MuzzleLocal, _armR);
    }

    public void Draw(DynamicBatch lit, Models m)
    {
        if (Dead) return; // the body bursts into gibs on death
        Color tint = HurtTimer > 0f ? new Color(255, 150, 150) : Color.White;
        float flash = HurtTimer > 0.2f ? 0.6f : 0f;
        lit.Add(m.Torso, ref _torso, tint, flash);
        lit.Add(m.Head, ref _head, tint, flash);
        lit.Add(m.Arm, ref _armR, tint, flash);
        lit.Add(m.Gun, ref _armR, Color.White);
        lit.Add(m.Arm, ref _armL, tint, flash);
        lit.Add(m.Leg, ref _legR, tint, flash);
        lit.Add(m.Leg, ref _legL, tint, flash);
    }
}
