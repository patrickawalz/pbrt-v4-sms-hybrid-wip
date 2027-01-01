// (not in pbrt-v4) sdfmetashapes.cs
//
// Metashapes: a field that other fields are children of. The children are shapes of any kind (any SdfNode); the field adds up a
// kernel of the distance to each of them, the way metaballs add up a kernel of the distance to the center of each ball
// (Blinn 1982, Wyvill, McPheeters and Wyvill 1986). Each child i of strength s_i gives
//
//     s_i (1 - (max(d_i, 0) / R)^2)^3   for d_i < R,   0 for d_i >= R,
//
// where d_i is the value of the child and R the falloff, and the surface is where the sum is the threshold. A ball of radius r is
// the child sphere(r) with the falloff R; metaballs(...) of sdfops.cs is that case with the distance to the center in place of the
// distance to the surface. The kernel has the slope 0 at the surface of a child and inside it, so the blobs of neighboring shapes
// join with a continuous slope, and the sum stays at the strength inside a child.
//
// The value of the field is a distance bound, like the value of every field of the system: the difference of the threshold and the
// sum, divided by the largest slope that the sum can have (a bound for the children that are 1-Lipschitz), which no step of a ray
// crosses the surface with. Away from the shapes that bound would be flat, so there the value is the distance to the nearest child
// less how far from a child the surface can be, which is also a lower bound of the distance to the surface (the surface is
// within `reach` of some child, since a sum of at least the threshold needs a kernel of at least the share of the threshold in the
// total strength).
//
// The field is not an exact distance, and a single child of strength 1 under a threshold below 1 is the child offset outward by
// reach: use offset(a, -d) (or a threshold of 1, where the blobs do not join) to keep a shape at its size.

using System;
using System.Linq.Expressions;

namespace pbrt
{

    // SdfMetaShapes Definition
    public sealed class SdfMetaShapes : SdfNode
    {
        // The largest slope of the kernel (1 - s^2)^3 as a function of s: 6 s (1 - s^2)^2 at s = 1 / sqrt(5), 96 / (25 sqrt(5))
        private const Float KernelSlope = 1.7175f;

        // SdfMetaShapes Public Methods
        public SdfMetaShapes(Float threshold, Float falloff, SdfNode[] children, Float[] strengths)
        {
            if (children.Length == 0 || children.Length != strengths.Length)
            {
                throw new ArgumentException("it takes at least one shape, and a strength for each");
            }
            if (!(threshold > 0))
            {
                throw new ArgumentException("the threshold must be above 0");
            }
            if (!(falloff > 0))
            {
                throw new ArgumentException("the falloff must be above 0");
            }
            this.threshold = threshold;
            this.falloff = falloff;
            this.children = (SdfNode[])children.Clone();
            this.strengths = (Float[])strengths.Clone();
            Float total = 0, slope = 0;
            for (int i = 0; i < children.Length; ++i)
            {
                if (!(strengths[i] > 0))
                {
                    throw new ArgumentException("a strength must be above 0");
                }
                total += strengths[i];
                slope += strengths[i] * KernelSlope * children[i].Lipschitz() / falloff;
            }
            inverseSlope = 1 / std.max(slope, 1e-5f);
            inverseFalloff = 1 / falloff;
            // A point of the surface has a kernel of at least threshold / total strength, so it is within reach of some child
            Float share = threshold / total;
            reach = share >= 1 ? 0 : falloff * std.sqrt(1 - std.pow(share, 1.0f / 3.0f));
        }

        public override Float Evaluate(Vector3f p)
        {
            Float sum = 0, nearest = Float.PositiveInfinity;
            for (int i = 0; i < children.Length; ++i)
            {
                Float distance = children[i].Evaluate(p);
                nearest = std.min(nearest, distance);
                if (distance < falloff)
                {
                    Float s = std.max(distance, 0) * inverseFalloff;
                    Float kernel = std.max(1 - s * s, 0);
                    sum += strengths[i] * kernel * kernel * kernel;
                }
            }
            Float blob = (threshold - sum) * inverseSlope;
            return blob > 0 ? std.max(blob, nearest - reach) : blob;
        }

        public override Expression Compile(SdfCompileContext context, Expression x, Expression y, Expression z)
        {
            Expression sum = context.Constant(0);
            Expression nearest = null;
            Expression zero = context.Constant(0), one = context.Constant(1);
            for (int i = 0; i < children.Length; ++i)
            {
                Expression distance = context.Compile(children[i], x, y, z);
                nearest = nearest == null ? distance : context.Min(nearest, distance);
                Expression s = context.Multiply(context.Max(distance, zero), context.Constant(inverseFalloff));
                Expression kernel = context.Max(context.Subtract(one, context.Multiply(s, s)), zero);
                Expression cube = context.Multiply(context.Multiply(kernel, kernel), kernel);
                sum = context.Add(sum, context.Multiply(context.Constant(strengths[i]), cube));
            }
            Expression blob = context.Define(context.Multiply(context.Subtract(context.Constant(threshold), sum), context.Constant(inverseSlope)));
            Expression far = context.Subtract(nearest, context.Constant(reach));
            return Expression.Condition(Expression.GreaterThan(blob, zero), context.Max(blob, far), blob);
        }

