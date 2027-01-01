// (not in pbrt-v4) sdfops.cs
//
// The operators and primitives that the Vectron of Octane Render has and sdf.cs did not:
//
//   inset(a, b, depth [, edge])      a pushed in by depth inside b (the pocket wall rises over the distance edge)
//   ink(a, b, width)                 a with a groove of the given width cut along the surface of b
//   clip(a, b [, thickness])         a thin skin of a (open: no cap) that is cut away outside b
//   julia(cx, cy, cz, cw [, iterations, bailout, slice, safety])   the quaternion Julia set
//   metaballs(threshold, x, y, z, radius, strength, ...)           blobs that add up (Wyvill kernel)
//   texdisplace(a, "kind", height [, offset, stepscale, "projection", scale])
//                                    the surface moved along the normal by height * texture + offset; kind is "noise", "fbm", "checker",
//                                    "ripple" or the name of an image file; projection is "xyz" (the point itself), "xy", "yz", "xz",
//                                    "spherical", "cylindrical", "box" or "triplanar"; scale multiplies the coordinates
//   label(a, i)                      names an operand for the materials (see SdfLabelTexture)
//   transfer(a, b)                   the shape of a with the materials of b
//   morph(a, b)  translate_t(a, vx, vy, vz)  rotate_t(a, rx, ry, rz)  displace_t(a, amplitude, frequency, speed [, octaves, roughness])
//   mandelbulbt(power0, power1 [, iterations, bailout, safety])
//                                    fields that change with the time of the ray (0 to 1 over the shutter), for motion blur
//
// Materials: the weight of every labelled operand at a point (smooth across the radius of a smooth union) is what Texture "sdflabel"
// returns for "integer label", so a material "mix" with that texture as its amount blends the materials of the operands.

using System;
using System.Collections.Generic;
using System.Linq.Expressions;

namespace pbrt
{

    // SdfTime Definition: the time of the ray that is being traced (the field of a motion blurred shape is a function of it)
    public static class SdfTime
    {
        [ThreadStatic]
        public static Float Current;

        public static Float Clamped()
        {
            return std.min(std.max(Current, 0), 1);
        }
    }

    // SdfWeights Definition: the share of every label at a point
    public sealed class SdfWeights
    {
        public void Add(int label, Float weight)
        {
            while (values.Count <= label)
            {
                values.Add(0);
            }
            values[label] += weight;
        }

        public Float Get(int label)
        {
            return label < values.Count ? values[label] : 0;
        }

        public static Float SmoothStep(Float t)
        {
            t = std.min(std.max(t, 0), 1);
            return t * t * (3 - 2 * t);
        }

        private readonly List<Float> values = new List<Float>();
    }

    // The field of a with the label for the materials
    public sealed class SdfLabel : SdfNode
    {
        public SdfLabel(SdfNode child, int label)
        {
            this.child = child;
            this.label = label;
        }

        public override bool IsExactOutside()
        {
            return child.IsExactOutside();
        }

        public override bool IsExactInside()
        {
            return child.IsExactInside();
        }

        public override Vector3f AnalyticGradient(Vector3f p, Float h)
        {
            return child.AnalyticGradient(p, h);
        }

        public override bool Bounds(out Vector3f lower, out Vector3f upper, out bool grows)
        {
            return child.Bounds(out lower, out upper, out grows);
        }

        // The label plays no part in the value
        public override SdfNode Prune(Vector3f center, Float radius, out Float lower, out Float upper)
        {
            return child.Prune(center, radius, out lower, out upper);
        }

        public override int NodeCount()
        {
            return 1 + child.NodeCount();
        }

        public override SdfNode WithProxies(int threshold, Float blend)
        {
            SdfNode wrapped = SdfProxy.Wrap(child, threshold, blend);
            return wrapped == child ? this : new SdfLabel(wrapped, label);
        }

        public override Float RayLipschitz(Vector3f from, Vector3f to)
        {
            return child.RayLipschitz(from, to);
        }

        public override Float Evaluate(Vector3f p)
        {
            return child.Evaluate(p);
        }

        public override Float Lipschitz()
        {
            return child.Lipschitz();
        }

        public override Float Lipschitz(Vector3f center, Float radius)
        {
            return child.Lipschitz(center, radius);
        }

        public override bool HasLocalBounds()
        {
            return child.HasLocalBounds();
        }

        public override bool IsRigorous()
        {
            return child.IsRigorous();
        }

        public override void Weights(Vector3f p, SdfWeights w, Float weight)
        {
            w.Add(label, weight);
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            return context.Compile(child, x, y, z);
        }

        private readonly SdfNode child;
        private readonly int label;
    }

