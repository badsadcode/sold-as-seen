using Godot;
using SoldAsSeen.Combat;

namespace SoldAsSeen.Vehicles;

/// <summary>How a car looks: model or greybox, lamps, beacon, smoke and dust. No gameplay lives here.</summary>
public partial class CarBody : Node3D
{
    private static readonly string[] WheelNames = ["WheelFrontLeft", "WheelFrontRight", "WheelRearLeft", "WheelRearRight"];

    private readonly Vehicle _car = null!;
    private readonly Node3D[] _wheels = new Node3D[4];
    private readonly CpuParticles3D[] _dust = new CpuParticles3D[4];
    private readonly StandardMaterial3D _paint = Matte(Colors.White, 0.45f);
    private readonly StandardMaterial3D _brakeLamp = Glow(new Color(0.9f, 0.05f, 0.03f), 0.6f);
    private readonly StandardMaterial3D[] _roofLamps = [Glow(LampRed, 0), Glow(LampRed, 0)];
    private Node3D? _beacon;
    private CpuParticles3D _smoke = null!;

    private static Color LampRed => new(1, 0.07f, 0.04f);

    public CarBody() { }
    public CarBody(Vehicle car) => _car = car;

    public override void _Ready()
    {
        VehicleSpec spec = _car.Spec;
        if (spec.Model is { } path) LoadModel(path);
        else BuildPickup(spec);

        _smoke = Particles(40, 1.6f, new Color(0.12f, 0.12f, 0.12f, 0.4f), 0.35f);
        _smoke.Position = new Vector3(0, spec.BodyCentre.Y + 0.3f, -1.5f);
        for (int i = 0; i < 4; i++) _dust[i] = Particles(18, 0.9f, Colors.White, 0.28f);
    }

    /// <summary>Wheels move with the suspension, not the body, so the car takes them over.</summary>
    public Node3D TakeWheel(int index)
    {
        Node3D wheel = _wheels[index];
        wheel.GetParent()?.RemoveChild(wheel);
        wheel.Owner = null;
        return wheel;
    }

    private void LoadModel(string path)
    {
        var model = GD.Load<PackedScene>(path).Instantiate<Node3D>();
        AddChild(model);
        for (int i = 0; i < 4; i++) _wheels[i] = model.GetNode<Node3D>(WheelNames[i]);

        // Positions below were read off the model.
        Headlamps(0.70f, 0.20f, -2.42f);
        foreach (float side in new[] { -1f, 1f })
        {
            Box(new Vector3(side * 0.62f, 0.37f, 2.93f), new Vector3(0.42f, 0.08f, 0.05f), _brakeLamp);
            Lamp(new Vector3(side * 0.376f, 1.326f, 0.47f), 0.085f, _roofLamps[0]);
            Lamp(new Vector3(side * 0.707f, 1.326f, 0.47f), 0.085f, _roofLamps[1]);
        }

        // One old-fashioned rotating beacon: two beams back to back, sweeping round.
        _beacon = new Node3D { Position = new Vector3(0, 1.42f, 0.4f), Visible = false };
        AddChild(_beacon);
        Lamp(Vector3.Zero, 0.14f, Glow(LampRed, 5), _beacon);
        _beacon.AddChild(new OmniLight3D { LightColor = LampRed, LightEnergy = 2.5f, OmniRange = 12, Position = Vector3.Up * 0.5f });
        foreach (float yaw in new[] { 0f, 180f })
            _beacon.AddChild(new SpotLight3D { RotationDegrees = new Vector3(-5, yaw, 0), LightColor = LampRed, LightEnergy = 14, SpotRange = 45, SpotAngle = 24, LightVolumetricFogEnergy = 3 });
    }

    private void BuildPickup(VehicleSpec spec)
    {
        _paint.AlbedoColor = spec.Paint;
        Vector3 size = spec.BodySize;
        var glass = Matte(new Color(0.05f, 0.07f, 0.09f), 0.15f);
        var steel = Matte(new Color(0.15f, 0.15f, 0.16f), 0.5f);
        var chrome = Matte(new Color(0.5f, 0.5f, 0.5f), 0.3f);
        chrome.Metallic = 0.8f;

        Box(new Vector3(0, 0.16f, 0), new Vector3(size.X, 0.5f, size.Z), _paint);
        Box(new Vector3(0, 0.24f, -size.Z / 2 - 0.02f), new Vector3(size.X * 0.6f, 0.2f, 0.06f), glass);
        foreach (float end in new[] { -1f, 1f })
            Box(new Vector3(0, 0.02f, end * (size.Z / 2 + 0.05f)), new Vector3(size.X + 0.05f, 0.18f, 0.2f), chrome);
        Box(new Vector3(0, 0.54f, -1.75f), new Vector3(size.X * 0.96f, 0.28f, 1.6f), _paint);

        var cabin = new Vector3(0, 0.89f, -0.35f);
        AddChild(new MeshInstance3D { Mesh = Taper(new Vector3(1.75f, 0.85f, 1.35f), 0.78f), Position = cabin, MaterialOverride = glass });
        Box(cabin + Vector3.Up * 0.445f, new Vector3(1.43f, 0.06f, 1.0f), _paint);

        foreach (float side in new[] { -1f, 1f })
        {
            Box(new Vector3(side * (size.X / 2 - 0.06f), 0.56f, 1.5f), new Vector3(0.12f, 0.4f, 2.1f), _paint);
            Box(new Vector3(side * size.X * 0.38f, 0.26f, size.Z / 2 + 0.02f), new Vector3(0.38f, 0.14f, 0.06f), _brakeLamp);
            Box(new Vector3(side * size.X * 0.38f, 0.24f, -size.Z / 2 - 0.03f), new Vector3(0.3f, 0.18f, 0.08f), Glow(new Color(1, 0.9f, 0.65f), 3));
        }
        Box(new Vector3(0, 0.56f, size.Z / 2 - 0.08f), new Vector3(size.X, 0.4f, 0.12f), _paint);
        Box(new Vector3(0, 1.04f, 1.1f), new Vector3(0.16f, 1.3f, 0.16f), steel);
        Box(new Vector3(0, 1.56f, 1.1f), new Vector3(0.7f, 0.35f, 0.08f), steel);

        Headlamps(size.X * 0.38f, 0.26f, -size.Z / 2 - 0.15f);
        for (int i = 0; i < 4; i++) _wheels[i] = GreyWheel(spec.WheelRadius);
    }

