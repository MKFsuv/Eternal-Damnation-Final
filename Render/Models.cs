using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

/// <summary>
/// Procedural low-poly models built from the concept sheets. Model space: +Y up, +Z forward, character's right = -X.
/// The soldier is made of rigid parts (N64-style stiff animation, no skinning). Each part's pivot is at its origin.
/// </summary>
public sealed class Models
{
    // Knight palette (from the owner's mock: blue-steel plate, gold trim, red cloth, pale horn tips)
    public static readonly Color Steel = new(62, 70, 104), SteelHi = new(104, 114, 156), SteelDark = new(34, 38, 58),
        Gold = new(206, 158, 62), GoldDark = new(140, 98, 34), HornDark = new(62, 34, 22), HornTip = new(196, 172, 140),
        Braid = new(214, 212, 204), Mail = new(150, 152, 162), MailDark = new(96, 98, 108), Cloth = new(118, 20, 22),
        CapeRed = new(98, 16, 18), CapeDark = new(58, 8, 10), Gauntlet = new(30, 32, 46), Leather = new(60, 36, 22);
    static readonly Color Metal = new(64, 64, 70), MetalDark = new(38, 38, 42), Wood = new(122, 72, 30), Black = new(8, 8, 12);
    static readonly Color Ember = new(255, 120, 30), EmberHot = new(255, 190, 90), Visor = new(255, 140, 40);

    // Swarm Drone palette
    static readonly Color DomeTop = new(158, 146, 172), Dome = new(112, 100, 128), Under = new(44, 38, 52),
        Rim = new(78, 68, 94), Claw = new(206, 198, 190), ClawTip = new(130, 28, 24);

    public readonly CpuMesh Torso, Head, ArmR, ArmL, Gun, Leg;
    // Knight extras: cape (own pivot at the upper back) and glow parts (drawn additive, own vertex colours).
    public readonly CpuMesh Cape, CapeGlow, HelmGlow;
    public CpuMesh SwordRunes;
    public readonly CpuMesh DroneA, DroneB, DroneLow, DroneEye;
    public readonly CpuMesh Cube, Shard;

    // Step 3: melee weapons (arm space, along -Y like the rifle) and the mower (its own ground-space origin).
    public CpuMesh Sword, Chainsaw, Mower;
    // Explosives (second weapon bank): launcher in arm space (along -Y like the rifle); rocket +Z forward;
    // grenade / sticky bomb / mine centred on their origin; *Light = small glow parts (blinking LEDs).
    public CpuMesh Launcher, Rocket, Grenade, Sticky, StickyLight, Mine, MineLight;
    // Step 3: Hunter-Killer (2 walk frames + glow parts) and Logic Glitcher (shell + glow core + ring).
    public CpuMesh HunterA, HunterB, HunterEye, HunterMuzzle;
    public CpuMesh GlitchShell, GlitchCore, Ring, Sphere;
    // Step 4: Mech Tank. Hull (treads + body) in hull space; Plates only drawn at full armour;
    // Turret rotates separately (pivot at its base); glow parts tinted at draw time.
    public CpuMesh TankHull, TankPlates, TankTurret, TankTurretPlates, TankLights, TankCore;

    /// <summary>Mech Tank turret-space points (turret pivot sits at hull y = TankTurretHeight).</summary>
    public const float TankTurretHeight = 1.55f;
    public static readonly Vector3 TankCannonL = new(0.32f, 0.62f, 3.0f), TankCannonR = new(-0.32f, 0.62f, 3.0f),
        TankNozzle = new(0f, 0.25f, 1.75f), TankMortar = new(0f, 1.9f, -0.2f);
    public static readonly Vector3 TankCoreLocal = new(0f, 1.62f, -0.55f);

    /// <summary>Gun muzzle in right-arm space (the arm points down its -Y axis).</summary>
    public static readonly Vector3 MuzzleLocal = new(0f, -1.62f, 0.03f);
    /// <summary>Hunter-Killer cannon muzzle / eye in its model space (+Z forward, right = -X).</summary>
    public static readonly Vector3 HunterMuzzleLocal = new(-0.62f, 1.38f, 1.2f), HunterEyeLocal = new(0f, 2.18f, 0.26f);
    /// <summary>Mower origin relative to the player root (in front, on the ground).</summary>
    public static readonly Vector3 MowerOffset = new(0f, 0f, 2.0f);

    /// <summary>Knight + weapon palette → texture material. Anything not listed is plate metal.</summary>
    static readonly System.Collections.Generic.Dictionary<uint, byte> _knightMat = BuildKnightMat();
    static System.Collections.Generic.Dictionary<uint, byte> BuildKnightMat()
    {
        var d = new System.Collections.Generic.Dictionary<uint, byte>();
        void Add(byte m, params Color[] cs) { foreach (var c in cs) d[c.PackedValue] = m; }
        Add(Mat.Mail, Mail, MailDark);
        Add(Mat.Cloth, Cloth, CapeRed, CapeDark, new Color(108, 18, 20), Braid, new Color(180, 178, 170), new Color(176, 174, 166), Leather);
        Add(Mat.Wood, Wood, new Color(150, 26, 28), new Color(42, 18, 24), new Color(70, 44, 30)); // painted wooden shield
        Add(Mat.None, Black);
        for (int i = 0; i <= 5; i++) Add(Mat.Shell, Color.Lerp(HornDark, HornTip, i / 5f));
        return d;
    }
    static byte KnightMat(Color c) => _knightMat.TryGetValue(c.PackedValue, out byte m) ? m : Mat.Metal;

