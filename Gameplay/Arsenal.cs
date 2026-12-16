using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

/// <summary>
/// The player's 9 slots (owner decision: one equipped at a time, switch with 1–9 / scroll wheel / d-pad,
/// fire with LMB / RT). Rifle = free aim through the crosshair. Melee and spells = soft auto-aim: they snap to
/// the best enemy in a cone in front of the crosshair, or go straight ahead if there is none.
/// All numbers below are PROPOSALS to tune in play.
/// </summary>
public sealed class Arsenal
{
    public const int Count = 13;
    public const int Rifle = 0, Sword = 1, Fists = 2, Chainsaw = 3, Mower = 4, Fireball = 5, Lightning = 6, Void = 7, Shield = 8;
    // Owner decision: explosives live in a second bank (Q swaps banks; 1–4 pick inside it). No cooldowns: fire rate only.
    public const int Rocket = 9, Grenade = 10, Sticky = 11, Mine = 12;
    public static readonly string[] Names = { "RIFLE", "SWORD", "FISTS", "CHAINSAW", "LAWN MOWER", "FIREBALL", "LIGHTNING", "VOID BLAST", "SHIELD",
                                              "ROCKET LAUNCHER", "GRENADES", "STICKY BOMBS", "MINES" };
    public static readonly string[] Labels = { "RF", "SW", "FS", "CS", "LM", "FB", "LT", "VB", "SH", "RL", "GR", "SB", "MN" };
    public static readonly float[] Cooldown = { 0f, 0f, 0f, 0f, 0f, 1.1f, 0.9f, 5f, 12f, 0f, 0f, 0f, 0f };
    public const float ShieldRadius = 3.4f, ShieldDuration = 4.5f;
    public static bool IsSpellSlot(int w) => w >= Fireball && w <= Shield;
    public static bool IsExplosive(int w) => w >= Rocket;
    public static int BankOf(int w) => w >= Rocket ? 1 : 0;
    public static int BankFirst(int bank) => bank == 0 ? Rifle : Rocket;
    public static int BankSize(int bank) => bank == 0 ? 9 : 4;
    // Time between shots/throws (a fire rate, not a cooldown bar).
    const float RocketRefire = 0.6f, ThrowRefire = 0.35f, MineRefire = 0.45f;

    public int Bank => BankOf(Equipped);
    readonly int[] _lastInBank = { Rifle, Rocket };

    public int Equipped;
    public readonly float[] Cd = new float[Count];
    public float ShieldTime;
    public bool Cutting;

    Player _p;
    FirstPersonCamera _cam;
    Horde _horde;
    World _world;
    Projectiles _proj;
    Feedback _fx;
    Sfx _sfx;
    Weapon _rifle;
    Random _rng;

    float _attackCd, _tick, _pendingT = -1f;
    int _combo;
    Vector3 _pendingDir;
    int _pendingKind, _pendingSide;

    static readonly Color Cyan = new(140, 210, 255), Violet = new(170, 60, 255), Gold = new(255, 200, 80), Orange = new(255, 130, 30);

    public void Init(Player p, FirstPersonCamera cam, Horde horde, World world, Projectiles proj, Feedback fx, Sfx sfx, Weapon rifle, Random rng)
    {
        _p = p; _cam = cam; _horde = horde; _world = world; _proj = proj; _fx = fx; _sfx = sfx; _rifle = rifle; _rng = rng;
    }

    public void Reset()
    {
        Equipped = Rifle;
        _lastInBank[0] = Rifle; _lastInBank[1] = Rocket;
        Array.Clear(Cd);
        ShieldTime = 0f;
        _attackCd = _tick = 0f;
        _pendingT = -1f;
        _combo = 0;
    }

    public Vector3 ShieldCenter => _p.Pos + new Vector3(0, 1f, 0);
    public float ShieldR => ShieldTime > 0f ? ShieldRadius : 0f;

    public void Equip(int w)
    {
        if (w == Equipped) return;
        Equipped = w;
        _lastInBank[BankOf(w)] = w;
        _attackCd = 0.12f; // brief draw time
        _combo = 0;
        _sfx.Click();
    }

