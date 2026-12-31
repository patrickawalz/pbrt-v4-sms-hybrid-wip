// (not in pbrt-v4) Guided lens sampling: Huang, Zheng, Xu, Kitamura and Wang, "Guided Lens Sampling for Efficient Monte Carlo
// Circle-of-Confusion Rendering", SIGGRAPH 2025.
//
// A bright point far from the plane of focus shows as a circle of confusion: only the few camera rays of a pixel that happen to pass
// through it bring its light, and a lens point drawn uniformly rarely makes such a ray. Here the highlights of the scene are kept as
// isotropic 3D Gaussians in the space of the camera, and the lens point of a camera ray is drawn towards them. Every ray of a film
// point passes through its point of focus xF, so drawing a point x of a Gaussian and taking the line through x and xF gives a point
// of the lens (the paper's bipolar-cone projection); its density over the area of the lens is, with w the direction of the line,
//
//     p(xl) = sum_i pi_i [F_i(w) + F_i(-w)] cos(theta) / |xF - xl|^2
//
// where F_i is the density of a direction towards the points of Gaussian i seen from xF (the directional transform of a Gaussian,
// photonguiding.cs) and theta the angle of the line to the axis of the lens. A line that misses the lens is a sample of zero (the
// paper's "trivial culling"), which keeps the estimate unbiased without a normalisation. The lens point is drawn this way with
// probability beta and uniformly otherwise, and the ray is weighted by the uniform density over the mixture of the two.
//
// The Gaussians are fitted as in the paper (section 4.2): a buffer over the pixels takes, for each camera ray, the first point that
// the ray hits (at the pixel that a pinhole would show it in) and the light of the ray; the pixels that are bright and far out of
// focus (their circle of confusion, equation 23, is larger than a threshold) are joined into connected patches, and each patch gives
// one Gaussian, at the centre of the box around its points with a deviation of half the radius of the sphere around the box.
//
// With the paper's first refinement (section 5.1): the probability beta of the guided lens point is fitted per pixel, by Adam on
// the Kullback-Leibler divergence, so that it falls where the highlight is hidden from the pixel. Not in: its second refinement
// (5.2), the polynomial offsets of the Gaussians for view-dependent highlights.

//
// Not in the paper: the lens histograms. The Gaussians only find small bright highlights; where a scene has none, the light over
// the lens of a pixel can still be far from even (an edge in focus in front of a bright background, a lens half hidden behind a
// near object). Each block of 8 by 8 pixels keeps a histogram of 8 by 8 cells over the unit square that the camera maps to the lens
// (the map keeps areas, so the cells are of equal area on the lens), of the second moment of the light of the rays of the block, and
// the lens point that is not drawn from the Gaussians is drawn from the histogram with probability "lensguidinghistogramfraction"
// and uniformly otherwise: its density is h(u) / A with h(u) = (1 - gamma) + gamma 64 P[cell of u]. The histograms are rebuilt
// between the passes, when the number of passes done is a power of two from 16 on, so they are fixed while a pass is drawn.

using System;
using System.Collections.Generic;
using static pbrt.pbrt;

namespace pbrt
{
    public sealed class LensGuide
    {
        // "lensguidingfraction": the probability of the guided lens point. "lensguidingcoc": the diameter of the circle of confusion,
        // in pixels, from which a pixel counts as out of focus. "lensguidingbrightness": how many times the mean of the image a pixel
        // has to be to count as a highlight. "lensguidingpasses": the passes that fit the Gaussians (they are fixed after).
        // "lensguidingmax": the most Gaussians kept (the brightest patches).
        public Float fraction = 0.8f;
        public Float cocThreshold = 8;
        public Float brightness = 4;
        public int fitPasses = 64;
        public int maxGaussians = 64;

        private PerspectiveCamera camera;
        private Bounds2i pixelBounds;
        private int width, height;
        // (the record buffer: per pixel the sum of the points in camera space, of the light, and the count)
        private double[] sumX, sumY, sumZ, sumL;
        private int[] count;
        private object[] rowGates;
        private bool recording = true;