    public Models()
    {
        var b = new MeshBuilder { Auto = KnightMat, TileScale = 0.3f, Round = 0.035f, BeamSides = 8 };

        Torso = BuildKnightTorso(b);
        Head = BuildKnightHead(b);
        b.Box(new(-0.15f, 0.265f, 0.262f), new(0.15f, 0.305f, 0.3f), Visor); // visor slit glow
        b.Box(new(-0.11f, 0.275f, 0.3f), new(0.11f, 0.295f, 0.305f), EmberHot);
        HelmGlow = b.Build();
        BuildKnightArm(b);
        ArmR = b.Build();
        BuildKnightArm(b);
        BuildShield(b);
        ArmL = b.Build();
        BuildCape(b, false);
        Cape = b.Build();
        BuildCape(b, true);
        CapeGlow = b.Build();

        // ---- Assault rifle (right-arm space; barrel along -Y, arm +Z = world up when aiming) ----
        b.Box(new(-0.07f, -1.38f, 0.0f), new(0.07f, -0.62f, 0.18f), Metal, Metal, MetalDark);
        b.Box(new(-0.06f, -0.66f, 0.02f), new(0.06f, -0.36f, 0.16f), Wood); // stock
        b.Box(new(-0.05f, -1.1f, -0.22f), new(0.05f, -0.92f, 0.02f), MetalDark); // magazine
        b.Box(new(-0.08f, -1.32f, -0.04f), new(0.08f, -1.12f, 0.05f), Wood); // foregrip
        b.Beam(new(0f, -1.36f, 0.09f), new(0f, -1.62f, 0.09f), 0.035f, MetalDark); // barrel
        b.Box(new(-0.03f, -0.95f, 0.18f), new(0.03f, -0.8f, 0.24f), MetalDark); // sight
        Gun = b.Build();

        // ---- Leg (pivot = hip) ----
        b.Box(new(-0.13f, -0.46f, -0.14f), new(0.13f, 0f, 0.14f), SteelDark);                 // cuisse (mostly under the mail)
        b.Box(new(-0.14f, -0.42f, -0.12f), new(0.14f, -0.36f, 0.15f), Steel);
        b.Box(new(-0.145f, -0.56f, -0.11f), new(0.145f, -0.44f, 0.18f), SteelHi, SteelHi, Steel); // knee cop
        b.Box(new(-0.05f, -0.54f, 0.18f), new(0.05f, -0.46f, 0.21f), Gold);
        b.Box(new(-0.13f, -0.86f, -0.14f), new(0.13f, -0.56f, 0.15f), Steel, Steel, SteelDark); // greave
        for (float y = -0.82f; y < -0.56f; y += 0.1f) // banded plates with gold rings
            b.Box(new(-0.14f, y, -0.15f), new(0.14f, y + 0.025f, 0.16f), Gold, Gold, GoldDark);
        b.Box(new(-0.15f, -0.95f, -0.16f), new(0.15f, -0.85f, 0.18f), Steel, SteelHi, SteelDark); // sabaton, stepped toe
        b.Box(new(-0.13f, -0.95f, 0.18f), new(0.13f, -0.89f, 0.27f), SteelHi, SteelHi, SteelDark);
        b.Box(new(-0.1f, -0.95f, 0.27f), new(0.1f, -0.915f, 0.34f), Steel, SteelHi, SteelDark);
        Leg = b.Build();

        // ---- Swarm Drone: two stiff animation frames + a cheap far LOD ----
        b.Auto = null; b.Mat = Mat.Shell; b.TileScale = 0.35f; b.Round = 0f; b.BeamSides = 4; // hundreds per frame: keep cheap
        DroneA = BuildDrone(b, 0, false);
        DroneB = BuildDrone(b, 1, false);
        DroneLow = BuildDrone(b, 0, true);
        b.Box(new(-0.16f, 0.1f, 0.44f), new(0.16f, 0.28f, 0.6f), Color.White); // glowing eye (tinted)
        b.Box(new(-0.34f, 0.02f, 0.38f), new(-0.24f, 0.09f, 0.5f), Color.White);
        b.Box(new(0.24f, 0.02f, 0.38f), new(0.34f, 0.09f, 0.5f), Color.White);
        DroneEye = b.Build();

        // ---- Generic white primitives, tinted at draw time (untextured: particles, gibs, rings) ----
        b.Mat = Mat.None;
        b.Box(new(-0.5f), new(0.5f), Color.White);
        Cube = b.Build();
        b.Octahedron(Vector3.Zero, new(0.5f, 0.5f, 0.5f), Color.White);
        Shard = b.Build();

        b.Auto = KnightMat; b.TileScale = 0.3f; b.Round = 0.025f; b.BeamSides = 8;
        BuildWeapons(b);
        BuildExplosives(b);
        b.Auto = null; b.Mat = Mat.Metal; b.TileScale = 0.45f; b.Round = 0.07f;
        BuildHunter(b);
        b.Mat = Mat.Shell; b.TileScale = 0.3f; b.Round = 0f; b.BeamSides = 6;
        BuildGlitcher(b);
        b.Mat = Mat.Metal; b.TileScale = 0.8f; b.Round = 0.12f; b.BeamSides = 10;
        BuildTank(b);
    }

    // ------------------------------------------------------------------ knight (player)

    /// <summary>A cone whose axis points along <paramref name="dir"/> (spikes, horn tips).</summary>
    static void Spike(MeshBuilder b, Vector3 baseC, Vector3 dir, float r, float h, Color baseCol, Color tipCol)
    {
        Matrix saved = b.Xf;
        dir.Normalize();
        Vector3 axis = Vector3.Cross(Vector3.UnitY, dir);
        float ang = MathF.Acos(MathHelper.Clamp(Vector3.Dot(Vector3.UnitY, dir), -1f, 1f));
        Matrix rot = axis.LengthSquared() < 1e-8f ? (dir.Y < 0 ? Matrix.CreateRotationX(MathHelper.Pi) : Matrix.Identity)
                                                   : Matrix.CreateFromAxisAngle(Vector3.Normalize(axis), ang);
        b.Xf = rot * Matrix.CreateTranslation(baseC) * saved;
        b.Cone(Vector3.Zero, r, h, 4, baseCol, tipCol);
        b.Xf = saved;
    }

    /// <summary>Thin ring of boxes around a vertical axis (gold bands on limbs and pauldrons).</summary>
    static void Band(MeshBuilder b, Vector3 c, float hx, float hz, float y0, float y1, Color col, Color? under = null)
        => b.Box(new(c.X - hx, y0, c.Z - hz), new(c.X + hx, y1, c.Z + hz), col, col, under ?? col);