    /// <summary>A box whose top is smaller than its base: instant windscreen rake.</summary>
    private static Mesh Taper(Vector3 size, float top)
    {
        // A four-sided cylinder is a square frustum; rotate it 45 degrees and stretch to fit.
        var frustum = new CylinderMesh { BottomRadius = 0.7071f, TopRadius = 0.7071f * top, Height = 1, RadialSegments = 4, Rings = 1 };
        var st = new SurfaceTool();
        st.AppendFrom(frustum, 0, new Transform3D(Basis.FromScale(size) * new Basis(Vector3.Up, Mathf.Pi / 4), Vector3.Zero));
        st.Deindex();
        st.SetSmoothGroup(uint.MaxValue);
        st.GenerateNormals();
        return st.Commit();
    }

    private void Headlamps(float x, float y, float z)
    {
        foreach (float side in new[] { -1f, 1f })
            AddChild(new SpotLight3D
            {
                Position = new Vector3(side * x, y, z), RotationDegrees = new Vector3(-4, 0, 0),
                LightColor = new Color(1, 0.88f, 0.65f), LightEnergy = 7, SpotRange = 48, SpotAngle = 27, LightVolumetricFogEnergy = 1.5f,
                ShadowEnabled = side > 0,
            });
    }

    public override void _Process(double delta)
    {
        bool wrecked = _car.Damage.Wrecked;
        bool braking = _car.Controls.Handbrake || _car.Controls.Throttle * _car.ForwardSpeed < -0.5f;
        _brakeLamp.EmissionEnergyMultiplier = wrecked ? 0 : braking ? 4 : 0.6f;
        _smoke.Emitting = wrecked || _car.Damage.PartFraction(CarSide.Front) < 0.5f;

        if (_beacon is null) return;
        _beacon.Visible = _car.SirenOn;
        _beacon.RotateY((float)delta * 9);
        bool first = Time.GetTicksMsec() / 170 % 2 == 0;
        _roofLamps[0].EmissionEnergyMultiplier = _car.SirenOn && first ? 6 : 0;
        _roofLamps[1].EmissionEnergyMultiplier = _car.SirenOn && !first ? 6 : 0;
    }

    /// <param name="at">Contact patch, in the car's space.</param>
    public void Dust(int wheel, Vector3 at, bool on, Color colour)
    {
        CpuParticles3D dust = _dust[wheel];
        dust.Emitting = on;
        if (!on) return;
        dust.Position = at - Position;
        dust.Color = colour;
    }

    private CpuParticles3D Particles(int amount, float life, Color colour, float size)
    {
        StandardMaterial3D material = Presentation.Effects.Smoke(Colors.White);
        material.VertexColorUseAsAlbedo = true;
        var particles = new CpuParticles3D
        {
            Emitting = false, Amount = amount, Lifetime = life, LocalCoords = false, Color = colour,
            Direction = Vector3.Up, Spread = 25, InitialVelocityMin = 0.8f, InitialVelocityMax = 2.6f, Gravity = Vector3.Up,
            ScaleAmountMin = 0.6f, ScaleAmountMax = 1.6f,
            Mesh = new SphereMesh { Radius = size, Height = size * 2, RadialSegments = 8, Rings = 4, Material = material },
        };
        AddChild(particles);
        return particles;
    }

    private static Node3D GreyWheel(float radius)
    {
        var wheel = new Node3D();
        Part(radius, 0.28f, 16, new Color(0.05f, 0.05f, 0.05f));
        Part(radius * 0.55f, 0.3f, 6, new Color(0.45f, 0.45f, 0.44f));
        return wheel;

        void Part(float r, float width, int sides, Color colour) => wheel.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = r, BottomRadius = r, Height = width, RadialSegments = sides },
            RotationDegrees = new Vector3(0, 0, 90), MaterialOverride = Matte(colour, 0.8f),
        });
    }

    /// <summary>Burnt out: everything black, every lamp dead.</summary>
    public void Char()
    {
        StandardMaterial3D soot = Matte(new Color(0.03f, 0.03f, 0.03f), 1);
        foreach (Node node in FindChildren("*", "GeometryInstance3D", owned: false))
            if (node is MeshInstance3D mesh) mesh.MaterialOverride = soot;
        foreach (Node node in FindChildren("*", "Light3D", owned: false)) ((Light3D)node).Visible = false;
    }

    private void Lamp(Vector3 at, float radius, Material material, Node3D? parent = null) =>
        (parent ?? this).AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = radius, Height = radius * 2, RadialSegments = 12, Rings = 6 }, Position = at, MaterialOverride = material });

    private void Box(Vector3 at, Vector3 size, Material material) =>
        AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = at, MaterialOverride = material });

    private static StandardMaterial3D Matte(Color colour, float roughness) => new() { AlbedoColor = colour, Roughness = roughness };

    private static StandardMaterial3D Glow(Color colour, float energy) =>
        new() { AlbedoColor = colour, EmissionEnabled = true, Emission = colour, EmissionEnergyMultiplier = energy };
}
