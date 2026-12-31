// (not in pbrt-v4) Efficiency-aware Russian roulette and splitting: Rath, Grittmann, Herholz, Weier and Slusallek, "EARS: Efficiency-Aware
// Russian Roulette and Splitting", ACM Transactions on Graphics 41(4), 2022.
//
// A path that arrives at a surface is ended by roulette or split into several, by a factor that maximises the efficiency of the image
// (one over variance times cost). The factor of a point is, with T the weight of the path over the estimate of the pixel,
//
//     s = sqrt(T^2 * M / c) * sqrt(C / E)
//
// where M is the second moment (to end paths) or the variance (to split them) of one sample of the light that the point reflects, c
// the cost of that sample, and C and E the cost and the squared relative error of a pixel sample over the image. M and c are learnt
// in a cache over the scene (an octree whose leaves hold 4 x 4 bins of the direction that the path arrives in), C and E over the
// image, in iterations: each iteration renders with the factors of the one before.
//
// Written from the paper; the authors' implementation (a recursive path tracer for Mitsuba 0.6, GPL 3) gave the constants (the
// weights of the leaves, the bounds of the factor, the outliers left out of the image average) and the rule that chooses between the
// second moment and the variance.
//
// The integrator here is a loop, not a recursion: a split leaves copies of the state of the path as it was when it left the point
// before, and each copy walks the same ray to the same point again and goes on from there with its own samples (integralvolpath.cs).
// That needs the point to be the same for every copy, so paths are split only at a surface that they reached through empty space; in
// a medium the factor is at most one.

using System;
using System.Collections.Generic;

using static pbrt.pbrt;
using PAttenuation = pbrt.PolarisedLightSystem.Attenuation;

namespace pbrt
{
    // The cache of the light that points reflect: the moments of one sample of it and its cost
    public sealed class EarsCache
    {
        public const int HistogramResolution = 4;
        public const int BinCount = HistogramResolution * HistogramResolution;
        public const double MinimumLeafWeightForSampling = 40000;
        public const double MinimumLeafWeightForTraining = 20000;

        public struct Training
        {
            public double weight;
            public double firstMoment;
            public double secondMoment;
            public double cost;
        }

        public struct Sampling
        {
            public bool valid;
            public bool learnt;
            public Float lrEstimate;
            // (second moment over cost, and variance over cost)
            public Float earsFactorR;
            public Float earsFactorS;
        }

        public sealed class Node
        {
            // (per child: the index of its node, or 0 for a leaf)
            public int[] child = new int[8];
            public Training[] training = new Training[8 * BinCount];
            public Sampling[] sampling = new Sampling[8 * BinCount];
        }

        private List<Node> nodes = new List<Node>();
        private Bounds3f bounds;

        public EarsCache(Bounds3f bounds)
        {
            this.bounds = bounds;
            nodes.Add(new Node());
            for (int stratum = 0; stratum < 8; ++stratum)
            {
                nodes[0].child[stratum] = SplitNodeIfNecessary(8 * MinimumLeafWeightForSampling);
            }
        }

        public int NodeCount()
        {
            return nodes.Count;
        }

        private int SplitNodeIfNecessary(double weight)
        {
            if (weight < MinimumLeafWeightForTraining)
            {
                return 0;
            }
            int newNodeIndex = nodes.Count;
            nodes.Add(new Node());
            for (int stratum = 0; stratum < 8; ++stratum)
            {
                int newChildIndex = SplitNodeIfNecessary(weight / 8);
                nodes[newNodeIndex].child[stratum] = newChildIndex;
            }
            return newNodeIndex;
        }

