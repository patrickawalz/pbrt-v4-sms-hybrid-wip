// (not in pbrt-v4) sparseconvnoise.cs: the field f = mean + amplitude * noise of one realization of a sparse convolution process (see sparseconv.cs).

using System;

namespace pbrt
{
    // ScProcess Definition: a mean and a sparse convolution covariance, evaluated for a seed (a realization)
    public sealed class ScProcess
    {
        public ScProcess(GpMean mean, ScCovariance covariance, int impulses, ScWeights weights)
        {
            if (impulses < 1)
            {
                throw new ArgumentException("There is at least one impulse per cell.");
            }
            this.mean = mean;
            this.covariance = covariance;
            this.impulses = impulses;
            this.weights = weights;
            radius = covariance.SupportRadius;
            edge = covariance.kernel.Edge(radius);
            // (the variance of the sum of the weighted kernels, per impulse density: lambda int h^2, with the unit variance of the weights)
            density = impulses / (radius * radius * radius);
            normalisation = 1 / std.sqrt(density * covariance.kernel.IntegralSquared());
            kernelMaximum = KernelMaximum(covariance.kernel, radius, edge);
            kernelGradientMaximum = covariance.kernel.MaximumGradient();
            logBase = std.log(covariance.multiResolutionBase);
        }

        public readonly GpMean mean;
        public readonly ScCovariance covariance;
        public readonly int impulses;
        public readonly ScWeights weights;

        // The weights of Bernoulli noise have the absolute value 1; of normal noise, the bound that a weight is below is taken from the weights that are there
        private readonly double radius, edge, density, normalisation, kernelMaximum, kernelGradientMaximum, logBase;

        private static double KernelMaximum(ScKernel kernel, double radius, double edge)
        {
            double best = std.abs(kernel.Value(new Vector3<double>(1e-9, 0, 0))) + std.abs(edge);
            if (double.IsInfinity(best) || double.IsNaN(best))
            {
                return double.PositiveInfinity;
            }
            int steps = 2000;
            for (int i = 1; i <= steps; ++i)
            {
                best = std.max(best, std.abs(kernel.Value(new Vector3<double>(radius * i / steps, 0, 0))) + std.abs(edge));
            }
            return best * 1.0001;
        }

        public bool HasRigorousBound
        {
            get { return !double.IsInfinity(kernelGradientMaximum) && !double.IsInfinity(kernelMaximum); }
        }

        // The unit noise (variance 1) of one level at the position q of the isotropic space of that level, with its gradient there
        private double Level(Vector3<double> q, uint seed, out Vector3<double> gradient)
        {
            double sum = 0;
            double gx = 0, gy = 0, gz = 0;
            double cx = std.floor(q.x / radius), cy = std.floor(q.y / radius), cz = std.floor(q.z / radius);
            ScKernel kernel = covariance.kernel;
            double radiusSquared = radius * radius;
            for (int dz = -1; dz <= 1; ++dz)
            {
                for (int dy = -1; dy <= 1; ++dy)
                {
                    for (int dx = -1; dx <= 1; ++dx)
                    {
                        int ix = (int)cx + dx, iy = (int)cy + dy, iz = (int)cz + dz;
                        // (a cell that the sphere of the support around q does not touch has no impulse that counts)
                        double ex = std.max(0, std.max(ix * radius - q.x, q.x - (ix + 1) * radius));
                        double ey = std.max(0, std.max(iy * radius - q.y, q.y - (iy + 1) * radius));
                        double ez = std.max(0, std.max(iz * radius - q.z, q.z - (iz + 1) * radius));
                        if (ex * ex + ey * ey + ez * ez >= radiusSquared)
                        {
                            continue;
                        }
                        ScRandom random = new ScRandom(ScRandom.Hash((uint)ix, (uint)iy, (uint)iz, seed));
                        for (int k = 0; k < impulses; ++k)
                        {
                            double sx = (ix + random.Next()) * radius, sy = (iy + random.Next()) * radius, sz = (iz + random.Next()) * radius;
                            double w = weights == ScWeights.Bernoulli ? ((random.NextUInt() & 1) != 0 ? 1.0 : -1.0) : random.NextNormal();
                            Vector3<double> d = new Vector3<double>(q.x - sx, q.y - sy, q.z - sz);
                            if (LengthSquared(d) >= radiusSquared)
                            {
                                continue;
                            }
                            sum += w * (kernel.Value(d) - edge);
                            Vector3<double> g = kernel.Gradient(d);
                            gx += w * g.x;
                            gy += w * g.y;
                            gz += w * g.z;
                        }
                    }
                }
            }
            gradient = new Vector3<double>(gx * normalisation, gy * normalisation, gz * normalisation);
            return sum * normalisation;
        }