        // (the Gaussians, in camera space; replaced as a whole between passes)
        private sealed class Field
        {
            public double[] mx, my, mz, sigma, weight;
            public int n;
        }
        private Field field;
        private int builds;
        public long guidedSamples, missedSamples;

        // (the paper's section 5.1) The probability of the guided lens point of each pixel, fitted to the light that its rays bring: where
        // the highlight is hidden from a pixel (behind a surface in focus) its probability falls towards the uniform lens point. Per
        // pixel: the parameter before the sigmoid, and the two moments and the step count of Adam.
        public bool optimiseFraction = true;
        private float[] blendParameter, blendFirst, blendSecond;
        private int[] blendSteps;
        private const float BlendRate = 0.1f;
        private const float BlendMax = 0.95f;

        // The lens histograms. "lensguidinghistogram": on or off. "lensguidinghistogramfraction": gamma.
        public bool histogram = true;
        public Float histogramFraction = 0.5f;
        private const int BlockSize = 8;
        private const int Cells = 8;
        private const int FirstHistogramPass = 16;
        private int blocksX, blocksY;
        private double[] cellMoment;
        private int[] blockSamples;
        // (what the sampling reads: per block the running sum of the probabilities of its cells, or null before the first build;
        // a block that has no histogram yet has a last entry of zero)
        private float[] cellCdf;
        private int histogramBuilds;
        public long histogramSamples;

        // What the lens point of the sample of this thread was drawn with, for the fit of the probability of its pixel
        private struct LastSample
        {
            public int pixel;
            public double guided, uniform, mixture;
            public float beta;
            public int cell;
            public float weight;
        }
        [ThreadStatic] private static LastSample last;

        private float BlendOf(int pixel)
        {
            return BlendMax / (1 + MathF.Exp(-blendParameter[pixel]));
        }

        // The light that the ray of the last sample of this thread brought (without the weight of the lens point): one step of Adam on
        // the Kullback-Leibler divergence between the light over the lens and the mixture, for the probability of the pixel
        public void Learn(Float light)
        {
            LastSample sample = last;
            last.pixel = -1;
            last.cell = -1;
            if (histogram && sample.cell >= 0 && cellMoment != null && light >= 0 && !Float.IsInfinity(light) && !Float.IsNaN(light))
            {
                // (the second moment of the light over the cell of the lens point: the square of the light over the density of the point)
                int block = sample.cell / (Cells * Cells);
                lock (rowGates[block / blocksX])
                {
                    cellMoment[sample.cell] += (double)light * light * sample.weight;
                    ++blockSamples[block];
                }
            }
            if (!optimiseFraction || sample.pixel < 0 || blendParameter == null || !(light > 0) || Float.IsInfinity(light) || !(sample.mixture > 0))
            {
                return;
            }
            // d/d(beta) of -L log q over the density q that the sample was drawn with, and beta through its sigmoid
            double gradient = -(light / sample.mixture) * (sample.guided - sample.uniform) / sample.mixture;
            gradient *= sample.beta * (1 - sample.beta / BlendMax);
            if (double.IsNaN(gradient) || double.IsInfinity(gradient))
            {
                return;
            }
            int i = sample.pixel;
            const float beta1 = 0.9f, beta2 = 0.999f, epsilon = 1e-8f;
            int step = ++blendSteps[i];
            blendFirst[i] = beta1 * blendFirst[i] + (1 - beta1) * (float)gradient;
            blendSecond[i] = beta2 * blendSecond[i] + (1 - beta2) * (float)(gradient * gradient);
            float mHat = blendFirst[i] / (1 - MathF.Pow(beta1, step));
            float vHat = blendSecond[i] / (1 - MathF.Pow(beta2, step));
            blendParameter[i] = Math.Clamp(blendParameter[i] - BlendRate * mHat / (MathF.Sqrt(vHat) + epsilon), -8, 8);
        }

