// (not in pbrt-v4) ribbon.cs
//
// The curved ribbons of Reshetov, "Ray/Ribbon Intersections" (Proc. ACM Comput. Graph. Interact. Tech. 5(3), 2022). A ribbon is the area of a ruled surface
// S(u, s) = B(u) + s g(u) / |g(u)|, |s| <= w(u), around the centerline B(u), a quadratic Bezier curve; the generator g(u) is interpolated linearly between two
// bitangents (plus the terms of equation (9) that make the connections of the segments smooth). The ray intersection solves a cubic equation (the robust solver
// of Appendix A, cubicsolver.cs) and finds the parameters v and t by the intersection with the encapsulating prism of Appendix B (Figure 18).
// A sequence of points defines a quadratic B-spline; each of its segments is one shape, as the triangles of a mesh are.

using System;
using System.Collections.Generic;

namespace pbrt
{
    // What a shape needs of a segment of a ribbon: the parameters u along the ribbon and v in [-1, 1] across its width
    public interface IRibbonSegment
    {
        int Index { get; }
        int Count { get; }
        Vector3<double> Position(double u, double v);
        void Derivatives(double u, double v, out Vector3<double> dpdu, out Vector3<double> dpdv);
        void Bounds(out Vector3<double> low, out Vector3<double> high);
        bool Intersect(Vector3<double> origin, Vector3<double> direction, double tmin, double tmax, double epsilon, out double t, out double hitU, out double hitV);
    }

    // One segment of a ribbon in object space (ribbon3: a quadratic directrix and a linear generator, a cubic equation)
    public sealed unsafe class RibbonSegment : IRibbonSegment
    {
        // The centerline (a quadratic Bezier curve)
        public Vector3<double> b0, b1, b2;
        // The bitangents of the generator at the ends: |bitangent0| = 1 and |bitangent1| = alpha
        public Vector3<double> bitangent0, bitangent1;
        // The terms of equation (9) for the smooth connection
        public double beta, gamma;
        // The quadratic Bezier coefficients of the half width
        public double width0, width1, width2;
        // The range of the parameter along the whole ribbon of the segment (for the texture coordinates), and the number of segments
        public int index, count;

        public int Index
        {
            get { return index; }
        }

        public int Count
        {
            get { return count; }
        }

        public Vector3<double> Center(double u)
        {
            double a = (1 - u) * (1 - u), b = 2 * u * (1 - u), c = u * u;
            return a * b0 + b * b1 + c * b2;
        }

        public Vector3<double> Velocity(double u)
        {
            return 2 * (1 - u) * (b1 - b0) + 2 * u * (b2 - b1);
        }

        public double Width(double u)
        {
            return (1 - u) * (1 - u) * width0 + 2 * u * (1 - u) * width1 + u * u * width2;
        }

        public double WidthDerivative(double u)
        {
            return 2 * (1 - u) * (width1 - width0) + 2 * u * (width2 - width1);
        }

        // The generator g(u) (not normalized): the interpolated bitangents and the correction e(u) of equation (9)
        public Vector3<double> Generator(double u)
        {
            Vector3<double> c1 = 2 * (b1 - b0), c2 = b0 - 2 * b1 + b2;
            Vector3<double> e = (beta * c2 + gamma * (c1 + u * c2)) * (u * (1 - u));
            return bitangent0 * (1 - u) + bitangent1 * u + e;
        }

        public Vector3<double> GeneratorDerivative(double u)
        {
            Vector3<double> c1 = 2 * (b1 - b0), c2 = b0 - 2 * b1 + b2;
            Vector3<double> m = beta * c2 + gamma * (c1 + u * c2);
            return bitangent1 - bitangent0 + gamma * c2 * (u * (1 - u)) + m * (1 - 2 * u);
        }

        // The point of the ribbon at (u, v), v in [-1, 1] across the width
        public Vector3<double> Position(double u, double v)
        {
            Vector3<double> g = Generator(u);
            double length = Length(g);
            Vector3<double> direction = length > 0 ? g / length : new Vector3<double>(0, 0, 0);
            return Center(u) + direction * (v * Width(u));
        }

        // The derivatives of the position with respect to u and v
        public void Derivatives(double u, double v, out Vector3<double> dpdu, out Vector3<double> dpdv)
        {
            Vector3<double> g = Generator(u);
            double length = Length(g);
            Vector3<double> direction = length > 0 ? g / length : new Vector3<double>(0, 0, 0);
            Vector3<double> gPrime = GeneratorDerivative(u);
            Vector3<double> directionPrime = length > 0 ? (gPrime - Dot(gPrime, direction) * direction) / length : new Vector3<double>(0, 0, 0);
            double w = Width(u);
            dpdu = Velocity(u) + v * (WidthDerivative(u) * direction + w * directionPrime);
            dpdv = w * direction;
        }