    static CpuMesh BuildKnightTorso(MeshBuilder b)
    {
        // Pivot = hips. Belt, banded belly, breastplate with gold piping and the anvil emblem, gorget.
        b.Box(new(-0.36f, 0f, -0.23f), new(0.36f, 0.1f, 0.23f), Leather);
        b.Box(new(-0.06f, 0.015f, 0.23f), new(0.06f, 0.085f, 0.25f), Gold);
        b.Box(new(-0.33f, 0.1f, -0.21f), new(0.33f, 0.16f, 0.21f), SteelDark);
        b.Box(new(-0.335f, 0.15f, -0.215f), new(0.335f, 0.21f, 0.215f), Steel, SteelHi, SteelDark);
        b.Box(new(-0.34f, 0.2f, -0.21f), new(0.34f, 0.64f, 0.21f), Steel, SteelHi, SteelDark);
        b.Box(new(-0.29f, 0.27f, 0.2f), new(0.29f, 0.6f, 0.25f), Steel, SteelHi, SteelDark); // chest swell
        b.Box(new(-0.21f, 0.62f, -0.19f), new(0.21f, 0.72f, 0.2f), SteelDark, Steel);         // gorget
        for (int s = -1; s <= 1; s += 2)
            b.Beam(new(s * 0.28f, 0.6f, 0.256f), new(0f, 0.43f, 0.258f), 0.016f, Gold);        // V piping
        b.Beam(new(0f, 0.43f, 0.258f), new(0f, 0.2f, 0.226f), 0.016f, Gold);
        b.Box(new(-0.335f, 0.205f, 0.21f), new(0.335f, 0.225f, 0.225f), Gold);
        b.Box(new(-0.11f, 0.5f, 0.25f), new(0.11f, 0.545f, 0.272f), Gold);                     // anvil emblem
        b.Box(new(-0.04f, 0.455f, 0.25f), new(0.04f, 0.5f, 0.272f), Gold);
        b.Box(new(-0.07f, 0.44f, 0.25f), new(0.07f, 0.46f, 0.272f), GoldDark);

        // Mail skirt with a red front panel (also carries the emblem) and a hip dagger on the left (+X).
        b.Box(new(-0.36f, -0.3f, -0.24f), new(0.36f, 0.02f, 0.24f), Mail, Mail, MailDark);
        for (float y = -0.26f; y < 0f; y += 0.07f)
            b.Box(new(-0.362f, y, -0.242f), new(0.362f, y + 0.012f, 0.242f), MailDark);
        b.Box(new(-0.365f, -0.33f, -0.245f), new(0.365f, -0.28f, 0.245f), MailDark);
        b.Box(new(-0.12f, -0.5f, 0.245f), new(0.12f, 0.02f, 0.27f), Cloth);
        b.Box(new(-0.12f, -0.56f, 0.245f), new(-0.04f, -0.5f, 0.27f), Cloth);
        b.Box(new(0.03f, -0.55f, 0.245f), new(0.1f, -0.5f, 0.27f), Cloth);
        b.Box(new(-0.06f, -0.13f, 0.27f), new(0.06f, -0.1f, 0.278f), Gold);
        b.Box(new(-0.02f, -0.2f, 0.27f), new(0.02f, -0.13f, 0.278f), Gold);
        b.Beam(new(0.37f, 0.12f, 0.06f), new(0.38f, 0.02f, 0.08f), 0.022f, Leather);
        b.Box(new(0.33f, 0.0f, 0.04f), new(0.43f, 0.03f, 0.12f), Gold);
        b.Beam(new(0.38f, 0.01f, 0.08f), new(0.42f, -0.36f, 0.16f), 0.026f, Steel, SteelHi);

        // Pauldrons: banded domes with gold rims and dark spikes.
        for (int s = -1; s <= 1; s += 2)
        {
            var c = new Vector3(s * 0.48f, 0.57f, 0f);
            b.Ellipsoid(c, new(0.25f, 0.21f, 0.25f), 12, 4, SteelHi, Steel, hemisphere: true);
            Band(b, c, 0.258f, 0.258f, 0.555f, 0.585f, Gold, GoldDark);
            Band(b, c + new Vector3(s * 0.01f, 0, 0), 0.24f, 0.235f, 0.475f, 0.56f, Steel, SteelDark);
            Band(b, c + new Vector3(s * 0.01f, 0, 0), 0.245f, 0.24f, 0.465f, 0.48f, Gold, GoldDark);
            Band(b, c + new Vector3(s * 0.025f, 0, 0), 0.215f, 0.215f, 0.395f, 0.47f, Steel, SteelDark);
            Band(b, c + new Vector3(s * 0.025f, 0, 0), 0.22f, 0.22f, 0.385f, 0.4f, Gold, GoldDark);
            Vector3[] dirs = { new(s * 0.3f, 1f, 0.35f), new(s * 0.45f, 1f, -0.02f), new(s * 0.3f, 1f, -0.4f), new(s * 1f, 0.25f, 0.05f) };
            foreach (var d in dirs)
            {
                Vector3 n = Vector3.Normalize(d);
                b.Box(c + n * new Vector3(0.25f, 0.21f, 0.25f) * 0.9f - new Vector3(0.035f), c + n * new Vector3(0.25f, 0.21f, 0.25f) * 0.9f + new Vector3(0.035f), Gold);
                Spike(b, c + n * new Vector3(0.25f, 0.21f, 0.25f) * 0.92f, d, 0.055f, 0.24f, SteelDark, Black);
            }
        }
        return b.Build();
    }

    static CpuMesh BuildKnightHead(MeshBuilder b)
    {
        // Pivot = neck. Great helm: box + dome, gold cross trim, visor slit, breathing holes, crown spikes.
        b.Box(new(-0.26f, 0.03f, -0.26f), new(0.26f, 0.44f, 0.26f), Steel, SteelHi, SteelDark);
        b.Ellipsoid(new(0, 0.42f, 0), new(0.262f, 0.2f, 0.262f), 12, 4, SteelHi, Steel, hemisphere: true);
        b.Box(new(-0.24f, 0.03f, 0.25f), new(0.24f, 0.37f, 0.28f), Steel, SteelHi, SteelDark);   // faceplate
        b.Box(new(-0.272f, 0.36f, -0.272f), new(0.272f, 0.405f, 0.286f), Gold, Gold, GoldDark);  // brow band
        b.Box(new(-0.25f, 0.235f, 0.27f), new(0.25f, 0.26f, 0.29f), Gold);                       // visor band
        b.Box(new(-0.16f, 0.26f, 0.276f), new(0.16f, 0.315f, 0.284f), Black);                    // slit (glow sits in front)
        b.Box(new(-0.026f, 0.03f, 0.278f), new(0.026f, 0.235f, 0.296f), Gold);                   // centre line
        for (int i = 0; i < 4; i++)                                                              // ... over the dome
        {
            float p0 = MathHelper.PiOver2 * i / 4f, p1 = MathHelper.PiOver2 * (i + 1) / 4f;
            Vector3 a = new(0, 0.42f + 0.212f * MathF.Sin(p0), 0.275f * MathF.Cos(p0));
            Vector3 c = new(0, 0.42f + 0.212f * MathF.Sin(p1), 0.275f * MathF.Cos(p1));
            b.Beam(a, c, 0.024f, Gold);
        }
        for (int r = 0; r < 3; r++)                                                              // breathing holes
            for (int c = 0; c < 3; c++)
            {
                float x = 0.075f + c * 0.05f, y = 0.08f + r * 0.05f;
                b.Box(new(x, y, 0.278f), new(x + 0.025f, y + 0.025f, 0.288f), Black);
            }
        b.Box(new(-0.2f, 0.12f, 0.278f), new(-0.15f, 0.17f, 0.29f), Gold);                     // cheek rivet
        b.Box(new(-0.2f, 0f, -0.2f), new(0.2f, 0.05f, 0.2f), SteelDark);
        Spike(b, new(0, 0.61f, 0.04f), new(0, 1, 0.2f), 0.03f, 0.08f, Gold, Gold);
        for (int s = -1; s <= 1; s += 2)
        {
            Spike(b, new(s * 0.13f, 0.58f, 0.02f), new(s * 0.4f, 1, 0.1f), 0.028f, 0.08f, Gold, Gold);
            // Horn: tapered segments, dark at the root fading to a pale tip, curving up and in.
            Vector3[] p =
            {
                new(s * 0.22f, 0.37f, -0.02f), new(s * 0.44f, 0.41f, -0.04f), new(s * 0.62f, 0.53f, -0.06f),
                new(s * 0.71f, 0.75f, -0.07f), new(s * 0.68f, 0.99f, -0.07f), new(s * 0.56f, 1.17f, -0.05f),
            };
            float[] w = { 0.09f, 0.074f, 0.058f, 0.044f, 0.03f, 0.016f };
            // Smooth curve: Catmull-Rom through the control points, 4 tube segments per span with tapering width,
            // and a small sphere at every joint so the round tube never kinks.
            var auto = b.Auto; b.Auto = null; b.Mat = Mat.Shell;
            const int sub = 4;
            Vector3 prev = p[0];
            for (int i = 0; i < p.Length - 1; i++)
            for (int k = 1; k <= sub; k++)
            {
                float t = k / (float)sub, g0 = (i + (k - 1) / (float)sub) / (p.Length - 1), g1 = (i + t) / (p.Length - 1);
                Vector3 cur = Vector3.CatmullRom(p[Math.Max(0, i - 1)], p[i], p[i + 1], p[Math.Min(p.Length - 1, i + 2)], t);
                float wa = MathHelper.Lerp(w[0], w[^1], g0), wb = MathHelper.Lerp(w[0], w[^1], g1);
                Color ca = Color.Lerp(HornDark, HornTip, g0), cb = Color.Lerp(HornDark, HornTip, g1);
                b.Beam(prev, cur, (wa + wb) * 0.5f, ca, cb);
                b.Ellipsoid(cur, new(wb * 1.12f), 8, 4, cb, cb);
                prev = cur;
            }
            b.Auto = auto;
            Spike(b, p[^1], p[^1] - p[^2], 0.014f, 0.06f, HornTip, HornTip);
            b.Beam(Vector3.Lerp(p[0], p[1], 0.25f), Vector3.Lerp(p[0], p[1], 0.5f), 0.095f, Gold, GoldDark); // gold root ring
            // White braids from under the helm, hanging over the chest.
            Vector3 b0 = new(s * 0.18f, 0.06f, 0.2f), b1 = new(s * 0.16f, -0.2f, 0.33f), b2 = new(s * 0.14f, -0.52f, 0.33f);
            b.Beam(b0, b1, 0.032f, Braid);
            b.Beam(b1, b2, 0.028f, Braid, new Color(180, 178, 170));
            for (float t = 0.15f; t < 1f; t += 0.3f)
            {
                Vector3 k = t < 0.5f ? Vector3.Lerp(b0, b1, t * 2f) : Vector3.Lerp(b1, b2, t * 2f - 1f);
                b.Box(k - new Vector3(0.04f, 0.018f, 0.04f), k + new Vector3(0.04f, 0.018f, 0.04f), new Color(176, 174, 166));
            }
            b.Box(b2 - new Vector3(0.035f, 0.05f, 0.035f), b2 + new Vector3(0.035f, 0f, 0.035f), Gold); // braid cuff
        }
        return b.Build();
    }

