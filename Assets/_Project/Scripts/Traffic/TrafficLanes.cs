using UnityEngine;

namespace TiffinRush.Traffic
{
    /// <summary>
    /// Lane geometry for AI traffic on the road graph. Traffic keeps to the LEFT (as in India).
    /// A trip along an edge A→B uses the lane on the left of the travel direction, from just past
    /// junction A to the stop line before junction B. Turns through a junction follow a curve
    /// from the stop line into the next lane. Pure maths, tested in edit mode.
    /// </summary>
    public static class TrafficLanes
    {
        public static Vector3 Dir(Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            d.y = 0f;
            return d.normalized;
        }

        /// <summary>Unit vector to the left of travel direction d (y up).</summary>
        public static Vector3 Left(Vector3 d) => new Vector3(-d.z, 0f, d.x);

        /// <summary>Where a car enters the lane after leaving junction a towards b.</summary>
        public static Vector3 LaneStart(Vector3 a, Vector3 b, float laneOffset, float junctionHalf)
        {
            Vector3 d = Dir(a, b);
            return a + d * junctionHalf + Left(d) * laneOffset;
        }

        /// <summary>The stop line before junction b when travelling from a.</summary>
        public static Vector3 StopLine(Vector3 a, Vector3 b, float laneOffset, float junctionHalf)
        {
            Vector3 d = Dir(a, b);
            return b - d * junctionHalf + Left(d) * laneOffset;
        }

        /// <summary>
        /// Control point for the curve through a junction: where the entry and exit lane lines
        /// cross. For straight on (parallel lines) it is the midpoint.
        /// </summary>
        public static Vector3 TurnControl(Vector3 entry, Vector3 entryDir, Vector3 exit, Vector3 exitDir)
        {
            float cross = entryDir.x * exitDir.z - entryDir.z * exitDir.x;
            if (Mathf.Abs(cross) < 0.05f) return (entry + exit) * 0.5f;
            // entry + entryDir * t = exit + exitDir * u, solved in 2D (x, z)
            Vector3 diff = exit - entry;
            float t = (diff.x * exitDir.z - diff.z * exitDir.x) / cross;
            return entry + entryDir * t;
        }

        public static Vector3 Bezier(Vector3 p0, Vector3 c, Vector3 p1, float t)
        {
            float u = 1f - t;
            return u * u * p0 + 2f * u * t * c + t * t * p1;
        }

        public static Vector3 BezierTangent(Vector3 p0, Vector3 c, Vector3 p1, float t)
        {
            return 2f * (1f - t) * (c - p0) + 2f * t * (p1 - c);
        }

        public static float BezierLength(Vector3 p0, Vector3 c, Vector3 p1, int steps = 12)
        {
            float length = 0f;
            Vector3 prev = p0;
            for (int i = 1; i <= steps; i++)
            {
                Vector3 p = Bezier(p0, c, p1, i / (float)steps);
                length += Vector3.Distance(prev, p);
                prev = p;
            }
            return length;
        }

        /// <summary>Speed that still lets a car stop within 'distance' at the given deceleration.</summary>
        public static float StoppingSpeed(float distance, float deceleration) =>
            distance <= 0f ? 0f : Mathf.Sqrt(2f * deceleration * distance);
    }
}
