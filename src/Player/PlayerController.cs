using System;
using Godot;
using InfiniteCity.Core;

namespace InfiniteCity.Player;

/// <summary>
/// First-person walking + free-flight controller. Global XZ position is stored in
/// doubles and derived from the (collided) node position each physics tick, so
/// collision results are authoritative while unlimited-distance exploration
/// stays precision-safe through the floating origin.
/// </summary>
public sealed partial class PlayerController : CharacterBody3D
{
    public enum MoveMode { Walk, Fly }

    private Camera3D _camera;
    private float _yaw, _pitch;

    public double GlobalX => Position.X + _originX;
    public double GlobalZ => Position.Z + _originZ;
    private double _originX, _originZ;

    public MoveMode Mode { get; private set; } = MoveMode.Walk;
    public float EyeHeight { get; private set; } = 1.70f;
    public bool IsSprinting { get; private set; }
    public float CurrentSpeed { get; private set; }

    private AppSettings _settings;
    private float _flySpeedMul = 1f;
    private const float WalkSpeed = 4.6f;
    private const float SprintMul = 1.8f;
    private const float CrouchMul = 0.45f;
    private const float Gravity = 9.8f;
    private float _verticalVel;
    private bool _crouching;

    public void Setup(AppSettings settings)
    {
        _settings = settings;

        var shape = new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.36f, Height = 1.75f }
        };
        shape.Position = new Vector3(0, 0.9f, 0);
        AddChild(shape);

        _camera = new Camera3D { Name = "Head", Fov = settings.Fov, Current = true, Near = 0.08f, Far = 2400f };
        AddChild(_camera);
        _camera.Position = new Vector3(0, EyeHeight, 0);
    }

    public void SetSpawn(double globalX, double globalZ)
    {
        _originX = globalX;
        _originZ = globalZ;
        Position = new Vector3(0, 6f, 0); // drop onto the ground from slightly above
    }

    public void SetOrigin(double ox, double oz)
    {
        _originX = ox;
        _originZ = oz;
        Position = new Vector3((float)(GlobalX - ox), Position.Y, (float)(GlobalZ - oz));
    }

    public void SetFov(float fov) { if (_camera != null) _camera.Fov = fov; }

    public void ToggleMode()
    {
        Mode = Mode == MoveMode.Walk ? MoveMode.Fly : MoveMode.Walk;
        _verticalVel = 0;
        if (Mode == MoveMode.Fly) Velocity = Vector3.Zero;
    }

    public float FlySpeedMultiplier => _flySpeedMul;
    public void AdjustFlySpeed(float mul) => _flySpeedMul = Math.Clamp(_flySpeedMul * mul, 0.15f, 40f);

    /// <summary>Directly place the player at global coordinates (teleport).</summary>
    public void Teleport(double globalX, double globalZ)
    {
        Position = new Vector3((float)(globalX - _originX), 40f, (float)(globalZ - _originZ));
        Velocity = Vector3.Zero;
    }

    public void LookInput(Vector2 relative)
    {
        float sens = _settings.MouseSensitivity * 0.0011f;
        _yaw -= relative.X * sens;
        _pitch -= relative.Y * sens * (_settings.InvertY ? -1f : 1f);
        _pitch = Math.Clamp(_pitch, -MathF.PI / 2f * 0.995f, MathF.PI / 2f * 0.995f);
        _camera.Rotation = new Vector3(_pitch, _yaw, 0);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        Vector2 input = Input.GetVector(
            Core.InputActions.MoveLeft, Core.InputActions.MoveRight,
            Core.InputActions.MoveForward, Core.InputActions.MoveBack);
        bool sprint = Input.IsActionPressed(Core.InputActions.Sprint);
        IsSprinting = sprint && input.LengthSquared() > 0.01f;

        Vector3 forward = new(-MathF.Sin(_yaw), 0, -MathF.Cos(_yaw));
        Vector3 right = new(MathF.Cos(_yaw), 0, -MathF.Sin(_yaw));

        // input.Y is negative when pressing forward (action axis convention)
        Vector3 wish = forward * -input.Y + right * input.X;
        if (wish.LengthSquared() > 1f) wish = wish.Normalized();

        if (Mode == MoveMode.Walk)
        {
            _crouching = Input.IsActionPressed(Core.InputActions.Descend);
            float speed = WalkSpeed * (sprint ? SprintMul : 1f) * (_crouching ? CrouchMul : 1f);
            Vector3 planar = wish * speed;

            if (IsOnFloor())
            {
                _verticalVel = -1.0f;
                if (Input.IsActionJustPressed(Core.InputActions.Jump))
                    _verticalVel = 4.8f;
            }
            else
            {
                _verticalVel -= Gravity * dt;
            }
            Velocity = new Vector3(planar.X, _verticalVel, planar.Z);
            MoveAndSlide();
            CurrentSpeed = new Vector3(Velocity.X, 0, Velocity.Z).Length();

            float targetEye = _crouching ? 1.05f : 1.70f;
            EyeHeight = Mathf.MoveToward(EyeHeight, targetEye, dt * 4f);
        }
        else
        {
            _crouching = false;
            EyeHeight = Mathf.MoveToward(EyeHeight, 1.70f, dt * 4f);
            float baseSpeed = _settings.FlySpeed * _flySpeedMul * (sprint ? 3.5f : 1f);
            float vertical = 0;
            if (Input.IsActionPressed(Core.InputActions.Jump)) vertical = 1;
            else if (Input.IsActionPressed(Core.InputActions.Descend)) vertical = -1;

            Vector3 target = wish * baseSpeed + Vector3.Up * vertical * baseSpeed * 0.8f;
            Velocity = Velocity.MoveToward(target, baseSpeed * 6f * dt);
            MoveAndSlide();
            CurrentSpeed = Velocity.Length();
        }

        _camera.Position = new Vector3(0, EyeHeight, 0);
    }
}