    public void Update(float dt, InputMap input)
    {
        for (int i = 0; i < Count; i++) Cd[i] = MathF.Max(0f, Cd[i] - dt);
        _attackCd -= dt;
        ShieldTime = MathF.Max(0f, ShieldTime - dt);

        if (input.BankSwap) Equip(_lastInBank[1 - Bank]);
        if (input.WeaponAbsolute >= 0) Equip(Math.Clamp(input.WeaponAbsolute, 0, Count - 1)); // dev bot
        if (input.WeaponSelect >= 0 && input.WeaponSelect < BankSize(Bank)) Equip(BankFirst(Bank) + input.WeaponSelect);
        if (input.WeaponCycle != 0)
        {
            int first = BankFirst(Bank), n = BankSize(Bank);
            Equip(first + ((Equipped - first + input.WeaponCycle) % n + n) % n);
        }

        _p.Weapon = Equipped;
        _p.SpeedMul = 1f;
        _p.EngineOn = false;
        _p.SpellReady = Cooldown[Equipped] > 0f ? 1f - Cd[Equipped] / Cooldown[Equipped] : 1f;
        Cutting = false;
        bool held = input.Fire && !_p.Dead;

        // Delayed melee hit (lands after the lunge closes the gap).
        if (_pendingT >= 0f)
        {
            _pendingT -= dt;
            if (_pendingT < 0f) ResolveMelee();
        }

        switch (Equipped)
        {
            case Rifle: if (held) FireRifle(); break;
            case Sword: if (held && _attackCd <= 0f) SwingSword(); break;
            case Fists: if (held && _attackCd <= 0f) ThrowPunch(); break;
            case Chainsaw: if (held) RunChainsaw(dt); break;
            case Mower: if (held) RunMower(dt); break;
            case Rocket: if (held && _attackCd <= 0f) FireRocket(); break;
            case Grenade: case Sticky: case Mine: if (held && _attackCd <= 0f) Throw(Equipped); break;
            default: if (held && Cd[Equipped] <= 0f) Cast(Equipped); break;
        }
        _sfx.Engines(Equipped == Chainsaw && held, Equipped == Mower && held, Cutting);
    }

    Vector3 Chest => _p.Pos + new Vector3(0, 1.2f, 0);
    static float YawOf(Vector3 d) => MathF.Atan2(d.X, d.Z);

    // ---------------------------------------------------------------- rifle (free aim)

    void FireRifle()
    {
        if (!_rifle.Ready) return;
        Vector3 o = _cam.Position;
        Vector3 up = Vector3.Cross(_cam.Right, _cam.Forward);
        Vector3 dir = Vector3.Normalize(_cam.Forward
            + _cam.Right * ((_rng.NextSingle() * 2f - 1f) * _rifle.Spread)
            + up * ((_rng.NextSingle() * 2f - 1f) * _rifle.Spread));
        float tMin = _cam.Boom * 0.9f;
        float tWorld = _world.Raycast(o, dir, tMin, _rifle.Range);
        Vector3 end;
        if (_horde.Raycast(o, dir, tMin, tWorld, out float t, out EnemyKind k, out int idx))
        {
            end = o + dir * t;
            _fx.Impact(end, true);
            _horde.Damage(k, idx, _rifle.Damage, new Vector3(dir.X, 0, dir.Z) * 3f);
        }
        else
        {
            end = o + dir * tWorld;
            if (tWorld < _rifle.Range) _fx.Impact(end, false);
        }
        _rifle.OnFired(_p.MuzzleWorld, end, dir, _rng);
        _p.OnShot();
        _sfx.Shot();
        _fx.AddShake(0.05f);
    }

    // ---------------------------------------------------------------- explosives (second bank)

    /// <summary>World point under the crosshair (enemy or surface), for free-aimed explosives.</summary>
    Vector3 CrosshairPoint(float range)
    {
        float tMin = _cam.Boom;
        float t = _world.Raycast(_cam.Position, _cam.Forward, tMin, range);
        if (_horde.Raycast(_cam.Position, _cam.Forward, tMin, t, out float te, out _, out _)) t = te;
        return _cam.Position + _cam.Forward * t;
    }

    void FireRocket()
    {
        _attackCd = RocketRefire;
        Vector3 from = _p.MuzzleWorld;
        Vector3 dir = Vector3.Normalize(CrosshairPoint(140f) - from);
        _proj.PlayerRocket(from + dir * 0.2f, dir);
        _p.OnShot();
        _fx.Burst(from, Orange, 6, 3f);
        _fx.AddShake(0.12f);
        _sfx.Shot();
    }