        // The bounds of the ribbon: those of the control points of the centerline, grown by the largest half width
        public void Bounds(out Vector3<double> low, out Vector3<double> high)
        {
            low = new Vector3<double>(std.min(b0.x, std.min(b1.x, b2.x)), std.min(b0.y, std.min(b1.y, b2.y)), std.min(b0.z, std.min(b1.z, b2.z)));
            high = new Vector3<double>(std.max(b0.x, std.max(b1.x, b2.x)), std.max(b0.y, std.max(b1.y, b2.y)), std.max(b0.z, std.max(b1.z, b2.z)));
            double widest = std.max(std.abs(width0), std.max(std.abs(width1), std.abs(width2)));
            low = low - new Vector3<double>(widest, widest, widest);
            high = high + new Vector3<double>(widest, widest, widest);
        }

        // The intersection of the ray (origin, direction of unit length) with the ribbon, the closest in (tmin, tmax); Appendix B of the paper
        public bool Intersect(Vector3<double> origin, Vector3<double> direction, double tmin, double tmax, double epsilon, out double t, out double hitU, out double hitV)
        {
            t = tmax;
            hitU = 0;
            hitV = 0;
            Vector3<double> c0 = b0 - origin;
            Vector3<double> c1 = 2 * (b1 - b0);
            Vector3<double> c2 = b0 - 2 * b1 + b2;

            // The scalar triple products of equation (1), (D(u) - O) . (g(u) x d) = 0, with D(u) = C0 + C1 u + C2 u^2 and g(u) = b0 + (b1 - b0) u + e(u)
            Vector3<double> g0 = Cross(bitangent0, direction);
            Vector3<double> g1 = Cross(bitangent1 - bitangent0, direction);
            double t01 = Dot(c0, Cross(c1, direction));
            double t02 = Dot(c0, Cross(c2, direction));
            double t12 = Dot(c1, Cross(c2, direction));
            double q0 = Dot(c0, g0);
            double q1 = Dot(c1, g0) + Dot(c0, g1) + beta * t02 + gamma * t01;
            double q2 = Dot(c2, g0) + Dot(c1, g1) + beta * (t12 - t02) + gamma * (t02 - t01);
            double q3 = Dot(c2, g1) - beta * t12 - gamma * t02;

            double* roots = stackalloc double[3];
            int count = SolveCubic(q3, q2, q1, q0, roots);
            bool found = false;
            for (int i = 0; i < count; ++i)
            {
                double u = roots[i];
                if (u < -1e-7 || u > 1 + 1e-7)
                {
                    continue;
                }
                u = std.max(0, std.min(1, u));
                double w = Width(u);
                Vector3<double> generator = Generator(u);
                double generatorLength = Length(generator);
                Vector3<double> velocity = Velocity(u);
                Vector3<double> center = c0 + c1 * u + c2 * (u * u);
                if (!(generatorLength > 0))
                {
                    continue;
                }
                Vector3<double> bn = generator / generatorLength;
                Vector3<double> sn = Cross(velocity, bn);
                double snLength = Length(sn);
                if (!(snLength > 0))
                {
                    continue;
                }
                sn = sn / snLength;
                // The ray intersects the ribbon only if it intersects one top and one bottom face of the prism around it (Figure 18)
                double ws = Dot(bn, direction) > 0 ? -1 : 1;
                Vector3<double> pn = (Dot(sn, direction) > 0 ? -1 : 1) * sn + ws * bn;
                Vector3<double> a = center + w * bn;
                Vector3<double> b = center - w * bn;
                double den = Dot(pn, direction);
                if (den == 0)
                {
                    continue;
                }
                double num = Dot(pn, center);
                double tn = (num - ws * w) / den;
                double tp = (num + ws * w) / den;
                double dn = Dot(tn * direction - b, sn);
                double dp = Dot(tp * direction - a, sn);
                if ((dn > 0) == (dp > 0))
                {
                    continue;
                }
                double vi = dn / (dn - dp);
                double ti = tn + (tp - tn) * vi;
                if (tmin < ti && ti < t)
                {
                    hitU = u;
                    hitV = 2 * vi - 1;
                    t = ti - epsilon / 2;
                    found = true;
                }
            }
            return found;
        }
    }