    // Transfer Materials: the distance of the shape and the labels of the other field
    public sealed class SdfTransfer : SdfNode
    {
        public SdfTransfer(SdfNode shape, SdfNode materials)
        {
            this.shape = shape;
            this.materials = materials;
        }

        public override bool IsExactOutside()
        {
            return shape.IsExactOutside();
        }

        public override bool IsExactInside()
        {
            return shape.IsExactInside();
        }

        public override Vector3f AnalyticGradient(Vector3f p, Float h)
        {
            return shape.AnalyticGradient(p, h);
        }

        public override bool Bounds(out Vector3f lower, out Vector3f upper, out bool grows)
        {
            return shape.Bounds(out lower, out upper, out grows);
        }

        public override Float Evaluate(Vector3f p)
        {
            return shape.Evaluate(p);
        }

        public override Float Lipschitz()
        {
            return shape.Lipschitz();
        }

        public override Float Lipschitz(Vector3f center, Float radius)
        {
            return shape.Lipschitz(center, radius);
        }

        public override bool HasLocalBounds()
        {
            return shape.HasLocalBounds();
        }

        public override bool IsRigorous()
        {
            return shape.IsRigorous();
        }

        public override void Weights(Vector3f p, SdfWeights w, Float weight)
        {
            materials.Weights(p, w, weight);
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            return context.Compile(shape, x, y, z);
        }

        private readonly SdfNode shape, materials;
    }

    // Inset: inside b the surface of a is pushed in by depth, with a wall of width edge at the border of b
    public sealed class SdfInset : SdfNode
    {
        public SdfInset(SdfNode a, SdfNode b, Float depth, Float edge)
        {
            this.a = a;
            this.b = b;
            this.depth = depth;
            this.edge = std.max(edge, 1e-5f);
        }

        public override bool Bounds(out Vector3f lower, out Vector3f upper, out bool grows)
        {
            if (!a.Bounds(out lower, out upper, out grows))
            {
                return false;
            }
            if (depth >= 0)
            {
                return true;
            }
            // A negative depth raises the surface by up to its size
            if (!grows)
            {
                return SdfExtent.None(out lower, out upper, out grows);
            }
            SdfExtent.Expand(ref lower, ref upper, -depth);
            return true;
        }

        public override Float Evaluate(Vector3f p)
        {
            return a.Evaluate(p) + depth * Weight(b.Evaluate(p));
        }

        private Float Weight(Float distanceToB)
        {
            return SdfWeights.SmoothStep(-distanceToB / edge);
        }

        public override Float Lipschitz()
        {
            // The smooth step has slope at most 3/2
            return a.Lipschitz() + std.abs(depth) * 1.5f * b.Lipschitz() / edge;
        }

        public override bool IsRigorous()
        {
            return a.IsRigorous() && b.IsRigorous();
        }

        public override void Weights(Vector3f p, SdfWeights w, Float weight)
        {
            a.Weights(p, w, weight);
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            Expression va = context.Compile(a, x, y, z), vb = context.Compile(b, x, y, z);
            Expression t = context.Define(context.Clamp(context.Divide(context.Negate(vb), context.Constant(edge)), 0, 1));
            Expression smooth = context.Multiply(context.Multiply(t, t), context.Subtract(context.Constant(3), context.Multiply(context.Constant(2), t)));
            return context.Add(va, context.Multiply(context.Constant(depth), smooth));
        }

        private readonly SdfNode a, b;
        private readonly Float depth, edge;
    }

    // Ink: a with the band of the given width around the surface of b removed (an engraved line)
    public sealed class SdfInk : SdfNode
    {
        public SdfInk(SdfNode a, SdfNode b, Float width)
        {
            this.a = a;
            this.b = b;
            this.width = width;
        }

        public override bool Bounds(out Vector3f lower, out Vector3f upper, out bool grows)
        {
            return a.Bounds(out lower, out upper, out grows);
        }

        public override Float Evaluate(Vector3f p)
        {
            return std.max(a.Evaluate(p), 0.5f * width - std.abs(b.Evaluate(p)));
        }

        public override Float Lipschitz()
        {
            return std.max(a.Lipschitz(), b.Lipschitz());
        }

        public override bool IsRigorous()
        {
            return a.IsRigorous() && b.IsRigorous();
        }

        public override void Weights(Vector3f p, SdfWeights w, Float weight)
        {
            // The walls of the groove belong to b
            if (a.Evaluate(p) >= 0.5f * width - std.abs(b.Evaluate(p)))
            {
                a.Weights(p, w, weight);
            }
            else
            {
                b.Weights(p, w, weight);
            }
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            Expression va = context.Compile(a, x, y, z), vb = context.Compile(b, x, y, z);
            return context.Max(va, context.Subtract(context.Constant(0.5f * width), context.Abs(vb)));
        }