        public override Vector3f AnalyticGradient(Vector3f p, Float h)
        {
            Float sum = 0, nearest = Float.PositiveInfinity;
            int nearestChild = 0;
            Float[] distances = new Float[children.Length];
            for (int i = 0; i < children.Length; ++i)
            {
                distances[i] = children[i].Evaluate(p);
                if (distances[i] < nearest)
                {
                    nearest = distances[i];
                    nearestChild = i;
                }
                if (distances[i] < falloff)
                {
                    Float s = std.max(distances[i], 0) * inverseFalloff;
                    Float kernel = std.max(1 - s * s, 0);
                    sum += strengths[i] * kernel * kernel * kernel;
                }
            }
            Float blob = (threshold - sum) * inverseSlope;
            if (blob > 0 && nearest - reach > blob)
            {
                return children[nearestChild].AnalyticGradient(p, h);
            }
            Vector3f gradient = new Vector3f(0, 0, 0);
            for (int i = 0; i < children.Length; ++i)
            {
                if (distances[i] > 0 && distances[i] < falloff)
                {
                    Float s = distances[i] * inverseFalloff;
                    Float slope = 6 * s * (1 - s * s) * (1 - s * s) * inverseFalloff;
                    // The value falls where the sum rises
                    gradient += children[i].AnalyticGradient(p, h) * (strengths[i] * slope * inverseSlope);
                }
            }
            return gradient;
        }

        // The box of the children, and the reach beyond them that the surface can have
        public override bool Bounds(out Vector3f lower, out Vector3f upper, out bool grows)
        {
            Float minX = Float.PositiveInfinity, minY = Float.PositiveInfinity, minZ = Float.PositiveInfinity;
            Float maxX = Float.NegativeInfinity, maxY = Float.NegativeInfinity, maxZ = Float.NegativeInfinity;
            for (int i = 0; i < children.Length; ++i)
            {
                if (!children[i].Bounds(out Vector3f childLower, out Vector3f childUpper, out bool childGrows))
                {
                    return SdfExtent.None(out lower, out upper, out grows);
                }
                minX = std.min(minX, childLower.x); minY = std.min(minY, childLower.y); minZ = std.min(minZ, childLower.z);
                maxX = std.max(maxX, childUpper.x); maxY = std.max(maxY, childUpper.y); maxZ = std.max(maxZ, childUpper.z);
            }
            lower = new Vector3f(minX, minY, minZ);
            upper = new Vector3f(maxX, maxY, maxZ);
            SdfExtent.Expand(ref lower, ref upper, reach);
            grows = false;
            return true;
        }

        public override bool IsRigorous()
        {
            for (int i = 0; i < children.Length; ++i)
            {
                if (!children[i].IsRigorous())
                {
                    return false;
                }
            }
            return true;
        }

        public override int NodeCount()
        {
            int count = 1;
            for (int i = 0; i < children.Length; ++i)
            {
                count += children[i].NodeCount();
            }
            return count;
        }

        // The share of a labelled child in the material at p is its share in the sum of the kernels
        public override void Weights(Vector3f p, SdfWeights w, Float weight)
        {
            Float[] contributions = new Float[children.Length];
            Float sum = 0, nearest = Float.PositiveInfinity;
            int nearestChild = 0;
            for (int i = 0; i < children.Length; ++i)
            {
                Float distance = children[i].Evaluate(p);
                if (distance < nearest)
                {
                    nearest = distance;
                    nearestChild = i;
                }
                if (distance < falloff)
                {
                    Float s = std.max(distance, 0) * inverseFalloff;
                    Float kernel = std.max(1 - s * s, 0);
                    contributions[i] = strengths[i] * kernel * kernel * kernel;
                    sum += contributions[i];
                }
            }
            if (sum <= 0)
            {
                children[nearestChild].Weights(p, w, weight);
                return;
            }
            for (int i = 0; i < children.Length; ++i)
            {
                if (contributions[i] > 0)
                {
                    children[i].Weights(p, w, weight * contributions[i] / sum);
                }
            }
        }

        private readonly Float threshold, falloff, inverseFalloff, inverseSlope, reach;
        private readonly SdfNode[] children;
        private readonly Float[] strengths;
    }

}
