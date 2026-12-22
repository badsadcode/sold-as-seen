using System;
using System.Collections.Generic;
using Godot;

namespace SoldAsSeen.World;

/// <summary>
/// The valley's drivable routes: a paved loop and a muddy shortcut through the sawmill.
/// Used three ways: to flatten and paint terrain, and as the AI's navigation graph.
/// Points are 2D (x, z); heights belong to <see cref="Valley"/>.
/// </summary>
public sealed class RoadNetwork
{
    private const float Spacing = 4f;

    private static readonly Vector2[] LoopControl =
    {
        new(-150, -20), new(-130, -110), new(-50, -150), new(50, -140), new(130, -100),
        new(160, -10), new(130, 90), new(50, 140), new(-50, 130), new(-130, 80),
    };

    private static readonly Vector2[] ShortcutControl =
    {
        new(-150, -20), new(-85, 12), new(-5, 2), new(55, -38), new(72, -75), new(88, -126),
    };

    public Vector2[] Loop { get; }
    public Vector2[] Shortcut { get; }

    /// <summary>All graph nodes: loop first, then shortcut.</summary>
    public Vector2[] Nodes { get; }
    private readonly List<int>[] _links;

    public RoadNetwork()
    {
        Loop = Resample(LoopControl, closed: true);
        Vector2[] shortcut = Resample(ShortcutControl, closed: false);
        // Snap both ends onto the loop so terrain and navigation actually join up.
        shortcut[0] = Loop[Nearest(Loop, shortcut[0])];
        shortcut[^1] = Loop[Nearest(Loop, shortcut[^1])];
        Shortcut = shortcut;

        Nodes = new Vector2[Loop.Length + Shortcut.Length];
        Loop.CopyTo(Nodes, 0);
        Shortcut.CopyTo(Nodes, Loop.Length);

        _links = new List<int>[Nodes.Length];
        for (int i = 0; i < _links.Length; i++) _links[i] = new List<int>(3);
        for (int i = 0; i < Loop.Length; i++) Link(i, (i + 1) % Loop.Length);
        for (int i = 1; i < Shortcut.Length; i++) Link(Loop.Length + i - 1, Loop.Length + i);
        Link(Loop.Length, Nearest(Loop, Shortcut[0]));
        Link(Nodes.Length - 1, Nearest(Loop, Shortcut[^1]));
    }

    public int NearestNode(Vector2 p) => Nearest(Nodes, p);

    /// <summary>Closest place to stand on any road, and the direction the road runs there.</summary>
    public (Vector2 At, Vector2 Along) NearestSpot(Vector2 p)
    {
        int node = Nearest(Nodes, p);
        return (Nodes[node], (Nodes[_links[node][0]] - Nodes[node]).Normalized());
    }

    /// <summary>Shortest route between two nodes, inclusive (Dijkstra).</summary>
    public List<int> Route(int from, int to)
    {
        var cost = new float[Nodes.Length];
        var previous = new int[Nodes.Length];
        Array.Fill(cost, float.PositiveInfinity);
        Array.Fill(previous, -1);
        var open = new PriorityQueue<int, float>();
        cost[from] = 0;
        open.Enqueue(from, 0);
        while (open.TryDequeue(out int node, out float queuedCost))
        {
            if (node == to) break;
            if (queuedCost > cost[node]) continue;
            foreach (int next in _links[node])
            {
                float c = cost[node] + Nodes[node].DistanceTo(Nodes[next]);
                if (c >= cost[next]) continue;
                cost[next] = c;
                previous[next] = node;
                open.Enqueue(next, c);
            }
        }

        var route = new List<int>();
        for (int n = to; n != -1; n = previous[n]) route.Add(n);
        route.Reverse();
        return route;
    }

    /// <summary>Distance from a point to a polyline, and the fractional point index of the closest spot.</summary>
    public static (float Distance, float Index) Closest(Vector2[] line, bool closed, Vector2 p)
    {
        float best = float.MaxValue, bestIndex = 0;
        int segments = closed ? line.Length : line.Length - 1;
        for (int i = 0; i < segments; i++)
        {
            Vector2 a = line[i], ab = line[(i + 1) % line.Length] - a;
            float t = Math.Clamp((p - a).Dot(ab) / Math.Max(ab.LengthSquared(), 1e-6f), 0, 1);
            float d = (a + ab * t).DistanceSquaredTo(p);
            if (d < best) { best = d; bestIndex = i + t; }
        }
        return (MathF.Sqrt(best), bestIndex);
    }

    private void Link(int a, int b) { _links[a].Add(b); _links[b].Add(a); }

    private static int Nearest(Vector2[] points, Vector2 p)
    {
        int best = 0;
        for (int i = 1; i < points.Length; i++)
            if (points[i].DistanceSquaredTo(p) < points[best].DistanceSquaredTo(p)) best = i;
        return best;
    }

    private static Vector2[] Resample(Vector2[] control, bool closed)
    {
        int n = control.Length;
        Vector2 At(int i) => closed ? control[(i % n + n) % n] : control[Math.Clamp(i, 0, n - 1)];
        var result = new List<Vector2> { control[0] };
        float carried = 0;
        Vector2 last = control[0];
        for (int i = 0; i < (closed ? n : n - 1); i++)
        {
            for (int s = 1; s <= 200; s++)
            {
                Vector2 p = At(i).CubicInterpolate(At(i + 1), At(i - 1), At(i + 2), s / 200f);
                carried += p.DistanceTo(last);
                last = p;
                if (carried >= Spacing) { result.Add(p); carried = 0; }
            }
        }
        if (!closed) result.Add(control[^1]);
        return result.ToArray();
    }
}
