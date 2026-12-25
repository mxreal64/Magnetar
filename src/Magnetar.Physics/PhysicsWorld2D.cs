using System.Numerics;
using Magnetar.Foundation;

namespace Magnetar.Physics;

public readonly struct Body2DTag;

/// <summary>Contract for Magnetar's first-class 2D physics world.</summary>
public interface IPhysicsWorld2D
{
    Vector2 Gravity { get; set; }
    Handle<Body2DTag> AddBody(Vector2 position, float radius, float mass = 1f, bool isStatic = false, float restitution = 0.5f);
    Vector2 GetPosition(Handle<Body2DTag> body);
    Vector2 GetVelocity(Handle<Body2DTag> body);
    void SetVelocity(Handle<Body2DTag> body, Vector2 velocity);
    void Step(float dt);
}

/// <summary>
/// Fast, deterministic pure-C# 2D circle rigidbody physics solver implementing <see cref="IPhysicsWorld2D"/>.
/// Zero native dependencies, zero steady-state allocations.
/// </summary>
public sealed class PhysicsWorld2D : IPhysicsWorld2D
{
    private struct Body2D
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public float Radius;
        public float InvMass;
        public float Restitution;
        public bool IsStatic;
    }

    private readonly SlotMap<Body2D> _bodies = new(64);
    private readonly List<Handle<Body2DTag>> _bodyHandles = [];

    public Vector2 Gravity { get; set; } = new(0f, -9.81f);

    public Handle<Body2DTag> AddBody(Vector2 position, float radius, float mass = 1f, bool isStatic = false, float restitution = 0.5f)
    {
        var raw = _bodies.Add(new Body2D
        {
            Position = position,
            Velocity = Vector2.Zero,
            Radius = MathF.Max(0.01f, radius),
            InvMass = isStatic ? 0f : 1f / MathF.Max(0.0001f, mass),
            Restitution = Math.Clamp(restitution, 0f, 1f),
            IsStatic = isStatic
        });
        var handle = new Handle<Body2DTag>(raw.Index, raw.Generation);
        _bodyHandles.Add(handle);
        return handle;
    }

    public Vector2 GetPosition(Handle<Body2DTag> body) => _bodies.GetRef(new Handle<Body2D>(body.Index, body.Generation)).Position;
    public Vector2 GetVelocity(Handle<Body2DTag> body) => _bodies.GetRef(new Handle<Body2D>(body.Index, body.Generation)).Velocity;

    public void SetVelocity(Handle<Body2DTag> body, Vector2 velocity) =>
        _bodies.GetRef(new Handle<Body2D>(body.Index, body.Generation)).Velocity = velocity;

    public void Step(float dt)
    {
        int count = _bodyHandles.Count;
        // 1. Integrate forces & positions.
        for (int i = 0; i < count; i++)
        {
            ref Body2D b = ref _bodies.GetRef(new Handle<Body2D>(_bodyHandles[i].Index, _bodyHandles[i].Generation));
            if (b.IsStatic) continue;
            b.Velocity += Gravity * dt;
            b.Position += b.Velocity * dt;
        }

        // 2. Pairwise circle collision detection & impulse resolution.
        for (int i = 0; i < count; i++)
        {
            ref Body2D a = ref _bodies.GetRef(new Handle<Body2D>(_bodyHandles[i].Index, _bodyHandles[i].Generation));
            for (int j = i + 1; j < count; j++)
            {
                ref Body2D b = ref _bodies.GetRef(new Handle<Body2D>(_bodyHandles[j].Index, _bodyHandles[j].Generation));
                if (a.IsStatic && b.IsStatic) continue;

                Vector2 delta = b.Position - a.Position;
                float distSq = delta.LengthSquared();
                float minDist = a.Radius + b.Radius;
                if (distSq >= minDist * minDist || distSq < 1e-8f) continue;

                float dist = MathF.Sqrt(distSq);
                Vector2 normal = delta / dist;
                float penetration = minDist - dist;
                float totalInvMass = a.InvMass + b.InvMass;
                if (totalInvMass <= 0f) continue;

                Vector2 correction = normal * (penetration / totalInvMass);
                a.Position -= correction * a.InvMass;
                b.Position += correction * b.InvMass;

                Vector2 relVel = b.Velocity - a.Velocity;
                float velAlongNormal = Vector2.Dot(relVel, normal);
                if (velAlongNormal > 0f) continue;

                float e = MathF.Min(a.Restitution, b.Restitution);
                float jImpulse = -(1f + e) * velAlongNormal / totalInvMass;
                Vector2 impulse = normal * jImpulse;
                a.Velocity -= impulse * a.InvMass;
                b.Velocity += impulse * b.InvMass;
            }
        }
    }
}
