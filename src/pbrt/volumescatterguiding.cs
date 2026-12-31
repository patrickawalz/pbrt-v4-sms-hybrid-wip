// (not in pbrt-v4) Volume scattering probability guiding: Xu, Herholz, Manzi, Papas and Gross, "Volume Scattering Probability Guiding"
// (SIGGRAPH Asia 2024). The probability that the ray of a path scatters in the medium before the next surface (the VSP) is that of the
// transmittance with delta tracking; here it is moved towards a target, which the guiding field of Open PGL learns for each direction
// (ParallaxAwareVonMisesFisherMixture.volumeScatterProbability, cpu/pathguiding.cs).
//
// A medium with a majorant (section 4 of the paper): the candidates of ratio tracking along the whole ray are kept. A candidate of the
// volume has the weight of its real collision times the null collisions before it, the surface has the product of all the null
// collisions (the ratio tracking transmittance); these are the probabilities of delta tracking, and sum to one. For the target the weights
// of the volume are scaled by target / (1 - transmittance estimate) and that of the surface by (1 - target) / estimate, mixed with the
// weights of delta tracking (the defensive mixture, alpha), and one candidate is drawn; its weight is its delta tracking weight over the
// probability it was drawn with. Where the ray has no candidate the surface is taken; the majorant is raised to at least
// -ln(1 - target) / distance and the target to target / (1 - exp(-majorant length)), so that the volume is reached as often as the
// target asks.
//
// Unbiased for any target: given the candidates, each is drawn with a positive probability wherever its delta tracking probability is
// positive (the mixture), and is weighed by the ratio of the two. The wavelengths: the candidates are drawn with one majorant for all
// of them (the largest), so that they do not depend on the hero wavelength; the probabilities of a candidate are then known for every
// wavelength, and the densities of the wavelengths of the path (VolumeContext.r) take their ratio to the hero's.
//
// A medium that is the same everywhere needs no candidates: the distance is drawn from the exponential density cut at the surface with
// the probability of the mixture, and the surface is taken otherwise, with their densities in closed form.

using System;
using static pbrt.pbrt;

namespace pbrt
{

    public static unsafe class VolumeScatterGuiding
    {
        // The largest target: the surface keeps a share
        public const Float MaxTarget = 0.999f;

        // (for the report of the guiding, MAGI_GUIDING_STATISTICS: the rays whose distance was drawn with a target, of each kind, and how
        // many of them scattered in the volume)
        public static long homogeneousRays, homogeneousCollisions, heterogeneousRays, heterogeneousCollisions, heterogeneousCandidates;

        // Whether the ray of the context is one whose distance is drawn with a target
        public static bool Applies(VolumeContext ctx, Medium medium)
        {
            return ctx.vspTarget >= 0 && ctx.mayScatter && ctx.joint == null && medium.volumeIntegrator.DistanceMode == VolumeDistanceSampling.Density &&
                   !ProductionPathIntegrator.Gathers(medium) && !Fluorescence.Active && !Phosphorescence.Active;
        }

        // The probability of the volume for a wavelength whose delta tracking probability of the surface is `through`
        static Float VolumeProbability(Float target, Float mix, Float through)
        {
            if (!(through > 0) || !(through < 1))
            {
                return 1 - through;
            }
            return mix * target + (1 - mix) * (1 - through);
        }

        // The medium that is the same everywhere, with the extinction sigma_t up to the distance (which may be infinite). Returns true for
        // a collision at t; weight is what the throughput of the path is multiplied by and r the densities of the wavelengths.
        public static bool SampleHomogeneous(VolumeContext ctx, SampledSpectrum sigma_t, SampledSpectrum scatter, Float distance, Float uChoice, Float uDistance,
                                             out Float t, out SampledSpectrum weight, ref SampledSpectrum r)
        {
            Float target = std.min(ctx.vspTarget, MaxTarget);
            SampledSpectrum through = new SampledSpectrum(0f);
            SampledSpectrum volume = new SampledSpectrum(0f);
            for (int i = 0; i < NSpectrumSamples; ++i)
            {
                through[i] = IsInf(distance) ? (sigma_t[i] > 0 ? 0 : 1) : FastExp(-sigma_t[i] * distance);
                volume[i] = VolumeProbability(target, ctx.vspMix, through[i]);
            }
            t = 0;
            System.Threading.Interlocked.Increment(ref homogeneousRays);
            if (uChoice < volume[0])
            {
                System.Threading.Interlocked.Increment(ref homogeneousCollisions);
                // (the exponential density of the hero wavelength cut at the distance)
                Float s0 = sigma_t[0];
                t = -std.log(1 - uDistance * (1 - through[0])) / s0;
                if (!(t >= 0) || !(t < distance))
                {
                    t = std.max<Float>(0, std.min(t, distance * OneMinusEpsilon));
                }
                SampledSpectrum pdf = new SampledSpectrum(0f);
                SampledSpectrum T = new SampledSpectrum(0f);
                for (int i = 0; i < NSpectrumSamples; ++i)
                {
                    T[i] = FastExp(-sigma_t[i] * t);
                    pdf[i] = through[i] < 1 ? volume[i] * sigma_t[i] * T[i] / (1 - through[i]) : 0;
                }
                if (!(pdf[0] > 0))
                {
                    weight = new SampledSpectrum(0f);
                    r = new SampledSpectrum(0f);
                    return true;
                }
                weight = T * scatter / pdf[0];
                r *= pdf / pdf[0];
                return true;
            }
            Float surface = 1 - volume[0];
            if (!(surface > 0))
            {
                weight = new SampledSpectrum(0f);
                r = new SampledSpectrum(0f);
                return false;
            }
            weight = through / surface;
            SampledSpectrum densities = new SampledSpectrum(0f);
            for (int i = 0; i < NSpectrumSamples; ++i)
            {
                densities[i] = (1 - volume[i]) / surface;
            }
            r *= densities;
            return false;
        }

