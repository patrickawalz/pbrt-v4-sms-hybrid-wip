// (not in pbrt-v4) Focal path guiding: Rath, Yazici and Slusallek, "Focal Path Guiding for Light Transport Simulation", SIGGRAPH 2023.
//
// Light that passes through a small region of space (a pinhole, the focus of a lens or a mirror, the virtual image behind a glossy
// surface) is found by sampling points of that region: a density over space, piecewise constant on the leaves of an octree, is learnt
// from the segments of the paths (the light that a segment carries is spread along it), and narrows on the focal points over the
// iterations because the leaves that many bright segments cross are refined. A direction is drawn by drawing a point from the
// density and going towards it; its density over directions is the integral of the density along the ray, times t^2.
//
// Two fields: the converging one for focal points in front of the point (on the segment, or beyond its end where the end is glossy),
// the diverging one for virtual images behind the point, sampled by going away from the drawn point.
//
// Written from the paper; the authors' implementation (Mitsuba 0.6, GPL 3: focal_guiding.h, focal_path.cpp) gave the constants (the
// threshold of a thousandth of the weight, the decay of a half, 14 levels, the glossiness of 0.3), the traversal order of the octree
// and the rule that shares the samples between the two fields by their weights.
//
// Here the fields are a guiding distribution like those of Open PGL (FocalSurfaceDistribution, FocalVolumeDistribution: the mixture
// of the distribution of the field of Open PGL at the point, where it has one, and the two focal fields), so they go wherever those
// go: integralvolpath, integralbdpt and vcm, with the mixture of the scattering function or with resampling, plain and polarised.

using System;
using System.Collections.Generic;
using System.Threading;

namespace pbrt
{
    // The density over space of one focal field
    public sealed class FocalOrthtree
    {
        public struct Child
        {
            // (the index of the node of the child, or 0 for a leaf)
            public int index;
            public double accumulator;
            public double densityTimesVolume;
            public Float density;
        }

        public sealed class Node
        {
            public Child[] children = new Child[8];
        }

        public Float threshold = 0.001f;
        public Float decay = 0.5f;
        public int maxDepth = 14;

        private List<Node> nodes = new List<Node>();
        private Bounds3f bounds;
        private double rootChildVolume;
        private double rootWeight;
        private double splittingThreshold;
        private bool[] keepNodes;

        public FocalOrthtree(Bounds3f bounds)
        {
            this.bounds = bounds;
            nodes.Add(new Node());
            Build();
        }

        public int NodeCount()
        {
            return nodes.Count;
        }

        // The weight of the field (the sum of what its leaves gathered), which also sets the threshold of the build
        public double SumDensities()
        {
            Vector3f extent = bounds.Diagonal();
            double volume = Math.Abs((double)extent.x * extent.y * extent.z);
            if (volume == 0)
            {
                return 0;
            }
            rootChildVolume = Math.Min(volume, 1e+20) / 8;
            rootWeight = SumDensities(0, out double rootAccumulator, rootChildVolume);
            splittingThreshold = threshold * rootWeight;
            return splittingThreshold;
        }

        private double SumDensities(int index, out double accumulator, double childVolume)
        {
            double sum = 0;
            accumulator = 0;
            Child[] children = nodes[index].children;
            for (int stratum = 0; stratum < 8; ++stratum)
            {
                // (a leaf that gathered nothing keeps a little, so that no density is zero)
                children[stratum].accumulator = Math.Max(children[stratum].accumulator, 1e-20);
                accumulator += children[stratum].accumulator;
                children[stratum].densityTimesVolume = children[stratum].accumulator;
                if (children[stratum].index != 0)
                {
                    children[stratum].densityTimesVolume = SumDensities(children[stratum].index, out children[stratum].accumulator, childVolume / 8);
                }
                sum += children[stratum].densityTimesVolume;
            }
            return sum;
        }

        public void Build()
        {
            SumDensities();
            Build(splittingThreshold);
        }