        public static LensGuide Create(ParameterDictionary parameters, PerspectiveCamera camera, Float lensRadius, FileLoc loc)
        {
            if (!parameters.GetOneBool("lensguiding", false))
            {
                return null;
            }
            LensGuide guide = new LensGuide();
            guide.fraction = parameters.GetOneFloat("lensguidingfraction", 0.8f);
            guide.cocThreshold = parameters.GetOneFloat("lensguidingcoc", 8);
            guide.brightness = parameters.GetOneFloat("lensguidingbrightness", 4);
            guide.fitPasses = parameters.GetOneInt("lensguidingpasses", 64);
            guide.maxGaussians = parameters.GetOneInt("lensguidingmax", 64);
            guide.optimiseFraction = parameters.GetOneBool("lensguidingoptimise", true);
            guide.histogram = parameters.GetOneBool("lensguidinghistogram", true);
            guide.histogramFraction = parameters.GetOneFloat("lensguidinghistogramfraction", 0.5f);
            if (!(guide.histogramFraction >= 0 && guide.histogramFraction <= 0.9f))
            {
                ErrorExit(loc, "\"lensguidinghistogramfraction\" must be in [0, 0.9]: the uniform lens point keeps a share of the rays, which is what makes the estimate unbiased.");
            }
            if (!(guide.fraction >= 0 && guide.fraction <= 0.95f))
            {
                ErrorExit(loc, "\"lensguidingfraction\" must be in [0, 0.95]: the uniform lens point keeps a share of the rays, which is what makes the estimate unbiased.");
            }
            if (!(lensRadius > 0))
            {
                Warning(loc, "\"lensguiding\" is for a camera with a lens (\"lensradius\" above 0): it is off.");
                return null;
            }
            guide.camera = camera;
            return guide;
        }

        private void Allocate()
        {
            pixelBounds = camera.GetFilm().PixelBounds();
            width = pixelBounds.pMax.x - pixelBounds.pMin.x;
            height = pixelBounds.pMax.y - pixelBounds.pMin.y;
            sumX = new double[width * height];
            sumY = new double[width * height];
            sumZ = new double[width * height];
            sumL = new double[width * height];
            count = new int[width * height];
            blendParameter = new float[width * height];
            blendFirst = new float[width * height];
            blendSecond = new float[width * height];
            blendSteps = new int[width * height];
            // (every pixel starts at "lensguidingfraction")
            float start = MathF.Log(fraction / (BlendMax - fraction + 1e-6f) + 1e-6f);
            Array.Fill(blendParameter, start);
            blocksX = (width + BlockSize - 1) / BlockSize;
            blocksY = (height + BlockSize - 1) / BlockSize;
            cellMoment = new double[blocksX * blocksY * Cells * Cells];
            blockSamples = new int[blocksX * blocksY];
            rowGates = new object[height];
            for (int y = 0; y < height; ++y)
            {
                rowGates[y] = new object();
            }
        }

        public bool Recording()
        {
            return recording;
        }

        // The first point that a camera ray hit (render space) and the light that the ray brought
        public void Record(Point3f pRender, Float time, Float light)
        {
            if (!recording || sumX == null || Float.IsNaN(light) || Float.IsInfinity(light) || light < 0)
            {
                return;
            }
            Point3f p = camera.GetCameraTransform().CameraFromRender(pRender, time);
            if (!(p.z > 0))
            {
                return;
            }
            // (the pixel that a pinhole would show the point in)
            Point3f raster = camera.RasterFromCamera(p);
            int x = (int)MathF.Floor(raster.x) - pixelBounds.pMin.x, y = (int)MathF.Floor(raster.y) - pixelBounds.pMin.y;
            if (x < 0 || y < 0 || x >= width || y >= height)
            {
                return;
            }
            int index = y * width + x;
            lock (rowGates[y])
            {
                sumX[index] += p.x;
                sumY[index] += p.y;
                sumZ[index] += p.z;
                sumL[index] += light;
                ++count[index];
            }
        }

