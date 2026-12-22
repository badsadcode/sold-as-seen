using System;
using Godot;
using SoldAsSeen.Combat;
using SoldAsSeen.Presentation;
using SoldAsSeen.World;

namespace SoldAsSeen.Vehicles;

/// <summary>What a driver, human or otherwise, is asking the car to do.</summary>
/// <param name="Throttle">1 forward, -1 brake or reverse.</param>
/// <param name="Steer">1 right, -1 left.</param>
public readonly record struct Controls(float Throttle, float Steer, bool Handbrake, bool Fire);

/// <summary>
/// Raycast-suspension car. Each wheel is a ray that pushes up like a spring and supplies
/// grip where it touches, limited by the surface, the load and the state of the tyre.
/// </summary>
public partial class Vehicle : RigidBody3D
{
    private sealed class Wheel
    {
        public required Vector3 Mount;
        public required bool Front;
        public required CarSide Side;
        public required Node3D Visual;
        public float Compression, Spin;
        public bool Grounded;
    }

    public VehicleSpec Spec { get; } = VehicleSpec.AuctionCruiser;
    public DamageModel Damage { get; } = null!;
    public Gun Gun { get; } = null!;
    public Controls Controls { get; set; }
    public bool SirenOn { get; set; }

    /// <summary>Raised when shot: (damage, shooter).</summary>
    public event Action<float, Vehicle>? Shot;

    public Vector3 Forward => -GlobalBasis.Z;
    public float ForwardSpeed => LinearVelocity.Dot(Forward);
    public Vector2 MapPosition => new(GlobalPosition.X, GlobalPosition.Z);
    public int GroundedWheels { get; private set; }
    public Surface CurrentSurface { get; private set; } = Surface.Road;

    private readonly Valley _valley = null!;
    private readonly Wheel[] _wheels = new Wheel[4];
    private CarBody _body = null!;
    private AudioStreamPlayer3D _engine = null!, _siren = null!, _crash = null!;
    private Vector3 _lastVelocity;
    private float _steer, _crashCooldown;

    public Vehicle() { }
    public Vehicle(VehicleSpec spec, Valley valley)
    {
        Spec = spec;
        _valley = valley;
        Damage = new DamageModel(spec.Armour, spec.Part, spec.Hull);
        Gun = new Gun(this, spec.Gun) { Position = spec.GunMount };
    }