        private static uint LevelSeed(uint seed, int level)
        {
            return level == 0 ? seed : (uint)(((ulong)seed * 0x9E3779B1UL) ^ ((ulong)(uint)level * 0x85EBCA6BUL)) + (uint)level;
        }

        // The unit noise at the world position p (the noise of the isotropic space of the kernel, whose gradient is mapped back by the transpose of the map)
        public double Noise(Vector3<double> p, uint seed, out Vector3<double> gradient)
        {
            if (covariance.lengthScaleField is ScConstantField)
            {
                // (a length scale that is constant: a factor of the map, one level)
                double scale = covariance.lengthScaleField.At(p);
                Vector3<double> q = covariance.worldToKernel.Multiply(p) / scale;
                Vector3<double> gi;
                double v = Level(q, seed, out gi);
                gradient = covariance.worldToKernel.MultiplyTranspose(gi) / scale;
                return v;
            }
            // (the scale varies: the two levels that hold it, blended with weights that vary with the position, so the gradient has the term of their gradient)
            double local = covariance.lengthScaleField.At(p);
            int low;
            double lowWeight, highWeight;
            double level = std.log(local) / logBase;
            low = (int)std.floor(level);
            double f = level - low;
            double norm = std.sqrt(1 - 2 * f + 2 * f * f);
            lowWeight = (1 - f) / norm;
            highWeight = f / norm;
            double scaleLow = std.pow(covariance.multiResolutionBase, low), scaleHigh = scaleLow * covariance.multiResolutionBase;
            Vector3<double> qLow = covariance.worldToKernel.Multiply(p) / scaleLow, qHigh = covariance.worldToKernel.Multiply(p) / scaleHigh;
            Vector3<double> gl, gh;
            double vl = Level(qLow, LevelSeed(seed, low), out gl);
            double vh = Level(qHigh, LevelSeed(seed, low + 1), out gh);
            Vector3<double> worldLow = covariance.worldToKernel.MultiplyTranspose(gl) / scaleLow, worldHigh = covariance.worldToKernel.MultiplyTranspose(gh) / scaleHigh;
            // (d/df of (1 - f) / N and of f / N, with N' = (2 f - 1) / N)
            double derivativeLow = -1 / norm - (1 - f) * (2 * f - 1) / (norm * norm * norm);
            double derivativeHigh = 1 / norm - f * (2 * f - 1) / (norm * norm * norm);
            Vector3<double> scaleGradient = covariance.lengthScaleField.Gradient(p);
            Vector3<double> fGradient = scaleGradient / (local * logBase);
            gradient = lowWeight * worldLow + highWeight * worldHigh + (derivativeLow * vl + derivativeHigh * vh) * fGradient;
            return lowWeight * vl + highWeight * vh;
        }

        // The field f = mean + amplitude * noise and its gradient (the gradient of the whole product where the amplitude varies)
        public double Evaluate(Vector3<double> p, uint seed, out Vector3<double> gradient)
        {
            Vector3<double> noiseGradient;
            double noise = Noise(p, seed, out noiseGradient);
            double amplitude = covariance.AmplitudeAt(p);
            Vector3<double> meanGradient = mean.Gradient(p);
            gradient = meanGradient + amplitude * noiseGradient;
            if (!(covariance.amplitudeField is ScConstantField))
            {
                gradient = gradient + (noise * covariance.sigma) * covariance.amplitudeField.Gradient(p);
            }
            return mean.Value(p) + amplitude * noise;
        }

        public double Value(Vector3<double> p, uint seed)
        {
            Vector3<double> gradient;
            return Evaluate(p, seed, out gradient);
        }

        // The field of the realization conditioned on the value and the gradient of a point (scconditioning.cs; stationary fields), with its gradient
        public double EvaluateConditioned(Vector3<double> p, uint seed, ScConditioning conditioning, out Vector3<double> gradient)
        {
            double value = Evaluate(p, seed, out gradient);
            if (conditioning == null)
            {
                return value;
            }
            Vector3<double> correctionGradient;
            double correction = conditioning.Correction(p, out correctionGradient);
            double amplitude = covariance.AmplitudeAt(p);
            gradient = gradient + amplitude * correctionGradient;
            return value + amplitude * correction;
        }