        private readonly SdfNode a, b;
        private readonly Float width;
    }

    // Clip: the skin of a (of the given thickness), kept only inside b; the cut leaves the skin open
    public sealed class SdfClip : SdfNode
    {
        public SdfClip(SdfNode a, SdfNode b, Float thickness)
        {
            this.a = a;
            this.b = b;
            this.thickness = thickness;
        }

        public override Float Evaluate(Vector3f p)
        {
            return std.max(std.abs(a.Evaluate(p)) - 0.5f * thickness, b.Evaluate(p));
        }

        public override Float Lipschitz()
        {
            return std.max(a.Lipschitz(), b.Lipschitz());
        }

        public override bool IsRigorous()
        {
            return a.IsRigorous() && b.IsRigorous();
        }

        public override void Weights(Vector3f p, SdfWeights w, Float weight)
        {
            a.Weights(p, w, weight);
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            Expression va = context.Compile(a, x, y, z), vb = context.Compile(b, x, y, z);
            return context.Max(context.Subtract(context.Abs(va), context.Constant(0.5f * thickness)), vb);
        }

        private readonly SdfNode a, b;
        private readonly Float thickness;
    }

    // The quaternion Julia set: z -> z^2 + c on (x, y, z, slice), with the usual distance estimate 0.5 |z| log |z| / |z'|
    public sealed class SdfJulia : SdfNode
    {
        public SdfJulia(Float cx, Float cy, Float cz, Float cw, int iterations, Float bailout, Float slice, Float safety)
        {
            c = new Float[] { cx, cy, cz, cw };
            this.iterations = iterations;
            this.bailout = bailout;
            this.slice = slice;
            this.safety = safety;
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            SdfScalar qx = px, qy = py, qz = pz, qw = SdfScalar.Of(context, slice);
            SdfScalar dx = SdfScalar.Of(context, 1), dy = SdfScalar.Of(context, 0), dz = SdfScalar.Of(context, 0), dw = SdfScalar.Of(context, 0);
            SdfScalar r2 = qx * qx + qy * qy + qz * qz + qw * qw;
            Float bailoutSquared = bailout * bailout;
            for (int i = 0; i < iterations; ++i)
            {
                // The iteration stops once the point has escaped: the state then stays as it is, so the test needs no flag
                SdfCondition active = r2.Lt(bailoutSquared);
                SdfScalar nx = qx * dx - qy * dy - qz * dz - qw * dw;
                SdfScalar ny = qx * dy + qy * dx + qz * dw - qw * dz;
                SdfScalar nz = qx * dz - qy * dw + qz * dx + qw * dy;
                SdfScalar nw = qx * dw + qy * dz - qz * dy + qw * dx;
                SdfScalar sx = qx * qx - qy * qy - qz * qz - qw * qw + c[0];
                SdfScalar sy = 2 * qx * qy + c[1];
                SdfScalar sz = 2 * qx * qz + c[2];
                SdfScalar sw = 2 * qx * qw + c[3];
                dx = SdfScalar.Select(active, 2 * nx, dx);
                dy = SdfScalar.Select(active, 2 * ny, dy);
                dz = SdfScalar.Select(active, 2 * nz, dz);
                dw = SdfScalar.Select(active, 2 * nw, dw);
                qx = SdfScalar.Select(active, sx, qx);
                qy = SdfScalar.Select(active, sy, qy);
                qz = SdfScalar.Select(active, sz, qz);
                qw = SdfScalar.Select(active, sw, qw);
                r2 = qx * qx + qy * qy + qz * qz + qw * qw;
            }
            SdfScalar r = r2.Sqrt();
            SdfScalar dr = (dx * dx + dy * dy + dz * dz + dw * dw).Sqrt();
            SdfScalar distance = 0.5f * r * r.Log() / dr;
            SdfScalar outside = SdfScalar.Select(r2.Lt(bailoutSquared), -1e-3f, safety * distance);
            return SdfScalar.Select(dr.Le(0) | r.Le(0), -1e-3f, outside).expression;
        }