        // The medium with a majorant. Returns true for a collision at `point` with the properties `at`.
        public static bool SampleHeterogeneous(VolumeContext ctx, Medium medium, Ray ray, Float distance, ref RNG rng, out Point3f point, out MediumProperties at,
                                               out SampledSpectrum weight, ref SampledSpectrum r)
        {
            SampledWavelengths lambda = ctx.lambda;
            Float target = std.min(ctx.vspTarget, MaxTarget);
            Float bound = IsInf(distance) || !(distance > 0) ? 0 : -std.log(1 - target) / distance;
            RayMajorantIterator iterator = medium.SampleRay(ray, distance, lambda);
            // (the product of the null collisions so far, for each wavelength)
            SampledSpectrum prefix = new SampledSpectrum(1f);
            double majorantLength = 0;
            int candidates = 0;
            Float sumHero = 0;
            SampledSpectrum chosenValue = default, chosenProbability = default;
            point = default;
            at = default;
            bool sampling = true;
            while (true)
            {
                pstd.optional<RayMajorantSegment> next = iterator.Next();
                if (!next)
                {
                    break;
                }
                RayMajorantSegment segment = next.value();
                Float majorant = std.max(segment.sigma_maj.MaxComponentValue(), bound);
                Float length = segment.tMax - segment.tMin;
                if (!(majorant > 0) || !(length > 0))
                {
                    continue;
                }
                if (IsInf(length))
                {
                    length = Float.MaxValue;
                }
                majorantLength += (double)majorant * length;
                if (!sampling)
                {
                    continue;
                }
                Float t = segment.tMin;
                while (true)
                {
                    t += SampleExponential(rng.Uniform<Float>(), majorant);
                    if (!(t < segment.tMax))
                    {
                        break;
                    }
                    ++candidates;
                    Point3f p = ray.Apply(t);
                    MediumProperties mp = medium.SamplePoint(p, ray.d, lambda, ray.time);
                    SampledSpectrum sigma_t = mp.sigma_a + mp.sigma_s;
                    SampledSpectrum real = new SampledSpectrum(0f);
                    for (int i = 0; i < NSpectrumSamples; ++i)
                    {
                        real[i] = Clamp(sigma_t[i] / majorant, 0, 1);
                    }
                    SampledSpectrum probability = real * prefix;
                    if (probability[0] > 0)
                    {
                        sumHero += probability[0];
                        if (rng.Uniform<Float>() * sumHero < probability[0])
                        {
                            chosenProbability = probability;
                            // (the scattering coefficient over the majorant, times the null collisions before: what a collision of delta
                            // tracking carries with its probability)
                            chosenValue = prefix * MediumEvents.ScatterWeight(mp) / majorant;
                            point = p;
                            at = mp;
                        }
                    }
                    for (int i = 0; i < NSpectrumSamples; ++i)
                    {
                        prefix[i] *= 1 - real[i];
                    }
                    if (!(bool)prefix)
                    {
                        // (nothing passes this candidate at any wavelength: the candidates after it have no weight)
                        sampling = false;
                        break;
                    }
                }
            }
            System.Threading.Interlocked.Increment(ref heterogeneousRays);
            System.Threading.Interlocked.Add(ref heterogeneousCandidates, candidates);
            if (candidates == 0)
            {
                // (no candidate: the surface, as delta tracking with this majorant would have it)
                weight = new SampledSpectrum(1f);
                return false;
            }
            Float none = (Float)Math.Exp(-majorantLength);
            Float raised = none < 1 ? std.min(target / (1 - none), MaxTarget) : target;
            SampledSpectrum volume = new SampledSpectrum(0f);
            for (int i = 0; i < NSpectrumSamples; ++i)
            {
                volume[i] = VolumeProbability(raised, ctx.vspMix, prefix[i]);
            }
            if (sumHero > 0 && rng.Uniform<Float>() < volume[0])
            {
                SampledSpectrum pmf = new SampledSpectrum(0f);
                for (int i = 0; i < NSpectrumSamples; ++i)
                {
                    pmf[i] = prefix[i] < 1 ? chosenProbability[i] * volume[i] / (1 - prefix[i]) : 0;
                }
                if (!(pmf[0] > 0))
                {
                    weight = new SampledSpectrum(0f);
                    r = new SampledSpectrum(0f);
                    return true;
                }
                System.Threading.Interlocked.Increment(ref heterogeneousCollisions);
                weight = chosenValue / pmf[0];
                r *= pmf / pmf[0];
                return true;
            }
            Float surface = sumHero > 0 ? 1 - volume[0] : 1;
            if (!(surface > 0))
            {
                weight = new SampledSpectrum(0f);
                r = new SampledSpectrum(0f);
                return false;
            }
            weight = prefix / surface;
            SampledSpectrum densities = new SampledSpectrum(0f);
            for (int i = 0; i < NSpectrumSamples; ++i)
            {
                densities[i] = (sumHero > 0 ? 1 - volume[i] : prefix[i]) / surface;
            }
            r *= densities;
            return false;
        }
    }

}  // namespace pbrt