    static void BuildKnightArm(MeshBuilder b)
    {
        // Pivot = shoulder, hangs down -Y. Banded plate, gold rings, couter, dark gauntlet.
        b.Box(new(-0.115f, -0.3f, -0.115f), new(0.115f, 0.04f, 0.115f), Steel, SteelHi, SteelDark);
        Band(b, Vector3.Zero, 0.125f, 0.125f, -0.2f, -0.175f, Gold, GoldDark);
        Band(b, Vector3.Zero, 0.125f, 0.125f, -0.1f, -0.075f, Gold, GoldDark);
        b.Box(new(-0.12f, -0.37f, -0.135f), new(0.12f, -0.28f, 0.11f), SteelHi, SteelHi, Steel); // couter
        b.Box(new(-0.105f, -0.57f, -0.105f), new(0.105f, -0.36f, 0.105f), Steel, SteelHi, SteelDark);
        Band(b, Vector3.Zero, 0.115f, 0.115f, -0.47f, -0.445f, Gold, GoldDark);
        Band(b, Vector3.Zero, 0.118f, 0.118f, -0.57f, -0.54f, Gold, GoldDark);
        b.Box(new(-0.12f, -0.74f, -0.12f), new(0.12f, -0.56f, 0.12f), Gauntlet, SteelDark);
        b.Box(new(-0.11f, -0.66f, 0.12f), new(0.11f, -0.6f, 0.14f), SteelDark);                   // knuckles
    }

    static void BuildShield(MeshBuilder b)
    {
        // Heater shield strapped to the left forearm, facing outward (+X) and a little forward.
        Color red = new(150, 26, 28), band = new(42, 18, 24), back = new(70, 44, 30);
        b.Box(new(0.1f, -0.33f, -0.05f), new(0.17f, -0.29f, 0.05f), Leather); // straps
        b.Box(new(0.1f, -0.52f, -0.05f), new(0.17f, -0.48f, 0.05f), Leather);
        b.Xf = Matrix.CreateRotationY(-0.3f) * Matrix.CreateTranslation(0.17f, -0.44f, 0.03f);
        Vector2[] o = { new(-0.22f, 0.3f), new(0.22f, 0.3f), new(0.22f, -0.04f), new(0.11f, -0.26f), new(0f, -0.37f), new(-0.11f, -0.26f), new(-0.22f, -0.04f) };
        Vector3 F(Vector2 p, float x) => new(x, p.Y, p.X); // (z, y) outline → shield local, +X = face
        var ctr = new Vector2(0, 0.02f);
        for (int i = 0; i < o.Length; i++)
        {
            Vector2 a = o[i], c = o[(i + 1) % o.Length];
            b.Tri(F(ctr, 0.035f), F(a, 0.035f), F(c, 0.035f), red, Vector3.UnitX);
            b.Tri(F(ctr, 0f), F(a, 0f), F(c, 0f), back, -Vector3.UnitX);
            b.Beam(F(a, 0.04f), F(c, 0.04f), 0.02f, Gold, GoldDark); // rim
        }
        b.Quad(F(new(-0.22f, 0.27f), 0.04f), F(new(-0.22f, 0.13f), 0.04f), F(new(0.22f, -0.03f), 0.04f), F(new(0.22f, 0.11f), 0.04f), band, Vector3.UnitX);
        var e = new Vector2(0, 0.06f);
        for (int i = 0; i < 8; i++) // emblem ring
        {
            float a0 = i * MathHelper.TwoPi / 8f, a1 = (i + 1) * MathHelper.TwoPi / 8f;
            b.Beam(F(e + new Vector2(MathF.Cos(a0), MathF.Sin(a0)) * 0.09f, 0.045f), F(e + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * 0.09f, 0.045f), 0.012f, Gold);
        }
        b.Box(new(0.04f, 0.085f, -0.055f), new(0.055f, 0.11f, 0.055f), Gold); // anvil
        b.Box(new(0.04f, 0.04f, -0.018f), new(0.055f, 0.085f, 0.018f), Gold);
        b.Box(new(0.04f, 0.0f, -0.03f), new(0.07f, 0.035f, 0.03f), Gold, Gold, GoldDark); // boss
        b.Xf = Matrix.Identity;
    }

