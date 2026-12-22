using Godot;
using SoldAsSeen.Vehicles;
using SoldAsSeen.World;

namespace SoldAsSeen.Presentation;

/// <summary>Follows the car from behind, swinging wide in slides. Can also sit on the bonnet.</summary>
public partial class ChaseCamera : Camera3D
{
    private readonly Vehicle _car = null!;
    private Vector3 _heading = Vector3.Forward;
    private bool _bonnet;
    private float _shake;

    public ChaseCamera() { }
    public ChaseCamera(Vehicle car)
    {
        _car = car;
        _heading = car.Basis * Vector3.Forward;
        car.Shot += (amount, _) => _shake = Mathf.Min(_shake + amount * 0.012f, 0.25f);
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off; // we follow the interpolated car ourselves
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        Transform3D car = _car.GetGlobalTransformInterpolated();
        Vector3 forward = -car.Basis.Z;
        bool back = Input.IsActionPressed("look_back");
        _shake = Mathf.MoveToward(_shake, 0, dt * 0.6f);
        Vector3 jolt = new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(-1.0, 1.0), 0) * _shake;
        Fov = Mathf.Lerp(Fov, 66 + Mathf.Clamp(_car.ForwardSpeed, 0, 45) * 0.42f, 1 - Mathf.Exp(-4 * dt));

        if (_bonnet)
        {
            GlobalTransform = new Transform3D(car.Basis, car * new Vector3(0, 1.0f, -0.75f) + jolt * 0.3f);
            if (back) RotateObjectLocal(Vector3.Up, Mathf.Pi);
            return;
        }

        Vector3 flat = new Vector3(forward.X, 0, forward.Z).Normalized();
        if (_car.LinearVelocity.Length() > 6 && _car.ForwardSpeed > 0)
            flat = flat.Lerp(new Vector3(_car.LinearVelocity.X, 0, _car.LinearVelocity.Z).Normalized(), 0.35f).Normalized();
        if (!flat.IsZeroApprox()) _heading = _heading.Lerp(flat, 1 - Mathf.Exp(-5.5f * dt)).Normalized();

        Vector3 look = back ? -_heading : _heading;
        Vector3 pivot = car.Origin + Vector3.Up * 1.7f;
        Vector3 wanted = pivot - look * 7.6f + Vector3.Up * 1.3f;
        if (Ray.Cast(_car, pivot, wanted, _car.GetRid()) is { } hit) wanted = pivot.Lerp(hit.Position, 0.88f);
        LookAtFromPosition(wanted + jolt, pivot + look * 7 + jolt);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("camera")) _bonnet = !_bonnet;
    }
}