        // Between the passes: the Gaussians from the record buffer, when the number of passes done is a power of two
        public void PreparePass(int pass)
        {
            if (blendParameter == null)
            {
                Allocate();
            }
            if (histogram && pass >= FirstHistogramPass && (pass & (pass - 1)) == 0)
            {
                BuildHistograms();
            }
            if (!recording || pass < 1 || (pass & (pass - 1)) != 0)
            {
                return;
            }
            Build();
            if (pass >= fitPasses)
            {
                recording = false;
                // (the buffer is read by Record alone, which stops with `recording`)
                sumX = null;
                sumY = null;
                sumZ = null;
                sumL = null;
                count = null;
            }
        }

        // The histograms of the blocks from the moments gathered so far
        private void BuildHistograms()
        {
            const int cellCount = Cells * Cells;
            float[] built = new float[blocksX * blocksY * cellCount];
            for (int block = 0; block < blocksX * blocksY; ++block)
            {
                // (a block is left without a histogram until its cells have 16 samples each on average)
                if (blockSamples[block] < 16 * cellCount)
                {
                    continue;
                }
                double total = 0;
                for (int c = 0; c < cellCount; ++c)
                {
                    total += Math.Sqrt(cellMoment[block * cellCount + c]);
                }
                if (!(total > 0) || double.IsInfinity(total))
                {
                    continue;
                }
                double running = 0;
                for (int c = 0; c < cellCount; ++c)
                {
                    running += Math.Sqrt(cellMoment[block * cellCount + c]) / total;
                    built[block * cellCount + c] = (float)running;
                }
                built[block * cellCount + cellCount - 1] = 1;
            }
            cellCdf = built;
            ++histogramBuilds;
        }