    static void BuildCape(MeshBuilder b, bool glow)
    {
        // Cape space: pivot at the upper back, hangs down -Y, back = -Z. Tattered strips flaring toward the hem.
        float[] len = { 1.22f, 1.36f, 1.16f, 1.3f, 1.2f, 1.38f, 1.18f };
        const int n = 7;
        const float x0 = -0.42f, w = 0.84f / n, flare = 1.28f;
        if (!glow) b.Box(new(-0.45f, -0.12f, -0.04f), new(0.45f, 0.04f, 0.05f), CapeDark, CapeRed); // mantle across the back
        for (int i = 0; i < n; i++)
        {
            float l = len[i], xa = x0 + i * w, xb = xa + w + 0.004f;
            var ta = new Vector3(xa, 0, 0); var tb = new Vector3(xb, 0, 0);
            var ba = new Vector3(xa * flare, -l, 0); var bb = new Vector3(xb * flare, -l, 0);
            var tooth = new Vector3((xa + xb) * 0.5f * flare + ((i & 1) == 0 ? 0.03f : -0.03f), -l - 0.12f, 0);
            if (!glow)
            {
                Color top = (i & 1) == 0 ? CapeRed : new Color(108, 18, 20);
                for (int f = 0; f < 2; f++)
                {
                    var dz = new Vector3(0, 0, f == 0 ? 0f : -0.018f); var nrm = f == 0 ? Vector3.UnitZ : -Vector3.UnitZ;
                    b.Tri(ta + dz, tb + dz, bb + dz, top, top, CapeDark, nrm);
                    b.Tri(ta + dz, bb + dz, ba + dz, top, CapeDark, CapeDark, nrm);
                    b.Tri(ba + dz, bb + dz, tooth + dz, CapeDark, CapeDark, CapeDark, nrm);
                }
            }
            else
            {
                // Ember hem along the ragged bottom, plus a few flame licks rising from it.
                b.Beam(ba + new Vector3(0, 0, -0.009f), tooth + new Vector3(0, 0, -0.009f), 0.022f, Ember, EmberHot);
                b.Beam(tooth + new Vector3(0, 0, -0.009f), bb + new Vector3(0, 0, -0.009f), 0.022f, EmberHot, Ember);
                if (i % 2 == 1)
                {
                    var m = Vector3.Lerp(ba, bb, 0.4f) + new Vector3(0, 0, -0.009f);
                    b.Beam(m, m + new Vector3(0.02f, 0.16f, 0), 0.012f, EmberHot, Ember);
                }
            }
        }
        // Burn holes: dark patches on the cloth, glowing rims in the glow mesh.
        Vector3[] holes = { new(0.2f, -0.62f, 0), new(-0.22f, -0.88f, 0), new(0.06f, -1.02f, 0) };
        float[] rim = { 1f, 0.7f, 1.15f, 0.8f, 1.05f, 0.65f }; // irregular hexagon radii → ragged burn shape
        foreach (var h in holes)
        {
            for (int k = 0; k < 6; k++)
            {
                float a0 = k * MathHelper.TwoPi / 6f + h.X * 7f, a1 = (k + 1) * MathHelper.TwoPi / 6f + h.X * 7f;
                Vector3 e0 = h + new Vector3(MathF.Cos(a0) * 0.06f * rim[k], MathF.Sin(a0) * 0.085f * rim[k], 0);
                Vector3 e1 = h + new Vector3(MathF.Cos(a1) * 0.06f * rim[(k + 1) % 6], MathF.Sin(a1) * 0.085f * rim[(k + 1) % 6], 0);
                if (!glow)
                {
                    b.Tri(h + new Vector3(0, 0, 0.006f), e0 + new Vector3(0, 0, 0.006f), e1 + new Vector3(0, 0, 0.006f), Black, Vector3.UnitZ);
                    b.Tri(h - new Vector3(0, 0, 0.024f), e0 - new Vector3(0, 0, 0.024f), e1 - new Vector3(0, 0, 0.024f), Black, -Vector3.UnitZ);
                }
                else b.Beam(e0 - new Vector3(0, 0, 0.009f), e1 - new Vector3(0, 0, 0.009f), 0.015f, (k & 1) == 0 ? Ember : EmberHot);
            }
        }
        if (glow) // outer edges glow toward the hem
            for (int s = -1; s <= 1; s += 2)
            {
                float lo = s < 0 ? len[0] : len[n - 1];
                b.Beam(new(s * 0.42f * (1 + (flare - 1) * 0.6f), -lo * 0.6f, -0.009f), new(s * 0.42f * flare, -lo, -0.009f), 0.016f, Ember, EmberHot);
            }
    }

