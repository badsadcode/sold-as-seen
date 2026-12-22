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
/// A rear-wheel-drive car. Each wheel is a ray that pushes up like a spring; the load on it
/// feeds a <see cref="Tyre"/>, and the <see cref="Drivetrain"/> turns the back pair. Lean, dive,
/// wheelspin and slides are not scripted anywhere: they fall out of those three.
/// </summary>
public partial class Vehicle : RigidBody3D
{
    private sealed class Wheel
    {
        public required Vector3 Mount;
        public required bool Front;
        public required CarSide Side;
        public required Node3D Visual;
        public readonly Tyre Tyre = new();
        public Wheel Opposite = null!;
        public Ray.Hit? Contact;
        public Surface Surface = Surface.Road;
        public float Compression, Load, Angle;
    }

    public VehicleSpec Spec { get; } = VehicleSpec.AuctionCruiser;
    public Drivetrain Drivetrain { get; } = null!;
    public DamageModel Damage { get; } = null!;
    public Gun Gun { get; } = null!;
    public Controls Controls { get; set; }
    public bool SirenOn { get; set; }

    /// <summary>Pretend the ground is this everywhere. For the handling lab.</summary>
    public Surface? SurfaceOverride { get; set; }

    /// <summary>Raised when shot: (damage, shooter).</summary>
    public event Action<float, Vehicle>? Shot;

    public Vector3 Forward => -GlobalBasis.Z;
    public float ForwardSpeed => LinearVelocity.Dot(Forward);
    public Vector2 MapPosition => new(GlobalPosition.X, GlobalPosition.Z);
    public int GroundedWheels { get; private set; }
    public Surface CurrentSurface { get; private set; } = Surface.Road;

    private const float MountHeight = 0.15f;
    private readonly float _hubHeight; // where the hubs sit on a parked car, in local space

    /// <summary>Spec positions are measured from the hubs; this puts them in the car's own space.</summary>
    public Vector3 FromHubs(Vector3 position) => position + Vector3.Up * _hubHeight;

    /// <summary>For the telemetry display: load as a share of a quarter of the car, and slip (over 1 is sliding).</summary>
    public (float Load, float Slip) WheelState(int index) => (_wheels[index].Load / (Spec.Mass * 3), _wheels[index].Tyre.Slip);

    private readonly Valley _valley = null!;
    private readonly Wheel[] _wheels = new Wheel[4];
    private CarBody _body = null!;
    private AudioStreamPlayer3D _engine = null!, _siren = null!, _crash = null!, _tyres = null!;
    private Vector3 _lastVelocity;
    private float _steer, _throttle, _crashCooldown;

    public Vehicle() { }
    public Vehicle(VehicleSpec spec, Valley valley)
    {
        Spec = spec;
        _valley = valley;
        Drivetrain = new Drivetrain(spec.Engine);
        _hubHeight = MountHeight - (spec.SuspensionTravel - spec.RestCompression);
        Damage = new DamageModel(spec.Armour, spec.Part, spec.Hull);
        Gun = new Gun(this, spec.Gun) { Position = FromHubs(spec.GunMount) };
    }