    public override void _Ready()
    {
        Mass = Spec.Mass;
        CenterOfMassMode = CenterOfMassModeEnum.Custom;
        CenterOfMass = new Vector3(0, -0.3f, 0);
        AngularDamp = 0.6f;
        LinearDamp = 0;
        ContactMonitor = true;
        MaxContactsReported = 4;
        CanSleep = false;
        PhysicsMaterialOverride = new PhysicsMaterial { Friction = 0.35f, Bounce = 0.1f };

        AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = Spec.BodySize }, Position = new Vector3(0, 0.12f, 0) });
        AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(Spec.BodySize.X * 0.8f, 0.6f, 2.0f) }, Position = new Vector3(0, 0.78f, 0.1f) });
        _body = new CarBody(this);
        AddChild(_body);
        AddChild(Gun);
        for (int i = 0; i < 4; i++)
        {
            bool front = i < 2, right = i % 2 == 1;
            _wheels[i] = new Wheel
            {
                Mount = new Vector3(right ? Spec.Track / 2 : -Spec.Track / 2, 0.15f, front ? -Spec.WheelBase / 2 : Spec.WheelBase / 2),
                Front = front,
                Side = right ? CarSide.Right : CarSide.Left,
                Visual = _body.AddWheel(Spec.WheelRadius),
            };
        }

        _engine = Speaker(Synth.EngineLoop, -8);
        _engine.Play();
        _siren = Speaker(Synth.SirenLoop, -2);
        _siren.UnitSize = 25;
        _crash = Speaker(Synth.Crash, 0);
        Damage.Destroyed += OnDestroyed;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (Damage.Wrecked) Controls = default;

        float speed = ForwardSpeed;
        float steerLimit = Spec.MaxSteerDegrees / (1 + MathF.Abs(speed) * 0.075f);
        _steer = Mathf.MoveToward(_steer, Controls.Steer * steerLimit, 95 * dt);
        CurrentSurface = _valley.SurfaceAt(MapPosition);

        GroundedWheels = 0;
        foreach (Wheel wheel in _wheels) SimulateWheel(wheel, speed, dt);
        ApplyCentralForce(-LinearVelocity * LinearVelocity.Length() * 0.45f); // air
        DetectCrash(dt);
        UpdateSound(speed);
    }

    private void SimulateWheel(Wheel wheel, float speed, float dt)
    {
        Vector3 up = GlobalBasis.Y;
        Vector3 mount = ToGlobal(wheel.Mount);
        float reach = Spec.SuspensionTravel + Spec.WheelRadius;
        Ray.Hit? hit = Ray.Cast(this, mount, mount - up * reach, GetRid());

        wheel.Grounded = hit is not null;
        float previous = wheel.Compression;
        Vector3 contact = hit?.Position ?? mount - up * reach;
        wheel.Compression = Spec.SuspensionTravel - Math.Clamp(mount.DistanceTo(contact) - Spec.WheelRadius, 0, Spec.SuspensionTravel);

        float steer = wheel.Front ? -Mathf.DegToRad(_steer) : 0;
        wheel.Spin -= speed / Spec.WheelRadius * dt;
        wheel.Visual.Position = wheel.Mount - Vector3.Up * (Spec.SuspensionTravel - wheel.Compression);
        wheel.Visual.Basis = new Basis(Vector3.Up, steer) * new Basis(Vector3.Right, wheel.Spin % Mathf.Tau);
        if (hit is null) return;
        GroundedWheels++;

        Vector3 normal = hit.Value.Normal;
        float load = MathF.Max(0, wheel.Compression * Spec.SpringStrength + (wheel.Compression - previous) / dt * Spec.Damping);
        load = MathF.Min(load, Spec.Mass * 14);
        Vector3 offset = contact - GlobalPosition;
        ApplyForce(up * load, offset);

        Vector3 rolling = Forward.Rotated(up, steer).Slide(normal).Normalized();
        Vector3 sideways = rolling.Cross(normal).Normalized();
        Vector3 centre = ToGlobal(CenterOfMass);
        Vector3 velocity = LinearVelocity + AngularVelocity.Cross(contact - centre);

        Surface surface = _valley.SurfaceAt(new Vector2(contact.X, contact.Z));
        float friction = Spec.TyreFriction * surface.Grip * Damage.TyreGrip(wheel.Side);
        if (Controls.Handbrake && !wheel.Front) friction *= 0.5f;
        float limit = friction * load;

        float along = LongitudinalForce(velocity.Dot(rolling), surface, wheel, dt);
        float across = -velocity.Dot(sideways) * Spec.Mass / 4 / dt * 0.45f;
        Vector2 grip = new Vector2(across, along).LimitLength(limit); // friction circle

        // Apply grip partway up towards the centre of mass: less body roll, fewer accidental rolls.
        Vector3 at = offset + up * (centre - contact).Dot(up) * 0.6f;
        ApplyForce(sideways * grip.X + rolling * grip.Y, at);
    }

    private float LongitudinalForce(float speed, Surface surface, Wheel wheel, float dt)
    {
        float quarter = Spec.Mass / 4;
        float stop = -speed * quarter / dt * 0.5f; // enough to halt without jittering backwards
        float resistance = Math.Clamp(stop, -surface.Drag * quarter, surface.Drag * quarter);
        if (Damage.PartFraction(wheel.Side) <= 0) resistance *= 3; // flat tyre: drags, and pulls to that side

        if (Controls.Handbrake && !wheel.Front)
            return Math.Clamp(stop, -Spec.BrakeForce / 4, Spec.BrakeForce / 4);

        float throttle = Controls.Throttle;
        bool braking = throttle * speed < 0 && MathF.Abs(speed) > 1;
        if (braking)
            return Math.Clamp(stop, -Spec.BrakeForce / 4, Spec.BrakeForce / 4) * MathF.Abs(throttle);
        if (throttle == 0)
            return resistance + Math.Clamp(stop, -quarter * 0.8f, quarter * 0.8f); // engine braking

        float top = throttle > 0 ? Spec.TopSpeed : 11;
        float available = MathF.Min(Spec.MaxDriveForce, Spec.Power / MathF.Max(MathF.Abs(speed), 1));
        available *= Damage.EnginePower * Math.Clamp((top - MathF.Abs(speed)) / 4, 0, 1);
        return throttle * available / 4 + resistance;
    }

    public void TakeHit(Vector3 point, float amount, Vehicle shooter)
    {
        Damage.Hit(SideOf(ToLocal(point)), amount);
        Shot?.Invoke(amount, shooter);
    }

    private CarSide SideOf(Vector3 local)
    {
        float x = local.X / Spec.BodySize.X, z = local.Z / Spec.BodySize.Z;
        if (MathF.Abs(x) > MathF.Abs(z)) return x > 0 ? CarSide.Right : CarSide.Left;
        return z > 0 ? CarSide.Rear : CarSide.Front;
    }

    /// <summary>A sudden change in velocity while touching something solid is a crash.</summary>
    private void DetectCrash(float dt)
    {
        Vector3 change = LinearVelocity - _lastVelocity;
        _lastVelocity = LinearVelocity;
        _crashCooldown -= dt;
        change -= GlobalBasis.Y * change.Dot(GlobalBasis.Y) * 0.7f; // hard landings hurt less
        float violence = change.Length();
        if (violence < 4.5f || GetContactCount() == 0 || _crashCooldown > 0) return;
        _crashCooldown = 0.3f;
        Damage.Hit(SideOf(GlobalBasis.Inverse() * -change), (violence - 3) * 3.2f);
        _crash.VolumeDb = Mathf.Clamp(violence - 12, -8, 4);
        _crash.Play();
    }

    /// <summary>Put the car back on its wheels where it stands.</summary>
    public void Recover()
    {
        Vector3 flat = new Vector3(Forward.X, 0, Forward.Z);
        if (flat.LengthSquared() < 0.01f) flat = Vector3.Forward;
        GlobalTransform = new Transform3D(Basis.LookingAt(flat.Normalized()), _valley.OnGround(MapPosition, 1.3f));
        LinearVelocity = AngularVelocity = _lastVelocity = Vector3.Zero;
        ResetPhysicsInterpolation();
    }

    public bool Overturned => GlobalBasis.Y.Y < 0.35f && LinearVelocity.Length() < 2;

    private void OnDestroyed()
    {
        SirenOn = false;
        ApplyCentralImpulse(Vector3.Up * Mass * 5);
        ApplyTorqueImpulse(new Vector3(1.2f, 0.3f, 1.8f) * Mass);
        Effects.Explosion(this, GlobalPosition);
        _body.Char();
        _engine.Stop();
    }

    private void UpdateSound(float speed)
    {
        if (Damage.Wrecked) { _siren.Stop(); return; }
        // Four fake gears, so acceleration has a shape.
        float gearSpan = Spec.TopSpeed / 4, abs = MathF.Abs(speed);
        int gear = Math.Min((int)(abs / gearSpan), 3);
        float revs = 0.55f + 0.18f * gear + 0.75f * (abs - gear * gearSpan) / gearSpan + 0.2f * MathF.Abs(Controls.Throttle);
        _engine.PitchScale = Mathf.Lerp(_engine.PitchScale, Math.Clamp(revs, 0.5f, 2.4f), 0.15f);
        if (SirenOn != _siren.Playing) { if (SirenOn) _siren.Play(); else _siren.Stop(); }
    }

    private AudioStreamPlayer3D Speaker(AudioStream stream, float volume)
    {
        var player = new AudioStreamPlayer3D { Stream = stream, VolumeDb = volume, UnitSize = 12 };
        AddChild(player);
        return player;
    }
}