        public override Float Evaluate(Vector3f p)
        {
            Float qx = p.x, qy = p.y, qz = p.z, qw = slice;
            Float dx = 1, dy = 0, dz = 0, dw = 0;
            Float r2 = qx * qx + qy * qy + qz * qz + qw * qw;
            for (int i = 0; i < iterations && r2 < bailout * bailout; ++i)
            {
                // d = 2 q d
                Float nx = qx * dx - qy * dy - qz * dz - qw * dw;
                Float ny = qx * dy + qy * dx + qz * dw - qw * dz;
                Float nz = qx * dz - qy * dw + qz * dx + qw * dy;
                Float nw = qx * dw + qy * dz - qz * dy + qw * dx;
                dx = 2 * nx;
                dy = 2 * ny;
                dz = 2 * nz;
                dw = 2 * nw;
                // q = q^2 + c
                Float sx = qx * qx - qy * qy - qz * qz - qw * qw + c[0];
                Float sy = 2 * qx * qy + c[1];
                Float sz = 2 * qx * qz + c[2];
                Float sw = 2 * qx * qw + c[3];
                qx = sx;
                qy = sy;
                qz = sz;
                qw = sw;
                r2 = qx * qx + qy * qy + qz * qz + qw * qw;
            }
            Float r = std.sqrt(r2);
            Float dr = std.sqrt(dx * dx + dy * dy + dz * dz + dw * dw);
            if (dr == 0 || r == 0)
            {
                return -1e-3f;
            }
            Float distance = 0.5f * r * std.log(r) / dr;
            // Inside (no escape) the iteration leaves r2 below the bailout: the point is in the set
            return r2 < bailout * bailout ? -1e-3f : safety * distance;
        }

        public override bool IsRigorous()
        {
            return false;
        }

        private readonly Float[] c;
        private readonly int iterations;
        private readonly Float bailout, slice, safety;
    }

    // Metaballs: the blobs add up, the surface is where the sum of their kernels (1 - (d / r)^2)^3 equals the threshold. The field is the
    // difference of the threshold and the sum, divided by the largest possible gradient, which makes it a safe (if short) distance bound.
    public sealed class SdfMetaballs : SdfNode
    {
        public SdfMetaballs(Float threshold, Float[] balls)
        {
            this.threshold = threshold;
            this.balls = (Float[])balls.Clone();
            count = balls.Length / 5;
            Float sum = 0;
            for (int i = 0; i < count; ++i)
            {
                sum += std.abs(balls[5 * i + 4]) * 1.7165f / balls[5 * i + 3];
            }
            // The kernel has slope 6 s (1 - s^2)^2 / r, at most 1.7165 / r
            gradientBound = std.max(sum, 1e-5f);
        }

        public override bool Bounds(out Vector3f lower, out Vector3f upper, out bool grows)
        {
            // A kernel ends at the radius of its ball
            grows = false;
            if (count == 0)
            {
                return SdfExtent.None(out lower, out upper, out grows);
            }
            Float minX = Float.PositiveInfinity, minY = Float.PositiveInfinity, minZ = Float.PositiveInfinity;
            Float maxX = Float.NegativeInfinity, maxY = Float.NegativeInfinity, maxZ = Float.NegativeInfinity;
            for (int i = 0; i < count; ++i)
            {
                Float r = std.abs(balls[5 * i + 3]);
                minX = std.min(minX, balls[5 * i] - r); minY = std.min(minY, balls[5 * i + 1] - r); minZ = std.min(minZ, balls[5 * i + 2] - r);
                maxX = std.max(maxX, balls[5 * i] + r); maxY = std.max(maxY, balls[5 * i + 1] + r); maxZ = std.max(maxZ, balls[5 * i + 2] + r);
            }
            lower = new Vector3f(minX, minY, minZ);
            upper = new Vector3f(maxX, maxY, maxZ);
            return true;
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            SdfScalar sum = SdfScalar.Of(context, 0);
            for (int i = 0; i < count; ++i)
            {
                SdfScalar dx = px - balls[5 * i], dy = py - balls[5 * i + 1], dz = pz - balls[5 * i + 2];
                Float r = balls[5 * i + 3];
                SdfScalar s2 = (dx * dx + dy * dy + dz * dz) / (r * r);
                SdfScalar k = 1 - s2;
                sum = sum + SdfScalar.Select(s2.Lt(1), balls[5 * i + 4] * k * k * k, 0);
            }
            return ((threshold - sum) / gradientBound).expression;
        }

        public override Float Evaluate(Vector3f p)
        {
            Float sum = 0;
            for (int i = 0; i < count; ++i)
            {
                Float dx = p.x - balls[5 * i], dy = p.y - balls[5 * i + 1], dz = p.z - balls[5 * i + 2];
                Float r = balls[5 * i + 3];
                Float s2 = (dx * dx + dy * dy + dz * dz) / (r * r);
                if (s2 < 1)
                {
                    Float k = 1 - s2;
                    sum += balls[5 * i + 4] * k * k * k;
                }
            }
            return (threshold - sum) / gradientBound;
        }

        private readonly Float threshold, gradientBound;
        private readonly Float[] balls;
        private readonly int count;
    }