    void BuildTank(MeshBuilder b)
    {
        Color armor = new(106, 96, 124), armorHi = new(140, 130, 160), frame = new(58, 52, 66), tread = new(36, 34, 40),
              wheel = new(84, 84, 92), plate = new(124, 112, 146), plateHi = new(160, 150, 186), gun = new(40, 38, 46);

        // ---- Hull: two tread blocks + body. Wide, low, heavy silhouette. ----
        for (int s = -1; s <= 1; s += 2)
        {
            float x0 = s * 1.0f, x1 = s * 1.72f;
            b.Box(new(MathF.Min(x0, x1), 0.05f, -2.05f), new(MathF.Max(x0, x1), 1.0f, 2.05f), tread, new Color(52, 50, 56));
            for (float z = -1.9f; z <= 1.95f; z += 0.32f) // tread ridges
                b.Box(new(MathF.Min(x0, x1) - 0.02f, 0.95f, z), new(MathF.Max(x0, x1) + 0.02f, 1.06f, z + 0.14f), new Color(24, 22, 26));
            for (int w = 0; w < 4; w++)
            {
                float z = -1.5f + w * 1.0f;
                b.Xf = Matrix.CreateRotationZ(MathHelper.PiOver2) * Matrix.CreateTranslation(s * 1.76f, 0.48f, z);
                b.Cylinder(Vector3.Zero, 0.36f, 0.08f, 8, wheel, frame);
                b.Xf = Matrix.Identity;
            }
        }
        b.Box(new(-1.05f, 0.45f, -1.85f), new(1.05f, 1.5f, 1.7f), frame, armor, tread);
        b.Box(new(-0.9f, 1.5f, -1.8f), new(0.9f, 1.62f, 0.9f), frame); // deck
        b.Box(new(-0.8f, 1.0f, -2.15f), new(0.8f, 1.45f, -1.85f), tread); // engine block (rear)
        b.Xf = Matrix.CreateRotationX(-0.55f) * Matrix.CreateTranslation(0, 1.0f, 1.75f);
        b.Box(new(-1.0f, -0.45f, -0.08f), new(1.0f, 0.45f, 0.1f), armor, armorHi); // sloped glacis
        b.Xf = Matrix.Identity;
        TankHull = b.Build();

        // ---- Armour plates (stage 0 only): side skirts, top plates over the core, front plate. ----
        for (int s = -1; s <= 1; s += 2)
        {
            b.Box(new(s > 0 ? 1.72f : -1.86f, 0.55f, -2.0f), new(s > 0 ? 1.86f : -1.72f, 1.25f, 2.0f), plate, plateHi);
            for (float z = -1.7f; z < 1.9f; z += 0.85f) // rivets
                b.Box(new(s > 0 ? 1.86f : -1.9f, 1.05f, z), new(s > 0 ? 1.9f : -1.86f, 1.13f, z + 0.1f), frame);
        }
        b.Box(new(-0.95f, 1.62f, -1.75f), new(0.95f, 1.85f, 0.05f), plate, plateHi); // covers the core
        b.Box(new(-0.4f, 1.85f, -1.5f), new(0.4f, 1.95f, -0.2f), frame);
        b.Xf = Matrix.CreateRotationX(-0.55f) * Matrix.CreateTranslation(0, 1.05f, 1.95f);
        b.Box(new(-1.08f, -0.5f, 0.0f), new(1.08f, 0.5f, 0.14f), plate, plateHi);
        b.Xf = Matrix.Identity;
        TankPlates = b.Build();

        // ---- Turret (pivot at base): body, twin cannons, flamethrower nozzle, mortar tube. ----
        b.Cylinder(Vector3.Zero, 0.95f, 0.3f, 8, frame, armor);
        b.Box(new(-0.85f, 0.25f, -1.0f), new(0.85f, 1.0f, 1.0f), armor, armorHi, frame);
        b.Box(new(-0.6f, 1.0f, -0.8f), new(0.6f, 1.2f, 0.5f), frame); // hatch
        b.Beam(new(0.32f, 0.62f, 0.9f), TankCannonL, 0.13f, gun, gun);
        b.Beam(new(-0.32f, 0.62f, 0.9f), TankCannonR, 0.13f, gun, gun);
        b.Box(new(0.18f, 0.48f, 2.75f), new(0.46f, 0.76f, 3.05f), frame); // muzzle brakes
        b.Box(new(-0.46f, 0.48f, 2.75f), new(-0.18f, 0.76f, 3.05f), frame);
        b.Beam(new(0f, 0.25f, 0.9f), TankNozzle, 0.1f, new Color(70, 50, 40)); // flamethrower
        b.Box(new(-0.22f, 0.12f, 0.7f), new(0.22f, 0.4f, 1.1f), new Color(120, 60, 30)); // fuel housing
        b.Beam(new(0f, 1.0f, -0.7f), TankMortar, 0.24f, gun, frame); // mortar tube
        b.Beam(new(-0.5f, 1.2f, -0.6f), new(-0.55f, 2.2f, -0.7f), 0.03f, armorHi); // antenna
        TankTurret = b.Build();

        b.Box(new(-0.95f, 0.3f, 0.95f), new(0.95f, 1.05f, 1.12f), plate, plateHi); // turret mantlet plate
        b.Box(new(0.85f, 0.3f, -0.9f), new(1.0f, 0.95f, 0.9f), plate, plateHi);
        b.Box(new(-1.0f, 0.3f, -0.9f), new(-0.85f, 0.95f, 0.9f), plate, plateHi);
        TankTurretPlates = b.Build();

        // ---- Glow: sensor eyes (turret space) and the reactor core (hull space). ----
        b.Box(new(0.5f, 0.8f, 1.12f), new(0.75f, 0.92f, 1.18f), Color.White);
        b.Box(new(-0.75f, 0.8f, 1.12f), new(-0.5f, 0.92f, 1.18f), Color.White);
        b.Octahedron(new(-0.55f, 2.25f, -0.7f), new(0.06f), Color.White);
        TankLights = b.Build();
        b.Octahedron(Vector3.Zero, new(0.5f, 0.42f, 0.5f), Color.White);
        TankCore = b.Build();
    }

    void BuildExplosives(MeshBuilder b)
    {
        Color olive = new(84, 92, 52), oliveDark = new(54, 60, 34), dark = new(36, 36, 42), brass = new(176, 140, 64),
              hazard = new(214, 170, 40), red = new(150, 30, 26);
        b.BeamSides = 12;

        // Rocket launcher: fat tube over the forearm, flared exhaust behind the hand, grip, sight, hazard band.
        b.Beam(new(0, -0.2f, 0.1f), new(0, -1.62f, 0.1f), 0.13f, olive, oliveDark);
        b.Beam(new(0, -1.5f, 0.1f), new(0, -1.66f, 0.1f), 0.155f, dark);                 // muzzle ring
        b.Beam(new(0, -0.05f, 0.1f), new(0, -0.24f, 0.1f), 0.17f, dark);                 // exhaust bell
        b.Beam(new(0, -1.0f, 0.1f), new(0, -1.08f, 0.1f), 0.14f, hazard);                // warning band
        b.Box(new(-0.04f, -0.86f, -0.1f), new(0.04f, -0.66f, 0.0f), dark);              // grip
        b.Box(new(-0.035f, -1.2f, 0.22f), new(0.035f, -0.95f, 0.3f), dark);              // sight rail
        b.Box(new(-0.05f, -1.0f, 0.3f), new(0.05f, -0.94f, 0.38f), brass);
        Launcher = b.Build();

        // Rocket: body, warhead, four tail fins (+Z forward).
        b.Beam(new(0, 0, -0.32f), new(0, 0, 0.22f), 0.065f, olive, oliveDark);
        b.Beam(new(0, 0, 0.18f), new(0, 0, 0.24f), 0.075f, hazard);
        Spike(b, new(0, 0, 0.22f), Vector3.UnitZ, 0.07f, 0.2f, red, dark);
        for (int i = 0; i < 4; i++)
        {
            b.Xf = Matrix.CreateRotationZ(i * MathHelper.PiOver2);
            b.Box(new(-0.012f, 0.05f, -0.34f), new(0.012f, 0.16f, -0.18f), dark);
            b.Xf = Matrix.Identity;
        }
        Rocket = b.Build();

        // Frag grenade: ribbed egg, fuse cap and lever.
        b.Ellipsoid(Vector3.Zero, new(0.1f, 0.125f, 0.1f), 10, 6, olive, oliveDark);
        b.Beam(new(0, 0.11f, 0), new(0, 0.17f, 0), 0.035f, brass);
        b.Box(new(0.02f, 0.06f, -0.02f), new(0.05f, 0.17f, 0.02f), dark);                 // lever
        Grenade = b.Build();

        // Sticky bomb: charge block with straps and a blinking light.
        b.Box(new(-0.13f, -0.06f, -0.09f), new(0.13f, 0.06f, 0.09f), dark, new Color(60, 60, 68), dark);
        b.Box(new(-0.135f, -0.065f, -0.03f), new(0.135f, 0.065f, 0.03f), hazard);
        b.Beam(new(-0.1f, 0.06f, 0.05f), new(0.08f, 0.1f, -0.04f), 0.008f, red);         // wires
        Sticky = b.Build();
        b.Mat = Mat.None;
        var auto = b.Auto; b.Auto = null;
        b.Octahedron(new(0.08f, 0.075f, 0.0f), new(0.03f), new Color(255, 50, 30));
        StickyLight = b.Build();
        b.Auto = auto;

        // Land mine: flat drum with a pressure plate and a light.
        b.Cylinder(new(0, 0, 0), 0.32f, 0.08f, 16, dark, new Color(70, 72, 60));
        b.Cylinder(new(0, 0.08f, 0), 0.17f, 0.04f, 12, oliveDark, olive);
        b.Cylinder(new(0, 0.12f, 0), 0.05f, 0.02f, 8, brass);
        Mine = b.Build();
        b.Auto = null; b.Mat = Mat.None;
        b.Octahedron(new(0.22f, 0.09f, 0), new(0.035f), new Color(255, 60, 30));
        MineLight = b.Build();
        b.Auto = auto;
        b.BeamSides = 8;
    }

