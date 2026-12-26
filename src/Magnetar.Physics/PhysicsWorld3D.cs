using System.Numerics;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuPhysics.CollisionDetection;
using BepuPhysics.Constraints;
using BepuUtilities;
using BepuUtilities.Memory;
using Magnetar.ECS;
using Magnetar.Foundation;

namespace Magnetar.Physics;

/// <summary>3D rigidbody component referencing a body inside <see cref="PhysicsWorld3D"/>.</summary>
public struct RigidBody3D
{
    public BodyHandle BodyHandle;
    public float Mass;
    public bool IsDynamic;
}

/// <summary>
/// 3D physics world powered by pure-C# SIMD-accelerated <b>BepuPhysics v2</b>.
/// Runs on a fixed-timestep accumulator and syncs transforms back to <see cref="World"/>.
/// </summary>
public sealed class PhysicsWorld3D : IDisposable
{
    private readonly struct MagnetarNarrowPhaseCallbacks : INarrowPhaseCallbacks
    {
        public void Initialize(Simulation simulation) { }
        public bool AllowContactGeneration(int workerIndex, CollidableReference a, CollidableReference b, ref float speculativeMargin) =>
            a.Mobility == CollidableMobility.Dynamic || b.Mobility == CollidableMobility.Dynamic;
        public bool AllowContactGeneration(int workerIndex, CollidablePair pair, int childIndexA, int childIndexB) => true;
        public bool ConfigureContactManifold<TManifold>(int workerIndex, CollidablePair pair, ref TManifold manifold, out PairMaterialProperties pairMaterial)
            where TManifold : unmanaged, IContactManifold<TManifold>
        {
            pairMaterial = new PairMaterialProperties
            {
                FrictionCoefficient = 0.7f,
                MaximumRecoveryVelocity = 2f,
                SpringSettings = new SpringSettings(30, 1)
            };
            return true;
        }
        public bool ConfigureContactManifold(int workerIndex, CollidablePair pair, int childIndexA, int childIndexB, ref ConvexContactManifold manifold) => true;
        public void Dispose() { }
    }

    private struct MagnetarPoseIntegratorCallbacks(Vector3 gravity) : IPoseIntegratorCallbacks
    {
        public Vector3 Gravity = gravity;
        private Vector3Wide _gravityWideDt;

        public readonly AngularIntegrationMode AngularIntegrationMode => AngularIntegrationMode.Nonconserving;
        public readonly bool AllowSubstepsForUnconstrainedBodies => false;
        public readonly bool IntegrateVelocityForKinematics => false;

        public void Initialize(Simulation simulation) { }
        public void PrepareForIntegration(float dt) => _gravityWideDt = Vector3Wide.Broadcast(Gravity * dt);

        public readonly void IntegrateVelocity(
            Vector<int> bodyIndices,
            Vector3Wide position,
            QuaternionWide orientation,
            BodyInertiaWide localInertia,
            Vector<int> integrationMask,
            int workerIndex,
            Vector<float> dt,
            ref BodyVelocityWide velocity)
        {
            velocity.Linear += _gravityWideDt;
        }
    }

    private readonly BufferPool _bufferPool;
    private readonly Simulation _simulation;
    private readonly float _fixedDt;
    private float _accumulator;
    private bool _disposed;

    public PhysicsWorld3D(Vector3? gravity = null, float fixedTimestep = 1f / 60f)
    {
        _fixedDt = fixedTimestep;
        _bufferPool = new BufferPool();
        _simulation = Simulation.Create(
            _bufferPool,
            new MagnetarNarrowPhaseCallbacks(),
            new MagnetarPoseIntegratorCallbacks(gravity ?? new Vector3(0f, -9.81f, 0f)),
            new SolveDescription(8, 1));
    }

    public Simulation Simulation => _simulation;

    public BodyHandle AddDynamicBox(Vector3 position, Vector3 size, float mass = 1f)
    {
        var box = new Box(size.X, size.Y, size.Z);
        BodyInertia inertia = box.ComputeInertia(mass);
        TypedIndex shapeIndex = _simulation.Shapes.Add(box);
        return _simulation.Bodies.Add(BodyDescription.CreateDynamic(
            new RigidPose(position, Quaternion.Identity),
            inertia,
            new CollidableDescription(shapeIndex, 0.1f),
            new BodyActivityDescription(0.01f)));
    }

    public BodyHandle AddDynamicSphere(Vector3 position, float radius, float mass = 1f)
    {
        var sphere = new Sphere(radius);
        BodyInertia inertia = sphere.ComputeInertia(mass);
        TypedIndex shapeIndex = _simulation.Shapes.Add(sphere);
        return _simulation.Bodies.Add(BodyDescription.CreateDynamic(
            new RigidPose(position, Quaternion.Identity),
            inertia,
            new CollidableDescription(shapeIndex, 0.1f),
            new BodyActivityDescription(0.01f)));
    }

    public StaticHandle AddStaticBox(Vector3 position, Vector3 size)
    {
        var box = new Box(size.X, size.Y, size.Z);
        TypedIndex shapeIndex = _simulation.Shapes.Add(box);
        return _simulation.Statics.Add(new StaticDescription(position, shapeIndex));
    }

    public RigidPose GetBodyPose(BodyHandle handle) => _simulation.Bodies.GetBodyReference(handle).Pose;

    /// <summary>Advances the simulation using a deterministic fixed-timestep accumulator.</summary>
    public int Step(float deltaTime, int maxSubsteps = 4)
    {
        _accumulator += deltaTime;
        int steps = 0;
        while (_accumulator >= _fixedDt && steps < maxSubsteps)
        {
            _simulation.Timestep(_fixedDt);
            _accumulator -= _fixedDt;
            steps++;
        }

        // Drop backlog after a stall instead of running in slow catch-up indefinitely.
        _accumulator = MathF.Min(_accumulator, _fixedDt);
        return steps;
    }

    /// <summary>Copies simulated dynamic poses into ECS <see cref="Transform3D"/> components.</summary>
    public unsafe void SyncToWorld(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        _activeSyncWorld = this;
        try
        {
            world.ForEach<Transform3D, RigidBody3D>(nint.Zero, &SyncCallback);
        }
        finally
        {
            _activeSyncWorld = null;
        }
    }

    [ThreadStatic]
    private static PhysicsWorld3D? _activeSyncWorld;

    private static void SyncCallback(Span<Transform3D> transforms, Span<RigidBody3D> bodies, nint _)
    {
        PhysicsWorld3D self = _activeSyncWorld!;
        for (int i = 0; i < bodies.Length; i++)
        {
            if (!bodies[i].IsDynamic)
            {
                continue;
            }

            RigidPose pose = self._simulation.Bodies.GetBodyReference(bodies[i].BodyHandle).Pose;
            transforms[i].Position = pose.Position;
            transforms[i].Rotation = pose.Orientation;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _simulation.Dispose();
        _bufferPool.Clear();
    }
}
