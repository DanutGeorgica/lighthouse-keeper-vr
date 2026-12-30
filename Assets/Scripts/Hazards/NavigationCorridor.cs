
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A stretch of water a boat will sail through: a polyline of points
/// (horizontal only) with a half-width. Used by PassageCoordinator to
/// tell whether a hazard blocks it.
/// </summary>
public class NavigationCorridor
{
    public readonly string Name;

    public readonly BoatRoute Route;

    private readonly List<Vector2> points = new List<Vector2>();

    public IReadOnlyList<Vector2> Points => points;

    public NavigationCorridor(string name, BoatRoute route)
    {
        Name = name;
        Route = route;
    }

    public void Add(Vector3 worldPoint)
    {
        Vector2 point = Flatten(worldPoint);

        if (points.Count == 0 || (points[points.Count - 1] - point).sqrMagnitude > 0.01f)
            points.Add(point);
    }

    public void AddRoute(BoatRoute route)
    {
        if (route == null)
            return;

        foreach (Transform waypoint in route.GetWaypoints())
        {
            if (waypoint != null)
                Add(waypoint.position);
        }
    }

    /// <summary>Horizontal distance from a point to the corridor's centre line.</summary>
    public float DistanceTo(Vector3 worldPoint)
    {
        Vector2 p = Flatten(worldPoint);

        if (points.Count == 0)
            return float.PositiveInfinity;

        if (points.Count == 1)
            return Vector2.Distance(p, points[0]);

        float best = float.PositiveInfinity;

        for (int i = 0; i < points.Count - 1; i++)
            best = Mathf.Min(best, DistanceToSegment(p, points[i], points[i + 1]));

        return best;
    }

    /// <summary>True if a hazard of the given radius at this point overlaps the corridor.</summary>
    public bool Contains(Vector3 worldPoint, float hazardRadius, float halfWidth)
    {
        return DistanceTo(worldPoint) <= halfWidth + hazardRadius;
    }

    public static Vector2 Flatten(Vector3 worldPoint)
    {
        return new Vector2(worldPoint.x, worldPoint.z);
    }

    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lengthSq = ab.sqrMagnitude;

        if (lengthSq < 0.0001f)
            return Vector2.Distance(p, a);

        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lengthSq);

        return Vector2.Distance(p, a + ab * t);
    }
}
