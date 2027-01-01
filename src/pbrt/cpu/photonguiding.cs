// (not in pbrt-v4) Guiding of the emission of light subpaths: "Online Photon Guiding with 3D Gaussians for Caustics Rendering"
// (arXiv 2403.03641, 2024).
//
// Each light has a mixture of isotropic 3D Gaussians over the points that its light subpaths should be sent to (the first points of
// the subpaths that were of use to the image). A light subpath leaves a point x0 of the light in a direction drawn by drawing a point
// from the mixture and going towards it; the density of the direction is the paper's directional transform of a Gaussian
// (equations 13 and 14), with d the distance from x0 to the mean and theta the angle of the direction to it:
//
//     F(w) = [ s^2 e^(-d^2 / 2 s^2) d cos + sqrt(pi / 2) s e^(-d^2 sin^2 / 2 s^2) (s^2 + d^2 cos^2) (1 + erf(d cos / (sqrt(2) s))) ] / (2 pi s^2)^(3/2)
//
// The direction is drawn from the mixture with probability beta and from the light's own emission otherwise, and its density is the
// mixture of the two, in the weights of the strategies too (Vertex.PDFLight). The mixtures are fitted online: each pass, the first
// points of the light subpaths, weighted by how often the subpath was used (merged or connected with light for the image) over the
// density that it was emitted with, give a gradient of the Kullback-Leibler divergence, and Adam takes a step.
//
// As the paper: 32 Gaussians a light, positions scaled so that the diameter of the scene is 20, standard deviations 0.65 times a
// sigmoid, weights by a softmax, Adam with a rate from 0.1 down to 0.01, the first pass without guiding and the Gaussians started
// from a k-means of its points, beta rising linearly to 0.75 over 128 passes.
//
// Here for the area lights and the lights that emit from one point (point, spot, goniometric, projection), and, with the mixture projected onto a
// plane as the paper does, for the lights that emit parallel rays into the scene from a disc outside it: the distant lights and the lights at infinity
// (environment maps, skies). For these the direction stays the light's own and the mixture draws the point that the ray goes through:
// the density of the ray over the plane across its direction is the Gaussians projected along the direction,
//
//     p(x) = sum_i pi_i exp(-r_i^2 / 2 s_i^2) / (2 pi s_i^2),   r_i the distance of the mean of Gaussian i from the line of the ray,
//
// mixed with the uniform density of the disc. A distant light has a mixture of its own; the lights at infinity share one, because a
// camera subpath that leaves the scene ends on all of them at once (Vertex.PDFLight has no single light there).
// The paper's adaptive choice of the light (a tree over the lights with the counts of their photons) is not
// here: the lights are chosen by the light sampler of the integrator.

using System;
using System.Collections.Generic;
using static pbrt.pbrt;

namespace pbrt
{
    // The mixture of one light
    public sealed class GaussianEmissionMixture
    {
        public const int Count = 32;
        public const double SigmaScale = 0.65;

        // (the parameters that Adam moves: the means in scaled coordinates, the standard deviations before the sigmoid, the weights
        // before the softmax)
        private double[] parameters = new double[Count * 5];
        private double[] firstMoment = new double[Count * 5];
        private double[] secondMoment = new double[Count * 5];
        private double[] gradient = new double[Count * 5];
        private double gradientWeight;
        private int steps;
        // (what the sampling reads: set between the passes)
        private double[] mean = new double[Count * 3];
        private double[] sigma = new double[Count];
        private double[] weight = new double[Count];
        private double[] cdf = new double[Count];
        public bool ready;

        private List<double> startPoints = new List<double>();
        private object gate = new object();

