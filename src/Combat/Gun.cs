using Godot;
using SoldAsSeen.Presentation;
using SoldAsSeen.Vehicles;
using SoldAsSeen.World;

namespace SoldAsSeen.Combat;

/// <param name="TraverseDegrees">Sideways aiming arc either side of straight ahead. 180 is a full turret.</param>
public sealed record GunSpec(float Damage, float ShotsPerSecond, float Range, float SpreadDegrees, float TraverseDegrees, int Ammo);

/// <summary>Hitscan machine gun. Swings onto its target within its arc, otherwise fires straight ahead.</summary>
public partial class Gun : Node3D
{
    private const float PitchLimit = 16f; // generous, because hills

    private readonly Vehicle _owner = null!;
    private AudioStreamPlayer3D _sound = null!;
    private OmniLight3D _flash = null!;
    private Node3D _barrel = null!;
    private float _cooldown;

    public GunSpec Spec { get; } = null!;
    public int Ammo { get; private set; }
    public Vehicle? Target { get; set; }
    public bool OnTarget { get; private set; }

    public Gun() { }
    public Gun(Vehicle owner, GunSpec spec)
    {
        _owner = owner;
        Spec = spec;
        Ammo = spec.Ammo;
    }

    public override void _Ready()
    {
        _barrel = new Node3D();
        AddChild(_barrel);
        _barrel.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.14f, 0.14f, 1.0f) },
            Position = new Vector3(0, 0, -0.4f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.08f, 0.09f), Metallic = 0.6f, Roughness = 0.4f },
        });
        _flash = new OmniLight3D { LightColor = new Color(1, 0.75f, 0.35f), LightEnergy = 4, OmniRange = 9, Visible = false, Position = new Vector3(0, 0.1f, -1.2f) };
        _barrel.AddChild(_flash);
        _sound = new AudioStreamPlayer3D { Stream = Synth.Gunshot, UnitSize = 18, MaxPolyphony = 5, VolumeDb = -3 };
        AddChild(_sound);
    }

    public override void _PhysicsProcess(double delta)
    {
        _cooldown -= (float)delta;
        _flash.Visible = _cooldown > 0.6f / Spec.ShotsPerSecond;

        Vector3 aim = AimDirection();
        if (!_barrel.GlobalBasis.Y.Cross(aim).IsZeroApprox()) _barrel.LookAt(_barrel.GlobalPosition + aim, GlobalBasis.Y);

        bool wantsFire = _owner.Controls.Fire && !_owner.Damage.Wrecked && Ammo > 0;
        if (wantsFire && _cooldown <= 0) Shoot(aim);
    }

    private Vector3 AimDirection()
    {
        Vector3 forward = -GlobalBasis.Z;
        OnTarget = false;
        if (Target is null || Target.Damage.Wrecked) return forward;

        Vector3 to = Target.GlobalPosition + Vector3.Up * 0.2f - GlobalPosition;
        Vector3 local = GlobalBasis.Inverse() * to;
        float yaw = Mathf.RadToDeg(Mathf.Abs(Mathf.Atan2(local.X, -local.Z)));
        float pitch = Mathf.RadToDeg(Mathf.Abs(Mathf.Atan2(local.Y, new Vector2(local.X, local.Z).Length())));
        OnTarget = to.Length() < Spec.Range && yaw < Spec.TraverseDegrees && pitch < PitchLimit + Spec.TraverseDegrees * 0.1f;
        return OnTarget ? to.Normalized() : forward;
    }

    private void Shoot(Vector3 aim)
    {
        _cooldown = 1f / Spec.ShotsPerSecond;
        Ammo--;
        _sound.PitchScale = (float)GD.RandRange(0.92, 1.08);
        _sound.Play();

        float spread = Mathf.DegToRad(Spec.SpreadDegrees);
        Vector3 side = aim.Cross(Vector3.Up).Normalized(), up = side.Cross(aim);
        Vector3 direction = (aim + side * (float)GD.Randfn(0, spread) + up * (float)GD.Randfn(0, spread)).Normalized();
        Vector3 from = GlobalPosition, to = from + direction * Spec.Range;

        if (Ray.Cast(this, from, to, _owner.GetRid()) is { } hit)
        {
            to = hit.Position;
            var struck = hit.Collider as Vehicle;
            struck?.TakeHit(to, Spec.Damage, _owner);
            Effects.Impact(this, to, hit.Normal, struck is not null);
        }
        Effects.Tracer(this, from + direction * 1.4f, to);
    }
}