    // Heights from a texture of the given kind over the projected coordinates
    public sealed class SdfHeight
    {
        public SdfHeight(string kind, string projection, Float scale)
        {
            this.projection = projection;
            this.scale = scale;
            switch (kind)
            {
                case "noise":
                case "fbm":
                case "checker":
                case "ripple":
                    this.kind = kind;
                    break;
                default:
                    this.kind = "image";
                    LoadImage(kind);
                    break;
            }
            triplanar = projection == "triplanar";
        }

        private void LoadImage(string filename)
        {
            Image image = Image.Read(filename, ColorEncoding.Linear).image;
            width = image.Resolution().x;
            height = image.Resolution().y;
            texels = new float[width * height];
            for (int y = 0; y < height; ++y)
            {
                for (int x = 0; x < width; ++x)
                {
                    float sum = 0;
                    int channels = std.min(image.NChannels(), 3);
                    for (int c = 0; c < channels; ++c)
                    {
                        sum += image.GetChannel(new Point2i(x, height - 1 - y), c);
                    }
                    texels[y * width + x] = sum / channels;
                }
            }
        }

        public bool NeedsNormal()
        {
            return triplanar;
        }

        // The height in [0, 1] (noise may be a little outside) at p; n is the unit normal where the projection needs it
        public Float Sample(Vector3f p, Vector3f n)
        {
            if (triplanar)
            {
                Float ax = (Float)std.pow(std.abs(n.x), 4), ay = (Float)std.pow(std.abs(n.y), 4), az = (Float)std.pow(std.abs(n.z), 4);
                Float total = std.max(ax + ay + az, 1e-30f);
                return (ax * Lookup(p, "yz") + ay * Lookup(p, "xz") + az * Lookup(p, "xy")) / total;
            }
            if (projection == "box")
            {
                Float ax = std.abs(p.x), ay = std.abs(p.y), az = std.abs(p.z);
                return Lookup(p, ax >= ay && ax >= az ? "yz" : (ay >= az ? "xz" : "xy"));
            }
            return Lookup(p, projection);
        }

        private Float Lookup(Vector3f p, string projection)
        {
            Float u, v;
            switch (projection)
            {
                case "xy":
                    u = p.x;
                    v = p.y;
                    break;
                case "yz":
                    u = p.y;
                    v = p.z;
                    break;
                case "xz":
                    u = p.x;
                    v = p.z;
                    break;
                case "spherical":
                    {
                        Float phi = std.atan2(p.y, p.x);
                        Float r = std.max(Length(p), 1e-30f);
                        u = (phi < 0 ? phi + 2 * Pi : phi) / (2 * Pi);
                        v = std.acos(std.min(std.max(p.z / r, -1), 1)) / Pi;
                        break;
                    }
                case "cylindrical":
                    {
                        Float phi = std.atan2(p.y, p.x);
                        u = (phi < 0 ? phi + 2 * Pi : phi) / (2 * Pi);
                        v = p.z;
                        break;
                    }
                default:
                    u = p.x;
                    v = p.y;
                    break;
            }
            u *= scale;
            v *= scale;
            switch (kind)
            {
                case "noise":
                    return 0.5f + 0.5f * pbrt.Noise(scale * p.x, scale * p.y, scale * p.z);
                case "fbm":
                    {
                        Float sum = 0, weight = 0.5f, f = scale;
                        for (int i = 0; i < 6; ++i)
                        {
                            sum += weight * pbrt.Noise(f * p.x, f * p.y, f * p.z);
                            weight *= 0.5f;
                            f *= 2;
                        }
                        return 0.5f + 0.5f * sum;
                    }
                case "checker":
                    return (((int)std.floor(u) + (int)std.floor(v)) & 1) == 0 ? 0 : 1;
                case "ripple":
                    return 0.5f + 0.5f * std.sin(2 * Pi * std.sqrt(u * u + v * v));
                default:
                    return Bilinear(u - std.floor(u), v - std.floor(v));
            }
        }

        private Float Bilinear(Float u, Float v)
        {
            Float fx = u * width - 0.5f, fy = v * height - 0.5f;
            int x0 = (int)std.floor(fx), y0 = (int)std.floor(fy);
            Float tx = fx - x0, ty = fy - y0;
            int x1 = (x0 + 1 + width) % width, y1 = (y0 + 1 + height) % height;
            x0 = (x0 + width) % width;
            y0 = (y0 + height) % height;
            return (1 - ty) * ((1 - tx) * texels[y0 * width + x0] + tx * texels[y0 * width + x1]) +
                   ty * ((1 - tx) * texels[y1 * width + x0] + tx * texels[y1 * width + x1]);
        }