        private void Refresh()
        {
            double largest = double.NegativeInfinity;
            for (int i = 0; i < Count; ++i)
            {
                largest = std.max(largest, parameters[Count * 4 + i]);
            }
            double sum = 0;
            for (int i = 0; i < Count; ++i)
            {
                mean[3 * i] = parameters[3 * i];
                mean[3 * i + 1] = parameters[3 * i + 1];
                mean[3 * i + 2] = parameters[3 * i + 2];
                sigma[i] = std.max(SigmaScale / (1 + std.exp(-parameters[Count * 3 + i])), 1e-4);
                weight[i] = std.exp(parameters[Count * 4 + i] - largest);
                sum += weight[i];
            }
            double running = 0;
            for (int i = 0; i < Count; ++i)
            {
                weight[i] /= sum;
                running += weight[i];
                cdf[i] = running;
            }
            cdf[Count - 1] = 1;
        }

        // The density of a direction from a point for one Gaussian (the directional transform)
        public static double DirectionalPdf(double d, double cosTheta, double s)
        {
            double s2 = s * s;
            double sin2 = std.max(0, 1 - cosTheta * cosTheta);
            double dc = d * cosTheta;
            double first = s2 * std.exp(-d * d / (2 * s2)) * dc;
            // (1 + erf(x) as erfc(-x): it stays accurate where the direction points away from the mean)
            double second = std.sqrt(Math.PI / 2) * s * std.exp(-d * d * sin2 / (2 * s2)) * (s2 + dc * dc) * Erfc(-dc / (std.sqrt(2) * s));
            double value = (first + second) / std.pow(2 * Math.PI * s2, 1.5);
            return value > 0 && !double.IsInfinity(value) ? value : 0;
        }

        // The density of a direction from the point x0 (scaled)
        public double Pdf(double x, double y, double z, Vector3f w)
        {
            double pdf = 0;
            for (int i = 0; i < Count; ++i)
            {
                double mx = mean[3 * i] - x, my = mean[3 * i + 1] - y, mz = mean[3 * i + 2] - z;
                double d = std.sqrt(mx * mx + my * my + mz * mz);
                double cosTheta = d > 0 ? (mx * w.x + my * w.y + mz * w.z) / d : 0;
                pdf += weight[i] * DirectionalPdf(d, std.clamp(cosTheta, -1, 1), sigma[i]);
            }
            return pdf;
        }

        // A direction from the point x0 (scaled): towards a point drawn from the mixture
        public bool Sample(double x, double y, double z, Float u, Point2f u0, Point2f u1, out Vector3f w)
        {
            int i = 0;
            while (i < Count - 1 && u >= cdf[i])
            {
                ++i;
            }
            // (three normal numbers by Box and Muller)
            double r0 = std.sqrt(-2 * std.log(std.max(1 - u0.x, 1e-30))), r1 = std.sqrt(-2 * std.log(std.max(1 - u1.x, 1e-30)));
            double n0 = r0 * std.cos(2 * Math.PI * u0.y), n1 = r0 * std.sin(2 * Math.PI * u0.y), n2 = r1 * std.cos(2 * Math.PI * u1.y);
            double dx = mean[3 * i] + sigma[i] * n0 - x, dy = mean[3 * i + 1] + sigma[i] * n1 - y, dz = mean[3 * i + 2] + sigma[i] * n2 - z;
            double length = std.sqrt(dx * dx + dy * dy + dz * dz);
            if (!(length > 0) || double.IsInfinity(length))
            {
                w = new Vector3f(0, 0, 1);
                return false;
            }
            w = new Vector3f((Float)(dx / length), (Float)(dy / length), (Float)(dz / length));
            return true;
        }

        // The density over the plane across the direction w of the line through the point x0 (scaled) in that direction: the Gaussians
        // projected along w
        public double PlanarPdf(double x, double y, double z, Vector3f w)
        {
            double pdf = 0;
            for (int i = 0; i < Count; ++i)
            {
                double mx = mean[3 * i] - x, my = mean[3 * i + 1] - y, mz = mean[3 * i + 2] - z;
                double along = mx * w.x + my * w.y + mz * w.z;
                double across2 = std.max(0, mx * mx + my * my + mz * mz - along * along);
                double s2 = sigma[i] * sigma[i];
                pdf += weight[i] * std.exp(-across2 / (2 * s2)) / (2 * Math.PI * s2);
            }
            return pdf;
        }

