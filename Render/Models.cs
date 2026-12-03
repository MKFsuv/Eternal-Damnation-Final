using System;
using Microsoft.Xna.Framework;

namespace Eternal_Damnation_Final;

/// <summary>
/// Procedural low-poly models built from the concept sheets. Model space: +Y up, +Z forward, character's right = -X.
/// The soldier is made of rigid parts (N64-style stiff animation, no skinning). Each part's pivot is at its origin.
/// </summary>
public sealed class Models
{
    // Soldier palette (from sheet: red headband, grey vest, olive pants, brown boots)
    static readonly Color Skin = new(226, 160, 118), Hair = new(92, 52, 26), Band = new(205, 22, 20),
        Vest = new(96, 99, 112), VestDark = new(62, 64, 74), Pants = new(98, 108, 40), Boots = new(98, 56, 26),
        Glove = new(34, 32, 32), Belt = new(70, 44, 24), Metal = new(64, 64, 70), MetalDark = new(38, 38, 42),
        Wood = new(122, 72, 30), Black = new(12, 10, 10), White = new(240, 236, 228);

    // Swarm Drone palette
    static readonly Color DomeTop = new(158, 146, 172), Dome = new(112, 100, 128), Under = new(44, 38, 52),
        Rim = new(78, 68, 94), Claw = new(206, 198, 190), ClawTip = new(130, 28, 24);

    public readonly CpuMesh Torso, Head, Arm, Gun, Leg;
    public readonly CpuMesh DroneA, DroneB, DroneLow, DroneEye;
    public readonly CpuMesh Cube, Shard;

    /// <summary>Gun muzzle in right-arm space (the arm points down its -Y axis).</summary>
    public static readonly Vector3 MuzzleLocal = new(0f, -1.62f, 0.03f);