        private void Build()
        {
            Float lensRadius = camera.LensRadius(), focalDistance = camera.FocalDistance();
            // (the width of a pixel at depth 1, from the points of two neighbouring pixels on the plane z = 1)
            Point3f centre = camera.CameraFromRaster(new Point3f(pixelBounds.pMin.x + width * 0.5f, pixelBounds.pMin.y + height * 0.5f, 0));
            Point3f beside = camera.CameraFromRaster(new Point3f(pixelBounds.pMin.x + width * 0.5f + 1, pixelBounds.pMin.y + height * 0.5f, 0));
            double pixelWidth = Math.Abs(beside.x / beside.z - centre.x / centre.z);
            double total = 0;
            long covered = 0;
            for (int i = 0; i < width * height; ++i)
            {
                if (count[i] > 0)
                {
                    total += sumL[i] / count[i];
                    ++covered;
                }
            }
            if (covered == 0 || !(total > 0) || !(pixelWidth > 0))
            {
                return;
            }
            double mean = total / covered;
            // The highlights: bright, and with a circle of confusion (equation 23, in pixels) above the threshold
            bool[] selected = new bool[width * height];
            for (int i = 0; i < width * height; ++i)
            {
                if (count[i] == 0)
                {
                    continue;
                }
                double depth = sumZ[i] / count[i];
                double coc = 2 * lensRadius * Math.Abs(depth - focalDistance) / (depth * focalDistance * pixelWidth);
                selected[i] = sumL[i] / count[i] > brightness * mean && coc > cocThreshold;
            }
            // The connected patches of the selected pixels (four neighbours), each with the box around its points
            int[] label = new int[width * height];
            List<double[]> patches = new List<double[]>();
            Stack<int> pending = new Stack<int>();
            for (int start = 0; start < width * height; ++start)
            {
                if (!selected[start] || label[start] != 0)
                {
                    continue;
                }
                // (lower and upper corner of the box, and the light of the patch)
                double[] patch = new double[] { double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity,
                                                double.NegativeInfinity, 0, 0 };
                patches.Add(patch);
                label[start] = patches.Count;
                pending.Push(start);
                while (pending.Count > 0)
                {
                    int i = pending.Pop();
                    double px = sumX[i] / count[i], py = sumY[i] / count[i], pz = sumZ[i] / count[i];
                    // (the box of the pixel: its point, as wide as a pixel is at its depth, equation 24)
                    double half = 0.5 * pixelWidth * pz;
                    patch[0] = Math.Min(patch[0], px - half);
                    patch[1] = Math.Min(patch[1], py - half);
                    patch[2] = Math.Min(patch[2], pz - half);
                    patch[3] = Math.Max(patch[3], px + half);
                    patch[4] = Math.Max(patch[4], py + half);
                    patch[5] = Math.Max(patch[5], pz + half);
                    patch[6] += sumL[i] / count[i];
                    patch[7] += 1;
                    int x = i % width, y = i / width;
                    if (x > 0 && selected[i - 1] && label[i - 1] == 0)
                    {
                        label[i - 1] = patches.Count;
                        pending.Push(i - 1);
                    }
                    if (x + 1 < width && selected[i + 1] && label[i + 1] == 0)
                    {
                        label[i + 1] = patches.Count;
                        pending.Push(i + 1);
                    }
                    if (y > 0 && selected[i - width] && label[i - width] == 0)
                    {
                        label[i - width] = patches.Count;
                        pending.Push(i - width);
                    }
                    if (y + 1 < height && selected[i + width] && label[i + width] == 0)
                    {
                        label[i + width] = patches.Count;
                        pending.Push(i + width);
                    }
                }
            }
            ++builds;
            if (patches.Count == 0)
            {
                field = null;
                return;
            }
            // (the brightest patches)
            patches.Sort((double[] a, double[] b) => b[6].CompareTo(a[6]));
            int n = Math.Min(patches.Count, Math.Max(maxGaussians, 1));
            Field built = new Field();
            built.n = n;
            built.mx = new double[n];
            built.my = new double[n];
            built.mz = new double[n];
            built.sigma = new double[n];
            built.weight = new double[n];
            double weightSum = 0;
            for (int k = 0; k < n; ++k)
            {
                double[] patch = patches[k];
                built.mx[k] = 0.5 * (patch[0] + patch[3]);
                built.my[k] = 0.5 * (patch[1] + patch[4]);
                built.mz[k] = 0.5 * (patch[2] + patch[5]);
                double dx = patch[3] - patch[0], dy = patch[4] - patch[1], dz = patch[5] - patch[2];
                double radius = 0.5 * Math.Sqrt(dx * dx + dy * dy + dz * dz);
                // (the deviation is alpha times the radius of the sphere around the box, alpha = 0.5)
                built.sigma[k] = Math.Max(0.5 * radius, 1e-6);
                // (the light that the Gaussian stands for: the mean light of the patch times the volume of the Gaussian)
                built.weight[k] = patch[6] / patch[7] * built.sigma[k] * built.sigma[k] * built.sigma[k];
                weightSum += built.weight[k];
            }
            for (int k = 0; k < n; ++k)
            {
                built.weight[k] /= weightSum;
            }
            field = built;
        }