    void Throw(int w)
    {
        _attackCd = w == Mine ? MineRefire : ThrowRefire;
        _p.StartAttack(0.3f, 0); // throwing motion
        Vector3 hand = _p.RightHandWorld;
        Vector3 inherit = new(_p.Vel.X * 0.5f, 0f, _p.Vel.Z * 0.5f);
        Vector3 f = _cam.Forward;
        switch (w)
        {
            case Grenade: _proj.PlayerGrenade(hand, f * 20f + Vector3.Up * 4f + inherit); break;
            case Sticky: _proj.PlayerSticky(hand, f * 23f + Vector3.Up * 3f + inherit); break;
            default: _proj.PlayerMine(hand, f * 8f + Vector3.Up * 3f + inherit); break; // short lob in front
        }
        _sfx.Swish();
    }

    // ---------------------------------------------------------------- melee (soft auto-aim)

    bool MeleeTarget(float range, float minCos, out Vector3 dirFlat, out float dist)
    {
        Vector3 fwd = _cam.FlatForward;
        if (_horde.FindTarget(Chest, fwd, range, minCos, false, out Vector3 pt, out _, out _))
        {
            Vector3 d = pt - Chest; d.Y = 0;
            dist = d.Length();
            dirFlat = dist > 1e-3f ? d / dist : fwd;
            return true;
        }
        dirFlat = fwd;
        dist = 0f;
        return false;
    }

    void BeginMelee(int kind, float reach, float lungeRange, float attackDur, int side)
    {
        bool has = MeleeTarget(lungeRange, 0.45f, out Vector3 dir, out float dist);
        float delay = 0.06f;
        if (has && dist > reach * 0.75f)
        {
            float lungeTime = MathF.Min(0.18f, (dist - reach * 0.6f) / 18f);
            _p.Lunge(dir, 18f, lungeTime);
            delay = lungeTime + 0.02f;
        }
        _p.FaceFor(YawOf(dir), attackDur + delay + 0.1f);
        _p.StartAttack(attackDur, side);
        _pendingDir = dir;
        _pendingKind = kind;
        _pendingSide = side;
        _pendingT = delay;
    }

    void SwingSword()
    {
        _attackCd = 0.34f;
        BeginMelee(Sword, 3.6f, 7.5f, 0.26f, _combo++ & 1);
        _sfx.Swish();
    }

    void ThrowPunch()
    {
        int step = _combo % 3;
        _combo++;
        _attackCd = step == 2 ? 0.38f : 0.19f;
        BeginMelee(Fists, 2.6f, 5.5f, step == 2 ? 0.3f : 0.16f, step == 2 ? 2 : (step & 1));
    }

    void ResolveMelee()
    {
        Vector3 origin = Chest;
        int hits;
        if (_pendingKind == Sword)
        {
            hits = _horde.DamageArc(origin, _pendingDir, 3.6f, 0.17f, 3f, 8f, 0f);
            _fx.SwordSweep(origin, _pendingDir, 3.2f);
            if (hits > 0) { _fx.RequestHitStop(0.035f); _fx.AddShake(0.15f); _sfx.Punch(); }
        }
        else
        {
            bool upper = _pendingSide == 2;
            hits = _horde.DamageArc(origin, _pendingDir, 2.7f, 0.45f, upper ? 2.6f : 1.6f, upper ? 6f : 15f, upper ? 13f : 0f);
            if (hits > 0)
            {
                _fx.RequestHitStop(upper ? 0.06f : 0.03f);
                _fx.AddShake(upper ? 0.3f : 0.12f);
                _fx.Burst(origin + _pendingDir * 1.4f, new Color(255, 230, 200), 6, 5f);
                _sfx.Punch();
            }
            else _sfx.Swish();
        }
    }

    void RunChainsaw(float dt)
    {
        _p.SpeedMul = 0.85f;
        _p.EngineOn = true;
        bool has = MeleeTarget(4.5f, 0.55f, out Vector3 dir, out _);
        _p.FaceFor(has ? YawOf(dir) : _cam.Yaw, 0.15f);
        _tick -= dt;
        if (_tick > 0f) return;
        _tick = 0.07f;
        int hits = _horde.DamageArc(Chest, dir, 3.4f, 0.65f, 0.75f, 1.5f, 0f);
        if (hits > 0)
        {
            Cutting = true;
            Vector3 tip = Chest + dir * 1.7f;
            _fx.Spray(tip, Vector3.Normalize(dir + _p.RightDir * 0.8f + Vector3.Up * 0.3f), 3);
            _fx.AddShake(0.06f);
        }
    }