        // A point drawn from the mixture (scaled)
        public unsafe void SamplePoint(Float u, Point2f u0, Point2f u1, double* x, double* y, double* z)
        {
            int i = 0;
            while (i < Count - 1 && u >= cdf[i])
            {
                ++i;
            }
            double r0 = std.sqrt(-2 * std.log(std.max(1 - u0.x, 1e-30))), r1 = std.sqrt(-2 * std.log(std.max(1 - u1.x, 1e-30)));
            *x = mean[3 * i] + sigma[i] * r0 * std.cos(2 * Math.PI * u0.y);
            *y = mean[3 * i + 1] + sigma[i] * r0 * std.sin(2 * Math.PI * u0.y);
            *z = mean[3 * i + 2] + sigma[i] * r1 * std.cos(2 * Math.PI * u1.y);
        }

        // A first point of a light subpath of this light (scaled) that was used `uses` times, emitted with the density q
        public void Record(double x, double y, double z, double uses, double q)
        {
            if (!(uses > 0) || !(q > 0) || double.IsNaN(x + y + z) || double.IsInfinity(x + y + z))
            {
                return;
            }
            lock (gate)
            {
                if (!ready)
                {
                    if (startPoints.Count < 4 * 65536)
                    {
                        startPoints.Add(x);
                        startPoints.Add(y);
                        startPoints.Add(z);
                        startPoints.Add(uses);
                    }
                    return;
                }
                // The gradient of -log of the density of the mixture over space at the point, times the weight of the sample
                double w = uses / q;
                Span<double> responsibility = stackalloc double[Count];
                double total = 0;
                for (int i = 0; i < Count; ++i)
                {
                    double dx = x - mean[3 * i], dy = y - mean[3 * i + 1], dz = z - mean[3 * i + 2];
                    double s = sigma[i];
                    double value = weight[i] * std.exp(-(dx * dx + dy * dy + dz * dz) / (2 * s * s)) / std.pow(2 * Math.PI * s * s, 1.5);
                    responsibility[i] = value;
                    total += value;
                }
                if (!(total > 0) || double.IsInfinity(total))
                {
                    // (the point is far from every Gaussian: it pulls the nearest one)
                    int nearest = 0;
                    double best = double.PositiveInfinity;
                    for (int i = 0; i < Count; ++i)
                    {
                        double dx = x - mean[3 * i], dy = y - mean[3 * i + 1], dz = z - mean[3 * i + 2];
                        double distance = (dx * dx + dy * dy + dz * dz) / (sigma[i] * sigma[i]);
                        if (distance < best)
                        {
                            best = distance;
                            nearest = i;
                        }
                    }
                    responsibility.Clear();
                    responsibility[nearest] = 1;
                    total = 1;
                }
                for (int i = 0; i < Count; ++i)
                {
                    double r = responsibility[i] / total;
                    double dx = x - mean[3 * i], dy = y - mean[3 * i + 1], dz = z - mean[3 * i + 2];
                    double s = sigma[i];
                    double distance2 = dx * dx + dy * dy + dz * dz;
                    gradient[3 * i] -= w * r * dx / (s * s);
                    gradient[3 * i + 1] -= w * r * dy / (s * s);
                    gradient[3 * i + 2] -= w * r * dz / (s * s);
                    // (the standard deviation through its sigmoid)
                    gradient[Count * 3 + i] -= w * r * (distance2 / (s * s * s) - 3 / s) * s * (1 - s / SigmaScale);
                    // (the weight through the softmax)
                    gradient[Count * 4 + i] -= w * (r - weight[i]);
                }
                gradientWeight += w;
            }
        }