        private Training[] Build(int index, bool needsSplitting)
        {
            Training[] sum = new Training[BinCount];
            for (int stratum = 0; stratum < 8; ++stratum)
            {
                Node node = nodes[index];
                if (node.child[stratum] == 0)
                {
                    if (needsSplitting)
                    {
                        double maxTrainingWeight = 0;
                        for (int bin = 0; bin < BinCount; ++bin)
                        {
                            maxTrainingWeight = Math.Max(maxTrainingWeight, node.training[stratum * BinCount + bin].weight);
                        }
                        node.child[stratum] = SplitNodeIfNecessary(maxTrainingWeight);
                    }
                }
                else
                {
                    Training[] built = Build(node.child[stratum], needsSplitting);
                    for (int bin = 0; bin < BinCount; ++bin)
                    {
                        node.training[stratum * BinCount + bin] = built[bin];
                    }
                }
                for (int bin = 0; bin < BinCount; ++bin)
                {
                    int slot = stratum * BinCount + bin;
                    Training training = node.training[slot];
                    sum[bin].weight += training.weight;
                    sum[bin].firstMoment += training.firstMoment;
                    sum[bin].secondMoment += training.secondMoment;
                    sum[bin].cost += training.cost;
                    LearnFrom(ref node.sampling[slot], training);
                    // (the next iteration learns from its own samples alone)
                    node.training[slot] = default;
                }
            }
            return sum;
        }

        private static void LearnFrom(ref Sampling sampling, Training training)
        {
            sampling.valid = training.weight >= MinimumLeafWeightForSampling;
            if (training.weight > 0)
            {
                double first = training.firstMoment / training.weight;
                double second = training.secondMoment / training.weight;
                double cost = training.cost / training.weight;
                sampling.learnt = true;
                sampling.lrEstimate = (Float)first;
                if (cost > 0)
                {
                    sampling.earsFactorR = (Float)(second / cost);
                    sampling.earsFactorS = (Float)(Math.Max(second - first * first, 0) / cost);
                }
                else
                {
                    sampling.earsFactorR = 0;
                    sampling.earsFactorS = 0;
                }
            }
        }

        // Between the iterations: the factors of the next iteration from the samples of the last, and the tree refined where it has
        // many samples
        public void Build(bool needsSplitting)
        {
            Build(0, needsSplitting);
        }

        public static int DirectionBin(Vector3f d)
        {
            if (Float.IsNaN(d.x + d.y + d.z) || Float.IsInfinity(d.x + d.y + d.z))
            {
                return 0;
            }
            Float cosTheta = MathF.Min(MathF.Max(d.z, -1), 1);
            Float phi = MathF.Atan2(d.y, d.x);
            while (phi < 0)
            {
                phi += 2 * MathF.PI;
            }
            Float x = (cosTheta + 1) / 2, y = phi / (2 * MathF.PI);
            return Math.Min((int)(x * HistogramResolution), HistogramResolution - 1) + Math.Min((int)(y * HistogramResolution), HistogramResolution - 1) * HistogramResolution;
        }

        // The factors for a point (of the deepest node on the way to its leaf that has enough samples, or of the root's child), and the
        // leaf that takes its samples
        public Sampling Lookup(Point3f p, int bin, out Node trainingNode, out int trainingSlot)
        {
            Vector3f extent = bounds.Diagonal();
            Float x = extent.x > 0 ? (p.x - bounds.pMin.x) / extent.x : 0.5f;
            Float y = extent.y > 0 ? (p.y - bounds.pMin.y) / extent.y : 0.5f;
            Float z = extent.z > 0 ? (p.z - bounds.pMin.z) / extent.z : 0.5f;
            x = ClampTo(x, 0, 0.99999f);
            y = ClampTo(y, 0, 0.99999f);
            z = ClampTo(z, 0, 0.99999f);
            Sampling sampling = default;
            int current = 0;
            while (true)
            {
                int stratum = 0;
                if (x >= 0.5f)
                {
                    stratum |= 1;
                    x = x * 2 - 1;
                }
                else
                {
                    x = x * 2;
                }
                if (y >= 0.5f)
                {
                    stratum |= 2;
                    y = y * 2 - 1;
                }
                else
                {
                    y = y * 2;
                }
                if (z >= 0.5f)
                {
                    stratum |= 4;
                    z = z * 2 - 1;
                }
                else
                {
                    z = z * 2;
                }
                Node node = nodes[current];
                int slot = stratum * BinCount + bin;
                if (current == 0 || node.sampling[slot].valid)
                {
                    sampling = node.sampling[slot];
                }
                if (node.child[stratum] == 0)
                {
                    trainingNode = node;
                    trainingSlot = slot;
                    return sampling;
                }
                current = node.child[stratum];
            }
        }