        // The densities of the next iteration from what the leaves gathered: a leaf with more than the threshold is split, a node with
        // less becomes a leaf
        public void Build(double threshold)
        {
            splittingThreshold = threshold;
            if (rootChildVolume == 0 || !(rootWeight > 0))
            {
                return;
            }
            keepNodes = new bool[nodes.Count];
            Array.Fill(keepNodes, true);
            Build(0, 0, rootChildVolume);
            PruneTree();
        }

        private void Build(int index, int currentDepth, double childVolume)
        {
            for (int stratum = 0; stratum < 8; ++stratum)
            {
                double accumulator = nodes[index].children[stratum].accumulator;
                double densityTimesVolume = nodes[index].children[stratum].densityTimesVolume;
                double density = densityTimesVolume / childVolume;
                bool wasLeafBefore = nodes[index].children[stratum].index == 0;
                bool isLeafNow = currentDepth >= maxDepth || densityTimesVolume <= splittingThreshold;
                if (wasLeafBefore && !isLeafNow)
                {
                    int newNodeIndex = nodes.Count;
                    Node created = new Node();
                    for (int k = 0; k < 8; ++k)
                    {
                        created.children[k].accumulator = accumulator / 8;
                        created.children[k].densityTimesVolume = densityTimesVolume / 8;
                    }
                    nodes.Add(created);
                    nodes[index].children[stratum].index = newNodeIndex;
                }
                if (!wasLeafBefore && isLeafNow)
                {
                    Discard(nodes[index].children[stratum].index);
                    nodes[index].children[stratum].index = 0;
                }
                if (!isLeafNow)
                {
                    Build(nodes[index].children[stratum].index, currentDepth + 1, childVolume / 8);
                }
                nodes[index].children[stratum].density = (Float)(density / rootWeight);
                nodes[index].children[stratum].accumulator *= decay;
            }
        }

        // (the authors' code drops the node alone and leaves the nodes below it in the list)
        private void Discard(int index)
        {
            if (index < keepNodes.Length)
            {
                keepNodes[index] = false;
            }
            for (int stratum = 0; stratum < 8; ++stratum)
            {
                if (nodes[index].children[stratum].index != 0)
                {
                    Discard(nodes[index].children[stratum].index);
                }
            }
        }

        private void PruneTree()
        {
            int[] remapping = new int[nodes.Count];
            int currentIndex = 0;
            for (int i = 0; i < nodes.Count; ++i)
            {
                remapping[i] = currentIndex;
                if (i >= keepNodes.Length || keepNodes[i])
                {
                    ++currentIndex;
                }
            }
            if (currentIndex == nodes.Count)
            {
                return;
            }
            List<Node> kept = new List<Node>(currentIndex);
            for (int i = 0; i < nodes.Count; ++i)
            {
                if (i < keepNodes.Length && !keepNodes[i])
                {
                    continue;
                }
                Node node = nodes[i];
                for (int stratum = 0; stratum < 8; ++stratum)
                {
                    node.children[stratum].index = remapping[node.children[stratum].index];
                }
                kept.Add(node);
            }
            nodes = kept;
        }

        // The integral of t^2 between two distances: what a piece of constant density along a ray gives to the density of its direction
        private static double Segment(double tNear, double tFar)
        {
            return (tFar * tFar * tFar - tNear * tNear * tNear) * (1.0 / 3.0);
        }

        // The leaves that a ray crosses, in order, with the distances where it enters and leaves each (the parametric traversal of
        // Revelles et al.: the ray is mirrored so that its direction is positive, `a` holds the mirrored dimensions)
        private struct Traversal
        {
            public int a;
            public double tNearX, tNearY, tNearZ, tFarX, tFarY, tFarZ;