        // Between the passes: the Gaussians are started from the points of the first passes, or Adam takes a step
        public void Step()
        {
            lock (gate)
            {
                if (!ready)
                {
                    if (startPoints.Count >= 4 * Count)
                    {
                        Start();
                        startPoints = null;
                        ready = true;
                    }
                    return;
                }
                if (!(gradientWeight > 0))
                {
                    return;
                }
                ++steps;
                // (the rate goes from 0.1 down to 0.01)
                double rate = 0.01 + 0.09 * std.exp(-steps / 32.0);
                const double beta1 = 0.9, beta2 = 0.999, epsilon = 1e-8;
                for (int k = 0; k < parameters.Length; ++k)
                {
                    double g = gradient[k] / gradientWeight;
                    if (double.IsNaN(g) || double.IsInfinity(g))
                    {
                        g = 0;
                    }
                    firstMoment[k] = beta1 * firstMoment[k] + (1 - beta1) * g;
                    secondMoment[k] = beta2 * secondMoment[k] + (1 - beta2) * g * g;
                    double mHat = firstMoment[k] / (1 - std.pow(beta1, steps));
                    double vHat = secondMoment[k] / (1 - std.pow(beta2, steps));
                    parameters[k] -= rate * mHat / (std.sqrt(vHat) + epsilon);
                    gradient[k] = 0;
                }
                gradientWeight = 0;
                Refresh();
            }
        }

        // The Gaussians from a k-means of the points gathered so far (each with its number of uses as weight)
        private void Start()
        {
            int n = startPoints.Count / 4;
            RNG rng = new RNG(0x5eed, (ulong)n);
            double[] centre = new double[Count * 3];
            for (int i = 0; i < Count; ++i)
            {
                int pick = (int)std.min((long)(rng.Uniform<Float>() * n), n - 1);
                centre[3 * i] = startPoints[4 * pick];
                centre[3 * i + 1] = startPoints[4 * pick + 1];
                centre[3 * i + 2] = startPoints[4 * pick + 2];
            }
            int[] owner = new int[n];
            double[] sums = new double[Count * 5];
            for (int round = 0; round < 12; ++round)
            {
                Array.Clear(sums, 0, sums.Length);
                for (int p = 0; p < n; ++p)
                {
                    double x = startPoints[4 * p], y = startPoints[4 * p + 1], z = startPoints[4 * p + 2], w = startPoints[4 * p + 3];
                    int nearest = 0;
                    double best = double.PositiveInfinity;
                    for (int i = 0; i < Count; ++i)
                    {
                        double dx = x - centre[3 * i], dy = y - centre[3 * i + 1], dz = z - centre[3 * i + 2];
                        double distance = dx * dx + dy * dy + dz * dz;
                        if (distance < best)
                        {
                            best = distance;
                            nearest = i;
                        }
                    }
                    owner[p] = nearest;
                    sums[5 * nearest] += w * x;
                    sums[5 * nearest + 1] += w * y;
                    sums[5 * nearest + 2] += w * z;
                    sums[5 * nearest + 3] += w;
                    sums[5 * nearest + 4] += w * best;
                }
                for (int i = 0; i < Count; ++i)
                {
                    if (sums[5 * i + 3] > 0)
                    {
                        centre[3 * i] = sums[5 * i] / sums[5 * i + 3];
                        centre[3 * i + 1] = sums[5 * i + 1] / sums[5 * i + 3];
                        centre[3 * i + 2] = sums[5 * i + 2] / sums[5 * i + 3];
                    }
                }
            }
            double totalWeight = 0;
            for (int i = 0; i < Count; ++i)
            {
                totalWeight += sums[5 * i + 3];
            }
            for (int i = 0; i < Count; ++i)
            {
                parameters[3 * i] = centre[3 * i];
                parameters[3 * i + 1] = centre[3 * i + 1];
                parameters[3 * i + 2] = centre[3 * i + 2];
                // (the spread of the points of the cluster about its centre, per dimension)
                double spread = sums[5 * i + 3] > 0 ? std.sqrt(sums[5 * i + 4] / sums[5 * i + 3] / 3) : 0.1;
                double s = std.clamp(spread, 0.03, 0.6);
                parameters[Count * 3 + i] = std.log(s / (SigmaScale - s));
                parameters[Count * 4 + i] = std.log(std.max(sums[5 * i + 3] / totalWeight, 1e-3));
            }
            Refresh();
        }

