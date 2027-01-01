// The native texture coordinates of the shapes that have a parametrization of their own ("uvmapping" "native" of the sdf shape): the
// helpers that those shapes share

using System;

namespace pbrt
{
    // SdfNativeUv Definition
    public static class SdfNativeUv
    {
        // The turn of (x, z) about the y axis as a fraction of a whole turn, from 0 to 1
        public static Float Turn(Float x, Float z)
        {
            return Wrap(std.atan2(z, x) / (2 * Pi));
        }

        // The fraction into [0, 1)
        public static Float Wrap(Float value)
        {
            return value - std.floor(value);
        }

        // The angle about the core of a tube, at the offset from the core along the ring and the height above it, as a fraction of a turn
        public static Float Tube(Float ringOffset, Float height)
        {
            return Wrap(std.atan2(height, ringOffset) / (2 * Pi));
        }

        // The longitude about the y axis (u) and the angle from the +y pole over pi (v) of the direction of p
        public static void Sphere(Vector3f p, out Float u, out Float v)
        {
            u = Turn(p.x, p.z);
            Float length = Length(p);
            v = length > 0 ? std.acos(std.min(std.max(p.y / length, -1), 1)) / Pi : 0;
        }

        // The fraction of the length of the profile (q0, y0) to (q1, y1) to (q2, y2) to (q3, y3) at its point nearest to (q, y): the
        // profile of a solid of revolution from the center of one cap, over the side, to the center of the other
        public static Float Profile(Float q, Float y, Float q0, Float y0, Float q1, Float y1, Float q2, Float y2, Float q3, Float y3)
        {
            Float l0 = std.sqrt((q1 - q0) * (q1 - q0) + (y1 - y0) * (y1 - y0)), l1 = std.sqrt((q2 - q1) * (q2 - q1) + (y2 - y1) * (y2 - y1));
            Float l2 = std.sqrt((q3 - q2) * (q3 - q2) + (y3 - y2) * (y3 - y2));
            Float total = l0 + l1 + l2;
            if (!(total > 0))
            {
                return 0;
            }
            Float best = Float.PositiveInfinity, along = 0;
            Segment(q, y, q0, y0, q1, y1, 0, ref best, ref along);
            Segment(q, y, q1, y1, q2, y2, l0, ref best, ref along);
            Segment(q, y, q2, y2, q3, y3, l0 + l1, ref best, ref along);
            return along / total;
        }

        private static void Segment(Float q, Float y, Float qa, Float ya, Float qb, Float yb, Float start, ref Float best, ref Float along)
        {
            Float ex = qb - qa, ey = yb - ya, length2 = ex * ex + ey * ey;
            if (!(length2 > 0))
            {
                return;
            }
            Float t = std.min(std.max(((q - qa) * ex + (y - ya) * ey) / length2, 0), 1);
            Float dx = q - (qa + ex * t), dy = y - (ya + ey * t), distance = dx * dx + dy * dy;
            if (distance < best)
            {
                best = distance;
                along = start + t * std.sqrt(length2);
            }
        }

        // The u about the axis from a to b (from the direction across that is fixed by the axis the direction is least along) and
        // the fraction along the axis of p, from the back of the cap at a to the front of the cap at b
        public static void Capsule(Vector3f p, Vector3f a, Vector3f b, Float radius, out Float u, out Float v)
        {
            Vector3f axis = b - a;
            Float length = Length(axis);
            Vector3f direction = length > 0 ? axis / length : new Vector3f(0, 1, 0);
            Vector3f helper = std.abs(direction.x) <= std.abs(direction.y) && std.abs(direction.x) <= std.abs(direction.z) ? new Vector3f(1, 0, 0)
                             : (std.abs(direction.y) <= std.abs(direction.z) ? new Vector3f(0, 1, 0) : new Vector3f(0, 0, 1));
            Vector3f across = SafeNormalize(Cross(direction, helper)), around = Cross(direction, across);
            Vector3f r = p - a;
            u = Wrap(std.atan2(Dot(r, around), Dot(r, across)) / (2 * Pi));
            v = std.min(std.max((Dot(r, direction) + radius) / (length + 2 * radius), 0), 1);
        }
    }
}