    void BuildWeapons(MeshBuilder b)
    {
        Color steel = new(140, 144, 156);
        // Serrated longsword (from the mock): dark blade with toothed edges, curved gold crossguard, gold pommel.
        Color blade = new(54, 58, 80), bladeHi = new(112, 118, 146), ridge = new(30, 32, 46);
        b.Ellipsoid(new(0, -0.52f, 0), new(0.058f), 6, 3, Gold, GoldDark);                          // pommel
        b.Box(new(-0.04f, -0.88f, -0.04f), new(0.04f, -0.56f, 0.04f), Leather);                     // grip
        for (float y = -0.84f; y < -0.58f; y += 0.07f)
            b.Box(new(-0.045f, y, -0.045f), new(0.045f, y + 0.02f, 0.045f), GoldDark);              // grip wraps
        b.Box(new(-0.055f, -0.96f, -0.05f), new(0.055f, -0.86f, 0.05f), Gold, Gold, GoldDark);      // guard block
        for (int s = -1; s <= 1; s += 2)                                                            // guard arms curve up toward the hand
        {
            b.Beam(new(s * 0.04f, -0.92f, 0), new(s * 0.16f, -0.95f, 0), 0.028f, Gold);
            b.Beam(new(s * 0.16f, -0.95f, 0), new(s * 0.27f, -0.89f, 0), 0.024f, Gold);
            b.Beam(new(s * 0.27f, -0.89f, 0), new(s * 0.32f, -0.77f, 0), 0.018f, Gold, GoldDark);
        }
        b.Box(new(-0.085f, -2.02f, -0.026f), new(0.085f, -0.96f, 0.026f), blade, bladeHi, blade);
        b.Box(new(-0.018f, -1.95f, -0.032f), new(0.018f, -0.98f, 0.032f), ridge);                  // fuller
        b.Box(new(-0.092f, -2.0f, -0.012f), new(-0.08f, -1.0f, 0.012f), bladeHi);                   // edge bevels
        b.Box(new(0.08f, -2.0f, -0.012f), new(0.092f, -1.0f, 0.012f), bladeHi);
        for (float y = -1.02f; y > -1.96f; y -= 0.11f)                                              // serrations
            for (int s = -1; s <= 1; s += 2)
            {
                var a = new Vector3(s * 0.088f, y, 0); var c = new Vector3(s * 0.088f, y - 0.08f, 0);
                var t = new Vector3(s * 0.135f, y - 0.015f, 0);
                b.Tri(a + new Vector3(0, 0, 0.012f), c + new Vector3(0, 0, 0.012f), t, bladeHi, blade, bladeHi, Vector3.UnitZ);
                b.Tri(a - new Vector3(0, 0, 0.012f), c - new Vector3(0, 0, 0.012f), t, blade, blade, bladeHi, -Vector3.UnitZ);
            }
        b.Xf = Matrix.CreateScale(1f, 1.8f, 0.3f) * Matrix.CreateTranslation(0, -2.02f, 0);
        b.Octahedron(Vector3.Zero, new(0.088f, 0.1f, 0.088f), blade);
        b.Xf = Matrix.Identity;
        Sword = b.Build();
        for (float y = -1.05f; y > -1.92f; y -= 0.085f)                                             // glowing runes
        {
            int k = (int)(-y * 100f) % 3;
            float w = k == 0 ? 0.012f : 0.024f, h = k == 1 ? 0.014f : 0.03f;
            b.Box(new(-w, y - h, -0.035f), new(w, y, 0.035f), k == 2 ? EmberHot : Ember);
        }
        SwordRunes = b.Build();

        // Chainsaw: red engine body at the hands, grey bar with dark teeth down -Y.
        Color sawRed = new(176, 32, 24), sawDark = new(40, 38, 40), bar = new(150, 150, 160);
        b.Box(new(-0.14f, -0.98f, -0.12f), new(0.14f, -0.56f, 0.28f), sawRed, sawRed, sawDark);
        b.Box(new(-0.15f, -0.8f, 0.28f), new(0.15f, -0.62f, 0.36f), sawDark); // top handle
        b.Box(new(-0.035f, -2.5f, -0.08f), new(0.035f, -0.96f, 0.14f), bar);
        for (float y = -2.45f; y < -1.0f; y += 0.12f)
        {
            b.Box(new(-0.045f, y, 0.14f), new(0.045f, y + 0.06f, 0.19f), sawDark);
            b.Box(new(-0.045f, y, -0.13f), new(0.045f, y + 0.06f, -0.08f), sawDark);
        }
        Chainsaw = b.Build();

        // Lawn mower: red deck, black engine, wheels, side chute on the right (-X), handle up to the player's hands.
        Color mowRed = new(190, 30, 24), mowTop = new(220, 52, 40), black = new(26, 24, 26), tyre = new(20, 20, 22);
        b.Box(new(-0.75f, 0.14f, -0.6f), new(0.75f, 0.5f, 0.6f), mowRed, mowTop, black);
        b.Box(new(-0.32f, 0.5f, -0.28f), new(0.32f, 0.9f, 0.26f), black, new Color(60, 60, 64));
        b.Cylinder(new(0.06f, 0.9f, 0f), 0.15f, 0.1f, 6, steel);
        b.Box(new(-1.15f, 0.16f, -0.2f), new(-0.72f, 0.42f, 0.2f), black); // side chute
        for (int i = 0; i < 4; i++)
        {
            float x = i < 2 ? -0.78f : 0.78f, z = (i & 1) == 0 ? -0.45f : 0.45f;
            b.Xf = Matrix.CreateRotationZ(MathHelper.PiOver2) * Matrix.CreateTranslation(x + (x < 0 ? 0.07f : -0.07f), 0.2f, z);
            b.Cylinder(Vector3.Zero, 0.2f, 0.14f, 8, tyre, steel);
        }
        b.Xf = Matrix.Identity;
        b.Beam(new(-0.42f, 0.48f, -0.58f), new(-0.3f, 1.02f, -1.46f), 0.04f, steel);
        b.Beam(new(0.42f, 0.48f, -0.58f), new(0.3f, 1.02f, -1.46f), 0.04f, steel);
        b.Beam(new(-0.32f, 1.02f, -1.46f), new(0.32f, 1.02f, -1.46f), 0.05f, black);
        Mower = b.Build();
    }