        public string Describe()
        {
            int heavy = 0;
            double smallest = double.PositiveInfinity;
            for (int i = 0; i < Count; ++i)
            {
                if (weight[i] > 0.5 / Count)
                {
                    ++heavy;
                }
                smallest = std.min(smallest, sigma[i]);
            }
            return ready ? heavy + " Gaussians above half the mean weight, the smallest deviation " + smallest.ToString("F3") + ", " + steps + " steps" : "not started";
        }
    }

    // What a light subpath was emitted with, for the fit of its light
    public struct LightEmissionRecord
    {
        public GaussianEmissionMixture mixture;
        public double x, y, z;
        public double q;
        public bool hasPoint;
    }

    public sealed class LightEmissionGuide
    {
        // "lightguidingfraction", "lightguidingramp": the probability of the guided direction rises linearly to the fraction over the
        // passes of the ramp
        public Float fraction = 0.75f;
        public int ramp = 128;
        private Float beta;
        private Point3f centre;
        private double scale;
        private Dictionary<Light, GaussianEmissionMixture> mixtures = new Dictionary<Light, GaussianEmissionMixture>();
        // (the one mixture of the lights at infinity)
        private GaussianEmissionMixture infiniteMixture = new GaussianEmissionMixture();
        private Float sceneRadius;
        private object gate = new object();
        public long guidedEmissions, recorded;

        [ThreadStatic] public static LightEmissionRecord last;

        public static LightEmissionGuide Create(ParameterDictionary parameters, Primitive aggregate, FileLoc loc)
        {
            if (!parameters.GetOneBool("lightguiding", false))
            {
                return null;
            }
            LightEmissionGuide guide = new LightEmissionGuide();
            guide.fraction = parameters.GetOneFloat("lightguidingfraction", 0.75f);
            guide.ramp = parameters.GetOneInt("lightguidingramp", 128);
            if (!(guide.fraction >= 0 && guide.fraction <= 0.95f))
            {
                ErrorExit(loc, "\"lightguidingfraction\" must be in [0, 0.95]: the emission of the light keeps a share of the subpaths, which is what makes the estimate unbiased.");
            }
            Bounds3f bounds = aggregate.Bounds();
            Float radius;
            Point3f boundsCentre;
            unsafe
            {
                bounds.BoundingSphere(&boundsCentre, &radius);
            }
            guide.centre = boundsCentre;
            guide.sceneRadius = radius;
            // (the positions are scaled so that the diameter of the scene is 20)
            guide.scale = radius > 0 ? 20.0 / (2 * radius) : 1;
            return guide;
        }

        public void PreparePass(int pass)
        {
            // (the first pass is without guiding: its points start the Gaussians)
            beta = pass < 1 ? 0 : (ramp > 0 ? fraction * std.min(1.0f, (Float)pass / ramp) : fraction);
            lock (gate)
            {
                foreach (GaussianEmissionMixture mixture in mixtures.Values)
                {
                    mixture.Step();
                }
            }
            infiniteMixture.Step();
        }

        private GaussianEmissionMixture MixtureOf(Light light, bool create)
        {
            lock (gate)
            {
                if (!mixtures.TryGetValue(light, out GaussianEmissionMixture mixture) && create)
                {
                    mixture = new GaussianEmissionMixture();
                    mixtures.Add(light, mixture);
                }
                return mixture;
            }
        }

        // The density of the direction w of a light subpath that leaves the point p of the light, given the density of the light's own
        // emission: the mixture of the two
        public Float MixedPdf(Light light, Point3f p, Vector3f w, Float ownPdf)
        {
            if (!(beta > 0) || !Guides(light))
            {
                return ownPdf;
            }
            GaussianEmissionMixture mixture = MixtureOf(light, false);
            if (mixture == null || !mixture.ready)
            {
                return ownPdf;
            }
            return (Float)(beta * mixture.Pdf((p.x - centre.x) * scale, (p.y - centre.y) * scale, (p.z - centre.z) * scale, w) + (1 - beta) * ownPdf);
        }

