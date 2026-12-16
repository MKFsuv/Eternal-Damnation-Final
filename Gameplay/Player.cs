using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

/// <summary>
/// The horned knight. Fast, DOOM-style movement (instant accel, dash, jump, melee lunges) over a multi-level world
/// (terrain, decks, ramps, crates), with a rigid-part pose quantised for stiff, punchy N64-style animation.
/// The pose changes per equipped weapon (rifle, sword, fists, chainsaw, lawn mower, spell hand).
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
    public Vector3 MuzzleWorld, HandWorld;

    // Set by the Arsenal each frame.
    public int Weapon;
    public float SpeedMul = 1f, AimYaw, AimTimer, AttackT = 99f, AttackDur = 0.3f, CastT = 99f, SpellReady = 1f;
    public int AttackSide;
    public bool EngineOn;

    /// <summary>Draw the whole knight (dev model viewer). In normal play the view is first person: only the view model.</summary>
    public bool ShowBody;

    Vector3 _dashDir;
    Matrix _vmR, _vmL; // first-person view-model arms (world space)
    float _dashSpeed = DashSpeed, _time, _capeAng = 0.1f;
    Matrix _torso, _head, _armL, _armR, _legL, _legR, _mower, _cape;

    public void Reset(World world)
    {
        Pos = new Vector3(0, world.SurfaceTop(0, 0), 0);
        Vel = Vector3.Zero;
        Yaw = MathF.Atan2(TerrainFn.GatePos.X, TerrainFn.GatePos.Y); // face the gate
        Hp = MaxHp;
        Dead = false;
        Grounded = true;
        OnSlag = false;
        ShootTimer = HurtTimer = Invuln = DashTimer = DashCd = RunPhase = DeathT = Recoil = AimTimer = 0f;
        AttackT = CastT = 99f;
        SpeedMul = 1f;
        Weapon = 0;
    }

    public bool Damage(float amount)
    {
        if (Dead || Invuln > 0f) return false;
        Hp -= amount;
        Invuln = 0.22f;
        HurtTimer = 0.3f;
        return true;
    }

    /// <summary>Continuous damage (fire, flamethrower) that ignores hit invulnerability.</summary>
    public void Burn(float amount)
    {
        if (Dead) return;
        Hp -= amount;
        HurtTimer = MathF.Max(HurtTimer, 0.12f);
    }

    public void OnShot()
    {
        ShootTimer = 0.4f;
        Recoil = 1f;
    }

    /// <summary>Face a direction for a short time (melee/spell aim).</summary>
    public void FaceFor(float yaw, float time)
    {
        AimYaw = yaw;
        AimTimer = MathF.Max(AimTimer, time);
    }

    public void StartAttack(float duration, int side)
    {
        AttackT = 0f;
        AttackDur = duration;
        AttackSide = side;
    }

    /// <summary>Short burst of movement toward a melee target.</summary>
    public void Lunge(Vector3 dirFlat, float speed, float time)
    {
        _dashDir = dirFlat;
        _dashSpeed = speed;
        DashTimer = MathF.Max(DashTimer, time);
    }

    public void Update(float dt, InputMap input, FirstPersonCamera cam, World world, Sfx sfx)
    {
        _time += dt;
        ShootTimer -= dt; HurtTimer -= dt; Invuln -= dt; DashTimer -= dt; DashCd -= dt; AimTimer -= dt;
        AttackT += dt; CastT += dt;
        Recoil = MathF.Max(0f, Recoil - dt * 9f);

        if (Dead)
        {
            DeathT += dt;
            Pose(cam, 0f, dt);
            return;
        }

        Vector3 fwd = cam.FlatForward, right = cam.Right;
        Vector2 mv = input.Move;
        Vector3 wish = fwd * mv.Y + right * mv.X;

        var hv = new Vector2(Vel.X, Vel.Z);
        var target = new Vector2(wish.X, wish.Z) * RunSpeed * SpeedMul;
        float accel = Grounded ? 85f : 32f;
        Vector2 diff = target - hv;
        float dl = diff.Length();
        hv = dl <= accel * dt || dl < 1e-5f ? target : hv + diff / dl * accel * dt;

        if (input.Dash && DashCd <= 0f)
        {
            _dashDir = wish.LengthSquared() > 0.01f ? Vector3.Normalize(wish) : new Vector3(MathF.Sin(Yaw), 0, MathF.Cos(Yaw));
            _dashSpeed = DashSpeed;
            DashTimer = 0.16f;
            DashCd = DashCooldown;
            sfx.Dash();
        }
        if (DashTimer > 0f) hv = new Vector2(_dashDir.X, _dashDir.Z) * _dashSpeed;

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
        if (!ShowBody) Yaw = cam.Yaw; // first person: the body always faces where you look
        else
        {
            // Dev model viewer (third person): turn toward the attack target / movement direction.
            float targetYaw = Yaw;
            if (AimTimer > 0f) targetYaw = AimYaw;
            else if (ShootTimer > 0f) targetYaw = cam.Yaw;
            else if (speed > 0.5f) targetYaw = MathF.Atan2(Vel.X, Vel.Z);
            Yaw += MathHelper.WrapAngle(targetYaw - Yaw) * (1f - MathF.Exp(-22f * dt));
        }

        RunPhase += speed * dt * 1.35f;
        Pose(cam, speed, dt);
    }

    static float Step4(float t) => MathF.Round(MathHelper.Clamp(t, 0f, 1f) * 4f) / 4f; // stiff 4-frame tweening

    void Pose(FirstPersonCamera cam, float speed, float dt)
    {
        float run = Grounded ? MathHelper.Clamp(speed / RunSpeed, 0f, 1f) : 0f;
        float s = MathF.Sin(RunPhase);
        float stepped = MathF.Round(s * 2f) / 2f; // 5 discrete poses = stiff N64 cadence
        float swing = stepped * 0.85f * run;
        float bob = Grounded ? MathF.Abs(stepped) * 0.08f * run : 0f;

        float legL = swing, legR = -swing, armL = -swing * 0.8f, armR = -0.65f + swing * 0.4f;
        float lean = run * 0.18f + (DashTimer > 0f ? 0.4f : 0f);
        float twist = 0f;
        if (!Grounded) { legL = -0.7f; legR = 0.35f; armL = -2.3f; }

        bool attacking = AttackT < AttackDur;
        float at = attacking ? AttackT / AttackDur : 1f;
        float jitter = EngineOn ? 0.05f * MathF.Sin(_time * 70f) : 0f;
        switch (Weapon)
        {
            case Arsenal.Rifle:
                if (ShootTimer > 0f)
                {
                    float ap = -MathHelper.PiOver2 + cam.Pitch * 0.6f - Recoil * 0.25f;
                    armR = ap;
                    armL = ap + 0.18f;
                }
                break;
            case Arsenal.Sword:
                armR = -0.95f;
                if (attacking)
                {
                    float q = Step4(at * 1.4f);
                    armR = MathHelper.Lerp(-2.9f, -0.35f, q);
                    twist = MathHelper.Lerp(0.75f, -0.75f, q) * (AttackSide == 0 ? 1f : -1f);
                    lean += 0.15f;
                }
                armL = MathF.Min(armL, -0.4f);
                break;
            case Arsenal.Fists:
                armR = -1.25f; armL = -1.25f; // guard up
                if (attacking)
                {
                    float q = Step4(at * 1.6f);
                    if (AttackSide == 2)
                    {
                        armR = MathHelper.Lerp(-0.3f, -2.9f, q); // uppercut
                        lean -= 0.2f;
                    }
                    else
                    {
                        float punch = q < 1f ? -1.62f : -1.25f;
                        if (AttackSide == 0) armR = punch; else armL = punch;
                        twist = (AttackSide == 0 ? -0.35f : 0.35f) * (1f - q * 0.5f);
                        lean += 0.2f;
                    }
                }
                break;
            case Arsenal.Chainsaw:
                armR = -1.25f + jitter;
                armL = -1.15f + jitter;
                lean += 0.1f;
                break;
            case Arsenal.Mower:
                armR = -0.85f + jitter * 0.5f;
                armL = -0.85f + jitter * 0.5f;
                lean += 0.12f;
                break;
            case Arsenal.Rocket:
                armR = -MathHelper.PiOver2 + cam.Pitch * 0.6f - Recoil * 0.2f; // launcher levelled at the crosshair
                break;
            case Arsenal.Grenade: case Arsenal.Sticky: case Arsenal.Mine:
                armR = attacking ? MathHelper.Lerp(-2.6f, -0.6f, Step4(at)) : -0.9f; // overarm throw
                break;
            default: // spells: casting hand forward
                armR = MathF.Max(armR, -0.7f);
                armL = CastT < 0.3f ? -1.6f : -0.55f;
                break;
        }

        Matrix root = Matrix.CreateRotationY(Yaw);
        root.Translation = Pos;
        _torso = Matrix.CreateRotationY(twist) * Matrix.CreateRotationX(lean) * Matrix.CreateTranslation(0, 0.95f + bob, 0) * root;
        _head = Matrix.CreateRotationY(-twist * 0.5f) * Matrix.CreateTranslation(0, 0.62f, 0) * _torso;
        _armR = Matrix.CreateRotationX(armR) * Matrix.CreateTranslation(-0.46f, 0.55f, 0) * _torso; // right = -X
        _armL = Matrix.CreateRotationX(armL) * Matrix.CreateTranslation(0.46f, 0.55f, 0) * _torso;
        _legR = Matrix.CreateRotationX(legR) * Matrix.CreateTranslation(-0.17f, 0.95f + bob, 0) * root;
        _legL = Matrix.CreateRotationX(legL) * Matrix.CreateTranslation(0.17f, 0.95f + bob, 0) * root;
        // Cape: world-space hang angle (bottom swings back), stepped idle sway, flung back when running/airborne/dashing.
        // It's parented to the torso, so subtract the torso lean to get its local angle.
        float sway = MathF.Round(MathF.Sin(_time * 1.6f) * 2f) / 2f * 0.05f;
        float capeTarget = 0.12f + sway + 0.5f * run;
        if (!Grounded) capeTarget = 0.85f;
        if (DashTimer > 0f) capeTarget = 0.95f;
        _capeAng += (capeTarget - _capeAng) * (1f - MathF.Exp(-7f * dt));
        float capeLocal = MathF.Round(_capeAng * 16f) / 16f - lean;
        _cape = Matrix.CreateRotationX(capeLocal) * Matrix.CreateTranslation(0, 0.64f, -0.27f) * _torso;
        _mower = Matrix.CreateTranslation(Models.MowerOffset + new Vector3(0, MathF.Abs(jitter) * 0.6f, 0)) * root;
        MuzzleWorld = Vector3.Transform(Models.MuzzleLocal, _armR);
        HandWorld = Vector3.Transform(new Vector3(0, -0.72f, 0.05f), _armL);
        RightHandWorld = Vector3.Transform(HandLocal, _armR);
    }

    /// <summary>Where a held grenade / sticky bomb / mine sits in right-arm space.</summary>
    static readonly Vector3 HandLocal = new(0, -0.8f, 0.12f);
    /// <summary>The right hand (throws leave from here).</summary>
    public Vector3 RightHandWorld;

    /// <summary>Held throwable in the right hand, hidden right after the release.</summary>
    void DrawHeld(DynamicBatch lit, DynamicBatch glow, Models m, in Matrix arm, float scale, float time)
    {
        bool released = AttackT < AttackDur && AttackT / AttackDur > 0.35f;
        if (released) return;
        Matrix w = Matrix.CreateScale(scale) * Matrix.CreateTranslation(HandLocal) * arm;
        switch (Weapon)
        {
            case Arsenal.Grenade: lit.Add(m.Grenade, ref w, Color.White); break;
            case Arsenal.Sticky:
                lit.Add(m.Sticky, ref w, Color.White);
                if (MathF.Sin(time * 4f) > 0f) glow.Add(m.StickyLight, ref w, Color.White);
                break;
            case Arsenal.Mine:
                Matrix mw = Matrix.CreateRotationX(MathHelper.PiOver2) * w; // held flat against the palm
                lit.Add(m.Mine, ref mw, Color.White);
                glow.Add(m.MineLight, ref mw, new Color(255, 200, 80));
                break;
        }
    }

    /// <summary>World position of the mower deck centre (for damage).</summary>
    public Vector3 MowerCenter => Vector3.Transform(new Vector3(0, 0.35f, 0.1f), _mower);
    /// <summary>World position and direction of the mower's side chute (right side).</summary>
    public Vector3 ChutePos => Vector3.Transform(new Vector3(-1.2f, 0.32f, 0f), _mower);
    public Vector3 RightDir => new(-MathF.Cos(Yaw), 0, MathF.Sin(Yaw));
    public Vector3 FacingDir => new(MathF.Sin(Yaw), 0, MathF.Cos(Yaw));

    // ------------------------------------------------------------------ first-person view model

    /// <summary>One view-model arm: arm mesh pointed forward (-Z view), knuckles up, then pitch (up), yaw (left) and
    /// roll about its length, placed at a shoulder point in view space and carried by the camera.</summary>
    static Matrix VmArm(Vector3 shoulder, float pitch, float yaw, float roll, in Matrix camWorld) =>
        Matrix.CreateScale(0.5f) * Matrix.CreateRotationX(-MathHelper.PiOver2) * Matrix.CreateRotationY(MathHelper.Pi)
        * Matrix.CreateRotationZ(roll) * Matrix.CreateRotationX(pitch) * Matrix.CreateRotationY(yaw)
        * Matrix.CreateTranslation(shoulder) * camWorld;

    /// <summary>
    /// Doom-style hands: right hand holds the weapon, left arm carries the shield (and casts spells).
    /// Stiff, stepped weapon bob while running; per-weapon idle/attack poses. Also sets MuzzleWorld/HandWorld.
    /// Call after the camera has updated.
    /// </summary>
    public void UpdateViewModel(FirstPersonCamera cam)
    {
        if (ShowBody) return;
        Matrix camWorld = cam.World;
        float speed = new Vector2(Vel.X, Vel.Z).Length();
        float run = Grounded ? MathHelper.Clamp(speed / RunSpeed, 0f, 1f) : 0f;
        float sx = MathF.Round(MathF.Sin(RunPhase) * 2f) / 2f, sy = MathF.Round(MathF.Abs(MathF.Cos(RunPhase)) * 2f) / 2f;
        var bob = new Vector3(sx * 0.03f * run, -sy * 0.025f * run + MathF.Sin(_time * 2f) * 0.004f, 0f);
        if (!Grounded) bob.Y += MathHelper.Clamp(-Vel.Y * 0.004f, -0.05f, 0.05f);

        // Shoulders sit just in front of / below the eye, so only forearms, hands and weapons are in frame:
        // right hand lower-right, shield arm lower-left (rolled so the shield face tilts up toward you).
        Vector3 sr = new Vector3(0.25f, -0.25f, -0.1f) + bob, sl = new Vector3(-0.29f, -0.27f, -0.08f) + bob;
        // Right arm / left (shield) arm: pitch (up), yaw (left), roll
        float rp = 0.2f, ry = 0.05f, rr = 0f, lp = 0.18f, ly = 0.08f, lr = -1.15f;
        bool attacking = AttackT < AttackDur;
        float at = attacking ? AttackT / AttackDur : 1f;
        float jitter = EngineOn ? 0.02f * MathF.Sin(_time * 70f) : 0f;
        switch (Weapon)
        {
            case Arsenal.Rifle:
                rp = 0.16f; ry = 0.06f;
                sr.Z += Recoil * 0.05f; rp += Recoil * 0.06f;
                break;
            case Arsenal.Sword:
                // Held at the right, blade angled up and in across the view.
                rp = 0.62f; ry = 0.3f; rr = -0.55f;
                if (attacking)
                {
                    float q = Step4(at * 1.4f);
                    // Forehand: high right → low left. Backhand: the reverse.
                    float a = AttackSide == 1 ? 1f - q : q;
                    rp = MathHelper.Lerp(1.05f, -0.25f, a);
                    ry = MathHelper.Lerp(-0.25f, 0.75f, a);
                    rr = MathHelper.Lerp(-0.8f, 0.7f, a);
                    sr.Z -= 0.06f * MathF.Sin(a * MathHelper.Pi);
                }
                break;
            case Arsenal.Fists:
                rp = 0.32f; ry = 0.12f; rr = 0.25f;
                lp = 0.3f; ly = -0.1f; lr = -0.9f;
                if (attacking)
                {
                    float q = Step4(at * 1.6f), thrust = q < 1f ? 1f : 0f;
                    if (AttackSide == 2) { rp = MathHelper.Lerp(-0.3f, 1.2f, q); sr.Z -= 0.08f; } // uppercut
                    else if (AttackSide == 0) { sr.Z -= 0.22f * thrust; sr.X -= 0.08f * thrust; rp = 0.18f; }
                    else { sl.Z -= 0.22f * thrust; sl.X += 0.08f * thrust; lp = 0.18f; }
                }
                break;
            case Arsenal.Chainsaw:
                rp = 0.1f + jitter; ry = 0.1f;
                lp = 0.2f + jitter; ly = -0.3f; lr = -0.6f;
                break;
            case Arsenal.Mower:
                rp = -0.15f + jitter; ry = 0.04f;
                lp = -0.15f + jitter; ly = -0.06f; lr = -0.6f;
                break;
            case Arsenal.Rocket:
                // Launcher on the right, levelled down the view; kicks back on each shot.
                rp = 0.14f; ry = 0.1f; sr.X -= 0.02f;
                sr.Z += Recoil * 0.09f; rp += Recoil * 0.1f;
                break;
            case Arsenal.Grenade: case Arsenal.Sticky: case Arsenal.Mine:
                // Held up in the right hand; an overarm throw drops it forward.
                rp = 0.45f; ry = 0.18f; rr = 0.3f;
                if (attacking)
                {
                    float q = Step4(at);
                    rp = MathHelper.Lerp(1.3f, -0.3f, q);
                    sr.Z += 0.08f * (1f - q) - 0.1f * q;
                }
                break;
            default: // spells: the left (shield) hand thrusts forward to cast
                rp = 0.1f; ry = 0.05f;
                bool casting = CastT < 0.3f;
                lp = 0.3f; ly = -0.05f; lr = -0.7f;
                if (casting) sl.Z -= 0.12f * (1f - CastT / 0.3f);
                break;
        }
        _vmR = VmArm(sr, rp, ry, rr, camWorld);
        _vmL = VmArm(sl, lp, ly, lr, camWorld);
        MuzzleWorld = Vector3.Transform(Models.MuzzleLocal, _vmR);
        HandWorld = Vector3.Transform(new Vector3(0, -0.85f, 0.05f), _vmL);
        RightHandWorld = Vector3.Transform(HandLocal, _vmR);
    }

    /// <summary>Draws the first-person hands + weapon (call between Renderer3D.BeginViewModel and its flush).</summary>
    public void DrawViewModel(DynamicBatch lit, DynamicBatch glow, Models m, float time)
    {
        if (ShowBody || Dead) return;
        Color tint = HurtTimer > 0f ? new Color(255, 150, 150) : Color.White;
        float flash = HurtTimer > 0.2f ? 0.5f : 0f;
        lit.Add(m.ArmR, ref _vmR, tint, flash);
        lit.Add(m.ArmL, ref _vmL, tint, flash);
        float ember = 0.62f + 0.14f * MathF.Sin(time * 9f) * MathF.Sin(time * 3.7f);
        switch (Weapon)
        {
            case Arsenal.Rifle: lit.Add(m.Gun, ref _vmR, Color.White); break;
            case Arsenal.Sword:
                lit.Add(m.Sword, ref _vmR, Color.White);
                glow.Add(m.SwordRunes, ref _vmR, Color.White * ember);
                break;
            case Arsenal.Chainsaw: lit.Add(m.Chainsaw, ref _vmR, Color.White); break;
            case Arsenal.Mower: case Arsenal.Fists: break;
            case Arsenal.Rocket: lit.Add(m.Launcher, ref _vmR, Color.White); break;
            case Arsenal.Grenade: case Arsenal.Sticky: case Arsenal.Mine: DrawHeld(lit, glow, m, _vmR, 1.8f, time); break;
            default:
            {
                Color c = SpellColor(Weapon);
                float pulse = 0.85f + 0.15f * MathF.Sin(time * 12f);
                float size = (CastT < 0.2f ? 0.22f : 0.12f) * pulse * (0.5f + 0.5f * SpellReady);
                Matrix w = Matrix.CreateScale(size) * Matrix.CreateFromYawPitchRoll(time * 5f, time * 3f, 0f);
                w.Translation = HandWorld;
                glow.Add(m.Shard, ref w, c * (0.4f + 0.6f * SpellReady));
                break;
            }
        }
    }

    static Color SpellColor(int w) => w switch
    {
        Arsenal.Fireball => new Color(255, 120, 20),
        Arsenal.Lightning => new Color(140, 210, 255),
        Arsenal.Void => new Color(170, 60, 255),
        _ => new Color(255, 210, 90),
    };

    public void Draw(DynamicBatch lit, DynamicBatch glow, Models m, float time)
    {
        if (Dead) return; // the body bursts into gibs on death
        if (!ShowBody)
        {
            // First person: the body isn't drawn; only the mower sits in the world in front of you.
            if (Weapon == Arsenal.Mower) lit.Add(m.Mower, ref _mower, Color.White);
            return;
        }
        Color tint = HurtTimer > 0f ? new Color(255, 150, 150) : Color.White;
        float flash = HurtTimer > 0.2f ? 0.6f : 0f;
        lit.Add(m.Torso, ref _torso, tint, flash);
        lit.Add(m.Head, ref _head, tint, flash);
        lit.Add(m.ArmR, ref _armR, tint, flash);
        lit.Add(m.ArmL, ref _armL, tint, flash);
        lit.Add(m.Leg, ref _legR, tint, flash);
        lit.Add(m.Leg, ref _legL, tint, flash);
        lit.Add(m.Cape, ref _cape, tint, flash);
        float ember = 0.62f + 0.14f * MathF.Sin(time * 9f) * MathF.Sin(time * 3.7f); // additive: keep below white-out
        glow.Add(m.CapeGlow, ref _cape, Color.White * ember);
        glow.Add(m.HelmGlow, ref _head, Color.White * (0.9f + 0.1f * MathF.Sin(time * 5f)));
        switch (Weapon)
        {
            case Arsenal.Rifle: lit.Add(m.Gun, ref _armR, Color.White); break;
            case Arsenal.Sword:
                lit.Add(m.Sword, ref _armR, Color.White);
                glow.Add(m.SwordRunes, ref _armR, Color.White * ember);
                break;
            case Arsenal.Chainsaw: lit.Add(m.Chainsaw, ref _armR, Color.White); break;
            case Arsenal.Mower: lit.Add(m.Mower, ref _mower, Color.White); break;
            case Arsenal.Fists: break;
            case Arsenal.Rocket: lit.Add(m.Launcher, ref _armR, Color.White); break;
            case Arsenal.Grenade: case Arsenal.Sticky: case Arsenal.Mine: DrawHeld(lit, glow, m, _armR, 1f, time); break;
            default:
            {
                Color c = Weapon switch
                {
                    Arsenal.Fireball => new Color(255, 120, 20),
                    Arsenal.Lightning => new Color(140, 210, 255),
                    Arsenal.Void => new Color(170, 60, 255),
                    _ => new Color(255, 210, 90),
                };
                float pulse = 0.85f + 0.15f * MathF.Sin(time * 12f);
                float size = (CastT < 0.2f ? 0.55f : 0.32f) * pulse * (0.5f + 0.5f * SpellReady);
                Matrix w = Matrix.CreateScale(size) * Matrix.CreateFromYawPitchRoll(time * 5f, time * 3f, 0f);
                w.Translation = HandWorld;
                glow.Add(m.Shard, ref w, c * (0.4f + 0.6f * SpellReady));
                break;
            }
        }
    }
}