    static CpuMesh HunterFrame(MeshBuilder b, int frame)
    {
        Color armor = new(122, 122, 134), armorHi = new(156, 156, 168), dark = new(48, 48, 56),
              olive = new(94, 100, 64), oliveDark = new(62, 68, 42), gun = new(36, 36, 42);
        // Legs (digitigrade-ish), two stiff frames.
        for (int s = -1; s <= 1; s += 2)
        {
            float swing = (frame == 0 ? 1 : -1) * s * 0.32f;
            var hip = new Vector3(s * 0.26f, 1.15f, 0);
            var knee = new Vector3(s * 0.3f, 0.64f, 0.16f + swing);
            var ankle = new Vector3(s * 0.3f, 0.14f, -0.08f + swing);
            b.Beam(hip, knee, 0.12f, olive, oliveDark);
            b.Beam(knee, ankle, 0.1f, oliveDark, olive);
            b.Box(ankle + new Vector3(-0.13f, -0.14f, -0.14f), ankle + new Vector3(0.13f, 0.04f, 0.26f), dark);
        }
        b.Box(new(-0.36f, 1.05f, -0.22f), new(0.36f, 1.28f, 0.22f), dark); // pelvis
        b.Box(new(-0.5f, 1.25f, -0.34f), new(0.5f, 2.0f, 0.36f), armor, armorHi, dark); // torso
        b.Box(new(-0.34f, 1.4f, 0.36f), new(0.34f, 1.86f, 0.42f), dark); // chest plate
        b.Box(new(-0.72f, 1.78f, -0.26f), new(-0.42f, 2.06f, 0.26f), armorHi); // shoulders
        b.Box(new(0.42f, 1.78f, -0.26f), new(0.72f, 2.06f, 0.26f), armorHi);
        b.Box(new(-0.24f, 2.0f, -0.22f), new(0.24f, 2.36f, 0.24f), dark); // head
        b.Beam(new(0.14f, 2.36f, -0.1f), new(0.2f, 2.8f, -0.14f), 0.025f, armor); // antenna
        // Right arm (-X): heavy cannon pointing forward.
        b.Beam(new(-0.62f, 1.82f, 0f), new(-0.62f, 1.4f, 0.18f), 0.11f, armor);
        b.Beam(new(-0.62f, 1.38f, 0.0f), new(-0.62f, 1.38f, 1.16f), 0.17f, gun, dark);
        b.Box(new(-0.8f, 1.2f, 0.1f), new(-0.44f, 1.56f, 0.5f), dark); // cannon housing
        // Left arm (+X): claw.
        b.Beam(new(0.62f, 1.82f, 0f), new(0.66f, 1.35f, 0.25f), 0.1f, armor);
        b.Beam(new(0.66f, 1.35f, 0.25f), new(0.62f, 1.15f, 0.6f), 0.08f, armor);
        b.Cone(new(0.62f, 1.1f, 0.62f), 0.06f, -0.0f + 0.3f, 3, dark, armorHi);
        return b.Build();
    }

    void BuildHunter(MeshBuilder b)
    {
        HunterA = HunterFrame(b, 0);
        HunterB = HunterFrame(b, 1);
        b.Box(new(-0.2f, 2.12f, 0.24f), new(0.2f, 2.26f, 0.29f), Color.White); // visor (tinted)
        b.Octahedron(new(0.2f, 2.84f, -0.14f), new(0.06f), Color.White);       // antenna light
        HunterEye = b.Build();
        b.Octahedron(Vector3.Zero, new(0.28f, 0.28f, 0.28f), Color.White);
        HunterMuzzle = b.Build();
    }

    void BuildGlitcher(MeshBuilder b)
    {
        Color shell = new(54, 22, 72), shellHi = new(110, 60, 140);
        for (int i = 0; i < 6; i++)
        {
            // Six spiked shards pointing out from the core (±X, ±Y, ±Z).
            Matrix r = i switch
            {
                0 => Matrix.Identity,
                1 => Matrix.CreateRotationX(MathHelper.Pi),
                2 => Matrix.CreateRotationZ(MathHelper.PiOver2),
                3 => Matrix.CreateRotationZ(-MathHelper.PiOver2),
                4 => Matrix.CreateRotationX(MathHelper.PiOver2),
                _ => Matrix.CreateRotationX(-MathHelper.PiOver2),
            };
            b.Xf = Matrix.CreateTranslation(0, 0.32f, 0) * r;
            b.Cone(Vector3.Zero, 0.16f, 0.42f, 4, shell, shellHi);
        }
        b.Xf = Matrix.Identity;
        GlitchShell = b.Build();
        b.Octahedron(Vector3.Zero, new(0.34f, 0.34f, 0.34f), Color.White);
        GlitchCore = b.Build();
        // Unit ring in the XZ plane (radius 1), used for glitch rings, shockwaves and the shield rim.
        b.Mat = Mat.None;
        for (int i = 0; i < 20; i++)
        {
            float a0 = i * MathHelper.TwoPi / 20f, a1 = (i + 1) * MathHelper.TwoPi / 20f;
            b.Beam(new(MathF.Cos(a0), 0, MathF.Sin(a0)), new(MathF.Cos(a1), 0, MathF.Sin(a1)), 0.035f, Color.White);
        }
        Ring = b.Build();
        b.Ellipsoid(Vector3.Zero, Vector3.One, 12, 8, Color.White, Color.White);
        Sphere = b.Build();
    }

    static CpuMesh BuildDrone(MeshBuilder b, int frame, bool low)
    {
        b.Ellipsoid(Vector3.Zero, new(0.55f, 0.42f, 0.55f), low ? 6 : 8, low ? 2 : 3, DomeTop, Dome, hemisphere: true);
        b.Cylinder(new(0, -0.08f, 0), 0.6f, 0.1f, low ? 6 : 8, Rim);
        if (!low)
        {
            b.Ellipsoid(new(0, -0.08f, 0), new(0.4f, 0.18f, 0.4f), 6, 2, Under, Under);
            b.Cone(new(0, 0.38f, -0.1f), 0.07f, 0.24f, 4, Rim, Under); // antenna spike
        }
        for (int k = 0; k < 4; k++)
        {
            float ang = MathHelper.PiOver4 + k * MathHelper.PiOver2;
            var dir = new Vector3(MathF.Cos(ang), 0, MathF.Sin(ang));
            bool raised = frame == 0 ? (k % 2 == 0) : (k % 2 == 1);
            Vector3 hip = dir * 0.42f + new Vector3(0, 0.05f, 0);
            Vector3 knee = dir * 0.85f + new Vector3(0, raised ? 0.62f : 0.42f, 0);
            Vector3 tip = dir * (raised ? 1.0f : 1.12f) + new Vector3(0, raised ? -0.22f : -0.45f, 0);
            b.Beam(hip, knee, low ? 0.07f : 0.06f, Claw);
            b.Beam(knee, tip, low ? 0.06f : 0.05f, Claw, low ? Claw : ClawTip);
        }
        return b.Build();
    }
}