        public static void Splat(Node node, int slot, double sum, double sumSquares, double cost, double weight)
        {
            lock (node)
            {
                node.training[slot].firstMoment += sum;
                node.training[slot].secondMoment += sumSquares;
                node.training[slot].cost += cost;
                node.training[slot].weight += weight;
            }
        }

        private static Float ClampTo(Float v, Float low, Float high)
        {
            return v < low ? low : (v > high ? high : v);
        }
    }

    // A point where a path was ended or split: the samples of the light that it reflects, one per copy of the path that left it
    public sealed class EarsVertex
    {
        public EarsCache.Node node;
        public int slot;
        public int copies;
        public int done;
        // (what turns light of the pixel into light that the point reflects: one over the weight of a copy that leaves the point)
        public double scale;
        public double sum, sumSquares, cost;
    }

    // One copy of the path at a point, and the copy of the point before that it descends from
    public sealed class EarsBranch
    {
        public EarsVertex vertex;
        public EarsBranch parent;
        public double sum, cost;
        // (the copies of the path, running or waiting, that descend from this one)
        public int live;
    }

    // A copy of a path that waits: the state of the path as it left the point before the split
    public sealed class EarsClone
    {
        public EarsBranch branch;
        public Float factor;
        public RayDifferential ray;
        public SampledSpectrum beta;
        public PAttenuation relative;
        public int depth;
        public Float p_b, etaScale, surfaceShade;
        public bool straightToLightCounts, specularBounce, anyNonSpecularBounces;
        public LightSampleContext prevIntrCtx;
        public ScEnsembleBxDF prevEnsemble;
        public int volumeCollisions;
        public SampledWavelengths lambda;
        public BoundaryStack stack;
        public VolumeContext ctx;
    }

    // The bookkeeping of the paths of one pixel sample (one per thread)
    public sealed class EarsPath
    {
        public Ears owner;
        public Point2i pixel;
        public Float pixelEstimate;
        public EarsBranch chain;
        public Stack<EarsClone> waiting = new Stack<EarsClone>();
        public double mark;
        public double cost;
        // (the state of the path at the top of the loop of the integrator, for the copies that a split leaves)
        public EarsClone top = new EarsClone();
        public bool topInVacuum;
        // (a copy on its way to the point where it was split off)
        public EarsClone arriving;
        public int iterationsSinceResume;

        // The light that the pixel gathered since the last call belongs to the copies in the chain
        public void Flush(Float light)
        {
            double gathered = light - mark;
            mark = light;
            if (gathered != 0 && !double.IsNaN(gathered) && !double.IsInfinity(gathered))
            {
                for (EarsBranch branch = chain; branch != null; branch = branch.parent)
                {
                    branch.sum += gathered * branch.vertex.scale;
                }
            }
        }

        // The cost of the point that the path is at: one for its ray, and one for each sample of the lights. With "mars" the samples of
        // the lights are not part of what a copy of this point costs.
        public void AddVertexCost(int neeSamples)
        {
            cost += (headIsHere ? 1 : 0) + neeSamples;
            for (EarsBranch branch = chain; branch != null; branch = branch.parent)
            {
                bool here = headIsHere && branch == chain;
                branch.cost += (here ? 1 : (headIsHere ? 1 : 0)) + (here && owner.mars ? 0 : neeSamples);
            }
        }