        // The lights that emit parallel rays from a disc outside the scene: the distant lights and the lights at infinity
        public static bool GuidesParallel(Light light)
        {
            return light.Type() == LightType.DeltaDirection || light.Type() == LightType.Infinite;
        }

        private GaussianEmissionMixture ParallelMixtureOf(Light light, bool create)
        {
            return light == null || light.Type() == LightType.Infinite ? infiniteMixture : MixtureOf(light, create);
        }

        // The density over the plane across w of a light subpath of a distant light or of a light at infinity (`light` null: the lights
        // at infinity) that goes through the point p in the direction w, given the uniform density of the disc: the mixture of the two
        public Float ParallelPdf(Light light, Point3f p, Vector3f w, Float ownPdf)
        {
            if (!(beta > 0))
            {
                return ownPdf;
            }
            GaussianEmissionMixture mixture = ParallelMixtureOf(light, false);
            if (mixture == null || !mixture.ready)
            {
                return ownPdf;
            }
            double planar = mixture.PlanarPdf((p.x - centre.x) * scale, (p.y - centre.y) * scale, (p.z - centre.z) * scale, w) * scale * scale;
            return (Float)(beta * planar + (1 - beta) * ownPdf);
        }

        // The emission of a light subpath of a distant light or of a light at infinity: the direction is the light's, and with
        // probability beta the ray goes through a point drawn from the mixture
        private unsafe void EmitParallel(Light light, ref LightLeSample les, Sampler sampler)
        {
            GaussianEmissionMixture mixture = ParallelMixtureOf(light, true);
            last.mixture = mixture;
            last.q = les.pdfPos;
            if (!mixture.ready || !(beta > 0))
            {
                return;
            }
            Vector3f w = les.ray.d;
            Point3f origin = les.ray.o;
            Float ownPdf = les.pdfPos;
            if (sampler.Get1D() < beta)
            {
                Float u = sampler.Get1D();
                Point2f u0 = sampler.Get2D(), u1 = sampler.Get2D();
                double z;
                double y;
                double x;
                mixture.SamplePoint(u, u0, u1, &x, &y, &z);
                Point3f through = new Point3f((Float)(centre.x + x / scale), (Float)(centre.y + y / scale), (Float)(centre.z + z / scale));
                // (the ray starts in the plane of the disc of the light, which is across w behind the scene)
                Float back = Dot(through - les.ray.o, w);
                origin = through - back * w;
                // (outside the disc the light's own emission has no density, and the ray cannot meet the scene)
                Vector3f fromAxis = origin - (centre - sceneRadius * w);
                if (LengthSquared(fromAxis) > Sqr(sceneRadius))
                {
                    ownPdf = 0;
                }
                System.Threading.Interlocked.Increment(ref guidedEmissions);
            }
            double planar = mixture.PlanarPdf((origin.x - centre.x) * scale, (origin.y - centre.y) * scale, (origin.z - centre.z) * scale, w) * scale * scale;
            Float pdfPos = (Float)(beta * planar + (1 - beta) * ownPdf);
            SampledSpectrum L = les.L;
            if (!(pdfPos > 0) || Float.IsInfinity(pdfPos) || Float.IsNaN(pdfPos))
            {
                L = new SampledSpectrum(0f);
                pdfPos = 1;
            }
            les = new LightLeSample(L, new Ray(origin, w, les.ray.time), pdfPos, les.pdfDir, les.medium);
            last.q = pdfPos;
        }

        // The lights whose subpaths are guided: the area lights, and the lights that emit from one point (point, spot, goniometric and
        // projection lights)
        public static bool Guides(Light light)
        {
            return light is DiffuseAreaLight || light is PointLight || light is SpotLight || light is GoniometricLight || light is ProjectionLight;
        }

