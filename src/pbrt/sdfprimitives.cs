// (not in pbrt-v4) sdfprimitives.cs
//
// More primitives of the signed distance fields (sdf.cs), after the list of Inigo Quilez's "distance functions"
// (https://iquilezles.org/articles/distfunctions). All of them are exact distances, inside and outside: most are bodies of
// revolution about y, whose distance is that of their outline in the half plane (the distance from the axis, y), written here
// from the segments and arcs of the outline. The names of the shapes and their parameters follow the article; the solid angle,
// the death star, the capped torus, the link, the box frame, the hexagonal prism and the rhombus follow its formulas, the
// others are worked out from their outlines and faces.

using System;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace pbrt
{

    // SdfOutline Definition
    // The pieces that the outlines are made of, in the half plane (q, y) with q the distance from the axis
    public static class SdfOutline
    {
        // The distance from the point (px, py) to the segment from (ax, ay) to (bx, by)
        public static double Segment(double px, double py, double ax, double ay, double bx, double by)
        {
            double ex = bx - ax, ey = by - ay, wx = px - ax, wy = py - ay;
            double squared = ex * ex + ey * ey;
            double t = squared > 0 ? std.min(std.max((wx * ex + wy * ey) / squared, 0), 1) : 0;
            double dx = wx - ex * t, dy = wy - ey * t;
            return std.sqrt(dx * dx + dy * dy);
        }

        // The signed distance to the box of half sizes (hx, hy) about the origin
        public static double Box(double px, double py, double hx, double hy)
        {
            double dx = std.abs(px) - hx, dy = std.abs(py) - hy;
            double ox = std.max(dx, 0), oy = std.max(dy, 0);
            return std.sqrt(ox * ox + oy * oy) + std.min(std.max(dx, dy), 0);
        }
    }

    // The twelve edges of a box of the given half sizes, as bars of the thickness e
    public sealed class SdfBoxFrame : SdfExactNode
    {
        public SdfBoxFrame(double hx, double hy, double hz, double thickness)
        {
            halfExtent = new Vector3<double>(hx, hy, hz);
            this.thickness = thickness;
        }

        private static double Bar(double x, double y, double z)
        {
            double ox = std.max(x, 0), oy = std.max(y, 0), oz = std.max(z, 0);
            return std.sqrt(ox * ox + oy * oy + oz * oz) + std.min(std.max(x, std.max(y, z)), 0);
        }

        public override bool Bounds(out Vector3<double> lower, out Vector3<double> upper, out bool grows)
        {
            return SdfExtent.Symmetric(halfExtent.x + thickness, halfExtent.y + thickness, halfExtent.z + thickness, out lower, out upper, out grows);
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            SdfScalar ex = px.Abs() - halfExtent.x, ey = py.Abs() - halfExtent.y, ez = pz.Abs() - halfExtent.z;
            SdfScalar qx = (ex + thickness).Abs() - thickness, qy = (ey + thickness).Abs() - thickness, qz = (ez + thickness).Abs() - thickness;
            return BarCompiled(ex, qy, qz).Min(BarCompiled(qx, ey, qz)).Min(BarCompiled(qx, qy, ez)).expression;
        }

        private static SdfScalar BarCompiled(SdfScalar x, SdfScalar y, SdfScalar z)
        {
            SdfScalar ox = x.Max(0), oy = y.Max(0), oz = z.Max(0);
            return (ox * ox + oy * oy + oz * oz).Sqrt() + x.Max(y.Max(z)).Min(0);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            double px = std.abs(p.x) - halfExtent.x, py = std.abs(p.y) - halfExtent.y, pz = std.abs(p.z) - halfExtent.z;
            double qx = std.abs(px + thickness) - thickness, qy = std.abs(py + thickness) - thickness, qz = std.abs(pz + thickness) - thickness;
            return std.min(std.min(Bar(px, qy, qz), Bar(qx, py, qz)), Bar(qx, qy, pz));
        }

        private readonly Vector3<double> halfExtent;
        private readonly double thickness;
    }

    // A part of a torus in the plane z = 0: the arc of the ring within the half angle (degrees) of the y axis, with round ends
    public sealed class SdfCappedTorus : SdfExactNode
    {
        public override bool NativeUv(Vector3<double> p, out double u, out double v)
        {
            u = SdfNativeUv.Wrap(std.atan2(p.x, p.y) / (2 * Math.PI) + 0.5);
            v = SdfNativeUv.Tube(std.sqrt(p.x * p.x + p.y * p.y) - majorRadius, p.z);
            return true;
        }

        public SdfCappedTorus(double halfAngleDegrees, double majorRadius, double minorRadius)
        {
            double angle = halfAngleDegrees * Math.PI / 180;
            sine = std.sin(angle);
            cosine = std.cos(angle);
            this.majorRadius = majorRadius;
            this.minorRadius = minorRadius;
        }

        public override bool Bounds(out Vector3<double> lower, out Vector3<double> upper, out bool grows)
        {
            // The arc reaches down to the height of its ends, and sideways to them unless it passes the widest point of the ring
            double side = (cosine > 0 ? sine : 1) * majorRadius + minorRadius;
            lower = new Vector3<double>(-side, majorRadius * cosine - minorRadius, -minorRadius);
            upper = new Vector3<double>(side, majorRadius + minorRadius, minorRadius);
            grows = true;
            return true;
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            SdfScalar ax = px.Abs();
            SdfScalar k = SdfScalar.Select((cosine * ax).Gt(sine * py), ax * sine + py * cosine, (ax * ax + py * py).Sqrt());
            return ((ax * ax + py * py + pz * pz + majorRadius * majorRadius - 2 * majorRadius * k).Max(0).Sqrt() - minorRadius).expression;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            double x = std.abs(p.x);
            double k = cosine * x > sine * p.y ? x * sine + p.y * cosine : std.sqrt(x * x + p.y * p.y);
            return std.sqrt(std.max(x * x + p.y * p.y + p.z * p.z + majorRadius * majorRadius - 2 * majorRadius * k, 0)) - minorRadius;
        }

        private readonly double sine, cosine, majorRadius, minorRadius;
    }

    // A link of a chain in the plane z = 0: two half rings of the radius R joined by straight parts of the half length le
    public sealed class SdfLink : SdfExactNode
    {
        public override bool NativeUv(Vector3<double> p, out double u, out double v)
        {
            // The fraction of the loop of the core (the two half circles about the ends of the straight part, and the two straight sides)
            double loop = 2 * Math.PI * majorRadius + 4 * halfLength, along;
            if (p.y > halfLength)
            {
                along = majorRadius * std.atan2(p.y - halfLength, p.x);
            }
            else if (p.y < -halfLength)
            {
                along = Math.PI * majorRadius + 2 * halfLength + majorRadius * (std.atan2(p.y + halfLength, p.x) + Math.PI);
            }
            else if (p.x < 0)
            {
                along = Math.PI * majorRadius + (halfLength - p.y);
            }
            else
            {
                along = 2 * Math.PI * majorRadius + 2 * halfLength + (p.y + halfLength);
            }
            u = SdfNativeUv.Wrap(along / loop);
            double stretched = std.max(std.abs(p.y) - halfLength, 0);
            v = SdfNativeUv.Tube(std.sqrt(p.x * p.x + stretched * stretched) - majorRadius, p.z);
            return true;
        }

        public SdfLink(double halfLength, double majorRadius, double minorRadius)
        {
            this.halfLength = halfLength;
            this.majorRadius = majorRadius;
            this.minorRadius = minorRadius;
        }

        public override Vector3<double> AnalyticGradient(Vector3<double> p, double h)
        {
            double qy = p.y - std.min(std.max(p.y, -halfLength), halfLength);
            double w = std.sqrt(p.x * p.x + qy * qy), ring = w - majorRadius;
            double length = std.sqrt(ring * ring + p.z * p.z);
            double scale = w > 0 ? ring / w : 0;
            return new Vector3<double>(p.x * scale / length, qy * scale / length, p.z / length);
        }

        public override bool Bounds(out Vector3<double> lower, out Vector3<double> upper, out bool grows)
        {
            return SdfExtent.Symmetric(majorRadius + minorRadius, halfLength + majorRadius + minorRadius, minorRadius, out lower, out upper, out grows);
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            SdfScalar v = (py.Abs() - halfLength).Max(0);
            SdfScalar ring = (px * px + v * v).Sqrt() - majorRadius;
            return ((ring * ring + pz * pz).Sqrt() - minorRadius).expression;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            double y = std.max(std.abs(p.y) - halfLength, 0);
            double ring = std.sqrt(p.x * p.x + y * y) - majorRadius;
            return std.sqrt(ring * ring + p.z * p.z) - minorRadius;
        }

        private readonly double halfLength, majorRadius, minorRadius;
    }

    // A prism along z over a regular hexagon whose sides are at the given distance from the axis
    public sealed class SdfHexPrism : SdfExactNode
    {
        public SdfHexPrism(double apothem, double halfHeight)
        {
            this.apothem = apothem;
            this.halfHeight = halfHeight;
        }

        public override bool Bounds(out Vector3<double> lower, out Vector3<double> upper, out bool grows)
        {
            return SdfExtent.Symmetric(apothem * 1.1547005383792517, apothem * 1.1547005383792517, halfHeight, out lower, out upper, out grows);
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            const double kx = -0.8660254037844386, ky = 0.5, kz = 0.5773502691896258;
            SdfScalar ax = px.Abs(), ay = py.Abs(), az = pz.Abs();
            SdfScalar fold = 2 * (kx * ax + ky * ay).Min(0);
            SdfScalar fx = ax - fold * kx, fy = ay - fold * ky;
            SdfScalar cx = fx.Clamp(-kz * apothem, kz * apothem);
            SdfScalar dx = fx - cx, dy = fy - apothem;
            SdfScalar outline = (dx * dx + dy * dy).Sqrt() * dy.SignOrMinusOne();
            SdfScalar cap = az - halfHeight;
            SdfScalar ox = outline.Max(0), oy = cap.Max(0);
            return (outline.Max(cap).Min(0) + (ox * ox + oy * oy).Sqrt()).expression;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            const double kx = -0.8660254037844386, ky = 0.5, kz = 0.5773502691896258;
            double x = std.abs(p.x), y = std.abs(p.y), z = std.abs(p.z);
            double fold = 2 * std.min(kx * x + ky * y, 0);
            x -= fold * kx;
            y -= fold * ky;
            double cx = std.min(std.max(x, -kz * apothem), kz * apothem);
            double dx = x - cx, dy = y - apothem;
            double outline = std.sqrt(dx * dx + dy * dy) * (y - apothem > 0 ? 1 : -1);
            double cap = z - halfHeight;
            double ox = std.max(outline, 0), oy = std.max(cap, 0);
            return std.min(std.max(outline, cap), 0) + std.sqrt(ox * ox + oy * oy);
        }

        private readonly double apothem, halfHeight;
    }

    // A prism along z over an equilateral triangle with a corner up, whose side is twice the given size
    public sealed class SdfTriPrism : SdfExactNode
    {
        public SdfTriPrism(double size, double halfHeight)
        {
            this.size = size;
            this.halfHeight = halfHeight;
        }

        public override bool Bounds(out Vector3<double> lower, out Vector3<double> upper, out bool grows)
        {
            return SdfExtent.Symmetric(size, size * 1.1547005383792517, halfHeight, out lower, out upper, out grows);
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            const double k = 1.7320508075688772;
            SdfScalar x0 = px.Abs() - size, y0 = py + size / k;
            SdfCondition flip = (x0 + k * y0).Gt(0);
            SdfScalar x1 = SdfScalar.Select(flip, (x0 - k * y0) / 2, x0), y1 = SdfScalar.Select(flip, (-k * x0 - y0) / 2, y0);
            SdfScalar x2 = x1 - x1.Max(-2 * size).Min(0);
            SdfScalar outline = -(x2 * x2 + y1 * y1).Sqrt() * y1.SignOrMinusOne();
            SdfScalar cap = pz.Abs() - halfHeight;
            SdfScalar ox = outline.Max(0), oy = cap.Max(0);
            return (outline.Max(cap).Min(0) + (ox * ox + oy * oy).Sqrt()).expression;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            const double k = 1.7320508075688772;
            double x = std.abs(p.x) - size, y = p.y + size / k;
            if (x + k * y > 0)
            {
                double rx = (x - k * y) / 2, ry = (-k * x - y) / 2;
                x = rx;
                y = ry;
            }
            x -= std.min(std.max(x, -2 * size), 0);
            double outline = -std.sqrt(x * x + y * y) * (y > 0 ? 1 : -1);
            double cap = std.abs(p.z) - halfHeight;
            double ox = std.max(outline, 0), oy = std.max(cap, 0);
            return std.min(std.max(outline, cap), 0) + std.sqrt(ox * ox + oy * oy);
        }

        private readonly double size, halfHeight;
    }

    // A cylinder along y of the given radius and half height whose rims are rounded with the given radius
    public sealed class SdfRoundedCylinder : SdfExactNode
    {
        public override bool NativeUv(Vector3<double> p, out double u, out double v)
        {
            u = SdfNativeUv.Turn(p.x, p.z);
            v = SdfNativeUv.Profile(std.sqrt(p.x * p.x + p.z * p.z), p.y, 0, -halfHeight, radius, -halfHeight, radius, halfHeight, 0, halfHeight);
            return true;
        }

        public SdfRoundedCylinder(double radius, double rounding, double halfHeight)
        {
            this.radius = radius;
            this.rounding = rounding;
            this.halfHeight = halfHeight;
        }

        public override Vector3<double> AnalyticGradient(Vector3<double> p, double h)
        {
            double length = std.sqrt(p.x * p.x + p.z * p.z);
            double ex = length - (radius - rounding), ey = std.abs(p.y) - (halfHeight - rounding);
            double ux = length > 0 ? p.x / length : 1, uz = length > 0 ? p.z / length : 0, vy = p.y < 0 ? -1 : 1;
            if (std.max(ex, ey) <= 0)
            {
                return ex > ey ? new Vector3<double>(ux, 0, uz) : new Vector3<double>(0, vy, 0);
            }
            double hx = std.max(ex, 0), hy = std.max(ey, 0), f = std.sqrt(hx * hx + hy * hy);
            return new Vector3<double>(hx * ux / f, hy * vy / f, hx * uz / f);
        }

        public override bool Bounds(out Vector3<double> lower, out Vector3<double> upper, out bool grows)
        {
            return SdfExtent.Symmetric(radius, halfHeight, radius, out lower, out upper, out grows);
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            SdfScalar q = (px * px + pz * pz).Sqrt();
            return (SdfCompiledMath.OutlineBox(q, py, radius - rounding, halfHeight - rounding) - rounding).expression;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            double q = std.sqrt(p.x * p.x + p.z * p.z);
            return SdfOutline.Box(q, p.y, radius - rounding, halfHeight - rounding) - rounding;
        }

        private readonly double radius, rounding, halfHeight;
    }

    // A cone along y cut at both ends: the radius r1 at y = -halfHeight and r2 at y = halfHeight
    public sealed class SdfCappedCone : SdfExactNode
    {
        public override bool NativeUv(Vector3<double> p, out double u, out double v)
        {
            u = SdfNativeUv.Turn(p.x, p.z);
            v = SdfNativeUv.Profile(std.sqrt(p.x * p.x + p.z * p.z), p.y, 0, -halfHeight, r1, -halfHeight, r2, halfHeight, 0, halfHeight);
            return true;
        }

        public SdfCappedCone(double halfHeight, double r1, double r2)
        {
            this.halfHeight = halfHeight;
            this.r1 = r1;
            this.r2 = r2;
        }

        // The closest point of the segment from (ax, ay) to (bx, by) to (px, py), kept if it is closer than the best so far
        private static void Closest(double px, double py, double ax, double ay, double bx, double by, ref double best,
                                    ref double cx, ref double cy)
        {
            double ex = bx - ax, ey = by - ay, squared = ex * ex + ey * ey;
            double t = squared > 0 ? std.min(std.max(((px - ax) * ex + (py - ay) * ey) / squared, 0), 1) : 0;
            double x = ax + ex * t, y = ay + ey * t;
            double distance = (px - x) * (px - x) + (py - y) * (py - y);
            if (distance < best)
            {
                best = distance;
                cx = x;
                cy = y;
            }
        }

        public override Vector3<double> AnalyticGradient(Vector3<double> p, double h)
        {
            // Away from the closest point of the outline, in the half plane of the point and the axis
            double q = std.sqrt(p.x * p.x + p.z * p.z), y = p.y;
            double best = double.PositiveInfinity, cx = 0, cy = 0;
            Closest(q, y, 0, -halfHeight, r1, -halfHeight, ref best, ref cx, ref cy);
            Closest(q, y, r1, -halfHeight, r2, halfHeight, ref best, ref cx, ref cy);
            Closest(q, y, 0, halfHeight, r2, halfHeight, ref best, ref cx, ref cy);
            bool inside = std.abs(y) < halfHeight && q < r1 + (r2 - r1) * (y + halfHeight) / (2 * halfHeight);
            double distance = std.sqrt(best) * (inside ? -1 : 1);
            if (distance == 0)
            {
                return new Vector3<double>(0, 1, 0);
            }
            double gq = (q - cx) / distance, gy = (y - cy) / distance;
            return q > 0 ? new Vector3<double>(gq * p.x / q, gy, gq * p.z / q) : new Vector3<double>(gq, gy, 0);
        }

        public override bool Bounds(out Vector3<double> lower, out Vector3<double> upper, out bool grows)
        {
            return SdfExtent.Symmetric(std.max(r1, r2), halfHeight, std.max(r1, r2), out lower, out upper, out grows);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            double q = std.sqrt(p.x * p.x + p.z * p.z), y = p.y;
            double distance = std.min(SdfOutline.Segment(q, y, 0, -halfHeight, r1, -halfHeight),
                                       std.min(SdfOutline.Segment(q, y, r1, -halfHeight, r2, halfHeight),
                                                SdfOutline.Segment(q, y, 0, halfHeight, r2, halfHeight)));
            bool inside = std.abs(y) < halfHeight && q < r1 + (r2 - r1) * (y + halfHeight) / (2 * halfHeight);
            return inside ? -distance : distance;
        }

        // The squared distance from (px, py) to the segment from (ax, ay) to (bx, by), for the compiled form
        private static Expression SegmentSquared(SdfCompileContext context, Expression px, Expression py, double ax, double ay, double bx, double by)
        {
            double ex = bx - ax, ey = by - ay, squared = ex * ex + ey * ey;
            Expression wx = context.Define(context.Subtract(px, context.Constant(ax)));
            Expression wy = context.Define(context.Subtract(py, context.Constant(ay)));
            Expression t = context.Constant(0);
            if (squared > 0)
            {
                t = context.Define(context.Clamp(context.Multiply(context.Add(context.Multiply(wx, context.Constant(ex)),
                                                                              context.Multiply(wy, context.Constant(ey))),
                                                                  context.Constant(1 / squared)), 0, 1));
            }
            Expression dx = context.Define(context.Subtract(wx, context.Multiply(context.Constant(ex), t)));
            Expression dy = context.Define(context.Subtract(wy, context.Multiply(context.Constant(ey), t)));
            return context.Add(context.Multiply(dx, dx), context.Multiply(dy, dy));
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            Expression q = context.Define(context.Sqrt(context.Add(context.Multiply(x, x), context.Multiply(z, z))));
            Expression first = SegmentSquared(context, q, y, 0, -halfHeight, r1, -halfHeight);
            Expression second = SegmentSquared(context, q, y, r1, -halfHeight, r2, halfHeight);
            Expression third = SegmentSquared(context, q, y, 0, halfHeight, r2, halfHeight);
            Expression distance = context.Define(context.Sqrt(context.Min(first, context.Min(second, third))));
            Expression radius = context.Add(context.Constant(r1), context.Multiply(context.Constant((r2 - r1) / (2 * halfHeight)),
                                                                                   context.Add(y, context.Constant(halfHeight))));
            Expression inside = Expression.AndAlso(Expression.LessThan(context.Abs(y), context.Constant(halfHeight)), Expression.LessThan(q, radius));
            return Expression.Condition(inside, context.Negate(distance), distance);
        }

        private readonly double halfHeight, r1, r2;
    }

    // Two balls, of the radius r1 at the origin and r2 at the height h on y, and the cone that touches both
    public sealed class SdfRoundCone : SdfExactNode
    {
        public override bool NativeUv(Vector3<double> p, out double u, out double v)
        {
            u = SdfNativeUv.Turn(p.x, p.z);
            v = std.min(std.max((p.y + r1) / (height + r1 + r2), 0), 1);
            return true;
        }

        public SdfRoundCone(double r1, double r2, double height)
        {
            this.r1 = r1;
            this.r2 = r2;
            this.height = height;
            b = (r1 - r2) / height;
            a = std.sqrt(std.max(1 - b * b, 0));
        }

        public override Vector3<double> AnalyticGradient(Vector3<double> p, double h)
        {
            double q = std.sqrt(p.x * p.x + p.z * p.z), y = p.y;
            double k = -q * b + y * a;
            if (k < 0)
            {
                return SafeNormalize(p);
            }
            if (k > a * height)
            {
                return SafeNormalize(new Vector3<double>(p.x, y - height, p.z));
            }
            return q > 0 ? new Vector3<double>(a * p.x / q, b, a * p.z / q) : new Vector3<double>(a, b, 0);
        }

        public override bool Bounds(out Vector3<double> lower, out Vector3<double> upper, out bool grows)
        {
            lower = new Vector3<double>(-std.max(r1, r2), std.min(-r1, height - r2), -std.max(r1, r2));
            upper = new Vector3<double>(std.max(r1, r2), std.max(r1, height + r2), std.max(r1, r2));
            grows = true;
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            double q = std.sqrt(p.x * p.x + p.z * p.z), y = p.y;
            double k = -q * b + y * a;
            if (k < 0)
            {
                return std.sqrt(q * q + y * y) - r1;
            }
            if (k > a * height)
            {
                return std.sqrt(q * q + (y - height) * (y - height)) - r2;
            }
            return q * a + y * b - r1;
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            Expression squared = context.Define(context.Add(context.Multiply(x, x), context.Multiply(z, z)));
            Expression q = context.Define(context.Sqrt(squared));
            Expression k = context.Define(context.Add(context.Multiply(q, context.Constant(-b)), context.Multiply(y, context.Constant(a))));
            Expression below = context.Subtract(context.Sqrt(context.Add(squared, context.Multiply(y, y))), context.Constant(r1));
            Expression above = context.Subtract(context.Sqrt(context.Add(squared, context.Multiply(context.Subtract(y, context.Constant(height)),
                                                                                                     context.Subtract(y, context.Constant(height))))),
                                                 context.Constant(r2));
            Expression side = context.Subtract(context.Add(context.Multiply(q, context.Constant(a)), context.Multiply(y, context.Constant(b))), context.Constant(r1));
            return Expression.Condition(Expression.LessThan(k, context.Constant(0)), below,
                                        Expression.Condition(Expression.GreaterThan(k, context.Constant(a * height)), above, side));
        }

        private readonly double r1, r2, height, a, b;
    }

    // The part of a ball of the given radius within the half angle (degrees) of the y axis: a cone with a round cap
    public sealed class SdfSolidAngle : SdfExactNode
    {
        public SdfSolidAngle(double halfAngleDegrees, double radius)
        {
            double angle = halfAngleDegrees * Math.PI / 180;
            sine = std.sin(angle);
            cosine = std.cos(angle);
            this.radius = radius;
        }

        public override bool Bounds(out Vector3<double> lower, out Vector3<double> upper, out bool grows)
        {
            double side = (cosine > 0 ? sine : 1) * radius;
            lower = new Vector3<double>(-side, std.min(radius * cosine, 0), -side);
            upper = new Vector3<double>(side, radius, side);
            grows = true;
            return true;
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            SdfScalar q = (px * px + pz * pz).Sqrt();
            SdfScalar ball = (q * q + py * py).Sqrt() - radius;
            SdfScalar along = (q * sine + py * cosine).Max(0).Min(radius);
            SdfScalar dx = q - sine * along, dy = py - cosine * along;
            SdfScalar side = (dx * dx + dy * dy).Sqrt() * (cosine * q - sine * py).SignOrMinusOne();
            return ball.Max(side).expression;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            double q = std.sqrt(p.x * p.x + p.z * p.z), y = p.y;
            double ball = std.sqrt(q * q + y * y) - radius;
            double along = std.min(std.max(q * sine + y * cosine, 0), radius);
            double dx = q - sine * along, dy = y - cosine * along;
            double side = std.sqrt(dx * dx + dy * dy) * (cosine * q - sine * y > 0 ? 1 : -1);
            return std.max(ball, side);
        }

        private readonly double sine, cosine, radius;
    }

    // The part of a ball of the radius r above the plane y = h (-r < h < r)
    public sealed class SdfCutSphere : SdfExactNode
    {
        public override bool NativeUv(Vector3<double> p, out double u, out double v)
        {
            SdfNativeUv.Sphere(p, out u, out v);
            return true;
        }

        public SdfCutSphere(double radius, double height)
        {
            this.radius = radius;
            this.height = height;
            rim = std.sqrt(std.max(radius * radius - height * height, 0));
        }

        public override bool Bounds(out Vector3<double> lower, out Vector3<double> upper, out bool grows)
        {
            double side = height > 0 ? std.sqrt(std.max(radius * radius - height * height, 0)) : radius;
            lower = new Vector3<double>(-side, height, -side);
            upper = new Vector3<double>(side, radius, side);
            grows = true;
            return true;
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            SdfScalar q = (px * px + pz * pz).Sqrt();
            SdfScalar length = (q * q + py * py).Sqrt();
            SdfScalar toRim = ((q - rim) * (q - rim) + (py - height) * (py - height)).Sqrt();
            SdfScalar arcOnSphere = SdfScalar.Select((radius * py / length).Ge(height), (length - radius).Abs(), toRim);
            SdfScalar arc = SdfScalar.Select(length.Gt(0), arcOnSphere, radius);
            SdfScalar disk = SdfScalar.Select(q.Le(rim), (py - height).Abs(), toRim);
            SdfScalar distance = arc.Min(disk);
            return SdfScalar.Select(length.Lt(radius) & py.Gt(height), -distance, distance).expression;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            double q = std.sqrt(p.x * p.x + p.z * p.z), y = p.y;
            double length = std.sqrt(q * q + y * y);
            double toRim = std.sqrt((q - rim) * (q - rim) + (y - height) * (y - height));
            // (the arc: the point of the sphere along the direction of p, if that is above the plane, or the rim)
            double arc = length > 0 ? (radius * y / length >= height ? std.abs(length - radius) : toRim) : radius;
            double disk = q <= rim ? std.abs(y - height) : toRim;
            double distance = std.min(arc, disk);
            return length < radius && y > height ? -distance : distance;
        }

        private readonly double radius, height, rim;
    }

    // A bowl: the part of a sphere of the radius r under the plane y = h, as a shell of the half thickness t with a round rim
    public sealed class SdfCutHollowSphere : SdfExactNode
    {
        public override bool NativeUv(Vector3<double> p, out double u, out double v)
        {
            SdfNativeUv.Sphere(p, out u, out v);
            return true;
        }

        public SdfCutHollowSphere(double radius, double height, double thickness)
        {
            this.radius = radius;
            this.height = height;
            this.thickness = thickness;
            rim = std.sqrt(std.max(radius * radius - height * height, 0));
        }

        public override bool Bounds(out Vector3<double> lower, out Vector3<double> upper, out bool grows)
        {
            double reach = radius + thickness;
            lower = new Vector3<double>(-reach, -reach, -reach);
            upper = new Vector3<double>(reach, std.min(height + thickness, reach), reach);
            grows = true;
            return true;
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            SdfScalar q = (px * px + pz * pz).Sqrt();
            SdfScalar near = ((q - rim) * (q - rim) + (py - height) * (py - height)).Sqrt();
            SdfScalar far = ((q * q + py * py).Sqrt() - radius).Abs();
            return (SdfScalar.Select((height * q).Lt(rim * py), near, far) - thickness).expression;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            double q = std.sqrt(p.x * p.x + p.z * p.z), y = p.y;
            double distance = height * q < rim * y ? std.sqrt((q - rim) * (q - rim) + (y - height) * (y - height))
                                                   : std.abs(std.sqrt(q * q + y * y) - radius);
            return distance - thickness;
        }

        private readonly double radius, height, thickness, rim;
    }

    // A ball of the radius ra at the origin less a ball of the radius rb at the distance d along x
    public sealed class SdfDeathStar : SdfExactNode
    {
        public SdfDeathStar(double ra, double rb, double distance)
        {
            this.ra = ra;
            this.rb = rb;
            this.distance = distance;
            a = (ra * ra - rb * rb + distance * distance) / (2 * distance);
            b = std.sqrt(std.max(ra * ra - a * a, 0));
        }

        public override bool Bounds(out Vector3<double> lower, out Vector3<double> upper, out bool grows)
        {
            return SdfExtent.Symmetric(ra, ra, ra, out lower, out upper, out grows);
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            SdfScalar r = (py * py + pz * pz).Sqrt();
            SdfScalar corner = ((px - a) * (px - a) + (r - b) * (r - b)).Sqrt();
            SdfScalar body = ((px * px + r * r).Sqrt() - ra).Max(-(((px - distance) * (px - distance) + r * r).Sqrt() - rb));
            return SdfScalar.Select((px * b - r * a).Gt(distance * (b - r).Max(0)), corner, body).expression;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            double x = p.x, y = std.sqrt(p.y * p.y + p.z * p.z);
            if (x * b - y * a > distance * std.max(b - y, 0))
            {
                return std.sqrt((x - a) * (x - a) + (y - b) * (y - b));
            }
            return std.max(std.sqrt(x * x + y * y) - ra, -(std.sqrt((x - distance) * (x - distance) + y * y) - rb));
        }

        private readonly double ra, rb, distance, a, b;
    }

    // A prism along y of the half height h over a rhombus with the half diagonals la along x and lb along z, its sides rounded
    public sealed class SdfRhombus : SdfExactNode
    {
        public SdfRhombus(double la, double lb, double halfHeight, double rounding)
        {
            this.la = la;
            this.lb = lb;
            this.halfHeight = halfHeight;
            this.rounding = rounding;
        }

        public override bool Bounds(out Vector3<double> lower, out Vector3<double> upper, out bool grows)
        {
            return SdfExtent.Symmetric(la + rounding, halfHeight, lb + rounding, out lower, out upper, out grows);
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            SdfScalar ax = px.Abs(), ay = py.Abs(), az = pz.Abs();
            SdfScalar f = ((la * la - 2 * la * ax - (lb * lb - 2 * lb * az)) / (la * la + lb * lb)).Clamp(-1, 1);
            SdfScalar dx = ax - 0.5 * la * (1 - f), dz = az - 0.5 * lb * (1 + f);
            SdfScalar outline = (dx * dx + dz * dz).Sqrt() * (ax * lb + az * la - la * lb).SignOrMinusOne() - rounding;
            SdfScalar cap = ay - halfHeight;
            SdfScalar ox = outline.Max(0), oy = cap.Max(0);
            return (outline.Max(cap).Min(0) + (ox * ox + oy * oy).Sqrt()).expression;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            double x = std.abs(p.x), y = std.abs(p.y), z = std.abs(p.z);
            double f = std.min(std.max((la * (la - 2 * x) - lb * (lb - 2 * z)) / (la * la + lb * lb), -1), 1);
            double dx = x - 0.5 * la * (1 - f), dz = z - 0.5 * lb * (1 + f);
            double outline = std.sqrt(dx * dx + dz * dz) * (x * lb + z * la - la * lb > 0 ? 1 : -1) - rounding;
            double cap = y - halfHeight;
            double ox = std.max(outline, 0), oy = std.max(cap, 0);
            return std.min(std.max(outline, cap), 0) + std.sqrt(ox * ox + oy * oy);
        }

        private readonly double la, lb, halfHeight, rounding;
    }

    // A pyramid of the given height over the square of side 1 on y = 0: the distance to its four faces and its base, negative
    // inside (the formula of the article was not used: as recalled it is too large under the base)
    public sealed class SdfPyramid : SdfExactNode
    {
        public SdfPyramid(double height)
        {
            this.height = height;
            tip = new Vector3<double>(0, height, 0);
            // (the slope of a face: inside is under the plane through an edge of the base and the tip)
            double length = std.sqrt(height * height + 0.25);
            faceY = 0.5 / length;
            faceX = height / length;
        }

        public override bool Bounds(out Vector3<double> lower, out Vector3<double> upper, out bool grows)
        {
            lower = new Vector3<double>(-0.5, 0, -0.5);
            upper = new Vector3<double>(0.5, height, 0.5);
            grows = true;
            return true;
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            SdfScalar ax = px.Abs(), az = pz.Abs();
            SdfScalar qx = ax.Max(az), qz = ax.Min(az);
            Vector3<double> a = new Vector3<double>(0.5, 0, -0.5), b = new Vector3<double>(0.5, 0, 0.5), c = new Vector3<double>(-0.5, 0, 0.5), d = new Vector3<double>(-0.5, 0, -0.5);
            SdfScalar distance = SdfCompiledMath.TriangleDistance(qx, py, qz, a, b, tip).Min(SdfCompiledMath.TriangleDistance(qx, py, qz, b, c, tip))
                                 .Min(SdfCompiledMath.TriangleDistance(qx, py, qz, a, b, c).Min(SdfCompiledMath.TriangleDistance(qx, py, qz, a, c, d)));
            SdfCondition inside = py.Gt(0) & (faceX * (qx - 0.5) + faceY * py).Lt(0);
            return SdfScalar.Select(inside, -distance, distance).expression;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            // (by the symmetries, the point is taken to the wedge x >= |z|: its nearest face is the one over the edge x = 0.5)
            double x = std.abs(p.x), z = std.abs(p.z);
            if (z > x)
            {
                double swap = x;
                x = z;
                z = swap;
            }
            Vector3<double> q = new Vector3<double>(x, p.y, z);
            Vector3<double> a = new Vector3<double>(0.5, 0, -0.5), b = new Vector3<double>(0.5, 0, 0.5), c = new Vector3<double>(-0.5, 0, 0.5),
                      d = new Vector3<double>(-0.5, 0, -0.5);
            double distance = std.min(std.min(SdfTriangle.Distance(q, a, b, tip), SdfTriangle.Distance(q, b, c, tip)),
                                       std.min(SdfTriangle.Distance(q, a, b, c), SdfTriangle.Distance(q, a, c, d)));
            bool inside = p.y > 0 && faceX * (x - 0.5) + faceY * p.y < 0;
            return inside ? -distance : distance;
        }

        private readonly double height, faceX, faceY;
        private readonly Vector3<double> tip;
    }

    // A triangle as a plate of the given half thickness with round edges (the distance to the triangle less the thickness)
    public sealed class SdfTriangle : SdfExactNode
    {
        public SdfTriangle(Vector3<double> a, Vector3<double> b, Vector3<double> c, double thickness)
        {
            this.a = a;
            this.b = b;
            this.c = c;
            this.thickness = thickness;
        }

        // The distance from p to the triangle a b c (the closest point by the regions of its corners, edges and face)
        public static double Distance(Vector3<double> p, Vector3<double> a, Vector3<double> b, Vector3<double> c)
        {
            Vector3<double> ab = b - a, ac = c - a, ap = p - a;
            double d1 = Dot(ab, ap), d2 = Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0)
            {
                return Length(ap);
            }
            Vector3<double> bp = p - b;
            double d3 = Dot(ab, bp), d4 = Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3)
            {
                return Length(bp);
            }
            double vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0)
            {
                return Length(ap - ab * (d1 / (d1 - d3)));
            }
            Vector3<double> cp = p - c;
            double d5 = Dot(ab, cp), d6 = Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6)
            {
                return Length(cp);
            }
            double vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0)
            {
                return Length(ap - ac * (d2 / (d2 - d6)));
            }
            double va = d3 * d6 - d5 * d4;
            if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
            {
                double w = (d4 - d3) / ((d4 - d3) + (d5 - d6));
                return Length(bp - (c - b) * w);
            }
            double denominator = 1 / (va + vb + vc);
            double v = vb * denominator, u = vc * denominator;
            return Length(ap - ab * v - ac * u);
        }

        public override bool Bounds(out Vector3<double> lower, out Vector3<double> upper, out bool grows)
        {
            lower = new Vector3<double>(std.min(a.x, std.min(b.x, c.x)) - thickness, std.min(a.y, std.min(b.y, c.y)) - thickness, std.min(a.z, std.min(b.z, c.z)) - thickness);
            upper = new Vector3<double>(std.max(a.x, std.max(b.x, c.x)) + thickness, std.max(a.y, std.max(b.y, c.y)) + thickness, std.max(a.z, std.max(b.z, c.z)) + thickness);
            grows = true;
            return true;
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            return (SdfCompiledMath.TriangleDistance(px, py, pz, a, b, c) - thickness).expression;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            return Distance(p, a, b, c) - thickness;
        }

        private readonly Vector3<double> a, b, c;
        private readonly double thickness;
    }

    // A flat quadrilateral with its corners in order around it, as a plate of the given half thickness with round edges
    public sealed class SdfQuad : SdfExactNode
    {
        public SdfQuad(Vector3<double> a, Vector3<double> b, Vector3<double> c, Vector3<double> d, double thickness)
        {
            this.a = a;
            this.b = b;
            this.c = c;
            this.d = d;
            this.thickness = thickness;
        }

        public override bool Bounds(out Vector3<double> lower, out Vector3<double> upper, out bool grows)
        {
            lower = new Vector3<double>(std.min(std.min(a.x, b.x), std.min(c.x, d.x)) - thickness, std.min(std.min(a.y, b.y), std.min(c.y, d.y)) - thickness, std.min(std.min(a.z, b.z), std.min(c.z, d.z)) - thickness);
            upper = new Vector3<double>(std.max(std.max(a.x, b.x), std.max(c.x, d.x)) + thickness, std.max(std.max(a.y, b.y), std.max(c.y, d.y)) + thickness, std.max(std.max(a.z, b.z), std.max(c.z, d.z)) + thickness);
            grows = true;
            return true;
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            return (SdfCompiledMath.TriangleDistance(px, py, pz, a, b, c).Min(SdfCompiledMath.TriangleDistance(px, py, pz, a, c, d)) - thickness).expression;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            return std.min(SdfTriangle.Distance(p, a, b, c), SdfTriangle.Distance(p, a, c, d)) - thickness;
        }

        private readonly Vector3<double> a, b, c, d;
        private readonly double thickness;
    }

    // A cylinder along y without ends
    public sealed class SdfInfiniteCylinder : SdfExactNode
    {
        public override bool NativeUv(Vector3<double> p, out double u, out double v)
        {
            u = SdfNativeUv.Turn(p.x, p.z);
            v = p.y;
            return true;
        }

        public SdfInfiniteCylinder(double radius)
        {
            this.radius = radius;
        }

        public override Vector3<double> AnalyticGradient(Vector3<double> p, double h)
        {
            double length = std.sqrt(p.x * p.x + p.z * p.z);
            return length > 0 ? new Vector3<double>(p.x / length, 0, p.z / length) : new Vector3<double>(1, 0, 0);
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            return ((px * px + pz * pz).Sqrt() - radius).expression;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            return std.sqrt(p.x * p.x + p.z * p.z) - radius;
        }

        private readonly double radius;
    }

    // A cone without end: its tip at the origin, opening downward along y with the given half angle (degrees)
    public sealed class SdfInfiniteCone : SdfExactNode
    {
        public override bool NativeUv(Vector3<double> p, out double u, out double v)
        {
            u = SdfNativeUv.Turn(p.x, p.z);
            v = std.max(std.sqrt(p.x * p.x + p.z * p.z) * sine - p.y * cosine, 0);
            return true;
        }

        public SdfInfiniteCone(double halfAngleDegrees)
        {
            double angle = halfAngleDegrees * Math.PI / 180;
            sine = std.sin(angle);
            cosine = std.cos(angle);
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            SdfScalar q = (px * px + pz * pz).Sqrt(), v = -py;
            SdfScalar along = (q * sine + v * cosine).Max(0);
            SdfScalar dx = q - sine * along, dy = v - cosine * along;
            return ((dx * dx + dy * dy).Sqrt() * SdfScalar.Select((q * cosine - v * sine).Lt(0), -1, SdfScalar.Of(context, 1))).expression;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            double q = std.sqrt(p.x * p.x + p.z * p.z), y = -p.y;
            double along = std.max(q * sine + y * cosine, 0);
            double dx = q - sine * along, dy = y - cosine * along;
            return std.sqrt(dx * dx + dy * dy) * (q * cosine - y * sine < 0 ? -1 : 1);
        }

        private readonly double sine, cosine;
    }

    // A change of metric (Quilez, "distance functions": the length8 of his torus82 and torus88): the Euclidean length replaced by
    // (|x|^n + |y|^n + ...)^(1/n), which squares the round shapes off as n grows. For n >= 2 this length is never above the
    // Euclidean one and its gradient is never longer than 1, so the fields are safe bounds of the distance, not exact ones.
    public static class SdfNorm
    {
        public static double Length(double x, double y, double power)
        {
            if (power == 2)
            {
                return std.sqrt(x * x + y * y);
            }
            return std.pow(std.pow(std.abs(x), power) + std.pow(std.abs(y), power), 1 / power);
        }

        public static double Length(double x, double y, double z, double power)
        {
            if (power == 2)
            {
                return std.sqrt(x * x + y * y + z * z);
            }
            return std.pow(std.pow(std.abs(x), power) + std.pow(std.abs(y), power) + std.pow(std.abs(z), power), 1 / power);
        }
    }

    // A torus about y whose ring is measured with one power and whose tube with another (2 and 8 make a ring with a square tube,
    // 8 and 8 a square ring with a square tube)
    public sealed class SdfNormTorus : SdfNode
    {
        public override bool NativeUv(Vector3<double> p, out double u, out double v)
        {
            u = SdfNativeUv.Turn(p.x, p.z);
            v = SdfNativeUv.Tube(std.sqrt(p.x * p.x + p.z * p.z) - majorRadius, p.y);
            return true;
        }

        public SdfNormTorus(double majorRadius, double minorRadius, double ringPower, double tubePower)
        {
            this.majorRadius = majorRadius;
            this.minorRadius = minorRadius;
            this.ringPower = ringPower;
            this.tubePower = tubePower;
        }

        public override bool Bounds(out Vector3<double> lower, out Vector3<double> upper, out bool grows)
        {
            SdfExtent.Symmetric(majorRadius + minorRadius, minorRadius, majorRadius + minorRadius, out lower, out upper, out grows);
            grows = false;
            return true;
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            SdfScalar ring = SdfCompiledMath.NormLength(px, pz, ringPower) - majorRadius;
            return (SdfCompiledMath.NormLength(ring, py, tubePower) - minorRadius).expression;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            return SdfNorm.Length(SdfNorm.Length(p.x, p.z, ringPower) - majorRadius, p.y, tubePower) - minorRadius;
        }

        private readonly double majorRadius, minorRadius, ringPower, tubePower;
    }

    // A ball in the changed metric: a cube with round edges, the rounder the smaller the power
    public sealed class SdfNormBall : SdfNode
    {
        public SdfNormBall(double radius, double power)
        {
            this.radius = radius;
            this.power = power;
        }

        public override bool Bounds(out Vector3<double> lower, out Vector3<double> upper, out bool grows)
        {
            SdfExtent.Symmetric(radius, radius, radius, out lower, out upper, out grows);
            grows = false;
            return true;
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            return (SdfCompiledMath.NormLength(px, py, pz, power) - radius).expression;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override double Evaluate(Vector3<double> p)
        {
            return SdfNorm.Length(p.x, p.y, p.z, power) - radius;
        }

        private readonly double radius, power;
    }

}  // namespace pbrt