        // ("mars") The light that one sample of the lights of this point gathered: for the points before, and as one sample of the cache of
        // the lights. divisor: the weight that the sample had.
        public void FlushNee(Float light, Float divisor)
        {
            double gathered = light - mark;
            mark = light;
            if (double.IsNaN(gathered) || double.IsInfinity(gathered))
            {
                gathered = 0;
            }
            for (EarsBranch branch = headIsHere && chain != null ? chain.parent : chain; branch != null; branch = branch.parent)
            {
                branch.sum += gathered * branch.vertex.scale;
            }
            if (neeNode != null)
            {
                double sample = divisor > 0 && !Float.IsInfinity(divisor) ? gathered / divisor : 0;
                EarsCache.Splat(neeNode, neeSlot, sample, sample * sample, 1, 1);
            }
        }

        // (whether the first copy of the chain is the one of the point that the path is at, and the leaf of the cache of the lights there)
        public bool headIsHere;
        public EarsCache.Node neeNode;
        public int neeSlot;

        // The copy that runs has ended
        public void EndCopy(Float light)
        {
            Flush(light);
            for (EarsBranch branch = chain; branch != null; branch = branch.parent)
            {
                if (--branch.live == 0)
                {
                    EarsVertex vertex = branch.vertex;
                    vertex.sum += branch.sum;
                    vertex.sumSquares += branch.sum * branch.sum;
                    vertex.cost += branch.cost;
                    if (++vertex.done == vertex.copies)
                    {
                        EarsCache.Splat(vertex.node, vertex.slot, vertex.sum, vertex.sumSquares, vertex.cost, vertex.copies);
                    }
                }
            }
            chain = null;
            arriving = null;
        }

        // The path arrived at a surface with the given weight (its weight as a number, PathGuiding.Weight). Returns the factor that
        // the weight of the path is divided by and the number of copies that go on from here (0: the path ends); for more than one,
        // the others wait with the state of the top of the loop. maySplit: the copies would arrive at this same point.
        public Float Decide(Point3f p, Vector3f direction, Float weight, bool maySplit, Sampler sampler, VolumeContext ctx, out int copies, out bool decided,
                            out int neeCount, out Float neeScale)
        {
            EarsCache.Sampling sampling = owner.cache.Lookup(p, EarsCache.DirectionBin(direction), out EarsCache.Node node, out int slot);
            Float factor = 1;
            decided = false;
            neeCount = 1;
            neeScale = 1;
            neeNode = null;
            headIsHere = true;
            Float neeFactor = 1;
            bool ownNee = false;
            if (owner.mars)
            {
                EarsCache.Sampling neeSampling = owner.cacheNee.Lookup(p, EarsCache.DirectionBin(direction), out neeNode, out neeSlot);
                // (the lights have a number of samples of their own where every copy arrives at this same point and nothing else of the
                // point depends on the scattering going on)
                ownNee = maySplit && owner.active && neeSampling.learnt && pixelEstimate >= 0 && weight > 0 && !Float.IsInfinity(weight);
                if (ownNee)
                {
                    neeFactor = owner.Factor(weight / (pixelEstimate + 1e-2f), neeSampling, true);
                }
            }
            if (owner.active && sampling.learnt && pixelEstimate >= 0 && weight > 0 && !Float.IsInfinity(weight))
            {
                factor = owner.Factor(weight / (pixelEstimate + 1e-2f), sampling, maySplit);
                decided = true;
            }
            copies = factor == 1 ? 1 : (int)(factor + sampler.Get1D());
            if (ownNee)
            {
                neeCount = neeFactor == 1 ? 1 : (int)(neeFactor + sampler.Get1D());
                // (the weight of the path is divided by the factor of the scattering where a copy goes on)
                neeScale = (copies > 0 ? factor : 1) / neeFactor;
            }
            else if (copies == 0)
            {
                neeCount = 0;
            }
            if (decided && Ears.Statistics)
            {
                owner.Count(factor, copies);
            }
            if (copies == 0)
            {
                headIsHere = false;
                return factor;
            }
            EarsVertex vertex = new EarsVertex();
            vertex.node = node;
            vertex.slot = slot;
            vertex.copies = copies;
            vertex.scale = weight > 0 && !Float.IsInfinity(weight) ? factor / weight : 0;
            if (copies > 1)
            {
                for (EarsBranch ancestor = chain; ancestor != null; ancestor = ancestor.parent)
                {
                    ancestor.live += copies - 1;
                }
            }
            EarsBranch before = chain;
            for (int copy = 0; copy < copies; ++copy)
            {
                EarsBranch branch = new EarsBranch();
                branch.vertex = vertex;
                branch.parent = before;
                branch.live = 1;
                if (copy == 0)
                {
                    chain = branch;
                }
                else
                {
                    EarsClone clone = new EarsClone();
                    clone.branch = branch;
                    clone.factor = factor;
                    clone.ray = top.ray;
                    clone.beta = top.beta;
                    clone.relative = top.relative;
                    clone.depth = top.depth;
                    clone.p_b = top.p_b;
                    clone.etaScale = top.etaScale;
                    clone.surfaceShade = top.surfaceShade;
                    clone.straightToLightCounts = top.straightToLightCounts;
                    clone.specularBounce = top.specularBounce;
                    clone.anyNonSpecularBounces = top.anyNonSpecularBounces;
                    clone.prevIntrCtx = top.prevIntrCtx;
                    clone.prevEnsemble = top.prevEnsemble;
                    clone.volumeCollisions = top.volumeCollisions;
                    clone.lambda = top.lambda;
                    clone.stack = top.stack;
                    clone.ctx = ctx.Copy();
                    waiting.Push(clone);
                }
            }
            return factor;
        }

