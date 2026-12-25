using Godot;

namespace SpiderBrowser.Physics;

internal sealed record RagdollPart(string First, string Last, float FirstBall, float LastBall, Vector3 Beyond, bool InLast, int Balls,
    float Mass, float Grip, float Tube, Vector3 TubeBeyond, RagdollJoint? Joint);

internal sealed record RagdollJoint(int From, bool Elbow, float Low, float High, Vector3 AxisA, Vector3 AxisB, Vector3 SideA, Vector3 SideB,
    (Vector3 Way, float Angle)[] Cones, float Drag = 0f);

internal static class RagdollParts
{
    public const float Ball = 0.3f;
    private const float Wide = 0.872665f, Arm = 1.570796f, Reach = 2.164208f, Stride = 1.675516f, Shut = -2.094395f, Open = -0.087266f;
    private static readonly Vector3 X = Vector3.Right, Y = Vector3.Up, Z = new(0f, 0f, 1f), None = Vector3.Zero;

    private static RagdollJoint Neck => new(0, false, -0.75f, 0.75f, -X, -X, Y, Y, [(-X, Wide)], 50f);
    private static RagdollJoint Shoulder(float low, float high) => new(0, false, low, high, -X, -X, Y, Y, [(-X, Arm), (Z, Reach)]);
    private static RagdollJoint Hip(float side) => new(0, false, -0.6f, 0.6f, X, -X, -Y, Y, [(X, Wide), (Y * side, Stride)]);
    private static RagdollJoint Hinge(int from) => new(from, true, Shut, Open, Y, Y, X, X, []);

    public static readonly RagdollPart[] Man =
    [
        new("pelvis", "head", 0.2f, 0.225f, None, false, 2, 300f, 1f, 0.18f, X * -0.15f, null),
        new("head", "head", 0.15f, 0.15f, X * -0.35f, false, 1, 50f, 0.25f, 0f, None, Neck),
        new("l_upperarm", "l_forearm", 0.1f, 0.1f, None, false, 2, 50f, 1f, 0f, None, Shoulder(-1.6f, -0.2f)),
        new("l_forearm", "l_hand", 0.1f, 0.1f, X * -0.15f, false, 2, 50f, 0.5f, 0.075f, X * -0.05f, Hinge(2)),
        new("r_upperarm", "r_forearm", 0.1f, 0.1f, None, false, 2, 50f, 1f, 0f, None, Shoulder(0.2f, 1.6f)),
        new("r_forearm", "r_hand", 0.1f, 0.1f, X * -0.15f, false, 2, 50f, 0.5f, 0.075f, X * -0.05f, Hinge(4)),
        new("l_thigh", "l_calf", 0.15f, 0.15f, None, false, 2, 50f, 1f, 0.11f, None, Hip(1f)),
        new("l_calf", "l_foot", 0.15f, 0.15f, X * -0.15f, false, 2, 50f, 0.25f, 0.1f, X * -0.05f, Hinge(6)),
        new("r_thigh", "r_calf", 0.15f, 0.15f, None, false, 2, 50f, 1f, 0.11f, None, Hip(-1f)),
        new("r_calf", "r_foot", 0.15f, 0.15f, X * -0.15f, false, 2, 50f, 0.25f, 0.1f, X * -0.05f, Hinge(8))
    ];

    public static readonly RagdollPart[] Venom =
    [
        Man[0] with { FirstBall = 0.35f, LastBall = 0.4f, Beyond = Z * 0.2f, InLast = true },
        Man[1] with { FirstBall = 0.25f },
        Man[2] with { FirstBall = 0.2f, LastBall = 0.2f },
        Man[3] with { FirstBall = 0.2f, LastBall = 0.2f, Beyond = X * -0.5f, InLast = true },
        Man[4] with { FirstBall = 0.2f, LastBall = 0.2f },
        Man[5] with { FirstBall = 0.2f, LastBall = 0.2f, Beyond = X * -0.5f, InLast = true },
        Man[6] with { FirstBall = 0.2f },
        Man[7],
        Man[8] with { FirstBall = 0.2f },
        Man[9]
    ];

    public static readonly (int A, int B)[] Apart = [(7, 9), (7, 8), (9, 6), (3, 0), (5, 0), (3, 6), (5, 8)];

    public static readonly (string Bone, Quaternion Turn)[] Slack =
    [
        ("head", new(0f, -0.212953f, 0f, 0.977062f)), ("neck_aux", Quaternion.Identity), ("neck", new(0f, 0.258819f, 0f, 0.965926f)),
        ("spine", Quaternion.Identity), ("spine1", Quaternion.Identity), ("spine2", Quaternion.Identity),
        ("r_hand", new(-0.706657f, -0.015419f, -0.015432f, 0.70722f)), ("r_foot", new(-0.033776f, 0.043755f, -0.067808f, 0.996166f)),
        ("l_hand", new(0.706657f, -0.015419f, 0.015432f, 0.70722f)), ("l_foot", new(0.033776f, 0.043755f, 0.067808f, 0.996166f))
    ];
}