    public Models()
    {
        var b = new MeshBuilder();

        // ---- Torso (pivot = hips) ----
        b.Box(new(-0.34f, 0.08f, -0.2f), new(0.34f, 0.62f, 0.2f), Vest, Vest, VestDark);
        b.Box(new(-0.36f, 0f, -0.22f), new(0.36f, 0.12f, 0.22f), Belt);
        b.Box(new(-0.1f, 0.02f, 0.2f), new(0.1f, 0.1f, 0.24f), new Color(170, 150, 60)); // buckle
        b.Box(new(-0.3f, 0.2f, 0.2f), new(-0.12f, 0.5f, 0.23f), VestDark); // chest pockets
        b.Box(new(0.12f, 0.2f, 0.2f), new(0.3f, 0.5f, 0.23f), VestDark);
        b.Box(new(-0.26f, 0.54f, -0.24f), new(0.26f, 0.68f, 0.23f), Band); // red scarf
        b.Box(new(-0.12f, 0.25f, -0.32f), new(0.08f, 0.62f, -0.22f), Band); // scarf tail
        Torso = b.Build();

        // ---- Head (pivot = neck), big chunky N64 proportions ----
        b.Box(new(-0.27f, 0f, -0.25f), new(0.27f, 0.52f, 0.27f), Skin);
        b.Box(new(-0.29f, 0.4f, -0.29f), new(0.29f, 0.6f, 0.27f), Hair);
        b.Box(new(-0.29f, 0.12f, -0.29f), new(0.29f, 0.42f, -0.2f), Hair);
        b.Cone(new(-0.12f, 0.58f, 0.05f), 0.14f, 0.16f, 4, Hair, Hair);
        b.Cone(new(0.12f, 0.58f, -0.05f), 0.14f, 0.18f, 4, Hair, Hair);
        b.Cone(new(0f, 0.58f, 0.16f), 0.12f, 0.14f, 4, Hair, Hair);
        b.Box(new(-0.295f, 0.3f, -0.295f), new(0.295f, 0.4f, 0.29f), Band); // headband
        b.Beam(new(0.05f, 0.35f, -0.3f), new(0.18f, 0.18f, -0.55f), 0.04f, Band); // headband tails
        b.Beam(new(-0.05f, 0.35f, -0.3f), new(-0.1f, 0.15f, -0.56f), 0.04f, Band);
        b.Box(new(-0.2f, 0.17f, 0.27f), new(-0.05f, 0.28f, 0.29f), White); // eyes
        b.Box(new(0.05f, 0.17f, 0.27f), new(0.2f, 0.28f, 0.29f), White);
        b.Box(new(-0.15f, 0.17f, 0.285f), new(-0.08f, 0.26f, 0.3f), Black);
        b.Box(new(0.08f, 0.17f, 0.285f), new(0.15f, 0.26f, 0.3f), Black);
        b.Box(new(-0.22f, 0.28f, 0.27f), new(-0.04f, 0.31f, 0.3f), Hair); // angry brows
        b.Box(new(0.04f, 0.28f, 0.27f), new(0.22f, 0.31f, 0.3f), Hair);
        b.Box(new(-0.04f, 0.1f, 0.27f), new(0.04f, 0.2f, 0.33f), Skin); // nose
        b.Box(new(-0.1f, 0.04f, 0.27f), new(0.1f, 0.07f, 0.29f), new Color(120, 50, 40)); // mouth
        Head = b.Build();

        // ---- Arm (pivot = shoulder, hangs down -Y) ----
        b.Box(new(-0.12f, -0.32f, -0.12f), new(0.12f, 0.04f, 0.12f), Vest);
        b.Box(new(-0.1f, -0.56f, -0.1f), new(0.1f, -0.3f, 0.1f), Skin);
        b.Box(new(-0.12f, -0.72f, -0.12f), new(0.12f, -0.54f, 0.12f), Glove);
        Arm = b.Build();

        // ---- Assault rifle (right-arm space; barrel along -Y, arm +Z = world up when aiming) ----
        b.Box(new(-0.07f, -1.38f, 0.0f), new(0.07f, -0.62f, 0.18f), Metal, Metal, MetalDark);
        b.Box(new(-0.06f, -0.66f, 0.02f), new(0.06f, -0.36f, 0.16f), Wood); // stock
        b.Box(new(-0.05f, -1.1f, -0.22f), new(0.05f, -0.92f, 0.02f), MetalDark); // magazine
        b.Box(new(-0.08f, -1.32f, -0.04f), new(0.08f, -1.12f, 0.05f), Wood); // foregrip
        b.Beam(new(0f, -1.36f, 0.09f), new(0f, -1.62f, 0.09f), 0.035f, MetalDark); // barrel
        b.Box(new(-0.03f, -0.95f, 0.18f), new(0.03f, -0.8f, 0.24f), MetalDark); // sight
        Gun = b.Build();

        // ---- Leg (pivot = hip) ----
        b.Box(new(-0.14f, -0.6f, -0.15f), new(0.14f, 0f, 0.15f), Pants);
        b.Box(new(-0.15f, -0.5f, 0.12f), new(0.0f, -0.3f, 0.17f), new Color(80, 88, 32)); // pocket
        b.Box(new(-0.16f, -0.95f, -0.17f), new(0.16f, -0.6f, 0.24f), Boots, Boots, new Color(50, 30, 16));
        Leg = b.Build();

        // ---- Swarm Drone: two stiff animation frames + a cheap far LOD ----
        DroneA = BuildDrone(b, 0, false);
        DroneB = BuildDrone(b, 1, false);
        DroneLow = BuildDrone(b, 0, true);
        b.Box(new(-0.16f, 0.1f, 0.44f), new(0.16f, 0.28f, 0.6f), Color.White); // glowing eye (tinted)
        b.Box(new(-0.34f, 0.02f, 0.38f), new(-0.24f, 0.09f, 0.5f), Color.White);
        b.Box(new(0.24f, 0.02f, 0.38f), new(0.34f, 0.09f, 0.5f), Color.White);
        DroneEye = b.Build();

        // ---- Generic white primitives, tinted at draw time ----
        b.Box(new(-0.5f), new(0.5f), Color.White);
        Cube = b.Build();
        b.Octahedron(Vector3.Zero, new(0.5f, 0.5f, 0.5f), Color.White);
        Shard = b.Build();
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
