using Godot;

namespace SoldAsSeen.World;

/// <summary>
/// The one place that casts rays. Godot hands back native objects for every query; disposing
/// them here keeps garbage down and avoids a crash at exit when thousands await collection.
/// </summary>
public static class Ray
{
    public readonly record struct Hit(Vector3 Position, Vector3 Normal, GodotObject? Collider);

    public static Hit? Cast(Node3D context, Vector3 from, Vector3 to, params Rid[] ignore)
    {
        var exclude = new Godot.Collections.Array<Rid>(ignore);
        using var query = PhysicsRayQueryParameters3D.Create(from, to);
        query.Exclude = exclude;
        using var result = context.GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (result.Count == 0) return null;
        return new Hit((Vector3)result["position"], (Vector3)result["normal"], result["collider"].AsGodotObject());
    }
}
