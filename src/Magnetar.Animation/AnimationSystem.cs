using System.Numerics;

namespace Magnetar.Animation;

/// <summary>Analytic two-bone inverse kinematics solver (arms, legs, foot placement).</summary>
public static class TwoBoneIk
{
    public readonly record struct Result(Vector3 MidJoint, Vector3 EndEffector);

    /// <summary>
    /// Computes the knee/elbow joint position given <paramref name="root"/>, <paramref name="target"/>,
    /// bone lengths, and a <paramref name="poleVector"/> indicating the bend direction.
    /// </summary>
    public static Result Solve(Vector3 root, Vector3 target, float lengthA, float lengthB, Vector3 poleVector)
    {
        Vector3 toTarget = target - root;
        float rawDist = toTarget.Length();
        float maxReach = MathF.Max(0.0001f, lengthA + lengthB - 0.0001f);
        float minReach = MathF.Abs(lengthA - lengthB) + 0.0001f;
        float dist = Math.Clamp(rawDist, minReach, maxReach);

        Vector3 dir = rawDist > 1e-5f ? toTarget / rawDist : Vector3.UnitY;
        // Law of cosines for distance along root->target line to bend projection.
        float cosAngle = Math.Clamp((lengthA * lengthA + dist * dist - lengthB * lengthB) / (2f * lengthA * dist), -1f, 1f);
        float along = lengthA * cosAngle;
        float height = MathF.Sqrt(MathF.Max(0f, lengthA * lengthA - along * along));

        Vector3 bend = poleVector - dir * Vector3.Dot(poleVector, dir);
        bend = bend.LengthSquared() > 1e-6f ? Vector3.Normalize(bend) : Vector3.UnitZ;

        Vector3 mid = root + dir * along + bend * height;
        Vector3 end = root + dir * dist;
        return new Result(mid, end);
    }
}

/// <summary>Frame-based 2D sprite animation clip state (zero-alloc runtime tick).</summary>
public struct SpriteAnimator2D
{
    public int FrameCount;
    public int CurrentFrame;
    public float FramesPerSecond;
    public float Elapsed;
    public bool Loop;

    public static SpriteAnimator2D Create(int frameCount, float fps = 12f, bool loop = true) => new()
    {
        FrameCount = Math.Max(1, frameCount),
        CurrentFrame = 0,
        FramesPerSecond = MathF.Max(0.01f, fps),
        Elapsed = 0f,
        Loop = loop
    };

    public void Tick(float deltaTime)
    {
        if (FrameCount <= 1)
        {
            return;
        }

        Elapsed += deltaTime;
        float frameDuration = 1f / FramesPerSecond;
        while (Elapsed >= frameDuration)
        {
            Elapsed -= frameDuration;
            if (CurrentFrame + 1 < FrameCount)
            {
                CurrentFrame++;
            }
            else if (Loop)
            {
                CurrentFrame = 0;
            }
        }
    }
}