    // The segments of the ribbon through a sequence of points: the quadratic B-spline of the points, with the bitangents from the normals
    public static class RibbonBuilder
    {
        // points: at least three; normals: the surface normal at each point, or null (the normal of the plane of the curve); widths: the half width at each point
        public static List<RibbonSegment> Build(Vector3<double>[] points, Vector3<double>[] normals, double[] widths)
        {
            List<RibbonSegment> segments = new List<RibbonSegment>();
            int count = points.Length - 2;
            if (count < 1)
            {
                return segments;
            }
            // The tangent and the desired normal at the joints (the ends of the segments): joint 0 is the first point, joint count the last, and the others the
            // middles of the points j and j + 1
            Vector3<double>[] planeNormals = PlaneNormals(points, count);
            Vector3<double>[] jointBitangent = new Vector3<double>[count + 1];
            for (int j = 0; j <= count; ++j)
            {
                Vector3<double> tangent = j == 0 ? points[1] - points[0] : j == count ? points[points.Length - 1] - points[points.Length - 2] : points[j + 1] - points[j];
                Vector3<double> normal;
                if (normals != null)
                {
                    normal = j == 0 ? normals[0] : j == count ? normals[points.Length - 1] : (normals[j] + normals[j + 1]) * 0.5;
                }
                else
                {
                    normal = planeNormals[j];
                }
                Vector3<double> bitangent = Cross(tangent, normal);
                jointBitangent[j] = LengthSquared(bitangent) > 0 ? SafeNormalize(bitangent) : OrthogonalTo(tangent);
            }
            for (int i = 0; i < count; ++i)
            {
                RibbonSegment segment = new RibbonSegment();
                segment.index = i;
                segment.count = count;
                Vector3<double> start = i == 0 ? points[0] : (points[i] + points[i + 1]) * 0.5;
                Vector3<double> end = i == count - 1 ? points[points.Length - 1] : (points[i + 1] + points[i + 2]) * 0.5;
                segment.b0 = start;
                segment.b1 = points[i + 1];
                segment.b2 = end;
                double startWidth = i == 0 ? widths[0] : (widths[i] + widths[i + 1]) * 0.5;
                double endWidth = i == count - 1 ? widths[points.Length - 1] : (widths[i + 1] + widths[i + 2]) * 0.5;
                segment.width0 = startWidth;
                segment.width1 = widths[i + 1];
                segment.width2 = endWidth;
                segments.Add(segment);
            }
            // The bitangents and the connections
            for (int i = 0; i < count; ++i)
            {
                RibbonSegment segment = segments[i];
                Vector3<double> start = i == 0 ? jointBitangent[0] : SafeNormalize(segments[i - 1].bitangent1);
                Vector3<double> end = jointBitangent[i + 1];
                if (Dot(start, end) < 0)
                {
                    end = -end;
                }
                segment.bitangent0 = start;
                segment.bitangent1 = end;
                segment.beta = 0;
                segment.gamma = 0;
                if (i > 0)
                {
                    Connect(segments[i - 1], segment);
                }
            }
            return segments;
        }

        // The normal of the plane of the curve at every joint: the average of the normals of the planes of the triples of points around it, with the same side
        // for all; where the curve is straight the normal of the neighbor is used
        private static Vector3<double>[] PlaneNormals(Vector3<double>[] points, int count)
        {
            Vector3<double>[] triples = new Vector3<double>[count];
            bool[] valid = new bool[count];
            for (int i = 0; i < count; ++i)
            {
                Vector3<double> normal = Cross(points[i + 1] - points[i], points[i + 2] - points[i + 1]);
                valid[i] = LengthSquared(normal) > 1e-24 * LengthSquared(points[i + 1] - points[i]) * LengthSquared(points[i + 2] - points[i + 1]);
                triples[i] = valid[i] ? SafeNormalize(normal) : new Vector3<double>(0, 0, 0);
            }
            for (int i = 1; i < count; ++i)
            {
                if (valid[i] && Dot(triples[i], triples[i - 1]) < 0)
                {
                    triples[i] = -triples[i];
                }
                else if (!valid[i] && valid[i - 1])
                {
                    triples[i] = triples[i - 1];
                    valid[i] = true;
                }
            }
            for (int i = count - 2; i >= 0; --i)
            {
                if (!valid[i] && valid[i + 1])
                {
                    triples[i] = triples[i + 1];
                    valid[i] = true;
                }
            }
            Vector3<double>[] result = new Vector3<double>[count + 1];
            for (int j = 0; j <= count; ++j)
            {
                Vector3<double> sum = new Vector3<double>(0, 0, 0);
                if (j > 0)
                {
                    sum = sum + triples[j - 1];
                }
                if (j < count)
                {
                    sum = sum + triples[j];
                }
                if (LengthSquared(sum) > 0)
                {
                    result[j] = SafeNormalize(sum);
                }
                else
                {
                    Vector3<double> tangent = j == 0 ? points[1] - points[0] : points[std.min(j + 1, points.Length - 1)] - points[j];
                    result[j] = OrthogonalTo(tangent);
                }
            }
            return result;
        }

