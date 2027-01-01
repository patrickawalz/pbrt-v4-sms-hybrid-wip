// (not in pbrt-v4) hairtessellator.cs
//
// Strands as triangles: where each cubic curve of a strand is cut, and the tubes or ribbons of triangles through the cuts.
//
// The cuts are adaptive as those of LuxCoreRender's strands are (by the bend of the curve and the change of its thickness,
// with no part for the camera), with the three things that its test lets through seen to: a part is judged at its quarters
// and not at its middle alone (a part that bends one way and then the other can have its middle on the chord), the error
// is in radii of the strand both for the distance from the chord and for the thickness (one number, one meaning), and a
// part whose ends differ in direction by more than the angle is always cut. A part of the curve from t0 to t1 is cut in
// two halves, up to maxDepth times, while
//
//   the tangents at its ends are more than `angle` apart, or
//   the curve at one of its quarters is farther from the chord than `error` radii, or
//   the radius at one of its quarters is more than `error` radii from the radius in a line between the ends.

using System;
using System.Collections.Generic;

namespace pbrt
{
    // HairTessellator Definition
    public static class HairTessellator
    {
        // HairTessellator Public Methods

        // The parameters at which the cubic curve of the Bezier values p (and radii r) is cut, from 0 to 1, in rising order
        public static List<double> Adaptive(Vector3<double>[] p, double[] r, double angle, double error, int maxDepth)
        {
            List<double> cuts = new List<double>();
            cuts.Add(0);
            Cut(p, r, std.cos(angle * Math.PI / 180), error, maxDepth, 0, 1, cuts);
            cuts.Add(1);
            return cuts;
        }

        public static List<double> Uniform(int steps)
        {
            List<double> cuts = new List<double>();
            for (int i = 0; i <= steps; ++i)
            {
                cuts.Add((double)i / steps);
            }
            return cuts;
        }

        public static Vector3<double> Point(Vector3<double>[] p, double t)
        {
            double s = 1 - t;
            return p[0] * (s * s * s) + p[1] * (3 * t * s * s) + p[2] * (3 * t * t * s) + p[3] * (t * t * t);
        }

        public static Vector3<double> Tangent(Vector3<double>[] p, double t)
        {
            double s = 1 - t;
            return (p[1] - p[0]) * (3 * s * s) + (p[2] - p[1]) * (6 * t * s) + (p[3] - p[2]) * (3 * t * t);
        }

        public static double Value(double[] g, double t)
        {
            double s = 1 - t;
            return g[0] * (s * s * s) + g[1] * (3 * t * s * s) + g[2] * (3 * t * t * s) + g[3] * (t * t * t);
        }

        // The rings of a strand as triangles, added to the mesh: at each ring (center, tangent, radius, v: its place along the
        // strand in [0, 1]) `sides` points around the centerline for a tube (2 for a ribbon: across the centerline, along the
        // first direction of the frame), in a frame that is carried along the strand without twist. The normals are away from
        // the centerline (of a ribbon: across it and its width); uv: around (or across) and along the strand.
        public static void AddStrand(List<Vector3<double>> centers, List<Vector3<double>> tangents, List<double> radii, List<double> along, int sides, List<Float> positions,
                                     List<Float> normals, List<Float> uvs, List<int> indices)
        {
            bool ribbon = sides == 2;
            int perRing = ribbon ? 2 : sides + 1;
            int first = positions.Count / 3;
            Vector3<double> across = default;
            for (int ring = 0; ring < centers.Count; ++ring)
            {
                Vector3<double> tangent = LengthSquared(tangents[ring]) > 0 ? SafeNormalize(tangents[ring]) : new Vector3<double>(0, 0, 1);
                // (the direction across of the ring before, less its part along this tangent)
                across = ring == 0 ? SafeNormalize(RibbonBuilder.OrthogonalTo(tangent)) : across - tangent * Dot(across, tangent);
                across = LengthSquared(across) > 1e-24 ? SafeNormalize(across) : SafeNormalize(RibbonBuilder.OrthogonalTo(tangent));
                Vector3<double> other = Cross(tangent, across);
                for (int k = 0; k < perRing; ++k)
                {
                    Vector3<double> offset, normal;
                    double u;
                    if (ribbon)
                    {
                        offset = across * (k == 0 ? -radii[ring] : radii[ring]);
                        normal = other;
                        u = k;
                    }
                    else
                    {
                        double turn = 2 * Math.PI * k / sides;
                        normal = across * std.cos(turn) + other * std.sin(turn);
                        offset = normal * radii[ring];
                        u = (double)k / sides;
                    }
                    Vector3<double> position = centers[ring] + offset;
                    positions.Add((Float)position.x);
                    positions.Add((Float)position.y);
                    positions.Add((Float)position.z);
                    normals.Add((Float)normal.x);
                    normals.Add((Float)normal.y);
                    normals.Add((Float)normal.z);
                    uvs.Add((Float)u);
                    uvs.Add((Float)along[ring]);
                }
            }
            for (int ring = 0; ring + 1 < centers.Count; ++ring)
            {
                for (int k = 0; k + 1 < perRing; ++k)
                {
                    int a = first + ring * perRing + k, b = a + 1, c = a + perRing, d = c + 1;
                    indices.Add(a);
                    indices.Add(b);
                    indices.Add(d);
                    indices.Add(a);
                    indices.Add(d);
                    indices.Add(c);
                }
            }
        }

        // HairTessellator Private Methods
        private static void Cut(Vector3<double>[] p, double[] r, double cosine, double error, int depth, double t0, double t1, List<double> cuts)
        {
            if (depth <= 0)
            {
                return;
            }
            Vector3<double> start = Point(p, t0), end = Point(p, t1), chord = end - start;
            double length = Length(chord);
            double r0 = std.max(0, Value(r, t0)), r1 = std.max(0, Value(r, t1));
            double allowed = error * std.max(0.5 * (r0 + r1), 1e-12);
            Vector3<double> d0 = Tangent(p, t0), d1 = Tangent(p, t1);
            bool cut = LengthSquared(d0) > 0 && LengthSquared(d1) > 0 && Dot(SafeNormalize(d0), SafeNormalize(d1)) < cosine;
            for (int quarter = 1; quarter <= 3 && !cut; ++quarter)
            {
                double fraction = 0.25 * quarter, t = t0 + (t1 - t0) * fraction;
                Vector3<double> from = Point(p, t) - start;
                double distance = length > 0 ? Length(Cross(chord, from)) / length : Length(from);
                cut = distance > allowed || std.abs(Value(r, t) - (r0 + (r1 - r0) * fraction)) > allowed;
            }
            if (!cut)
            {
                return;
            }
            double middle = 0.5 * (t0 + t1);
            Cut(p, r, cosine, error, depth - 1, t0, middle, cuts);
            cuts.Add(middle);
            Cut(p, r, cosine, error, depth - 1, middle, t1, cuts);
        }
    }
}