        // The copy that was on its way has arrived at its point
        public Float Arrive()
        {
            Float factor = arriving.factor;
            chain = arriving.branch;
            arriving = null;
            headIsHere = true;
            neeNode = null;
            return factor;
        }
    }

    public sealed class Ears
    {
        public static readonly bool Statistics = Environment.GetEnvironmentVariable("MAGI_EARS_STATISTICS") == "1";

        public EarsCache cache;
        // "rrs" "mars": the samples of the lights and the scattering of a point have each a number of their own (Meyer, Rath, Yazici and
        // Slusallek, "MARS: Multi-sample Allocation through Russian roulette and Splitting", SIGGRAPH Asia 2024), with a cache for each
        public bool mars = false;
        public EarsCache cacheNee;
        // "rrs" "ears": roulette and splitting; "ear": roulette alone
        public bool splitting = true;

        // The factor of a point for a technique: with the second moment where that ends paths, with the variance where both split, and
        // one where the two disagree
        public Float Factor(Float throughput, EarsCache.Sampling sampling, bool maySplit)
        {
            Float splittingFactorS = MathF.Sqrt(throughput * throughput * sampling.earsFactorS) * imageEarsFactor;
            Float splittingFactorR = MathF.Sqrt(throughput * throughput * sampling.earsFactorR) * imageEarsFactor;
            Float factor;
            if (splittingFactorR > 1)
            {
                factor = splittingFactorS < 1 ? 1 : splittingFactorS;
            }
            else
            {
                factor = splittingFactorR;
            }
            if (Float.IsNaN(factor))
            {
                factor = 1;
            }
            factor = MathF.Min(factor, maySplit && splitting ? splittingMax : 1);
            return MathF.Max(factor, splittingMin);
        }
        public Float splittingMin = 0.05f;
        public Float splittingMax = 20;
        public int outlierRejection = 10;
        // (the factors are used once the cache and the image have had their iterations)
        public bool active;
        public Float imageEarsFactor;

        private openpgl.ImageSpaceGuidingBuffer buffer;
        private Point2i origin;
        private openpgl.Vector2i resolution;
        private int iteration;
        private double updateSeconds;

        // The squared relative error and the cost of the pixel samples of the iteration, with the largest errors apart (they are left
        // out of the average: a few outliers would otherwise decide the factor of the whole image)
        private object imageLock = new object();
        private double errorSum, costSum, sampleCount;
        private double[] outlierErrors;
        private double[] outlierCosts;
        private int outliers;
        private bool hasPixelEstimate;

