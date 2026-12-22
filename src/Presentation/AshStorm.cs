using Godot;

namespace SoldAsSeen.Presentation;

/// <summary>Sky, light and fog. <see cref="Begin"/> rolls the ash in over half a minute.</summary>
public partial class AshStorm : Node3D
{
    private const float RollInSeconds = 28;

    private Environment _environment = null!;
    private ProceduralSkyMaterial _sky = null!;
    private DirectionalLight3D _sun = null!;
    private CpuParticles3D _flakes = null!;
    private bool _started;

    /// <summary>0 is a normal overcast evening, 1 is the full storm.</summary>
    public float Intensity { get; private set; }

    /// <summary>Metres at which another car can still be made out.</summary>
    public float SightRange => Mathf.Lerp(130, 42, Intensity);

    public bool Started => _started;
    public void Begin(bool immediately = false) { _started = true; if (immediately) Intensity = 1; }

    public override void _Ready()
    {
        _sky = new ProceduralSkyMaterial { SunAngleMax = 12, GroundCurve = 0.1f };
        _environment = new Environment
        {
            BackgroundMode = Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = _sky },
            AmbientLightSource = Environment.AmbientSource.Sky, AmbientLightEnergy = 1.5f,
            TonemapMode = Environment.ToneMapper.Aces,
            GlowEnabled = true, GlowIntensity = 0.5f, GlowBloom = 0.05f,
            SsaoEnabled = true,
            FogEnabled = true, FogSkyAffect = 0.35f, FogAerialPerspective = 0,
            VolumetricFogEnabled = true, VolumetricFogLength = 70, VolumetricFogAmbientInject = 0.4f,
        };
        AddChild(new WorldEnvironment { Environment = _environment });
        _sun = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-24, 128, 0), ShadowEnabled = true, DirectionalShadowMaxDistance = 140,
        };
        AddChild(_sun);
        _flakes = new CpuParticles3D
        {
            Amount = 500, Lifetime = 5, Emitting = false, LocalCoords = false,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(28, 9, 28),
            Direction = new Vector3(1, -0.4f, 0.3f), Spread = 20, InitialVelocityMin = 1.5f, InitialVelocityMax = 4, Gravity = new Vector3(0, -0.4f, 0),
            Mesh = new QuadMesh
            {
                Size = new Vector2(0.06f, 0.06f),
                Material = new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.60f, 0.58f), BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
            },
        };
        AddChild(_flakes);
        Apply();
    }

    public override void _Process(double delta)
    {
        if (_started) Intensity = Mathf.MoveToward(Intensity, 1, (float)delta / RollInSeconds);
        _flakes.Emitting = Intensity > 0.05f;
        if (GetViewport().GetCamera3D() is { } camera) _flakes.GlobalPosition = camera.GlobalPosition + Vector3.Up * 4;
        Apply();
    }

    private void Apply()
    {
        Color horizon = new Color(0.66f, 0.60f, 0.52f).Lerp(new Color(0.30f, 0.27f, 0.25f), Intensity);
        _sky.SkyHorizonColor = _sky.GroundHorizonColor = horizon;
        _sky.SkyTopColor = new Color(0.30f, 0.37f, 0.44f).Lerp(new Color(0.17f, 0.15f, 0.15f), Intensity);
        _sky.GroundBottomColor = new Color(0.16f, 0.16f, 0.15f);
        _sun.LightColor = new Color(1, 0.84f, 0.64f).Lerp(new Color(0.9f, 0.55f, 0.35f), Intensity);
        _sun.LightEnergy = Mathf.Lerp(1.5f, 0.2f, Intensity);
        _environment.FogLightColor = horizon;
        _environment.FogDensity = Mathf.Lerp(0.0028f, 0.036f, Intensity * Intensity);
        _environment.FogSkyAffect = Mathf.Lerp(0.3f, 1, Intensity);
        _environment.VolumetricFogDensity = Mathf.Lerp(0.002f, 0.02f, Intensity);
        _environment.VolumetricFogAlbedo = horizon;
    }
}