            public Traversal(Bounds3f bounds, Point3f origin, Vector3f direction)
            {
                a = 0;
                double ox = origin.x, oy = origin.y, oz = origin.z, dx = direction.x, dy = direction.y, dz = direction.z;
                if (dx == 0)
                {
                    dx = 1e-10;
                }
                if (dy == 0)
                {
                    dy = 1e-10;
                }
                if (dz == 0)
                {
                    dz = 1e-10;
                }
                if (dx < 0)
                {
                    ox = ((double)bounds.pMax.x + bounds.pMin.x) - ox;
                    dx = -dx;
                    a |= 1;
                }
                if (dy < 0)
                {
                    oy = ((double)bounds.pMax.y + bounds.pMin.y) - oy;
                    dy = -dy;
                    a |= 2;
                }
                if (dz < 0)
                {
                    oz = ((double)bounds.pMax.z + bounds.pMin.z) - oz;
                    dz = -dz;
                    a |= 4;
                }
                tNearX = (bounds.pMin.x - ox) / dx;
                tNearY = (bounds.pMin.y - oy) / dy;
                tNearZ = (bounds.pMin.z - oz) / dz;
                tFarX = (bounds.pMax.x - ox) / dx;
                tFarY = (bounds.pMax.y - oy) / dy;
                tFarZ = (bounds.pMax.z - oz) / dz;
            }

            public double MaxT()
            {
                return Math.Min(tFarX, Math.Min(tFarY, tFarZ));
            }
        }

        private interface ILeafVisitor
        {
            void Leaf(Node node, int stratum, double tNear, double tFar);
        }

        private struct PdfVisitor : ILeafVisitor
        {
            public double sum;

            public void Leaf(Node node, int stratum, double tNear, double tFar)
            {
                sum += node.children[stratum].density * Segment(tNear, tFar);
            }
        }

        private struct SplatVisitor : ILeafVisitor
        {
            public double weight;

            public void Leaf(Node node, int stratum, double tNear, double tFar)
            {
                double amount = weight * (tFar - tNear);
                if (double.IsNaN(amount) || double.IsInfinity(amount) || amount < 0)
                {
                    return;
                }
                // (an atomic add: the threads of a pass splat at once)
                ref double accumulator = ref node.children[stratum].accumulator;
                double seen = Volatile.Read(ref accumulator);
                while (true)
                {
                    double before = Interlocked.CompareExchange(ref accumulator, seen + amount, seen);
                    if (before == seen)
                    {
                        break;
                    }
                    seen = before;
                }
            }
        }

        private void Traverse<V>(ref V visitor, int nodeIndex, int a, double nearX, double nearY, double nearZ, double farX, double farY, double farZ, double tMax)
            where V : struct, ILeafVisitor
        {
            if (Math.Min(farX, Math.Min(farY, farZ)) < 0)
            {
                return;
            }
            if (Math.Max(nearX, Math.Max(nearY, nearZ)) > tMax)
            {
                return;
            }
            double midX = (nearX + farX) / 2, midY = (nearY + farY) / 2, midZ = (nearZ + farZ) / 2;
            // (the child that the ray is in before it enters the node: the one of the corner that it comes from; the children that the
            // ray does not cross on its way are passed over by the test of their distances)
            int currNode = 0;
            Node node = nodes[nodeIndex];
            do
            {
                double childNearX = (currNode & 1) != 0 ? midX : nearX, childFarX = (currNode & 1) != 0 ? farX : midX;
                double childNearY = (currNode & 2) != 0 ? midY : nearY, childFarY = (currNode & 2) != 0 ? farY : midY;
                double childNearZ = (currNode & 4) != 0 ? midZ : nearZ, childFarZ = (currNode & 4) != 0 ? farZ : midZ;
                int stratum = a ^ currNode;
                if (node.children[stratum].index == 0)
                {
                    double t0 = Math.Max(childNearX, Math.Max(childNearY, childNearZ));
                    double t1 = Math.Min(childFarX, Math.Min(childFarY, childFarZ));
                    if (t1 >= 0 && t0 < t1 && t0 < tMax)
                    {
                        visitor.Leaf(node, stratum, Math.Max(t0, 0), Math.Min(t1, tMax));
                    }
                }
                else
                {
                    Traverse(ref visitor, node.children[stratum].index, a, childNearX, childNearY, childNearZ, childFarX, childFarY, childFarZ, tMax);
                }
                // (the next child is across the plane that the ray leaves this one through; across a plane of the node itself, the end)
                int exitDimension = childFarX < childFarY ? (childFarX < childFarZ ? 0 : 2) : (childFarY < childFarZ ? 1 : 2);
                int flag = 1 << exitDimension;
                currNode = (currNode & flag) != 0 ? 8 : (currNode | flag);
            } while (currNode < 8);
        }