        private readonly string kind, projection;
        private readonly Float scale;
        private readonly bool triplanar;
        private float[] texels;
        private int width, height;
    }

    // Texture displacement of the field: the surface moves along its normal by height * texture + offset (Octane's Vectron texture
    // displacement with its Height, Offset and Step Scale)
    public sealed class SdfTextureDisplace : SdfNode
    {
        public SdfTextureDisplace(SdfNode child, SdfHeight texture, Float height, Float offset, Float stepScale, Float domainRadius)
        {
            this.child = child;
            this.texture = texture;
            this.height = height;
            this.offset = offset;
            // The gradient of the texture, measured over a sample of the domain
            Float largest = 0;
            RNG rng = new RNG(5);
            const Float h = 1e-3f;
            for (int i = 0; i < 4000; ++i)
            {
                Vector3f p = new Vector3f((2 * rng.Uniform<Float>() - 1) * domainRadius, (2 * rng.Uniform<Float>() - 1) * domainRadius,
                                            (2 * rng.Uniform<Float>() - 1) * domainRadius);
                Vector3f n = SafeNormalize(p);
                Float gx = (texture.Sample(p + new Vector3f(h, 0, 0), n) - texture.Sample(p - new Vector3f(h, 0, 0), n)) / (2 * h);
                Float gy = (texture.Sample(p + new Vector3f(0, h, 0), n) - texture.Sample(p - new Vector3f(0, h, 0), n)) / (2 * h);
                Float gz = (texture.Sample(p + new Vector3f(0, 0, h), n) - texture.Sample(p - new Vector3f(0, 0, h), n)) / (2 * h);
                largest = std.max(largest, std.sqrt(gx * gx + gy * gy + gz * gz));
            }
            lipschitz = (child.Lipschitz() + std.abs(height) * largest * 1.25f) / std.max(stepScale, 1e-6f);
        }

        public override Float Evaluate(Vector3f p)
        {
            Vector3f n = texture.NeedsNormal() ? SafeNormalize(child.Gradient(p, SdfNode.DifferenceStep)) : new Vector3f(0, 0, 1);
            return child.Evaluate(p) - (offset + height * texture.Sample(p, n));
        }

        // What the image takes off the child at a point, for a projection that does not ask for the normal
        public Float Height(Float x, Float y, Float z)
        {
            return offset + height * texture.Sample(new Vector3f(x, y, z), new Vector3f(0, 0, 1));
        }

        // The child is compiled and the image is a call, unless the projection needs the gradient of the child
        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            if (texture.NeedsNormal())
            {
                return null;
            }
            return context.Subtract(context.Compile(child, x, y, z),
                                    Expression.Call(Expression.Constant(this), typeof(SdfTextureDisplace).GetMethod("Height"), x, y, z));
        }

        public override Float Lipschitz()
        {
            return lipschitz;
        }

        public override bool IsRigorous()
        {
            // The gradient of the texture is measured, not proven
            return false;
        }

        public override void Weights(Vector3f p, SdfWeights w, Float weight)
        {
            child.Weights(p, w, weight);
        }