    public override void _Ready()
    {
        Mass = Spec.Mass;
        CenterOfMassMode = CenterOfMassModeEnum.Custom;
        CenterOfMass = FromHubs(Spec.CentreOfMass);
        AngularDamp = 0.1f;
        LinearDamp = 0;
        // Replace, not combine: Godot's default damping would otherwise add a hidden 10% per second.
        LinearDampMode = AngularDampMode = DampMode.Replace;
        ContactMonitor = true;
        MaxContactsReported = 4;
        CanSleep = false;
        PhysicsMaterialOverride = new PhysicsMaterial { Friction = 0.35f, Bounce = 0.1f };

        AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = Spec.BodySize }, Position = FromHubs(Spec.BodyCentre) });
        AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = Spec.CabinSize }, Position = FromHubs(Spec.CabinCentre) });
        _body = new CarBody(this) { Position = FromHubs(Vector3.Zero) };
        AddChild(_body);
        AddChild(Gun);
        for (int i = 0; i < 4; i++)
        {
            bool front = i < 2, right = i % 2 == 1;
            _wheels[i] = new Wheel
            {
                Mount = new Vector3(right ? Spec.Track / 2 : -Spec.Track / 2, MountHeight, front ? -Spec.WheelBase / 2 : Spec.WheelBase / 2),
                Front = front,
                Side = right ? CarSide.Right : CarSide.Left,
                Visual = _body.TakeWheel(i),
            };
            AddChild(_wheels[i].Visual);
        }
        for (int i = 0; i < 4; i++) _wheels[i].Opposite = _wheels[i ^ 1];

        _tyres = Speaker(Synth.TyreLoop, -60);
        _tyres.Play();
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
        CurrentSurface = SurfaceAt(GlobalPosition);

        float speed = ForwardSpeed;
        _throttle = Mathf.MoveToward(_throttle, Controls.Throttle, 5 * dt); // a foot, not a switch
        UpdateSteering(speed, dt);

        // One pedal axis: it brakes against the current direction of travel, then drives.
        bool braking = _throttle * speed < 0 && MathF.Abs(speed) > 1;
        bool reverse = _throttle < 0 && !braking;
        float drivenSpin = (_wheels[2].Tyre.Spin + _wheels[3].Tyre.Spin) / 2;
        float torque = Drivetrain.Update(braking ? 0 : MathF.Abs(_throttle) * Feathering(), reverse, drivenSpin, Damage.EnginePower, dt);
        if (Controls.Handbrake || Damage.Wrecked) torque = 0;

        foreach (Wheel wheel in _wheels) Suspend(wheel, dt);
        GroundedWheels = 0;
        foreach (Wheel wheel in _wheels)
        {
            float brake = braking ? BrakeTorque(wheel) * MathF.Abs(_throttle) : 0;
            if (Controls.Handbrake && !wheel.Front) brake = Spec.BrakeTorque * 0.6f;
            if (Damage.Wrecked) brake = Spec.BrakeTorque;
            Roll(wheel, wheel.Front ? 0 : torque, brake, dt);
        }
        Tyre.Couple(_wheels[2].Tyre, _wheels[3].Tyre, 0.12f);

        ApplyCentralForce(-LinearVelocity * LinearVelocity.Length() * 0.55f); // air
        DetectCrash(dt);
        UpdateSound();
    }

    /// <summary>Angle from where the car points to where it is going; positive when travelling to the right of the nose.</summary>
    private float SlideDegrees()
    {
        if (ForwardSpeed < 5) return 0;
        Vector3 travel = GlobalBasis.Inverse() * LinearVelocity;
        return Mathf.RadToDeg(MathF.Atan2(travel.X, -travel.Z));
    }

    /// <summary>
    /// Full lock gives the tightest line the tyres can hold at this speed, rather than an
    /// instant skid. In a slide, the wheels also turn some of the way into it by themselves.
    /// </summary>
    private void UpdateSteering(float speed, float dt)
    {
        float grip = Spec.FrontGrip * CurrentSurface.Grip * 12;
        float tightest = MathF.Atan(Spec.WheelBase * grip / MathF.Max(speed * speed, 1)) + 0.13f * CurrentSurface.Looseness;
        float limit = MathF.Min(Spec.MaxSteerDegrees, Mathf.RadToDeg(tightest));

        float target = Math.Clamp(Controls.Steer * limit + SlideDegrees() * Spec.SlideAssist, -Spec.MaxSteerDegrees, Spec.MaxSteerDegrees);
        _steer = Mathf.MoveToward(_steer, target, 110 * dt);
    }

    /// <summary>Digital keys are flat out or nothing, so ease off in heavy wheelspin or a slide that is getting away.</summary>
    private float Feathering()
    {
        float slip = MathF.Max(_wheels[2].Tyre.Slip, _wheels[3].Tyre.Slip);
        float spin = Math.Clamp(1.7f - 0.5f * slip, 0.1f, 1);
        float slide = 1 - Mathf.SmoothStep(20, 50, MathF.Abs(SlideDegrees()));
        return Mathf.Lerp(1, spin * slide, Spec.ThrottleAssist);
    }

    /// <summary>Digital keys always stamp on the brakes, so ease off a wheel that is about to lock.</summary>
    private float BrakeTorque(Wheel wheel)
    {
        float share = wheel.Front ? Spec.FrontBrakeShare : 1 - Spec.FrontBrakeShare;
        float cadence = wheel.Tyre.Slip > 1.3f ? 0.35f : 1;
        return Spec.BrakeTorque * share / 2 * cadence;
    }

    private void Suspend(Wheel wheel, float dt)
    {
        Vector3 up = GlobalBasis.Y, mount = ToGlobal(wheel.Mount);
        float reach = Spec.SuspensionTravel + Spec.WheelRadius;
        wheel.Contact = Ray.Cast(this, mount, mount - up * reach, GetRid());

        float previous = wheel.Compression;
        float length = wheel.Contact is { } hit ? mount.DistanceTo(hit.Position) - Spec.WheelRadius : Spec.SuspensionTravel;
        wheel.Compression = Spec.SuspensionTravel - Math.Clamp(length, 0, Spec.SuspensionTravel);

        float speed = (wheel.Compression - previous) / dt;
        float bumpStop = MathF.Max(0, wheel.Compression - Spec.SuspensionTravel * 0.8f) * Spec.SpringStrength * 4;
        wheel.Load = wheel.Compression * Spec.SpringStrength + bumpStop + speed * (speed > 0 ? Spec.BumpDamping : Spec.ReboundDamping);
    }

    private void Roll(Wheel wheel, float driveTorque, float brakeTorque, float dt)
    {
        float steer = wheel.Front ? -Mathf.DegToRad(_steer) : 0;
        float inertia = 1.6f + (wheel.Front ? 0 : Drivetrain.InertiaPerWheel);
        wheel.Angle -= wheel.Tyre.Spin * dt;
        wheel.Visual.Position = wheel.Mount - Vector3.Up * (Spec.SuspensionTravel - wheel.Compression);
        wheel.Visual.Basis = new Basis(Vector3.Up, steer) * new Basis(Vector3.Right, wheel.Angle % Mathf.Tau);

        if (wheel.Contact is not { } ground)
        {
            wheel.Load = 0;
            wheel.Tyre.SpinFreely(inertia, driveTorque, brakeTorque, dt);
            return;
        }
        GroundedWheels++;

        // The anti-roll bar borrows load from the wheel across the axle.
        float bar = wheel.Front ? Spec.FrontAntiRoll : Spec.RearAntiRoll;
        wheel.Load += (wheel.Compression - wheel.Opposite.Compression) * bar;
        wheel.Load = Math.Clamp(wheel.Load, 0, Spec.Mass * 16);

        Vector3 up = GlobalBasis.Y;
        Vector3 offset = ground.Position - GlobalPosition;
        ApplyForce(up * wheel.Load, offset);

        Vector3 rolling = Forward.Rotated(up, steer).Slide(ground.Normal).Normalized();
        Vector3 sideways = rolling.Cross(ground.Normal).Normalized();
        Vector3 velocity = LinearVelocity + AngularVelocity.Cross(ground.Position - ToGlobal(CenterOfMass));
        float along = velocity.Dot(rolling), across = velocity.Dot(sideways);

        Surface surface = wheel.Surface = SurfaceAt(ground.Position);
        float grip = (wheel.Front ? Spec.FrontGrip : Spec.RearGrip) * surface.Grip * Damage.TyreGrip(wheel.Side);
        if (Controls.Handbrake && !wheel.Front) grip *= 0.7f; // locked wheels let the tail swing
        bool flat = Damage.PartFraction(wheel.Side) <= 0;
        if (flat) brakeTorque += 260; // a flat drags, and pulls to that side

        (float push, float hold) = wheel.Tyre.Update(along, across, wheel.Load * grip, surface, Spec.WheelRadius, inertia, driveTorque, brakeTorque, dt);
        float drag = surface.Drag * Spec.Mass / 4;
        push += Math.Clamp(-along * Spec.Mass / 4 / dt * 0.2f, -drag, drag);
        ApplyForce(rolling * push + sideways * hold, offset + up * 0.12f); // roll centre just off the ground
    }

    public void TakeHit(Vector3 point, float amount, Vehicle shooter)
    {
        Damage.Hit(SideOf(ToLocal(point)), amount);
        Shot?.Invoke(amount, shooter);
    }

    private CarSide SideOf(Vector3 local)
    {
        float x = local.X / Spec.BodySize.X, z = (local.Z - Spec.BodyCentre.Z) / Spec.BodySize.Z;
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
        Damage.Hit(SideOf(GlobalBasis.Inverse() * -change + Vector3.Back * Spec.BodyCentre.Z), (violence - 3) * 3.2f);
        _crash.VolumeDb = Mathf.Clamp(violence - 12, -8, 4);
        _crash.Play();
    }

    private Surface SurfaceAt(Vector3 at) => SurfaceOverride ?? _valley.SurfaceAt(new Vector2(at.X, at.Z));

    /// <summary>Put the car back on its wheels on the nearest road, facing whichever way it mostly was.</summary>
    public void Recover()
    {
        (Vector2 at, Vector2 along) = _valley.Roads.NearestSpot(MapPosition);
        if (along.Dot(new Vector2(Forward.X, Forward.Z)) < 0) along = -along;
        PlaceAt(new Transform3D(Basis.LookingAt(new Vector3(along.X, 0, along.Y)), _valley.OnGround(at, 1.0f)));
    }

    /// <summary>Teleport, optionally already moving.</summary>
    public void PlaceAt(Transform3D where, Vector3 velocity = default)
    {
        GlobalTransform = where;
        LinearVelocity = _lastVelocity = velocity;
        AngularVelocity = Vector3.Zero;
        foreach (Wheel wheel in _wheels) wheel.Tyre.Reset(velocity.Dot(-where.Basis.Z), Spec.WheelRadius);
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
        _tyres.Stop();
    }

    private void UpdateSound()
    {
        if (Damage.Wrecked) { _siren.Stop(); return; }
        _engine.PitchScale = 0.45f + 1.75f * Drivetrain.RpmFraction;
        _engine.VolumeDb = Mathf.Lerp(-13, -6, MathF.Abs(_throttle));
        if (SirenOn != _siren.Playing) { if (SirenOn) _siren.Play(); else _siren.Stop(); }

        // The tyres start to talk just before they let go: that is the warning to ease off.
        float slide = 0;
        for (int i = 0; i < 4; i++)
        {
            Wheel wheel = _wheels[i];
            float slip = wheel.Load > 300 ? wheel.Tyre.Slip : 0;
            slide = MathF.Max(slide, Mathf.SmoothStep(0.8f, 2.2f, slip));
            _body.Dust(i, wheel.Visual.Position + Vector3.Down * Spec.WheelRadius, slip > 1.6f, wheel.Surface.Dust);
        }
        bool hard = CurrentSurface.Looseness < 1.2f;
        _tyres.PitchScale = hard ? 0.9f + 0.25f * slide : 0.35f;
        _tyres.VolumeDb = Mathf.LinearToDb(MathF.Max(slide * (hard ? 0.5f : 0.35f), 0.001f));
    }

    private AudioStreamPlayer3D Speaker(AudioStream stream, float volume)
    {
        var player = new AudioStreamPlayer3D { Stream = stream, VolumeDb = volume, UnitSize = 12 };
        AddChild(player);
        return player;
    }
}