        // The density of a direction from a point: the integral of the density over space along the ray, times t^2
        public Float Pdf(Point3f origin, Vector3f direction)
        {
            Traversal traversal = new Traversal(bounds, origin, direction);
            PdfVisitor visitor = new PdfVisitor();
            double tMax = double.PositiveInfinity;
            if (Math.Max(traversal.tNearX, Math.Max(traversal.tNearY, traversal.tNearZ)) < traversal.MaxT())
            {
                Traverse(ref visitor, 0, traversal.a, traversal.tNearX, traversal.tNearY, traversal.tNearZ, traversal.tFarX, traversal.tFarY, traversal.tFarZ, tMax);
            }
            return double.IsNaN(visitor.sum) || double.IsInfinity(visitor.sum) ? 0 : (Float)visitor.sum;
        }

        // What a segment carries, spread evenly along it (up to the distance, or to where the ray leaves the field)
        public void Splat(Point3f origin, Vector3f direction, Float distance, Float contribution)
        {
            if (Float.IsNaN(contribution) || Float.IsInfinity(contribution) || !(contribution > 0))
            {
                return;
            }
            Traversal traversal = new Traversal(bounds, origin, direction);
            double length = Math.Min(distance, traversal.MaxT());
            if (!(length > 0) || double.IsInfinity(length))
            {
                return;
            }
            SplatVisitor visitor = new SplatVisitor();
            visitor.weight = contribution / length;
            if (Math.Max(traversal.tNearX, Math.Max(traversal.tNearY, traversal.tNearZ)) < traversal.MaxT())
            {
                Traverse(ref visitor, 0, traversal.a, traversal.tNearX, traversal.tNearY, traversal.tNearZ, traversal.tFarX, traversal.tFarY, traversal.tFarZ, length);
            }
        }

        // A point drawn from the density: down the tree by the densities of the children, one dimension at a time, then uniform in the leaf
        public Point3f SamplePoint(Float u0, Float u1, Float u2)
        {
            Span<Float> sample = stackalloc Float[3] { u0, u1, u2 };
            Span<Float> point = stackalloc Float[3] { 0, 0, 0 };
            Float stepsize = 1;
            int nodeIndex = 0;
            do
            {
                Child[] children = nodes[nodeIndex].children;
                int childIndex = 0;
                for (int dim = 0; dim < 3; ++dim)
                {
                    Float p0 = 0, p1 = 0;
                    for (int child = 0; child < (1 << (3 - dim)); ++child)
                    {
                        int ci = (child << dim) | childIndex;
                        if ((child & 1) == 0)
                        {
                            p0 += children[ci].density;
                        }
                        else
                        {
                            p1 += children[ci].density;
                        }
                    }
                    p0 = p0 + p1 > 0 ? p0 / (p0 + p1) : 0.5f;
                    int slab = sample[dim] >= p0 ? 1 : 0;
                    childIndex |= slab << dim;
                    if (slab != 0)
                    {
                        point[dim] += stepsize / 2;
                        sample[dim] = (sample[dim] - p0) / (1 - p0);
                    }
                    else
                    {
                        sample[dim] = sample[dim] / p0;
                    }
                    if (!(sample[dim] < 1))
                    {
                        sample[dim] = MathF.BitDecrement(1.0f);
                    }
                    if (!(sample[dim] >= 0))
                    {
                        sample[dim] = 0;
                    }
                }
                nodeIndex = children[childIndex].index;
                stepsize /= 2;
            } while (nodeIndex != 0);
            Vector3f extent = bounds.Diagonal();
            return new Point3f(bounds.pMin.x + (point[0] + sample[0] * stepsize) * extent.x, bounds.pMin.y + (point[1] + sample[1] * stepsize) * extent.y,
                               bounds.pMin.z + (point[2] + sample[2] * stepsize) * extent.z);
        }
    }

