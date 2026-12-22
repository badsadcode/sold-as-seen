using System;
using Godot;

namespace SoldAsSeen.World;

/// <param name="Grip">Multiplier on tyre friction.</param>
/// <param name="Drag">Rolling resistance: deceleration in m/s² at speed.</param>
/// <param name="Looseness">How much further a tyre can slip before it reaches peak grip. Loose ground lets go gently.</param>
/// <param name="SlideGrip">Grip left once fully sliding, as a fraction of the peak.</param>
/// <param name="Dust">Colour thrown up by spinning wheels.</param>
public readonly record struct Surface(string Name, float Grip, float Drag, float Looseness, float SlideGrip, Color Dust)
{
    public static readonly Surface Road = new("Road", 1.0f, 0.15f, 1f, 0.76f, new Color(0.75f, 0.75f, 0.75f, 0.35f));
    public static readonly Surface Gravel = new("Gravel", 0.85f, 0.4f, 1.6f, 0.85f, new Color(0.55f, 0.49f, 0.40f, 0.5f));
    public static readonly Surface Grass = new("Grass", 0.80f, 0.4f, 1.5f, 0.82f, new Color(0.35f, 0.32f, 0.20f, 0.45f));
    public static readonly Surface Mud = new("Mud", 0.60f, 0.7f, 1.7f, 0.85f, new Color(0.24f, 0.16f, 0.10f, 0.7f));
}

/// <summary>Terrain: heights, surfaces, mesh and collision, all derived from one height grid.</summary>
public partial class Valley : Node3D
{
    public const float Size = 480f;
    private const float Cell = 2f;
    private const int N = (int)(Size / Cell) + 1;
    private const float Half = Size / 2f;

    public const float RoadHalfWidth = 5f;
    public const float MudHalfWidth = 4.2f;
    public static readonly Vector2 MillCentre = new(72, -72);
    public const float MillRadius = 34f;

    public RoadNetwork Roads { get; } = new();

    private readonly float[] _height = new float[N * N];
    private readonly float[] _roadDistance = new float[N * N];
    private readonly float[] _mudDistance = new float[N * N];
    private readonly FastNoiseLite _hills = new() { Seed = 76, Frequency = 0.011f, FractalOctaves = 3 };
    private readonly FastNoiseLite _grain = new() { Seed = 340, Frequency = 0.09f, FractalOctaves = 3 };