        // The bound of the gradient of the conditioned field over a segment: the bound of the realization and that of the correction
        public double SegmentLipschitzConditioned(Vector3<double> a, Vector3<double> b, uint seed, ScConditioning conditioning)
        {
            double bound = SegmentLipschitz(a, b, seed);
            return conditioning == null ? bound : bound + covariance.AmplitudeAt(a) * conditioning.gradientBound;
        }

        // The sums over the impulses that touch the box [lower, upper] of the isotropic space of a level: of the absolute weights (times the bound of the
        // kernel and of its gradient)
        private void Sums(Vector3<double> lowerWorld, Vector3<double> upperWorld, uint seed, double levelScale, out double valueSum, out double gradientSum, out double hessianSum)
        {
            // (the box of the world in the isotropic space: the bounds of its corners)
            double lx = double.MaxValue, ly = double.MaxValue, lz = double.MaxValue, ux = double.MinValue, uy = double.MinValue, uz = double.MinValue;
            for (int c = 0; c < 8; ++c)
            {
                Vector3<double> q = covariance.worldToKernel.Multiply(new Vector3<double>((c & 1) != 0 ? upperWorld.x : lowerWorld.x,
                                                                              (c & 2) != 0 ? upperWorld.y : lowerWorld.y,
                                                                              (c & 4) != 0 ? upperWorld.z : lowerWorld.z)) / levelScale;
                lx = std.min(lx, q.x);
                ly = std.min(ly, q.y);
                lz = std.min(lz, q.z);
                ux = std.max(ux, q.x);
                uy = std.max(uy, q.y);
                uz = std.max(uz, q.z);
            }
            int x0 = (int)std.floor((lx - radius) / radius), x1 = (int)std.floor((ux + radius) / radius);
            int y0 = (int)std.floor((ly - radius) / radius), y1 = (int)std.floor((uy + radius) / radius);
            int z0 = (int)std.floor((lz - radius) / radius), z1 = (int)std.floor((uz + radius) / radius);
            valueSum = 0;
            gradientSum = 0;
            hessianSum = 0;
            for (int iz = z0; iz <= z1; ++iz)
            {
                for (int iy = y0; iy <= y1; ++iy)
                {
                    for (int ix = x0; ix <= x1; ++ix)
                    {
                        double cx0 = std.max(0, std.max(ix * radius - ux, lx - (ix + 1) * radius));
                        double cy0 = std.max(0, std.max(iy * radius - uy, ly - (iy + 1) * radius));
                        double cz0 = std.max(0, std.max(iz * radius - uz, lz - (iz + 1) * radius));
                        if (cx0 * cx0 + cy0 * cy0 + cz0 * cz0 >= radius * radius)
                        {
                            continue;
                        }
                        ScRandom random = new ScRandom(ScRandom.Hash((uint)ix, (uint)iy, (uint)iz, seed));
                        for (int k = 0; k < impulses; ++k)
                        {
                            double sx = (ix + random.Next()) * radius, sy = (iy + random.Next()) * radius, sz = (iz + random.Next()) * radius;
                            double w = weights == ScWeights.Bernoulli ? ((random.NextUInt() & 1) != 0 ? 1.0 : -1.0) : random.NextNormal();
                            double dx = std.max(0, std.max(lx - sx, sx - ux)), dy = std.max(0, std.max(ly - sy, sy - uy)), dz = std.max(0, std.max(lz - sz, sz - uz));
                            if (dx * dx + dy * dy + dz * dz >= radius * radius)
                            {
                                continue;
                            }
                            double a = std.abs(w);
                            valueSum += a;
                            double beyond = std.sqrt(dx * dx + dy * dy + dz * dz);
                            gradientSum += a * covariance.kernel.MaximumGradientBeyond(beyond);
                            hessianSum += a * covariance.kernel.MaximumHessianBeyond(beyond);
                        }
                    }
                }
            }
            valueSum *= kernelMaximum * normalisation;
            gradientSum *= normalisation / levelScale * covariance.normBound;
            hessianSum *= normalisation / (levelScale * levelScale) * covariance.normBound * covariance.normBound;
        }