    // The two focal fields of a scene
    public sealed class FocalField
    {
        public FocalOrthtree converging;
        public FocalOrthtree diverging;
        public Float divergeProbability = 0.5f;
        // (the fields are sampled once they have been built from the samples of an iteration)
        public bool ready;
        public int iteration;
        public double buildSeconds;
        // The end of a segment at a surface smoother than this may hide a virtual image beyond it (Ruppert et al. 2020)
        public const Float GlossyRoughness = 0.3f;

        [ThreadStatic] private static RNG threadRng;
        [ThreadStatic] private static bool threadRngSeeded;

        public FocalField(Bounds3f sceneBounds, Float threshold, int maxDepth, Float decay)
        {
            // (a little larger than the scene, so that the points on its faces are inside)
            Vector3f pad = sceneBounds.Diagonal() * 0.001f + new Vector3f(1e-4f, 1e-4f, 1e-4f);
            Bounds3f bounds = new Bounds3f(sceneBounds.pMin - pad, sceneBounds.pMax + pad);
            converging = new FocalOrthtree(bounds);
            diverging = new FocalOrthtree(bounds);
            converging.threshold = threshold;
            diverging.threshold = threshold;
            converging.maxDepth = maxDepth;
            diverging.maxDepth = maxDepth;
            converging.decay = decay;
            diverging.decay = decay;
        }

        // A direction from a point: towards a point of the converging field, or away from one of the diverging field. u chooses the field.
        public Vector3f Sample(Point3f origin, Float u)
        {
            // (the three numbers of the point are the thread's own: the callers have two for a direction)
            if (!threadRngSeeded)
            {
                threadRng = new RNG((ulong)Environment.CurrentManagedThreadId * 0x9E3779B97F4A7C15UL + (ulong)DateTime.UtcNow.Ticks, (ulong)Environment.CurrentManagedThreadId);
                threadRngSeeded = true;
            }
            RNG rng = threadRng;
            bool isDiverging = u < divergeProbability;
            FocalOrthtree tree = isDiverging ? diverging : converging;
            Float u0 = rng.Uniform<Float>(), u1 = rng.Uniform<Float>(), u2 = rng.Uniform<Float>();
            threadRng = rng;
            Point3f target = tree.SamplePoint(u0, u1, u2);
            Vector3f direction = target - origin;
            Float length = Length(direction);
            if (!(length > 0))
            {
                return new Vector3f(0, 0, 1);
            }
            direction /= length;
            return isDiverging ? -direction : direction;
        }

        public Float Pdf(Point3f origin, Vector3f direction)
        {
            Float pdf = 0;
            if (divergeProbability < 1)
            {
                pdf += (1 - divergeProbability) * converging.Pdf(origin, direction);
            }
            if (divergeProbability > 0)
            {
                pdf += divergeProbability * diverging.Pdf(origin, -direction);
            }
            return pdf;
        }

        // A segment of a path, from a point in a direction over a distance, with the light of the pixel that it carried. glossyEnd: the
        // segment ends at a glossy surface, beyond which a virtual image may lie: the whole ray is splatted, and the ray behind the
        // point for the diverging field
        public void Splat(Point3f origin, Vector3f direction, Float distance, Float contribution, bool glossyEnd)
        {
            converging.Splat(origin, direction, glossyEnd ? Float.PositiveInfinity : distance, contribution);
            if (glossyEnd)
            {
                diverging.Splat(origin, -direction, Float.PositiveInfinity, contribution);
            }
        }

