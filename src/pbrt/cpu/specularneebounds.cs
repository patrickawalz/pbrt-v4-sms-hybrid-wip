// (not in pbrt-v4) specularneebounds.cs
//
// The hierarchy that finds the triangles of specular next event estimation (Loubet, Zeltner, Holzschuch and Jakob 2020, sections 4.2 to 4.5).
// Before the connections of a light through an object, rays are traced from the light to points spread evenly over each triangle of the
// object, reflected and (for a dielectric) refracted by its scattering function, and followed to the first surface that is not specular: the
// box of those points is where the triangle sends the light (one box for its reflections, one for its refractions), with the irradiance that
// it is expected to send there. A hierarchy of the boxes gives, for a point pv, the triangles that have it in their box, and those alone are
// weighed by their slope-space integral (specularnee.cs) for the choice of the triangle. A node of the hierarchy is gone into with the probability
// min(1, Imax / T), Imax the most irradiance of its triangles and T a threshold ("float specularNeeprune", 0: every node), and a path whose radiance
// by the ordinary strategies is below a threshold is left out of the boxes ("float specularNeeactivation").
//
// The boxes do not hold every path (the paper says so): a point pv outside the box of a triangle has no connection through that triangle, the
// density of it is 0 there, and the path stays whole with the strategies that it is combined with (SpecularNeeDensityBounded is the density for any
// point, as the weights need it). The paper does not give the estimate with the nodes left out by chance; here each triangle found has the
// probability q of being found, the triangle is taken in proportion to W / q (W: its slope-space integral), and the estimate is divided by
// W d / sum(W / q) (d: the density of the point in the triangle), whose mean is the one of every triangle. The weight of the strategy against
// the others must be the same function of the path wherever it is asked, so with nodes left out it is taken from the density of the tree of
// specularnee.cs, inside the boxes.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace pbrt
{
    public sealed partial class SpecularManifoldSampler
    {
        // The ray of a light to a point: where it starts, and what the light sends to the point (its irradiance on a surface that faces it,
        // the mean of the wavelengths). False where the light sends nothing there.
        public delegate bool SpecularNeeLightRay(Point3f at, Float u0, Float u1, out Point3f origin, out Float arriving);

        // A node of the hierarchy of the boxes: the box of its entries, the most irradiance of one of them, its two children (-1 at a leaf) and
        // at a leaf its entry (twice the triangle, plus 1 for the refractions)
        struct SpecularNeeBoundNode
        {
            public double[] box;
            public double irradiance;
            public int left, right;
            public int entry;
        }

        sealed class SpecularNeeBounds
        {
            public double[][] boxes;
            public double[] irradiance;
            public SpecularNeeBoundNode[] nodes;
        }

        // ("integer specularNeeboundsamples") The rays per triangle (0: 500 for a surface that is nearly smooth to 2000 for a rough one, as the paper has)
        public int specularNeeBoundSamples;
        // ("float specularNeeactivation") The radiance that a path must have by the ordinary strategies to be in the boxes
        public double specularNeeActivation;
        // ("float specularNeeprune") The threshold T of the irradiance, for the probability of going into a node (0: every node)
        public double specularNeePrune;

        readonly ConcurrentDictionary<(CasterKey, Light), Lazy<SpecularNeeBounds>> specularNeeBounds = new ConcurrentDictionary<(CasterKey, Light), Lazy<SpecularNeeBounds>>();

        static bool InsideBox(double[] box, Vector3<double> p)
        {
            return p.x >= box[0] && p.x <= box[3] && p.y >= box[1] && p.y <= box[4] && p.z >= box[2] && p.z <= box[5];
        }

        int SpecularNeeSampleCount(SpecularNeeObject o)
        {
            if (specularNeeBoundSamples > 0)
            {
                return specularNeeBoundSamples;
            }
            double t = std.min(1, std.max(0, (std.log(std.max(o.alpha, 1e-6)) - std.log(0.001)) / (std.log(0.05) - std.log(0.001))));
            return (int)(500 + 1500 * t);
        }

        SpecularNeeBounds MakeSpecularNeeBounds(ManifoldTracer tracer, CasterKey key, SpecularNeeObject o, SpecularNeeLightRay lightRay)
        {
            int triangles = o.positions.Length / 3;
            SpecularNeeBounds made = new SpecularNeeBounds();
            made.boxes = new double[2 * triangles][];
            made.irradiance = new double[2 * triangles];
            int[] counts = new int[2 * triangles];
            int samples = SpecularNeeSampleCount(o);
            int kinds = o.eta > 0 ? 2 : 1;
            for (int k = 0; k < triangles; ++k)
            {
                Vector3<double> p0 = o.positions[3 * k], p1 = o.positions[3 * k + 1], p2 = o.positions[3 * k + 2];
                double area = 0.5 * Length(Cross(p1 - p0, p2 - p0));
                if (!(area > 0))
                {
                    continue;
                }
                RNG rng = new RNG((ulong)k, 0x534e4545UL);
                for (int s = 0; s < samples; ++s)
                {
                    double root = std.sqrt(rng.Uniform<double>()), second = rng.Uniform<double>();
                    Vector3<double> at = p0 * (1 - root) + p1 * (root * (1 - second)) + p2 * (root * second);
                    Point3f point = new Point3f((Float)at.x, (Float)at.y, (Float)at.z);
                    Float uLight0 = rng.Uniform<Float>(), uLight1 = rng.Uniform<Float>();
                    if (!lightRay(point, uLight0, uLight1, out Point3f origin, out Float arriving) || !(arriving > 0))
                    {
                        continue;
                    }
                    Vector3f direction = point - origin;
                    Float distance = Length(direction);
                    if (!(distance > 0))
                    {
                        continue;
                    }
                    direction /= distance;
                    // The ray from the light: the point of the triangle is the first surface on it
                    Ray ray = new Ray(origin + direction * (1e-4f * distance), direction, 0);
                    if (!tracer.Trace(ray, Infinity, out SurfaceInteraction hit, out BSDF bsdf) || !key.Matches(hit) ||
                        Distance(hit.p(), point) > 1e-3f * (distance + 1e-3f) || !(bool)bsdf)
                    {
                        continue;
                    }
                    for (int kind = 0; kind < kinds; ++kind)
                    {
                        Float uComponent = rng.Uniform<Float>();
                        Point2f uDirection = new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>());
                        pstd.optional<BSDFSample> scattered = bsdf.Sample_f(-direction, uComponent, uDirection, TransportMode.Importance,
                                                                             kind == 0 ? BxDFReflTransFlags.Reflection : BxDFReflTransFlags.Transmission);
                        if (!scattered || scattered.value().pdf == 0 || !(bool)scattered.value().f)
                        {
                            continue;
                        }
                        Vector3f wi = scattered.value().wi;
                        // (the radiance that the point sends on, which is what the ordinary strategies find of the path)
                        double radiance = arriving * scattered.value().f.Average() * AbsDot(direction, hit.shading.n);
                        if (!(radiance > 0) || radiance < specularNeeActivation)
                        {
                            continue;
                        }
                        Ray onward = new Ray(ManifoldSolver.RayOrigin(hit, wi), wi, 0);
                        if (!tracer.Trace(onward, Infinity, out SurfaceInteraction receiver, out BSDF receiverBsdf) || !(bool)receiverBsdf ||
                            !IsNonSpecular(receiverBsdf.Flags()))
                        {
                            continue;
                        }
                        double far = DistanceSquared(receiver.p(), hit.p());
                        if (!(far > 0))
                        {
                            continue;
                        }
                        int entry = 2 * k + kind;
                        Vector3<double> r = new Vector3<double>(receiver.p());
                        double[] box = made.boxes[entry];
                        if (box == null)
                        {
                            made.boxes[entry] = new double[] { r.x, r.y, r.z, r.x, r.y, r.z };
                        }
                        else
                        {
                            box[0] = std.min(box[0], r.x);
                            box[1] = std.min(box[1], r.y);
                            box[2] = std.min(box[2], r.z);
                            box[3] = std.max(box[3], r.x);
                            box[4] = std.max(box[4], r.y);
                            box[5] = std.max(box[5], r.z);
                        }
                        made.irradiance[entry] += radiance * area * AbsDot(wi, hit.n) * AbsDot(wi, receiver.n) / far;
                        ++counts[entry];
                    }
                }
            }
            List<int> entries = new List<int>();
            for (int entry = 0; entry < 2 * triangles; ++entry)
            {
                double[] box = made.boxes[entry];
                if (box == null)
                {
                    continue;
                }
                made.irradiance[entry] /= counts[entry];
                // (the points of a surface are in a box that has no thickness across it)
                double pad = 1e-4 * (std.abs(box[3] - box[0]) + std.abs(box[4] - box[1]) + std.abs(box[5] - box[2])) + 1e-6;
                for (int axis = 0; axis < 3; ++axis)
                {
                    box[axis] -= pad;
                    box[axis + 3] += pad;
                }
                entries.Add(entry);
            }
            List<SpecularNeeBoundNode> nodes = new List<SpecularNeeBoundNode>();
            if (entries.Count > 0)
            {
                BuildSpecularNeeBoundNode(made, entries, 0, entries.Count, nodes);
            }
            made.nodes = nodes.ToArray();
            ManifoldStats.Count("specularnee-bounds-built");
            return made;
        }

        // The node of entries[first .. first + count): split at the middle of the centres of the boxes along the axis that they spread most on
        static int BuildSpecularNeeBoundNode(SpecularNeeBounds bounds, List<int> entries, int first, int count, List<SpecularNeeBoundNode> nodes)
        {
            SpecularNeeBoundNode node = new SpecularNeeBoundNode();
            node.box = new double[] { double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity,
                                      double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity };
            double[] low = new double[] { double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity };
            double[] high = new double[] { double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity };
            for (int i = first; i < first + count; ++i)
            {
                double[] box = bounds.boxes[entries[i]];
                for (int axis = 0; axis < 3; ++axis)
                {
                    node.box[axis] = std.min(node.box[axis], box[axis]);
                    node.box[axis + 3] = std.max(node.box[axis + 3], box[axis + 3]);
                    double centre = 0.5 * (box[axis] + box[axis + 3]);
                    low[axis] = std.min(low[axis], centre);
                    high[axis] = std.max(high[axis], centre);
                }
                node.irradiance = std.max(node.irradiance, bounds.irradiance[entries[i]]);
            }
            node.left = -1;
            node.right = -1;
            node.entry = -1;
            int index = nodes.Count;
            nodes.Add(node);
            if (count == 1)
            {
                node.entry = entries[first];
                nodes[index] = node;
                return index;
            }
            int split = 0;
            if (high[1] - low[1] > high[split] - low[split])
            {
                split = 1;
            }
            if (high[2] - low[2] > high[split] - low[split])
            {
                split = 2;
            }
            entries.Sort(first, count, Comparer<int>.Create((int a, int b) =>
            {
                double ca = bounds.boxes[a][split] + bounds.boxes[a][split + 3], cb = bounds.boxes[b][split] + bounds.boxes[b][split + 3];
                return ca < cb ? -1 : ca > cb ? 1 : a.CompareTo(b);
            }));
            int half = count / 2;
            node.left = BuildSpecularNeeBoundNode(bounds, entries, first, half, nodes);
            node.right = BuildSpecularNeeBoundNode(bounds, entries, first + half, count - half, nodes);
            nodes[index] = node;
            return index;
        }

        SpecularNeeBounds SpecularNeeBoundsEntry(ManifoldTracer tracer, CasterKey key, SpecularNeeObject o, Light light, SpecularNeeLightRay lightRay)
        {
            return specularNeeBounds.GetOrAdd((key, light), ((CasterKey, Light) k) => new Lazy<SpecularNeeBounds>(() => MakeSpecularNeeBounds(tracer, key, o, lightRay))).Value;
        }

        // The entry that a triangle has for the two points: its reflections (the points on one side of it) or its refractions; -1 for a point in
        // its plane
        static int SpecularNeeEntryOf(SpecularNeeObject o, int k, Vector3<double> pv, Vector3<double> pl)
        {
            Vector3<double> p0 = o.positions[3 * k];
            Vector3<double> face = Cross(o.positions[3 * k + 1] - p0, o.positions[3 * k + 2] - p0);
            Vector3<double> centre = (p0 + o.positions[3 * k + 1] + o.positions[3 * k + 2]) * (1.0 / 3);
            double sides = Dot(face, pv - centre) * Dot(face, pl - centre);
            if (sides == 0)
            {
                return -1;
            }
            return 2 * k + (sides < 0 ? 1 : 0);
        }

        // The triangles that have pv in their box, each with what it is predicted to send from pl to pv over the probability that it was found;
        // `next`: the random numbers of the nodes that are gone into by chance (null: every node is gone into)
        unsafe void SpecularNeeCandidates(SpecularNeeObject o, SpecularNeeBounds bounds, Vector3<double> pv, Vector3<double> pl, Func<double> next, List<int> found, List<double> weights)
        {
            if (bounds.nodes.Length == 0)
            {
                return;
            }
            double[] slopes = new double[6];
            Stack<(int, double)> stack = new Stack<(int, double)>();
            stack.Push((0, 1));
            while (stack.Count > 0)
            {
                (int index, double above) = stack.Pop();
                SpecularNeeBoundNode node = bounds.nodes[index];
                if (!InsideBox(node.box, pv))
                {
                    continue;
                }
                // (the node is gone into with the probability min(1, Imax / T) in all: this much, given that the node above it was)
                double probability = above;
                if (next != null && specularNeePrune > 0)
                {
                    probability = std.min(1, node.irradiance / specularNeePrune);
                    if (!(probability > 0))
                    {
                        continue;
                    }
                    if (probability < above && next() * above >= probability)
                    {
                        continue;
                    }
                    probability = std.min(probability, above);
                }
                if (node.entry < 0)
                {
                    stack.Push((node.left, probability));
                    stack.Push((node.right, probability));
                    continue;
                }
                int k = node.entry / 2;
                double area;
                double weight;
                if (SpecularNeeEntryOf(o, k, pv, pl) != node.entry || !SpecularNeeTriangle(o, k, pv, pl, slopes, &weight, &area) || !(weight > 0))
                {
                    continue;
                }
                found.Add(k);
                weights.Add(weight / probability);
            }
        }

        // A point of the object for the connection of pv to pl of the light, among the triangles that have pv in their box: the point, and what
        // the estimate is divided by (over the area of the object: the density of the point where every node is gone into)
        public unsafe bool SpecularNeeSampleBounded(ManifoldTracer tracer, CasterKey key, Light light, SpecularNeeLightRay lightRay, Point3f pvPoint, Point3f plPoint, Func<double> next,
                                      double uTriangle, double u0, double u1, Point3f* point, double* divisor)
        {
            *point = pvPoint;
            *divisor = 0;
            SpecularNeeObject o = SpecularNeeEntry(tracer, key);
            if (!o.valid)
            {
                return false;
            }
            SpecularNeeBounds bounds = SpecularNeeBoundsEntry(tracer, key, o, light, lightRay);
            Vector3<double> pv = new Vector3<double>(pvPoint), pl = new Vector3<double>(plPoint);
            List<int> found = new List<int>();
            List<double> weights = new List<double>();
            SpecularNeeCandidates(o, bounds, pv, pl, next, found, weights);
            double total = 0;
            for (int i = 0; i < found.Count; ++i)
            {
                total += weights[i];
            }
            if (!(total > 0))
            {
                return false;
            }
            double target = std.min(uTriangle, 0.999999999) * total;
            int chosen = found.Count - 1;
            double running = 0;
            for (int i = 0; i < found.Count; ++i)
            {
                running += weights[i];
                if (running > target)
                {
                    chosen = i;
                    break;
                }
            }
            double[] slopes = new double[6];
            double areaDensity;
            Vector3<double> p;
            double ownArea;
            double ownWeight;
            if (!SpecularNeeTriangle(o, found[chosen], pv, pl, slopes, &ownWeight, &ownArea) ||
                !SpecularNeeSampleInside(o, found[chosen], pv, pl, u0, u1, &p, &areaDensity))
            {
                return false;
            }
            *point = new Point3f((Float)p.x, (Float)p.y, (Float)p.z);
            *divisor = ownWeight / total * areaDensity;
            return *divisor > 0 && !double.IsNaN(*divisor) && !double.IsInfinity(*divisor);
        }

        // The density over the area of the object that the weights take for the point `at` of the object, for the connection of pv to pl of the
        // light: 0 where pv is outside the box of the triangle of the point. With every node gone into it is the density of SpecularNeeSampleBounded;
        // with nodes left out by chance, the one of the tree of the triangles (SpecularNeeDensity)
        public unsafe double SpecularNeeDensityBounded(ManifoldTracer tracer, CasterKey key, Light light, SpecularNeeLightRay lightRay, Point3f pvPoint, Point3f plPoint, Point3f at)
        {
            SpecularNeeObject o = SpecularNeeEntry(tracer, key);
            if (!o.valid)
            {
                return 0;
            }
            Vector3<double> pv = new Vector3<double>(pvPoint), pl = new Vector3<double>(plPoint), q = new Vector3<double>(at);
            double b2;
            double b1;
            double b0;
            int triangle;
            int leafIndex;
            if (!SpecularNeeLocate(o, q, &leafIndex, &triangle, &b0, &b1, &b2))
            {
                return 0;
            }
            SpecularNeeBounds bounds = SpecularNeeBoundsEntry(tracer, key, o, light, lightRay);
            int entry = SpecularNeeEntryOf(o, triangle, pv, pl);
            if (entry < 0 || bounds.boxes[entry] == null || !InsideBox(bounds.boxes[entry], pv))
            {
                return 0;
            }
            if (specularNeePrune > 0)
            {
                return SpecularNeeDensity(tracer, key, pvPoint, plPoint, at);
            }
            List<int> found = new List<int>();
            List<double> weights = new List<double>();
            SpecularNeeCandidates(o, bounds, pv, pl, null, found, weights);
            double total = 0, own = 0;
            for (int i = 0; i < found.Count; ++i)
            {
                total += weights[i];
                if (found[i] == triangle)
                {
                    own = weights[i];
                }
            }
            if (!(total > 0) || !(own > 0))
            {
                return 0;
            }
            return own / total * SpecularNeeDensityInside(o, triangle, pv, pl, b0, b1, b2);
        }
    }
}
