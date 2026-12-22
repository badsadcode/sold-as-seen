using Godot;

namespace SoldAsSeen.Presentation;

/// <summary>Short-lived visual effects. Each cleans up after itself.</summary>
public static class Effects
{
    private static readonly StandardMaterial3D TracerMaterial = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(3, 2.2f, 0.9f),
    };
    private static readonly StandardMaterial3D SparkMaterial = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(3, 1.7f, 0.5f),
    };
    private static readonly StandardMaterial3D DustMaterial = Smoke(new Color(0.38f, 0.33f, 0.27f, 0.5f));

    public static StandardMaterial3D Smoke(Color colour) => new()
    {
        AlbedoColor = colour, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 1,
    };

    public static void Tracer(Node context, Vector3 from, Vector3 to)
    {
        float length = Mathf.Min(from.DistanceTo(to), 9);
        if (length < 1) return;
        Vector3 direction = from.DirectionTo(to);
        var streak = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.05f, 0.05f, length), Material = TracerMaterial },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off,
        };
        Vector3 start = from + direction * length / 2, end = to - direction * length / 2;
        Stage(context).AddChild(streak);
        streak.LookAtFromPosition(start, start + direction, Mathf.Abs(direction.Y) > 0.99f ? Vector3.Right : Vector3.Up);
        Tween tween = streak.CreateTween();
        tween.TweenProperty(streak, "global_position", end, Mathf.Max(0.03f, start.DistanceTo(end) / 320));
        tween.TweenCallback(Callable.From(streak.QueueFree));
    }

    public static void Impact(Node context, Vector3 at, Vector3 normal, bool metal) =>
        Burst(context, at, normal, metal ? 8 : 5, metal ? 0.3f : 0.6f, metal ? 7 : 3, metal ? 0.04f : 0.16f, metal ? SparkMaterial : DustMaterial);

    public static void Explosion(Node context, Vector3 at)
    {
        Burst(context, at, Vector3.Up, 40, 0.8f, 13, 0.35f, SparkMaterial);
        Burst(context, at, Vector3.Up, 36, 3.2f, 5, 1.3f, Smoke(new Color(0.07f, 0.06f, 0.06f, 0.6f)));
        var flash = new OmniLight3D { LightColor = new Color(1, 0.55f, 0.2f), LightEnergy = 20, OmniRange = 45 };
        var boom = new AudioStreamPlayer3D { Stream = Synth.Explosion, UnitSize = 45, VolumeDb = 4 };
        Stage(context).AddChild(flash);
        flash.GlobalPosition = at + Vector3.Up * 2;
        flash.AddChild(boom);
        boom.Play();
        Tween tween = flash.CreateTween();
        tween.TweenProperty(flash, "light_energy", 0, 0.7);
        tween.TweenInterval(2);
        tween.TweenCallback(Callable.From(flash.QueueFree));
    }

    private static void Burst(Node context, Vector3 at, Vector3 normal, int amount, float life, float speed, float size, Material material)
    {
        var burst = new CpuParticles3D
        {
            OneShot = true, Explosiveness = 0.95f, Amount = amount, Lifetime = life,
            Direction = normal, Spread = 55, InitialVelocityMin = speed * 0.3f, InitialVelocityMax = speed, Gravity = Vector3.Down * 6,
            ScaleAmountMin = 0.5f, ScaleAmountMax = 1.3f,
            Mesh = new SphereMesh { Radius = size, Height = size * 2, RadialSegments = 6, Rings = 3, Material = material },
        };
        Stage(context).AddChild(burst);
        burst.GlobalPosition = at;
        burst.Emitting = true;
        burst.Finished += burst.QueueFree;
    }

    private static Node Stage(Node context) => context.GetTree().CurrentScene;
}