        // Between the iterations. The two fields are refined with one threshold (of the sum of their weights), and the samples are
        // shared between them by their weights.
        public void Build()
        {
            DateTime start = DateTime.UtcNow;
            double convergingThreshold = converging.SumDensities();
            double divergingThreshold = diverging.SumDensities();
            double threshold = convergingThreshold + divergingThreshold;
            divergeProbability = divergingThreshold == 0 ? 0 : (Float)(divergingThreshold / (divergingThreshold + convergingThreshold));
            converging.Build(threshold);
            diverging.Build(threshold);
            ++iteration;
            ready = true;
            buildSeconds += (DateTime.UtcNow - start).TotalSeconds;
        }

        private static Float Length(Vector3f v)
        {
            return MathF.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
        }
    }

    // The guiding distribution of a surface point with the focal fields: the mixture of the distribution of Open PGL's field at the
    // point (none where the field has no fit there) and the focal fields
    public sealed class FocalSurfaceDistribution : openpgl.ISurfaceSamplingDistribution
    {
        public FocalField field;
        public openpgl.ISurfaceSamplingDistribution inner;
        public Point3f origin;
        // (the share of the samples that go to the focal fields)
        public Float fraction;

        public override void init(in openpgl.ParallaxAwareVonMisesFisherMixture distribution, openpgl.Vector3 samplePosition)
        {
        }

        public override void applyCosineProduct(openpgl.Vector3 normal)
        {
            if (inner != null)
            {
                inner.applyCosineProduct(normal);
            }
        }

        public override bool supportsApplyCosineProduct()
        {
            return inner != null && inner.supportsApplyCosineProduct();
        }

        public override openpgl.Vector3 sample(openpgl.Vector2 sample)
        {
            if (inner != null && sample.x >= fraction)
            {
                return inner.sample(new openpgl.Vector2((sample.x - fraction) / (1 - fraction), sample.y));
            }
            Vector3f direction = field.Sample(origin, sample.y);
            return new openpgl.Vector3(direction.x, direction.y, direction.z);
        }

        public override float pdf(openpgl.Vector3 dir)
        {
            Float focal = field.Pdf(origin, new Vector3f(dir.x, dir.y, dir.z));
            return inner != null ? (1 - fraction) * inner.pdf(dir) + fraction * focal : focal;
        }

        public override float samplePdf(openpgl.Vector2 sample, out openpgl.Vector3 dir)
        {
            dir = this.sample(sample);
            return pdf(dir);
        }

        public override float pdfLi(openpgl.Vector3 dir)
        {
            Float focal = field.Pdf(origin, new Vector3f(dir.x, dir.y, dir.z));
            return inner != null ? (1 - fraction) * inner.pdfLi(dir) + fraction * focal : focal;
        }

        public override float volumeScatterProbability(openpgl.Vector3 dir)
        {
            return inner != null ? inner.volumeScatterProbability(dir) : float.NaN;
        }

        public override openpgl.Vector3 incomingRadiance(openpgl.Vector3 dir, bool directLightMIS)
        {
            return inner != null ? inner.incomingRadiance(dir, directLightMIS) : new openpgl.Vector3(float.NaN);
        }

        public override openpgl.Vector3 outgoingRadiance(openpgl.Vector3 dir)
        {
            return inner != null ? inner.outgoingRadiance(dir) : new openpgl.Vector3(float.NaN);
        }

        public override openpgl.Vector3 irradiance(openpgl.Vector3 normal, bool directLightMIS)
        {
            return inner != null ? inner.irradiance(normal, directLightMIS) : new openpgl.Vector3(float.NaN);
        }

        public override bool validate()
        {
            return inner == null || inner.validate();
        }

        public override void clear()
        {
            inner = null;
        }