    void RunMower(float dt)
    {
        _p.SpeedMul = 0.8f;
        _p.EngineOn = true;
        _p.FaceFor(_cam.Yaw, 0.15f); // steer with the camera
        _tick -= dt;
        if (_tick > 0f) return;
        _tick = 0.06f;
        int hits = _horde.DamageSphere(_p.MowerCenter, 1.5f, 0.9f, 3f, 0f);
        if (hits > 0)
        {
            Cutting = true;
            _fx.Spray(_p.ChutePos, Vector3.Normalize(_p.RightDir + Vector3.Up * 0.35f), 4);
            _fx.AddShake(0.05f);
        }
    }

    // ---------------------------------------------------------------- spells (cooldowns, soft auto-aim)

    void Cast(int w)
    {
        Cd[w] = Cooldown[w];
        _p.CastT = 0f;
        Vector3 hand = _p.HandWorld;
        switch (w)
        {
            case Fireball:
            {
                Vector3 aim = SpellAimPoint(45f, 0.96f, out _, out _, out _);
                Vector3 to = aim - hand;
                float dist = to.Length();
                const float speed = 34f;
                float t = dist / speed;
                aim.Y += 0.5f * 7f * t * t; // compensate the slight arc
                Vector3 vel = Vector3.Normalize(aim - hand) * speed;
                _proj.PlayerFireball(hand, vel);
                _p.FaceFor(YawOf(vel), 0.35f);
                _fx.Burst(hand, Orange, 8, 4f);
                _sfx.Cast();
                break;
            }
            case Lightning:
            {
                Vector3 aim = SpellAimPoint(35f, 0.94f, out bool found, out EnemyKind k, out int idx);
                _p.FaceFor(YawOf(aim - _p.Pos), 0.35f);
                if (found) _horde.Lightning(hand, k, idx, 6, 7.5f, 3f, Cyan);
                else { _fx.AddArc(hand, aim, Cyan, 0.15f); _fx.Burst(aim, Cyan, 6, 4f); }
                _fx.AddShake(0.15f);
                _sfx.Lightning();
                break;
            }
            case Void:
            {
                Vector3 c = _p.Pos + new Vector3(0, 1f, 0);
                _horde.DamageSphere(c, 8.5f, 2.5f, 22f, 9f);
                _fx.AddRing(_p.Pos + new Vector3(0, 0.3f, 0), 0.5f, 9.5f, 0.35f, Violet);
                _fx.AddRing(c, 0.5f, 8f, 0.28f, new Color(230, 180, 255));
                _fx.Burst(c, Violet, 20, 12f);
                _fx.AddShake(0.45f);
                _fx.RequestHitStop(0.05f);
                _sfx.VoidBlast();
                break;
            }
            case Shield:
                ShieldTime = ShieldDuration;
                _fx.AddRing(ShieldCenter, 0.3f, ShieldRadius, 0.25f, Gold);
                _sfx.Shield();
                break;
        }
    }

    /// <summary>Best enemy (with line of sight) near the crosshair, else the world point under the crosshair.</summary>
    Vector3 SpellAimPoint(float range, float minCos, out bool found, out EnemyKind k, out int idx)
    {
        found = _horde.FindTarget(_cam.Position, _cam.Forward, range + _cam.Boom, minCos, true, out Vector3 pt, out k, out idx);
        if (found) return pt;
        float t = _world.Raycast(_cam.Position, _cam.Forward, _cam.Boom, range + _cam.Boom);
        return _cam.Position + _cam.Forward * t;
    }

    public void Draw(DynamicBatch glow, Models m, float time)
    {
        if (ShieldTime <= 0f) return;
        float fade = MathF.Min(1f, ShieldTime / 0.6f);
        float flicker = ShieldTime < 1f ? (0.6f + 0.4f * MathF.Sin(time * 40f)) : 1f;
        Matrix w = Matrix.CreateScale(ShieldRadius) * Matrix.CreateRotationY(time * 0.6f);
        w.Translation = ShieldCenter;
        glow.Add(m.Sphere, ref w, new Color(30, 22, 6) * (fade * flicker));
        for (int i = 0; i < 3; i++)
        {
            Matrix r = Matrix.CreateScale(ShieldRadius * (0.55f + 0.45f * MathF.Abs(MathF.Sin(time * 1.3f + i * 2.1f))))
                       * Matrix.CreateRotationX(MathHelper.PiOver2 * (i == 1 ? 1 : 0)) * Matrix.CreateRotationY(time * (1.2f + i));
            r.Translation = ShieldCenter;
            glow.Add(m.Ring, ref r, Gold * (0.6f * fade * flicker));
        }
    }
}