        // A bound of the Hessian of the field over the segment [a, b] (stationary fields: the mean and the impulses that touch its box; infinite for the others)
        public double SegmentHessian(Vector3<double> a, Vector3<double> b, uint seed)
        {
            if (!covariance.IsStationary || !HasRigorousBound)
            {
                return double.PositiveInfinity;
            }
            Vector3<double> lower = new Vector3<double>(std.min(a.x, b.x), std.min(a.y, b.y), std.min(a.z, b.z));
            Vector3<double> upper = new Vector3<double>(std.max(a.x, b.x), std.max(a.y, b.y), std.max(a.z, b.z));
            double meanHessian = mean.HessianBound(lower, upper);
            if (double.IsInfinity(meanHessian))
            {
                return meanHessian;
            }
            double v, g, hessian;
            Sums(lower, upper, seed, covariance.lengthScaleField.At(a), out v, out g, out hessian);
            return meanHessian + covariance.sigma * hessian;
        }

        // A bound of the length of the gradient of the field over the segment [a, b] of the world, from the impulses that touch its box: the
        // gradient of the mean and the gradient of the noise (the gradient of an amplitude and of the levels that vary included)
        public double SegmentLipschitz(Vector3<double> a, Vector3<double> b, uint seed)
        {
            Vector3<double> lower = new Vector3<double>(std.min(a.x, b.x), std.min(a.y, b.y), std.min(a.z, b.z));
            Vector3<double> upper = new Vector3<double>(std.max(a.x, b.x), std.max(a.y, b.y), std.max(a.z, b.z));
            double meanLipschitz = mean.Lipschitz();
            if (covariance.IsStationary)
            {
                double v, g, hs;
                Sums(lower, upper, seed, covariance.lengthScaleField.At(a), out v, out g, out hs);
                return meanLipschitz + covariance.sigma * g;
            }
            double length = Length(b - a);
            double scaleMin = covariance.lengthScaleField.Minimum(), scaleMax = covariance.lengthScaleField.Maximum();
            if (!(covariance.lengthScaleField is ScConstantField))
            {
                // (the scales that the segment holds: those at its ends, and the rate of change over its length)
                double sa = covariance.lengthScaleField.At(a), sb = covariance.lengthScaleField.At(b);
                double slack = covariance.lengthScaleField.Lipschitz() * length;
                scaleMin = std.max(scaleMin, std.min(sa, sb) - slack);
                scaleMax = std.min(scaleMax, std.max(sa, sb) + slack);
            }
            double amplitudeMax = covariance.sigma * covariance.amplitudeField.Maximum();
            double amplitudeLipschitz = covariance.sigma * covariance.amplitudeField.Lipschitz();
            double noiseValue = 0, noiseGradient = 0;
            if (covariance.lengthScaleField is ScConstantField)
            {
                double s = covariance.lengthScaleField.At(a);
                double v, g, hs;
                Sums(lower, upper, seed, s, out v, out g, out hs);
                noiseValue = v;
                noiseGradient = g;
                double levelRate = 0;
                return meanLipschitz + amplitudeMax * (noiseGradient + levelRate * noiseValue) + amplitudeLipschitz * noiseValue;
            }
            int lowLevel = (int)std.floor(std.log(scaleMin) / logBase), highLevel = (int)std.floor(std.log(scaleMax) / logBase) + 1;
            double[] levelGradient = new double[highLevel - lowLevel + 1];
            double[] levelValue = new double[highLevel - lowLevel + 1];
            for (int level = lowLevel; level <= highLevel; ++level)
            {
                double v, g, hs;
                Sums(lower, upper, LevelSeed(seed, level), std.pow(covariance.multiResolutionBase, level), out v, out g, out hs);
                levelValue[level - lowLevel] = v;
                levelGradient[level - lowLevel] = g;
            }
            // (at every point only two adjacent levels count, with weights that are the cosine and the sine of an angle, so their combination is at most the
            // length of the vector of the two bounds; the weights turn with the position at the rate 1 / N^2 <= 2 of the blend parameter, which varies at
            // the rate of the level index)
            double rate = covariance.lengthScaleField.Lipschitz() / (scaleMin * logBase);
            double worst = 0;
            for (int level = lowLevel; level < highLevel; ++level)
            {
                double g0 = levelGradient[level - lowLevel], g1 = levelGradient[level + 1 - lowLevel];
                double v0 = levelValue[level - lowLevel], v1 = levelValue[level + 1 - lowLevel];
                double gradientPart = std.sqrt(g0 * g0 + g1 * g1);
                double valuePart = std.sqrt(v0 * v0 + v1 * v1);
                double turning = std.min(2 * valuePart, 1.7 * (v0 + v1));
                worst = std.max(worst, amplitudeMax * (gradientPart + rate * turning) + amplitudeLipschitz * valuePart);
            }
            return meanLipschitz + worst;
        }
    }
}