        private long decisions, ended, split, copiesMade;

        [ThreadStatic] private static EarsPath threadPath;

        public static Ears Create(ParameterDictionary parameters, Camera camera, Primitive aggregate, FileLoc loc)
        {
            string rrs = parameters.GetOneString("rrs", "classic");
            if (rrs == "classic")
            {
                return null;
            }
            if (rrs != "ears" && rrs != "ear" && rrs != "mars")
            {
                ErrorExit(loc, "\"rrs\" is \"classic\", \"ear\" (efficiency-aware Russian roulette), \"ears\" (with splitting) or \"mars\" (the lights and the scattering with a number of samples each).");
            }
            Ears ears = new Ears();
            ears.splitting = rrs != "ear";
            ears.mars = rrs == "mars";
            ears.splittingMin = parameters.GetOneFloat("splittingmin", 0.05f);
            ears.splittingMax = parameters.GetOneFloat("splittingmax", 20);
            ears.outlierRejection = parameters.GetOneInt("outlierrejection", 10);
            if (!(ears.splittingMin > 0 && ears.splittingMin <= 1) || !(ears.splittingMax >= 1))
            {
                ErrorExit(loc, "\"splittingmin\" must be in (0, 1] and \"splittingmax\" at least 1: a cache that wrongly has no light for a part of the scene would otherwise end every path there.");
            }
            ears.cache = new EarsCache(aggregate.Bounds());
            ears.cacheNee = ears.mars ? new EarsCache(aggregate.Bounds()) : null;
            Bounds2i pixelBounds = camera.GetFilm().PixelBounds();
            ears.origin = pixelBounds.pMin;
            ears.resolution = new openpgl.Vector2i(pixelBounds.pMax.x - pixelBounds.pMin.x, pixelBounds.pMax.y - pixelBounds.pMin.y);
            openpgl.PGLImageSpaceGuidingBufferConfig config = new openpgl.PGLImageSpaceGuidingBufferConfig();
            config.resolution = ears.resolution;
            config.contributionEstimate = true;
            config.vspEstimate = false;
            ears.buffer = new openpgl.ImageSpaceGuidingBuffer(config);
            ears.outlierErrors = new double[Math.Max(ears.outlierRejection, 0)];
            ears.outlierCosts = new double[Math.Max(ears.outlierRejection, 0)];
            return ears;
        }

        public EarsPath Begin(Point2i pixel, Float light)
        {
            EarsPath path = threadPath;
            if (path == null || path.owner != this)
            {
                path = new EarsPath();
                path.owner = this;
                threadPath = path;
            }
            path.pixel = pixel;
            path.chain = null;
            path.waiting.Clear();
            path.mark = light;
            path.cost = 1;
            path.arriving = null;
            path.iterationsSinceResume = 0;
            path.pixelEstimate = -1;
            path.headIsHere = false;
            path.neeNode = null;
            openpgl.Vector2i at = new openpgl.Vector2i(pixel.x - origin.x, pixel.y - origin.y);
            if (hasPixelEstimate && at.x >= 0 && at.y >= 0 && at.x < resolution.x && at.y < resolution.y)
            {
                openpgl.Vector3 estimate = buffer.getContributionEstimate(at);
                Float value = (estimate.x + estimate.y + estimate.z) / 3;
                path.pixelEstimate = Float.IsNaN(value) || Float.IsInfinity(value) ? -1 : MathF.Max(value, 0);
            }
            return path;
        }