        public override string toString()
        {
            return "FocalSurfaceDistribution [" + (inner != null ? inner.toString() : "") + "]";
        }

        public override void setRegion(openpgl.IRegion region)
        {
            if (inner != null)
            {
                inner.setRegion(region);
            }
        }

        public override openpgl.IRegion getRegion()
        {
            return inner != null ? inner.getRegion() : null;
        }
    }

    // The same for a point of a medium
    public sealed class FocalVolumeDistribution : openpgl.IVolumeSamplingDistribution
    {
        public FocalField field;
        public openpgl.IVolumeSamplingDistribution inner;
        public Point3f origin;
        public Float fraction;

        public override void init(in openpgl.ParallaxAwareVonMisesFisherMixture distribution, openpgl.Vector3 samplePosition)
        {
        }

        public override openpgl.Vector3 sample(openpgl.Vector2 sample)
        {
            if (inner != null && sample.x >= fraction)
            {
                return inner.sample(new openpgl.Vector2((sample.x - fraction) / (1 - fraction), sample.y));
            }
            Vector3f direction = field.Sample(origin, sample.y);
            return new openpgl.Vector3(direction.x, direction.y, direction.z);
        }

        public override float pdf(openpgl.Vector3 dir)
        {
            Float focal = field.Pdf(origin, new Vector3f(dir.x, dir.y, dir.z));
            return inner != null ? (1 - fraction) * inner.pdf(dir) + fraction * focal : focal;
        }

        public override float samplePdf(openpgl.Vector2 sample, out openpgl.Vector3 dir)
        {
            dir = this.sample(sample);
            return pdf(dir);
        }

        public override float pdfLi(openpgl.Vector3 dir)
        {
            Float focal = field.Pdf(origin, new Vector3f(dir.x, dir.y, dir.z));
            return inner != null ? (1 - fraction) * inner.pdfLi(dir) + fraction * focal : focal;
        }

        public override float volumeScatterProbability(openpgl.Vector3 dir)
        {
            return inner != null ? inner.volumeScatterProbability(dir) : float.NaN;
        }

        public override openpgl.Vector3 incomingRadiance(openpgl.Vector3 dir, bool directLightMIS)
        {
            return inner != null ? inner.incomingRadiance(dir, directLightMIS) : new openpgl.Vector3(float.NaN);
        }

        public override openpgl.Vector3 outgoingRadiance(openpgl.Vector3 dir)
        {
            return inner != null ? inner.outgoingRadiance(dir) : new openpgl.Vector3(float.NaN);
        }

        public override openpgl.Vector3 inScatteredRadiance(openpgl.Vector3 dir, float g, bool directLightMIS)
        {
            return inner != null ? inner.inScatteredRadiance(dir, g, directLightMIS) : new openpgl.Vector3(float.NaN);
        }

        public override openpgl.Vector3 fluence(bool directLightMIS)
        {
            return inner != null ? inner.fluence(directLightMIS) : new openpgl.Vector3(float.NaN);
        }

        public override bool validate()
        {
            return inner == null || inner.validate();
        }

        public override void clear()
        {
            inner = null;
        }

        public override void applySingleLobeHenyeyGreensteinProduct(openpgl.Vector3 dir, float meanCosine)
        {
            if (inner != null)
            {
                inner.applySingleLobeHenyeyGreensteinProduct(dir, meanCosine);
            }
        }

        public override bool supportsApplySingleLobeHenyeyGreensteinProduct()
        {
            return inner != null && inner.supportsApplySingleLobeHenyeyGreensteinProduct();
        }

        public override string toString()
        {
            return "FocalVolumeDistribution [" + (inner != null ? inner.toString() : "") + "]";
        }

        public override void setRegion(openpgl.IRegion region)
        {
            if (inner != null)
            {
                inner.setRegion(region);
            }
        }

        public override openpgl.IRegion getRegion()
        {
            return inner != null ? inner.getRegion() : null;
        }
    }

}  // namespace pbrt