    public override void _Ready()
    {
        ComputeHeights();
        ArrayMesh mesh = BuildMesh();
        AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = BuildMaterial() });
        var body = new StaticBody3D();
        body.AddChild(new CollisionShape3D { Shape = mesh.CreateTrimeshShape() });
        AddBoundary(body);
        AddChild(body);
    }

    public float HeightAt(Vector2 p) => Sample(_height, p);
    public float RoadDistance(Vector2 p) => Sample(_roadDistance, p);
    public float MudDistance(Vector2 p) => Sample(_mudDistance, p);
    public Vector3 OnGround(Vector2 p, float lift = 0) => new(p.X, HeightAt(p) + lift, p.Y);

    public Surface SurfaceAt(Vector2 p)
    {
        if (RoadDistance(p) < RoadHalfWidth) return Surface.Road;
        if (p.DistanceTo(MillCentre) < MillRadius) return Surface.Gravel;
        if (MudDistance(p) < MudHalfWidth) return Surface.Mud;
        return Surface.Grass;
    }

    private float WildHeight(Vector2 p)
    {
        float h = _hills.GetNoise2Dv(p) * 9f;
        // Two hills inside the loop break sight lines across the valley.
        h += 17f * MathF.Exp(-p.DistanceSquaredTo(new Vector2(5, 72)) / 1500f);
        h += 13f * MathF.Exp(-p.DistanceSquaredTo(new Vector2(-62, -70)) / 1100f);
        h += 60f * Mathf.SmoothStep(178f, 240f, p.Length());
        return h;
    }

    private void ComputeHeights()
    {
        float[] loopHeights = SmoothedHeights(Roads.Loop, closed: true);
        float[] mudHeights = SmoothedHeights(Roads.Shortcut, closed: false);
        mudHeights[0] = ProfileAt(loopHeights, RoadNetwork.Closest(Roads.Loop, true, Roads.Shortcut[0]).Index);
        mudHeights[^1] = ProfileAt(loopHeights, RoadNetwork.Closest(Roads.Loop, true, Roads.Shortcut[^1]).Index);
        float millHeight = ProfileAt(mudHeights, RoadNetwork.Closest(Roads.Shortcut, false, MillCentre).Index);

        for (int z = 0; z < N; z++)
        for (int x = 0; x < N; x++)
        {
            var p = new Vector2(x * Cell - Half, z * Cell - Half);
            (float roadD, float roadI) = RoadNetwork.Closest(Roads.Loop, true, p);
            (float mudD, float mudI) = RoadNetwork.Closest(Roads.Shortcut, false, p);

            // Blend towards whichever man-made surfaces are close, weighted by proximity.
            float wRoad = 1 - Mathf.SmoothStep(RoadHalfWidth + 2, 24, roadD);
            float wMud = (1 - Mathf.SmoothStep(MudHalfWidth + 2, 20, mudD)) * Mathf.SmoothStep(4, 16, roadD);
            float wMill = (1 - Mathf.SmoothStep(MillRadius, MillRadius + 18, p.DistanceTo(MillCentre))) * Mathf.SmoothStep(4, 16, roadD);
            float total = wRoad + wMud + wMill;
            float h = WildHeight(p);
            if (total > 0)
            {
                float made = (wRoad * ProfileAt(loopHeights, roadI) + wMud * ProfileAt(mudHeights, mudI) + wMill * millHeight) / total;
                h = Mathf.Lerp(h, made, MathF.Max(wRoad, MathF.Max(wMud, wMill)));
            }

            int i = z * N + x;
            _height[i] = h;
            _roadDistance[i] = roadD;
            _mudDistance[i] = mudD;
        }
    }

    private float[] SmoothedHeights(Vector2[] line, bool closed)
    {
        const int reach = 7;
        var result = new float[line.Length];
        for (int i = 0; i < line.Length; i++)
        {
            float sum = 0;
            for (int o = -reach; o <= reach; o++)
            {
                int j = closed ? (i + o + line.Length) % line.Length : Math.Clamp(i + o, 0, line.Length - 1);
                sum += WildHeight(line[j]);
            }
            result[i] = sum / (2 * reach + 1);
        }
        return result;
    }

    private static float ProfileAt(float[] profile, float index)
    {
        int i = (int)index;
        return Mathf.Lerp(profile[i % profile.Length], profile[(i + 1) % profile.Length], index - i);
    }

    private static float Sample(float[] grid, Vector2 p)
    {
        float gx = Math.Clamp((p.X + Half) / Cell, 0, N - 1.001f), gz = Math.Clamp((p.Y + Half) / Cell, 0, N - 1.001f);
        int x = (int)gx, z = (int)gz, i = z * N + x;
        float top = Mathf.Lerp(grid[i], grid[i + 1], gx - x);
        float bottom = Mathf.Lerp(grid[i + N], grid[i + N + 1], gx - x);
        return Mathf.Lerp(top, bottom, gz - z);
    }

    private ArrayMesh BuildMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int z = 0; z < N; z++)
        for (int x = 0; x < N; x++)
        {
            st.SetUV(new Vector2(x / (N - 1f), z / (N - 1f)));
            st.AddVertex(new Vector3(x * Cell - Half, _height[z * N + x], z * Cell - Half));
        }
        for (int z = 0; z < N - 1; z++)
        for (int x = 0; x < N - 1; x++)
        {
            int i = z * N + x;
            st.AddIndex(i); st.AddIndex(i + 1); st.AddIndex(i + N);
            st.AddIndex(i + 1); st.AddIndex(i + N + 1); st.AddIndex(i + N);
        }
        st.GenerateNormals();
        return st.Commit();
    }

    private StandardMaterial3D BuildMaterial()
    {
        const int pixels = 1440;
        var data = new byte[pixels * pixels * 3];
        for (int y = 0; y < pixels; y++)
        for (int x = 0; x < pixels; x++)
        {
            var p = new Vector2((x + 0.5f) / pixels * Size - Half, (y + 0.5f) / pixels * Size - Half);
            Color c = GroundColour(p);
            int i = (y * pixels + x) * 3;
            data[i] = (byte)c.R8; data[i + 1] = (byte)c.G8; data[i + 2] = (byte)c.B8;
        }
        Image image = Image.CreateFromData(pixels, pixels, false, Image.Format.Rgb8, data);
        image.GenerateMipmaps();
        return new StandardMaterial3D
        {
            AlbedoTexture = ImageTexture.CreateFromImage(image),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            Roughness = 0.95f,
        };
    }

    private Color GroundColour(Vector2 p)
    {
        float grain = _grain.GetNoise2Dv(p), speck = _grain.GetNoise2Dv(p * 9f);
        float edge = grain * 1.4f;
        Color c = new Color(0.25f, 0.33f, 0.15f).Lerp(new Color(0.38f, 0.36f, 0.20f), Mathf.Clamp(grain + 0.45f, 0, 1));

        float mill = 1 - Mathf.SmoothStep(MillRadius - 2, MillRadius + 2, p.DistanceTo(MillCentre) + edge * 2);
        c = c.Lerp(new Color(0.50f, 0.44f, 0.36f), mill);

        float mudD = MudDistance(p);
        float mud = (1 - Mathf.SmoothStep(MudHalfWidth - 1, MudHalfWidth + 1, mudD + edge)) * (1 - mill * 0.6f);
        float rut = 1 - Mathf.SmoothStep(0.2f, 0.8f, MathF.Abs(mudD - 1.3f));
        c = c.Lerp(new Color(0.29f, 0.19f, 0.12f).Darkened(rut * 0.35f), mud);

        float roadD = RoadDistance(p);
        float shoulder = 1 - Mathf.SmoothStep(RoadHalfWidth, RoadHalfWidth + 2.5f, roadD + edge);
        c = c.Lerp(new Color(0.50f, 0.46f, 0.39f), shoulder);
        float road = 1 - Mathf.SmoothStep(RoadHalfWidth - 0.6f, RoadHalfWidth, roadD + edge * 0.3f);
        c = c.Lerp(new Color(0.33f, 0.34f, 0.37f), road);
        float line = 1 - Mathf.SmoothStep(0.12f, 0.45f, roadD);
        c = c.Lerp(new Color(0.88f, 0.68f, 0.20f), line * Mathf.Clamp(0.65f + grain, 0, 1)); // worn centre line

        return c.Lightened(Mathf.Clamp(speck * 0.12f, 0, 1)).Darkened(Mathf.Clamp(-speck * 0.25f, 0, 1));
    }

    private static void AddBoundary(StaticBody3D body)
    {
        for (int side = 0; side < 4; side++)
        {
            bool alongX = side < 2;
            float offset = side % 2 == 0 ? -(Half - 4) : Half - 4;
            body.AddChild(new CollisionShape3D
            {
                Shape = new BoxShape3D { Size = alongX ? new Vector3(Size, 200, 4) : new Vector3(4, 200, Size) },
                Position = alongX ? new Vector3(0, 50, offset) : new Vector3(offset, 50, 0),
            });
        }
    }
}
