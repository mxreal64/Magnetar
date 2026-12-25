using System.Numerics;
using Magnetar.Platform;

namespace Magnetar.Rendering;

/// <summary>Interactive free-fly camera controller for <see cref="Camera3D"/> (WASD/QE + Shift + Right-Mouse look).</summary>
public struct FlyCameraController
{
    public float Yaw;
    public float Pitch;
    public float MoveSpeed;
    public float MouseSensitivity;

    public static FlyCameraController Create(float yaw = -0.35f, float pitch = -0.28f) => new()
    {
        Yaw = yaw,
        Pitch = pitch,
        MoveSpeed = 6.5f,
        MouseSensitivity = 0.0035f
    };

    public void Update(ref Camera3D camera, InputState input, float deltaTime)
    {
        if (input.IsMouseDown(MouseButton.Right))
        {
            Yaw -= input.MouseDelta.X * MouseSensitivity;
            Pitch = Math.Clamp(Pitch - input.MouseDelta.Y * MouseSensitivity, -1.48f, 1.48f);
        }

        camera.Rotation = Quaternion.CreateFromYawPitchRoll(Yaw, Pitch, 0f);

        Vector3 forward = Vector3.Transform(-Vector3.UnitZ, camera.Rotation);
        Vector3 right = Vector3.Transform(Vector3.UnitX, camera.Rotation);
        Vector3 up = Vector3.UnitY;

        Vector3 move = Vector3.Zero;
        if (input.IsKeyDown(KeyCode.W)) move += forward;
        if (input.IsKeyDown(KeyCode.S)) move -= forward;
        if (input.IsKeyDown(KeyCode.D)) move += right;
        if (input.IsKeyDown(KeyCode.A)) move -= right;
        if (input.IsKeyDown(KeyCode.E)) move += up;
        if (input.IsKeyDown(KeyCode.Q)) move -= up;

        if (move.LengthSquared() > 1e-6f)
        {
            float speed = MoveSpeed * (input.IsKeyDown(KeyCode.LeftShift) ? 2.5f : 1f);
            camera.Position += Vector3.Normalize(move) * (speed * deltaTime);
        }
    }
}