        // The emission of a light subpath of an area light, from the point that the light sampled: the direction is drawn from the mixture
        // of the light with probability beta, and the sample comes back with that direction, what the light emits in it and the mixed
        // density. Returns false where the light emits nothing in the direction (the subpath is its first vertex alone).
        public void Emit(Light light, ref LightLeSample les, Sampler sampler, SampledWavelengths lambda)
        {
            last = default;
            if (!les.intr && GuidesParallel(light))
            {
                EmitParallel(light, ref les, sampler);
                return;
            }
            bool area = light is DiffuseAreaLight && les.intr;
            if (!area && (les.intr || !Guides(light)))
            {
                return;
            }
            GaussianEmissionMixture mixture = MixtureOf(light, true);
            Interaction intr = area ? les.intr.value() : null;
            Point3f p = area ? intr.p() : les.ray.o;
            double x = (p.x - centre.x) * scale, y = (p.y - centre.y) * scale, z = (p.z - centre.z) * scale;
            last.mixture = mixture;
            last.q = les.pdfDir;
            if (!mixture.ready || !(beta > 0))
            {
                return;
            }
            Float choose = sampler.Get1D();
            Vector3f w = les.ray.d;
            if (choose < beta)
            {
                Float u = sampler.Get1D();
                Point2f u0 = sampler.Get2D(), u1 = sampler.Get2D();
                if (!mixture.Sample(x, y, z, u, u0, u1, out w))
                {
                    w = les.ray.d;
                }
                else
                {
                    System.Threading.Interlocked.Increment(ref guidedEmissions);
                }
            }
            Float pdfPos, ownPdf;
            unsafe
            {
                if (area)
                {
                    light.PDF_Le(intr, w, &pdfPos, &ownPdf);
                }
                else
                {
                    light.PDF_Le(new Ray(p, w, les.ray.time), &pdfPos, &ownPdf);
                }
            }
            Float pdfDir = (Float)(beta * mixture.Pdf(x, y, z, w) + (1 - beta) * ownPdf);
            SampledSpectrum L;
            if (area)
            {
                L = ownPdf > 0 ? light.L(p, intr.n, intr.uv, w, lambda, intr.time) : new SampledSpectrum(0f);
            }
            else if (!light.PointEmission(w, lambda, les.ray.time, out L))
            {
                L = new SampledSpectrum(0f);
            }
            if (!(pdfDir > 0) || Float.IsInfinity(pdfDir) || Float.IsNaN(pdfDir))
            {
                L = new SampledSpectrum(0f);
                pdfDir = 1;
            }
            if (area)
            {
                les = new LightLeSample(L, new Ray(intr.SpawnRay(w)), intr, les.pdfPos, pdfDir);
            }
            else
            {
                Ray guided = new Ray(p, w, les.ray.time);
                les = new LightLeSample(L, guided, les.pdfPos, pdfDir, les.medium);
            }
            last.q = pdfDir;
        }

        // The first point of the light subpath that was just emitted
        public void FirstPoint(Point3f p)
        {
            last.x = (p.x - centre.x) * scale;
            last.y = (p.y - centre.y) * scale;
            last.z = (p.z - centre.z) * scale;
            last.hasPoint = last.mixture != null;
        }

        // A light subpath was used `uses` times for the image
        public void Record(in LightEmissionRecord record, int uses)
        {
            if (record.mixture == null || !record.hasPoint || uses <= 0)
            {
                return;
            }
            System.Threading.Interlocked.Increment(ref recorded);
            record.mixture.Record(record.x, record.y, record.z, uses, record.q);
        }

        public void Report()
        {
            Printf("light guiding: %d guided emissions, %d light subpaths recorded, the probability of the guided direction is %.2f\n", guidedEmissions, recorded, beta);
            lock (gate)
            {
                int index = 0;
                foreach (GaussianEmissionMixture mixture in mixtures.Values)
                {
                    if (index++ < 8)
                    {
                        Printf("light guiding: light %d: %s\n", index, mixture.Describe());
                    }
                }
            }
            if (infiniteMixture.ready)
            {
                Printf("light guiding: the lights at infinity: %s\n", infiniteMixture.Describe());
            }
        }
    }

}  // namespace pbrt