        // The pixel sample is done: its light and cost for the image, and for the estimate of the pixel
        public void PixelSample(EarsPath path, Float light, bool volume, Float albedo, Vector3f normal)
        {
            if (Float.IsNaN(light) || Float.IsInfinity(light) || light < 0)
            {
                return;
            }
            openpgl.Vector2i at = new openpgl.Vector2i(path.pixel.x - origin.x, path.pixel.y - origin.y);
            if (at.x < 0 || at.y < 0 || at.x >= resolution.x || at.y >= resolution.y)
            {
                return;
            }
            openpgl.PGLImageSpaceSample sample = openpgl.PGLImageSpaceSample.Create();
            sample.contribution = new openpgl.Vector3(light, light, light);
            sample.albedo = new openpgl.Vector3(albedo, albedo, albedo);
            sample.normal = new openpgl.Vector3(normal.x, normal.y, normal.z);
            sample.SetSurfaceEvent(!volume);
            buffer.addSample(at, sample);
            if (path.pixelEstimate < 0)
            {
                return;
            }
            double norm = path.pixelEstimate + 1e-2;
            double difference = light / norm - path.pixelEstimate / norm;
            double error = difference * difference;
            lock (imageLock)
            {
                sampleCount += 1;
                errorSum += error;
                costSum += path.cost;
                // (the largest errors so far, in descending order)
                int length = outlierErrors.Length;
                if (length > 0 && (outliers < length || error > outlierErrors[length - 1]))
                {
                    int insertionPoint = outliers < length ? outliers : length - 1;
                    while (insertionPoint > 0 && error >= outlierErrors[insertionPoint - 1])
                    {
                        outlierErrors[insertionPoint] = outlierErrors[insertionPoint - 1];
                        outlierCosts[insertionPoint] = outlierCosts[insertionPoint - 1];
                        --insertionPoint;
                    }
                    outlierErrors[insertionPoint] = error;
                    outlierCosts[insertionPoint] = path.cost;
                    if (outliers < length)
                    {
                        ++outliers;
                    }
                }
            }
        }

        public void Count(Float factor, int copies)
        {
            System.Threading.Interlocked.Increment(ref decisions);
            if (copies == 0)
            {
                System.Threading.Interlocked.Increment(ref ended);
            }
            else if (copies > 1)
            {
                System.Threading.Interlocked.Increment(ref split);
                System.Threading.Interlocked.Add(ref copiesMade, copies - 1);
            }
        }

        // Between the passes. An iteration ends when the number of passes done is a power of two from 4 on (each iteration is as long
        // as all before it together): the estimate of the pixels is denoised, the factor of the image and the factors of the cache
        // are those of the iteration that ended, and the paths of the passes of an iteration all see the same factors.
        public void PreparePass(int pass)
        {
            if (pass < 4 || (pass & (pass - 1)) != 0)
            {
                return;
            }
            DateTime start = DateTime.UtcNow;
            buffer.update();
            bool hadPixelEstimate = hasPixelEstimate;
            hasPixelEstimate = true;
            cache.Build(true);
            if (cacheNee != null)
            {
                cacheNee.Build(true);
            }
            bool hasImageFactor = false;
            lock (imageLock)
            {
                double count = sampleCount - outliers, error = errorSum, cost = costSum;
                for (int i = 0; i < outliers; ++i)
                {
                    error -= outlierErrors[i];
                    cost -= outlierCosts[i];
                }
                if (hadPixelEstimate && count > 0 && error > 0 && cost > 0)
                {
                    imageEarsFactor = (Float)Math.Sqrt((cost / count) / (error / count));
                    hasImageFactor = !Float.IsNaN(imageEarsFactor) && !Float.IsInfinity(imageEarsFactor);
                }
                sampleCount = 0;
                errorSum = 0;
                costSum = 0;
                outliers = 0;
            }
            ++iteration;
            // (the first iterations render with the roulette of the integrator: the caches have to have somewhat converged)
            active = hasImageFactor && iteration >= 3;
            updateSeconds += (DateTime.UtcNow - start).TotalSeconds;
        }

        public void Report()
        {
            Printf("ears: %d iterations, %.1f s between them, the cache has %d nodes, the factor of the image is %f\n", iteration, updateSeconds, cache.NodeCount(), imageEarsFactor);
            if (Statistics)
            {
                Printf("ears: %d decisions, %d paths ended, %d split into %d more copies\n", decisions, ended, split, copiesMade);
            }
        }
    }

}  // namespace pbrt