        private readonly SdfNode child;
        private readonly SdfHeight texture;
        private readonly Float height, offset, lipschitz;
    }

    // A mix of two fields by the time of the ray
    public sealed class SdfMorph : SdfNode
    {
        public SdfMorph(SdfNode a, SdfNode b)
        {
            this.a = a;
            this.b = b;
        }

        public override bool Bounds(out Vector3f lower, out Vector3f upper, out bool grows)
        {
            return SdfExtent.Merge(a, b, out lower, out upper, out grows);
        }

        public override Float Evaluate(Vector3f p)
        {
            Float t = SdfTime.Clamped();
            if (t <= 0)
            {
                return a.Evaluate(p);
            }
            if (t >= 1)
            {
                return b.Evaluate(p);
            }
            return (1 - t) * a.Evaluate(p) + t * b.Evaluate(p);
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            Expression t = context.Define(Expression.Call(typeof(SdfTime).GetMethod("Clamped")));
            Expression da = context.Compile(a, x, y, z), db = context.Compile(b, x, y, z);
            return context.Add(context.Multiply(context.Subtract(context.Constant(1), t), da), context.Multiply(t, db));
        }

        public override Float Lipschitz()
        {
            // The weight is constant along a ray
            return std.max(a.Lipschitz(), b.Lipschitz());
        }

        public override bool IsRigorous()
        {
            return a.IsRigorous() && b.IsRigorous();
        }

        public override void Weights(Vector3f p, SdfWeights w, Float weight)
        {
            Float t = SdfTime.Clamped();
            a.Weights(p, w, weight * (1 - t));
            b.Weights(p, w, weight * t);
        }

        private readonly SdfNode a, b;
    }

    // The child moved by v per unit of time
    public sealed class SdfTimeTranslate : SdfNode
    {
        public SdfTimeTranslate(SdfNode child, Vector3f velocity)
        {
            this.child = child;
            this.velocity = velocity;
        }

        public override bool IsExactOutside()
        {
            return child.IsExactOutside();
        }

        public override bool IsExactInside()
        {
            return child.IsExactInside();
        }

        public override Vector3f AnalyticGradient(Vector3f p, Float h)
        {
            return child.AnalyticGradient(p - velocity * SdfTime.Clamped(), h);
        }

        public override Float Evaluate(Vector3f p)
        {
            return child.Evaluate(p - velocity * SdfTime.Clamped());
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            Expression t = context.Define(Expression.Call(typeof(SdfTime).GetMethod("Clamped")));
            return context.Compile(child, context.Define(context.Subtract(x, context.Multiply(context.Constant(velocity.x), t))),
                                   context.Define(context.Subtract(y, context.Multiply(context.Constant(velocity.y), t))),
                                   context.Define(context.Subtract(z, context.Multiply(context.Constant(velocity.z), t))));
        }

        public override Float Lipschitz()
        {
            return child.Lipschitz();
        }

        public override bool IsRigorous()
        {
            return child.IsRigorous();
        }

        public override void Weights(Vector3f p, SdfWeights w, Float weight)
        {
            child.Weights(p - velocity * SdfTime.Clamped(), w, weight);
        }

        private readonly SdfNode child;
        private readonly Vector3f velocity;
    }

    // The child rotated by (rx, ry, rz) degrees over the unit of time (about x, then y, then z)
    public sealed class SdfTimeRotate : SdfNode
    {
        public SdfTimeRotate(SdfNode child, Float rx, Float ry, Float rz)
        {
            this.child = child;
            this.rx = rx;
            this.ry = ry;
            this.rz = rz;
        }

        private Vector3f Inverse(Vector3f p)
        {
            Float t = SdfTime.Clamped() * Pi / 180;
            Float a = rx * t, b = ry * t, c = rz * t;
            // The inverse of Rz Ry Rx is Rx^-1 Ry^-1 Rz^-1
            Float ca = std.cos(c), sa = std.sin(-c);
            Float x1 = ca * p.x - sa * p.y, y1 = sa * p.x + ca * p.y, z1 = p.z;
            Float cb = std.cos(b), sb = std.sin(-b);
            Float x2 = cb * x1 + sb * z1, y2 = y1, z2 = -sb * x1 + cb * z1;
            Float cc = std.cos(a), sc = std.sin(-a);
            return new Vector3f(x2, cc * y2 - sc * z2, sc * y2 + cc * z2);
        }

        public override bool IsExactOutside()
        {
            return child.IsExactOutside();
        }

        public override bool IsExactInside()
        {
            return child.IsExactInside();
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            SdfScalar px = new SdfScalar(context, x), py = new SdfScalar(context, y), pz = new SdfScalar(context, z);
            SdfScalar t = new SdfScalar(context, context.Define(Expression.Call(typeof(SdfTime).GetMethod("Clamped")))) * Pi / 180;
            SdfScalar a = t * rx, b = t * ry, c = t * rz;
            SdfScalar ca = c.Cos(), sa = (-c).Sin();
            SdfScalar x1 = ca * px - sa * py, y1 = sa * px + ca * py;
            SdfScalar cb = b.Cos(), sb = (-b).Sin();
            SdfScalar x2 = cb * x1 + sb * pz, z2 = -sb * x1 + cb * pz;
            SdfScalar cc = a.Cos(), sc = (-a).Sin();
            return context.Compile(child, x2.expression, (cc * y1 - sc * z2).expression, (sc * y1 + cc * z2).expression);
        }

        public override Float Evaluate(Vector3f p)
        {
            return child.Evaluate(Inverse(p));
        }

        public override Float Lipschitz()
        {
            return child.Lipschitz();
        }

        public override bool IsRigorous()
        {
            return child.IsRigorous();
        }

        public override void Weights(Vector3f p, SdfWeights w, Float weight)
        {
            child.Weights(Inverse(p), w, weight);
        }

        private readonly SdfNode child;
        private readonly Float rx, ry, rz;
    }

    // Noise displacement whose noise travels through space at the given speed
    public sealed class SdfTimeDisplacement : SdfNode
    {
        public SdfTimeDisplacement(SdfNode child, Float amplitude, Float frequency, Float speed, int octaves, Float roughness)
        {
            this.child = child;
            this.amplitude = amplitude;
            this.frequency = frequency;
            this.speed = speed;
            this.octaves = octaves;
            this.roughness = roughness;
            Float sum = 0, weight = 1, rate = 1;
            for (int i = 0; i < octaves; ++i)
            {
                sum += weight * rate;
                weight *= roughness;
                rate *= 2;
            }
            lipschitz = child.Lipschitz() + std.abs(amplitude) * frequency * SdfNoiseDisplacement.NoiseGradientBound * sum;
        }

        public override Float Evaluate(Vector3f p)
        {
            return child.Evaluate(p) + Offset(p.x, p.y, p.z);
        }

        // What the moving noise adds to the child at a point
        public Float Offset(Float x, Float y, Float z)
        {
            Float shift = speed * SdfTime.Clamped();
            Float value = 0, weight = 1, scale = frequency;
            for (int i = 0; i < octaves; ++i)
            {
                value += weight * pbrt.Noise(x * scale, y * scale, z * scale + shift * scale);
                weight *= roughness;
                scale *= 2;
            }
            return amplitude * value;
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            return context.Add(context.Compile(child, x, y, z),
                               Expression.Call(Expression.Constant(this), typeof(SdfTimeDisplacement).GetMethod("Offset"), x, y, z));
        }

        public override Float Lipschitz()
        {
            return lipschitz;
        }

        public override bool IsRigorous()
        {
            return child.IsRigorous();
        }

        public override void Weights(Vector3f p, SdfWeights w, Float weight)
        {
            child.Weights(p, w, weight);
        }

        private readonly SdfNode child;
        private readonly Float amplitude, frequency, speed, roughness, lipschitz;
        private readonly int octaves;
    }

    // A Mandelbulb whose power goes from power0 to power1 over the time (the instances are made for 256 steps of the time)
    public sealed class SdfTimeMandelbulb : SdfNode
    {
        public SdfTimeMandelbulb(Float power0, Float power1, int iterations, Float bailout, Float safety)
        {
            steps = new SdfNode[257];
            for (int i = 0; i <= 256; ++i)
            {
                steps[i] = new SdfMandelbulb(power0 + (power1 - power0) * i / 256.0f, iterations, bailout, safety);
            }
        }

        public override Float Evaluate(Vector3f p)
        {
            return steps[(int)std.rint(SdfTime.Clamped() * 256)].Evaluate(p);
        }

        public override bool IsRigorous()
        {
            return false;
        }

        private readonly SdfNode[] steps;
    }

    // Texture "sdflabel": the weight (0 to 1) of a labelled operand of the field at the point, to use as the amount of a mix material
    public sealed class SdfLabelTexture : FloatTexture
    {
        public SdfLabelTexture(Transform renderFromTexture, SdfNode field, int label, int versus)
        {
            this.renderFromTexture = renderFromTexture;
            this.field = field;
            this.label = label;
            this.versus = versus;
        }

        public override Float Evaluate(TextureEvalContext ctx)
        {
            Point3f p = renderFromTexture.ApplyInverse(ctx.p);
            SdfWeights w = new SdfWeights();
            field.Weights(new Vector3f(p.x, p.y, p.z), w, 1);
            if (versus >= 0)
            {
                // The share of the label among the two labels alone (for the inner mix of a nest of mix materials)
                Float sum = w.Get(label) + w.Get(versus);
                return sum > 0 ? (Float)(w.Get(label) / sum) : (Float)0;
            }
            return (Float)w.Get(label);
        }

        public override Float MinValue()
        {
            return 0;
        }

        public override Float MaxValue()
        {
            return 1;
        }

        public override string ToString()
        {
            return pbrt.StringPrintf("[ SdfLabelTexture label: %d ]", label);
        }

        public static SdfLabelTexture Create(Transform renderFromTexture, TextureParameterDictionary parameters, FileLoc loc)
        {
            string expression = parameters.GetOneString("sdf", "");
            if (expression.Length == 0)
            {
                pbrt.ErrorExit(loc, "sdflabel texture: the \"string sdf\" expression is required.");
            }
            SdfParseContext context = new SdfParseContext();
            context.legacyPhases = parameters.GetOneBool("legacyphases", false);
            context.domainRadius = parameters.GetOneFloat("domainradius", 2);
            context.meshLoader = SdfMeshLoader.Load;
            context.vdbLoader = SdfVdbLoader.Load;
            // Not compiled: the weights are found by walking the tree
            return new SdfLabelTexture(renderFromTexture, SdfParser.Parse(expression, context), parameters.GetOneInt("label", 0),
                                        parameters.GetOneInt("versus", -1));
        }

        private readonly Transform renderFromTexture;
        private readonly SdfNode field;
        private readonly int label;
        private readonly int versus;
    }

}  // namespace pbrt