        public static Vector3<double> OrthogonalTo(Vector3<double> direction)
        {
            Vector3<double> axis = std.abs(direction.x) < std.abs(direction.y) && std.abs(direction.x) < std.abs(direction.z) ? new Vector3<double>(1, 0, 0) :
                             std.abs(direction.y) < std.abs(direction.z) ? new Vector3<double>(0, 1, 0) : new Vector3<double>(0, 0, 1);
            Vector3<double> result = Cross(direction, axis);
            return LengthSquared(result) > 0 ? SafeNormalize(result) : new Vector3<double>(1, 0, 0);
        }

        // Section 4.1: the terms beta, gamma (and the length alpha of the last bitangent) of the segment next that make the surface normals of both segments the
        // same along the joint. The normal at (u, v) is parallel to X + v w Y with X = B' x b and Y = g' x g / |g|^2; the tangent B' is the same on both sides of
        // a joint of the quadratic B-spline and so is g (up to its length), so the normals agree for every v when Y is the same on both sides: with
        // g(u0) = alpha_p b before and b after, the component of g' that is perpendicular to b of the next segment is that of the previous one divided by alpha_p.
        // That is two equations for alpha, beta and gamma; alpha is chosen to minimize beta^2 + gamma^2.
        public static void Connect(RibbonSegment previous, RibbonSegment next)
        {
            Vector3<double> b = next.bitangent0;
            Vector3<double> c1 = 2 * (previous.b1 - previous.b0), c2 = previous.b0 - 2 * previous.b1 + previous.b2;
            double previousAlpha = Length(previous.bitangent1);
            // g'(1) of the previous segment
            Vector3<double> previousGenerator = previous.bitangent1 - previous.bitangent0 - (previous.beta * c2 + previous.gamma * (c1 + c2));
            Vector3<double> nc1 = 2 * (next.b1 - next.b0), nc2 = next.b0 - 2 * next.b1 + next.b2;
            Vector3<double> unitEnd = SafeNormalize(next.bitangent1);
            // A basis of the plane perpendicular to b
            Vector3<double> e1 = OrthogonalTo(b);
            Vector3<double> e2 = SafeNormalize(Cross(b, e1));
            double m11 = Dot(e1, nc2), m12 = Dot(e1, nc1);
            double m21 = Dot(e2, nc2), m22 = Dot(e2, nc1);
            double determinant = m11 * m22 - m12 * m21;
            if (!(previousAlpha > 0) || std.abs(determinant) < 1e-12 * std.max(1e-300, std.abs(m11 * m22) + std.abs(m12 * m21)))
            {
                next.bitangent1 = unitEnd;
                return;
            }
            Vector3<double> target = previousGenerator / previousAlpha;
            double r1 = Dot(e1, target), r2 = Dot(e2, target);
            double s1 = Dot(e1, unitEnd), s2 = Dot(e2, unitEnd);
            // [beta, gamma] = M^-1 (r - alpha s) = p + alpha q
            double p0 = (m22 * r1 - m12 * r2) / determinant, p1 = (-m21 * r1 + m11 * r2) / determinant;
            double q0 = -(m22 * s1 - m12 * s2) / determinant, q1 = -(-m21 * s1 + m11 * s2) / determinant;
            double denominator = q0 * q0 + q1 * q1;
            double alpha = denominator > 0 ? -(p0 * q0 + p1 * q1) / denominator : 1;
            if (!(alpha > 1e-3) || double.IsNaN(alpha) || double.IsInfinity(alpha))
            {
                // the bitangent must keep its direction: take the smallest positive length that is allowed
                alpha = 1;
            }
            next.beta = p0 + alpha * q0;
            next.gamma = p1 + alpha * q1;
            next.bitangent1 = unitEnd * alpha;
            if (double.IsNaN(next.beta) || double.IsNaN(next.gamma) || double.IsInfinity(next.beta) || double.IsInfinity(next.gamma))
            {
                next.beta = 0;
                next.gamma = 0;
                next.bitangent1 = unitEnd;
            }
        }
    }
}
