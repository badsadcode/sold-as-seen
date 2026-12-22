using System.Collections.Generic;
using Godot;

namespace SoldAsSeen.World;

/// <summary>Everything standing on the terrain: trees and the sawmill. Greybox shapes only.</summary>
public partial class Scenery : Node3D
{
    private readonly Valley _valley;
    private readonly RandomNumberGenerator _rng = new() { Seed = 1981 };
    private StaticBody3D _solid = null!;

    public Scenery(Valley valley) => _valley = valley;
    public Scenery() : this(null!) { }

    public override void _Ready()
    {
        _solid = new StaticBody3D();
        AddChild(_solid);
        PlantTrees();
        BuildSawmill();
    }

    private void PlantTrees()
    {
        var spots = new List<Vector2>();
        for (int attempt = 0; attempt < 9000 && spots.Count < 1500; attempt++)
        {
            var p = new Vector2(_rng.RandfRange(-225, 225), _rng.RandfRange(-225, 225));
            // Always leave room for a car to fit between trunks. Forest thickens uphill; inside the loop it is sparse enough to weave through.
            float edge = Mathf.SmoothStep(110, 190, p.Length());
            if (_rng.Randf() > 0.12f + edge) continue;
            if (_valley.RoadDistance(p) < 12 || _valley.MudDistance(p) < 9) continue;
            if (p.DistanceTo(Valley.MillCentre) < Valley.MillRadius + 5) continue;
            if (spots.Exists(o => o.DistanceSquaredTo(p) < 36)) continue;
            spots.Add(p);
        }

        // One mesh per tree part, instanced: a trunk and three stacked cones.
        var transforms = new Transform3D[spots.Count];
        for (int i = 0; i < spots.Count; i++)
        {
            float scale = _rng.RandfRange(0.8f, 1.5f);
            Basis basis = new Basis(Vector3.Up, _rng.Randf() * Mathf.Tau).Scaled(new Vector3(scale, scale * _rng.RandfRange(0.9f, 1.25f), scale));
            transforms[i] = new Transform3D(basis, _valley.OnGround(spots[i], -0.3f));
            _solid.AddChild(new CollisionShape3D
            {
                Shape = new CylinderShape3D { Radius = 0.38f * scale, Height = 8 },
                Position = transforms[i].Origin + Vector3.Up * 4,
            });
        }
        Color bark = new(0.19f, 0.13f, 0.09f);
        Instances(transforms, new CylinderMesh { BottomRadius = 0.4f, TopRadius = 0.22f, Height = 5, RadialSegments = 7, Rings = 1 }, 2.5f, bark, false);
        for (int tier = 0; tier < 3; tier++)
        {
            var cone = new CylinderMesh { BottomRadius = 2.7f - tier * 0.7f, TopRadius = 0, Height = 5, RadialSegments = 8, Rings = 1 };
            Instances(transforms, cone, 5f + tier * 2.6f, new Color(0.07f, 0.15f + tier * 0.015f, 0.09f), true);
        }
    }

    private void Instances(Transform3D[] at, Mesh mesh, float lift, Color colour, bool varied)
    {
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = at.Length };
        for (int i = 0; i < at.Length; i++)
        {
            multi.SetInstanceTransform(i, at[i].TranslatedLocal(Vector3.Up * lift));
            multi.SetInstanceColor(i, varied ? colour.Lightened((i * 37 % 100) / 700f) : colour);
        }
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = multi,
            MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 1 },
        });
    }

    private void BuildSawmill()
    {
        Color tin = new(0.42f, 0.40f, 0.38f), rust = new(0.40f, 0.20f, 0.12f), wood = new(0.42f, 0.30f, 0.18f), cream = new(0.62f, 0.57f, 0.45f);

        // Drive-through saw shed: posts and a roof, open at both ends.
        foreach (float x in new[] { -6f, 6f })
        {
            Box(new Vector3(-17 + x, 2.5f, -2), new Vector3(0.5f, 5, 24), tin);
        }
        Box(new Vector3(-17, 5.3f, -2), new Vector3(14, 0.6f, 26), rust);

        Box(new Vector3(20, 2.2f, 14), new Vector3(9, 4.4f, 6), cream);          // office
        Box(new Vector3(20, 4.6f, 14), new Vector3(10, 0.4f, 7), rust);
        Box(new Vector3(17, 3.5f, -18), new Vector3(8, 7, 8), rust);             // sawdust hopper
        Cylinder(new Vector3(26, 9, -10), 1.3f, 18, tin, Vector3.Zero);           // chimney
        Box(new Vector3(8, 0.9f, 24), new Vector3(10, 1.8f, 2.4f), wood);        // stacked planks
        Box(new Vector3(-6, 0.9f, 25), new Vector3(2.4f, 1.8f, 7), wood);

        LogPile(new Vector3(9, 0, -9), 0.3f);
        LogPile(new Vector3(13, 0, 3), 1.2f);
        LogPile(new Vector3(-26, 0, 17), -0.5f);
    }

    private void LogPile(Vector3 at, float yaw)
    {
        const float r = 0.75f;
        for (int row = 0; row < 3; row++)
        for (int i = 0; i < 4 - row; i++)
        {
            Vector3 offset = new Vector3((i - (3 - row) / 2f) * r * 2, r + row * r * 1.73f, 0).Rotated(Vector3.Up, yaw);
            Cylinder(at + offset, r, 9, new Color(0.33f, 0.22f, 0.13f).Lightened(_rng.Randf() * 0.12f), new Vector3(Mathf.Pi / 2, yaw, 0));
        }
    }

    private void Box(Vector3 local, Vector3 size, Color colour) =>
        Solid(local, Vector3.Zero, new BoxMesh { Size = size }, new BoxShape3D { Size = size }, colour);

    private void Cylinder(Vector3 local, float radius, float height, Color colour, Vector3 rotation) =>
        Solid(local, rotation, new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = height, RadialSegments = 12 },
            new CylinderShape3D { Radius = radius, Height = height }, colour);

    private void Solid(Vector3 local, Vector3 rotation, Mesh mesh, Shape3D shape, Color colour)
    {
        Vector3 position = _valley.OnGround(Valley.MillCentre) + local;
        AddChild(new MeshInstance3D { Mesh = mesh, Position = position, Rotation = rotation, MaterialOverride = new StandardMaterial3D { AlbedoColor = colour, Roughness = 0.9f } });
        _solid.AddChild(new CollisionShape3D { Shape = shape, Position = position, Rotation = rotation });
    }
}