        // The lens point of a camera sample (in the unit square that the camera maps to the lens), drawn towards the highlights or
        // uniformly, and the weight of its ray. Returns false for a guided line that misses the lens: a sample of zero.
        public bool Sample(ref CameraSample cameraSample, Sampler sampler, out Float weight)
        {
            weight = 1;
            last.pixel = -1;
            last.cell = -1;
            Field f = field;
            float[] cdf = histogram && histogramFraction > 0 ? cellCdf : null;
            if (blockSamples == null || (f == null && !histogram))
            {
                return true;
            }
            // (the pixel of the sample, the probability of its guided lens point and its block)
            int pixelX = (int)MathF.Floor(cameraSample.pFilm.x) - pixelBounds.pMin.x, pixelY = (int)MathF.Floor(cameraSample.pFilm.y) - pixelBounds.pMin.y;
            int pixel = pixelX >= 0 && pixelY >= 0 && pixelX < width && pixelY < height ? pixelY * width + pixelX : -1;
            const int cellCount = Cells * Cells;
            int block = pixel >= 0 ? (pixelY / BlockSize) * blocksX + pixelX / BlockSize : -1;
            bool hasHistogram = cdf != null && block >= 0 && cdf[block * cellCount + cellCount - 1] > 0;
            double lensRadius = camera.LensRadius(), focalDistance = camera.FocalDistance();
            Point3f pCamera = camera.CameraFromRaster(new Point3f(cameraSample.pFilm.x, cameraSample.pFilm.y, 0));
            Vector3f direction = Normalize((Vector3f)pCamera);
            // (the point of focus of the film point)
            double scale = direction.z > 0 ? focalDistance / direction.z : 0;
            double fx = direction.x * scale, fy = direction.y * scale, fz = direction.z * scale;
            // The Gaussians whose centre, seen through the point of focus, is on the lens or within a deviation of it (equation 22)
            int fieldCount = f != null && fraction > 0 && direction.z > 0 ? f.n : 0;
            Span<int> kept = stackalloc int[Math.Max(fieldCount, 1)];
            int nKept = 0;
            double keptWeight = 0;
            for (int i = 0; i < fieldCount; ++i)
            {
                double dz = f.mz[i] - fz;
                if (Math.Abs(dz) < 1e-9)
                {
                    continue;
                }
                double t = -fz / dz;
                double lx = fx + (f.mx[i] - fx) * t, ly = fy + (f.my[i] - fy) * t;
                if (Math.Sqrt(lx * lx + ly * ly) < lensRadius + f.sigma[i])
                {
                    kept[nKept++] = i;
                    keptWeight += f.weight[i];
                }
            }
            bool hasGaussians = nKept > 0 && keptWeight > 0;
            if (!hasGaussians && !hasHistogram)
            {
                // (nothing to draw from yet: the lens point of the camera sample, which the histogram of the block still learns from)
                if (histogram && block >= 0)
                {
                    last.cell = block * cellCount + CellOf(cameraSample.pLens);
                    last.weight = 1;
                }
                return true;
            }
            Float beta = !hasGaussians ? 0 : (optimiseFraction && pixel >= 0 ? BlendOf(pixel) : fraction);
            double area = Math.PI * lensRadius * lensRadius;
            double xl, yl;
            Point2f unit;
            if (hasGaussians && sampler.Get1D() < beta)
            {
                // A point of one of the Gaussians, and the line through it and the point of focus
                double pick = sampler.Get1D() * keptWeight;
                int chosen = kept[nKept - 1];
                for (int k = 0; k < nKept; ++k)
                {
                    pick -= f.weight[kept[k]];
                    if (pick < 0)
                    {
                        chosen = kept[k];
                        break;
                    }
                }
                Point2f u0 = sampler.Get2D(), u1 = sampler.Get2D();
                double r0 = Math.Sqrt(-2 * Math.Log(Math.Max(1 - u0.x, 1e-30))), r1 = Math.Sqrt(-2 * Math.Log(Math.Max(1 - u1.x, 1e-30)));
                double px = f.mx[chosen] + f.sigma[chosen] * r0 * Math.Cos(2 * Math.PI * u0.y), py = f.my[chosen] + f.sigma[chosen] * r0 * Math.Sin(2 * Math.PI * u0.y);
                double pz = f.mz[chosen] + f.sigma[chosen] * r1 * Math.Cos(2 * Math.PI * u1.y);
                double dz = pz - fz;
                double t = Math.Abs(dz) > 1e-12 ? -fz / dz : double.NaN;
                xl = fx + (px - fx) * t;
                yl = fy + (py - fy) * t;
                if (double.IsNaN(xl + yl) || double.IsInfinity(xl + yl) || !(xl * xl + yl * yl < lensRadius * lensRadius))
                {
                    System.Threading.Interlocked.Increment(ref missedSamples);
                    weight = 0;
                    return false;
                }
                System.Threading.Interlocked.Increment(ref guidedSamples);
                unit = InvertUniformDiskConcentricSample(new Point2f((Float)(xl / lensRadius), (Float)(yl / lensRadius)));
                unit = new Point2f(Clamp(unit.x, 0, OneMinusEpsilon), Clamp(unit.y, 0, OneMinusEpsilon));
            }
            else
            {
                unit = cameraSample.pLens;
                if (hasHistogram && sampler.Get1D() < histogramFraction)
                {
                    // A cell of the histogram of the block, and the point of the camera sample within it
                    Float pick = sampler.Get1D();
                    int cell = 0;
                    while (cell < cellCount - 1 && pick >= cdf[block * cellCount + cell])
                    {
                        ++cell;
                    }
                    unit = new Point2f(Math.Min((cell % Cells + unit.x) / Cells, OneMinusEpsilon), Math.Min((cell / Cells + unit.y) / Cells, OneMinusEpsilon));
                    System.Threading.Interlocked.Increment(ref histogramSamples);
                }
                Point2f pLens = SampleUniformDiskConcentric(unit);
                xl = pLens.x * lensRadius;
                yl = pLens.y * lensRadius;
            }
            cameraSample.pLens = unit;
            // The density of the lens point from the histogram of the block, times the area of the lens
            int unitCell = CellOf(unit);
            double h = 1;
            if (hasHistogram)
            {
                int at = block * cellCount + unitCell;
                double probability = cdf[at] - (unitCell > 0 ? cdf[at - 1] : 0);
                h = (1 - histogramFraction) + histogramFraction * cellCount * probability;
            }
            // The density of the lens point from the Gaussians: both directions of the line through the point of focus
            double guided = 0;
            if (hasGaussians)
            {
                double wx = fx - xl, wy = fy - yl, wz = fz;
                double distance2 = wx * wx + wy * wy + wz * wz;
                double distance = Math.Sqrt(distance2);
                wx /= distance;
                wy /= distance;
                wz /= distance;
                for (int k = 0; k < nKept; ++k)
                {
                    int i = kept[k];
                    double mx = f.mx[i] - fx, my = f.my[i] - fy, mz = f.mz[i] - fz;
                    double d = Math.Sqrt(mx * mx + my * my + mz * mz);
                    double cosine = d > 0 ? Math.Clamp((mx * wx + my * wy + mz * wz) / d, -1, 1) : 0;
                    guided += f.weight[i] / keptWeight * (GaussianEmissionMixture.DirectionalPdf(d, cosine, f.sigma[i]) + GaussianEmissionMixture.DirectionalPdf(d, -cosine, f.sigma[i]));
                }
                guided *= Math.Abs(wz) / distance2;
            }
            double mixture = beta * guided + (1 - beta) * h / area;
            weight = (Float)((1 / area) / mixture);
            if (Float.IsNaN(weight) || Float.IsInfinity(weight))
            {
                weight = 0;
                return false;
            }
            last.pixel = hasGaussians ? pixel : -1;
            last.guided = guided;
            last.uniform = h / area;
            last.mixture = mixture;
            last.beta = beta;
            last.cell = histogram && block >= 0 ? block * cellCount + unitCell : -1;
            last.weight = weight;
            return true;
        }

        // The cell of the lens histogram that a point of the unit square is in
        private static int CellOf(Point2f unit)
        {
            int x = Math.Clamp((int)(unit.x * Cells), 0, Cells - 1), y = Math.Clamp((int)(unit.y * Cells), 0, Cells - 1);
            return y * Cells + x;
        }

        public void Report()
        {
            Field f = field;
            Printf("lens guiding: %d Gaussians after %d fits, %d guided lens points, %d lines that missed the lens\n", f != null ? f.n : 0, builds, guidedSamples, missedSamples);
            if (histogram)
            {
                Printf("lens guiding: the lens histograms were built %d times, %d lens points drawn from them\n", histogramBuilds, histogramSamples);
            }
        }
    }

}  // namespace pbrt
