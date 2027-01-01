// (not in pbrt-v4) Path guiding with the port of Intel Open PGL (src/ext/openpgl), the way Blender Cycles uses the library
// (intern/cycles/kernel/integrator/guiding.h, intern/cycles/integrator/path_trace.cpp and path_trace_work_cpu.cpp):
//
//   a field of the incident radiance (a kd-tree over the scene whose leaves hold parallax-aware mixtures of von Mises-Fisher lobes) is fitted
//   to the samples of the paths of the passes so far; at a point of a path the mixture of the leaf of the point, times the cosine of the
//   surface or the Henyey-Greenstein lobe of the medium, is one of two ways to draw the next direction, the scattering function of the point
//   being the other, and the direction is drawn from the one-sample mixture of the two (BSDF.Guided, GuidedPhaseFunction).
//
// Unbiased: the density of a direction is the density of that mixture wherever the path asks for it (the sample, next event estimation and
// the emission that the path finds), the field does not change within a pass (it is updated between passes, from the samples of the passes
// before), and the choice of the leaf (stochastic nearest neighbours) does not depend on the direction that is drawn.
//
// "guidingtype" "ris" is Cycles' resampling between the two (BSDF.GuidedRis), for integralvolpath. Not taken from Cycles: its "roughness"
// sampling type, and the guiding of the direction after a subsurface scattering.

using System;
using System.Collections.Generic;
using static pbrt.pbrt;

namespace pbrt
{

    // The phase function of a point of a medium with the guiding distribution of the point: the value is the phase function's and the
    // direction is drawn from the mixture of the two, whose density PDF() is
    public sealed unsafe class GuidedPhaseFunction : PhaseFunction
    {
        public GuidedPhaseFunction(PhaseFunction phase, openpgl.IVolumeSamplingDistribution guide, Float probability)
        {
            this.phase = phase;
            this.guide = guide;
            this.probability = probability;
        }

        public override Float p(Vector3f wo, Vector3f wi)
        {
            return phase.p(wo, wi);
        }

        public override bool WavelengthDependent()
        {
            return phase.WavelengthDependent();
        }

        public override SampledSpectrum pSpectral(Vector3f wo, Vector3f wi)
        {
            return phase.pSpectral(wo, wi);
        }

        public override bool DependsOnAngleOnly()
        {
            return false;
        }

        public override pstd.optional<PhaseFunctionSample> Sample_p(Vector3f wo, Point2f u)
        {
            if (u.x < probability)
            {
                openpgl.Vector3 d = guide.sample(new openpgl.Vector2(u.x / probability, u.y));
                Vector3f wi = new Vector3f(d.x, d.y, d.z);
                Float value = phase.p(wo, wi);
                Float pdf = probability * guide.pdf(d) + (1 - probability) * phase.PDF(wo, wi);
                if (!(value > 0) || !(pdf > 0) || Float.IsInfinity(pdf))
                {
                    return default;
                }
                PhaseFunctionSample fromGuide = new PhaseFunctionSample();
                fromGuide.p = value;
                fromGuide.wi = wi;
                fromGuide.pdf = pdf;
                return fromGuide;
            }
            Point2f remapped = new Point2f(std.min((u.x - probability) / (1 - probability), OneMinusEpsilon), u.y);
            pstd.optional<PhaseFunctionSample> ps = phase.Sample_p(wo, remapped);
            if (!ps || ps.value().pdf == 0)
            {
                return default;
            }
            PhaseFunctionSample s = ps.value();
            if (s.delta)
            {
                // (the ray goes on undisturbed: the guide has no density for it)
                s.pdf *= 1 - probability;
                return s;
            }
            s.pdf = probability * guide.pdf(new openpgl.Vector3(s.wi.x, s.wi.y, s.wi.z)) + (1 - probability) * s.pdf;
            if (!(s.pdf > 0) || Float.IsInfinity(s.pdf))
            {
                return default;
            }
            return s;
        }

        public override Float PDF(Vector3f wo, Vector3f wi)
        {
            return probability * guide.pdf(new openpgl.Vector3(wi.x, wi.y, wi.z)) + (1 - probability) * phase.PDF(wo, wi);
        }

        // The light that the field has leave this point in a direction (Open PGL: the histogram of the region), or -1
        public Float OutgoingRadiance(Vector3f wo)
        {
            Float radiance = guide.outgoingRadiance(new openpgl.Vector3(wo.x, wo.y, wo.z)).x;
            return Float.IsNaN(radiance) ? -1 : radiance;
        }

        // (volumescatterguiding.cs) The volume scattering probability that the guiding field has for a direction from this point
        public Float VolumeScatterProbability(Vector3f wi)
        {
            Float probability = guide.volumeScatterProbability(new openpgl.Vector3(wi.x, wi.y, wi.z));
            return Float.IsNaN(probability) ? -1 : probability;
        }

        public override string ToString()
        {
            return StringPrintf("[ GuidedPhaseFunction phase: %s probability: %f ]", phase, probability);
        }

        private PhaseFunction phase;
        private openpgl.IVolumeSamplingDistribution guide;
        private Float probability;
    }

    // What a thread keeps for the path that it follows: the segments of the path, for the samples of the field, and the guiding
    // distributions of its points (one for each point: the scattering functions of the earlier points of a path stay in use)
    public sealed class GuidedPath
    {
        public PathGuiding owner;
        public openpgl.PathSegmentDataStorage segments = new openpgl.PathSegmentDataStorage();
        public List<openpgl.ISurfaceSamplingDistribution> surfaces = new List<openpgl.ISurfaceSamplingDistribution>();
        public List<openpgl.IVolumeSamplingDistribution> volumes = new List<openpgl.IVolumeSamplingDistribution>();
        public int surfacesUsed, volumesUsed;
        // (focalguiding.cs) the distributions with the focal fields, and per segment what the path had gathered when it scattered there
        public List<FocalSurfaceDistribution> focalSurfaces = new List<FocalSurfaceDistribution>();
        public List<FocalVolumeDistribution> focalVolumes = new List<FocalVolumeDistribution>();
        public int focalSurfacesUsed, focalVolumesUsed;
        public Float[] focalLight = new Float[64];
        public bool record;
        public bool usable;
        public int last = -1;
        public Float lastLight;
        public Float lastWeight;
        // ("guidingrr") The probability that the camera subpath of a bidirectional integrator survives the roulette after the vertex that
        // it is at, or -1
        public Float survival = -1;
    }

    public sealed class PathGuiding
    {
        // The parameters (those of Cycles, with its defaults: "guiding_training_samples" 128, "surface_guiding_probability" and
        // "volume_guiding_probability" 0.5, "guiding_roughness_threshold" 0.05, guide direct light and use MIS weights on)
        public Float surfaceProbability = 0.5f;
        public Float volumeProbability = 0.5f;
        public int trainingSamples = 128;
        public Float roughnessThreshold = 0.05f;
        public bool deterministic = true;
        // ("guidingtype" "ris") Cycles' resampled importance sampling at the surfaces whose BxDF samples in closed form
        public bool ris = false;
        // ("guidingvsp") Volume scattering probability guiding (volumescatterguiding.cs): the share of the target in the mixture with the
        // probability of the transmittance ("guidingvspmix", 0.75 in the paper), and whether the target is the one for the least
        // variance ("guidingvspvariance": the square roots of the second moments; else the shares of the contributions)
        public bool vsp = false;
        public Float vspMix = 0.75f;
        // "guidingvspcamera": the rays of the camera get their volume scattering probability from the image-space guiding buffer of
        // Open PGL (the share of the light of the pixel that comes over a first point in a medium), which the field cannot give them
        public bool vspCamera = true;
        // "guidingrr": the Russian roulette of Open PGL (GuidedRussianRoulette: the adjoint-driven roulette of Vorba and Krivanek 2016
        // without its splitting), from the light that the field has leave the point and the denoised estimate of the pixel in the
        // image-space guiding buffer. "guidingrrmin", "guidingrrmax": the bounds of the probability to survive; the least is above zero,
        // which is what keeps the estimate unbiased.
        // "guidingfocal": focal path guiding (focalguiding.cs) beside the field of Open PGL. "guidingfocalfraction": the share of the
        // guided samples that the focal fields take where the field of Open PGL has a distribution too (elsewhere they take all).
        // "guidingfocalthreshold", "guidingfocaldepth", "guidingfocaldecay": the share of the weight above which a leaf of the octrees
        // is split, their greatest depth, and what a leaf keeps of what it gathered from one iteration to the next.
        public FocalField focal;
        public Float focalFraction = 0.5f;
        public bool roulette = false;
        public Float rouletteMin = 0.05f;
        public Float rouletteMax = 1;
        // The pixel that this thread is at (RayIntegrator.EvaluatePixelSample)
        [ThreadStatic] public static Point2i pixel;

        private const int MaxSegments = 1024;

        private openpgl.Device device;
        private openpgl.ISurfaceVolumeField field;
        private openpgl.SampleDataStorage storage;
        private bool trained;
        private bool training = true;
        private double updateSeconds;
        private int updates;
        private ulong surfaceSamples, volumeSamples;
        private Float farDistance;
        private bool varianceBasedVsp;
        // (Open PGL: ImageSpaceGuidingBuffer) null where neither the roulette nor the rays of the camera use it
        private openpgl.ImageSpaceGuidingBuffer buffer;
        private Point2i bufferOrigin;
        private openpgl.Vector2i bufferResolution;
        private int bufferUpdates;
        private double bufferSeconds;
        public static long rouletteDecisions, rouletteEnded;
        private static readonly bool Statistics = Environment.GetEnvironmentVariable("MAGI_GUIDING_STATISTICS") == "1";

        public static void CountRoulette(bool ended)
        {
            if (Statistics)
            {
                System.Threading.Interlocked.Increment(ref ended ? ref rouletteEnded : ref rouletteDecisions);
            }
        }

        [ThreadStatic] private static GuidedPath threadPath;

        // stochasticLookup: the leaf of the field for a point is drawn among the nearest leaves (Open PGL's default, which hides the borders
        // of the leaves), or is the leaf that holds the point. A bidirectional integrator needs the second: the density that a camera subpath
        // would have had at a vertex of a light subpath has to be a function of the vertex alone.
        public PathGuiding(Bounds3f sceneBounds, bool stochasticLookup, bool varianceBasedVsp = false, openpgl.SignatureSTreeBuilder.Settings adaptiveTree = null)
        {
            device = new openpgl.Device();
            openpgl.PGLFieldArguments arguments = new openpgl.PGLFieldArguments();
            // (Cycles: path_trace.cpp, PathTrace::guiding_prepare_structures)
            openpgl.PGLFieldArguments.pglFieldArgumentsSetDefaults(arguments, openpgl.PGL_SPATIAL_STRUCTURE_TYPE.PGL_SPATIAL_STRUCTURE_KDTREE,
                                                                  openpgl.PGL_DIRECTIONAL_DISTRIBUTION_TYPE.PGL_DIRECTIONAL_DISTRIBUTION_PARALLAX_AWARE_VMM,
                                                                  deterministic);
            arguments.spatialSturctureArguments.knnLookup = stochasticLookup;
            arguments.spatialSturctureArguments.illuminationAware = adaptiveTree;
            arguments.varianceBasedVSP = varianceBasedVsp;
            this.varianceBasedVsp = varianceBasedVsp;
            field = device.newField(arguments);
            storage = openpgl.SampleDataStorage.newSampleDataStorage();
            Float diagonal = Length(sceneBounds.Diagonal());
            farDistance = diagonal > 0 && !Float.IsInfinity(diagonal) ? 4 * diagonal : 1e6f;
        }

        public static PathGuiding Create(ParameterDictionary parameters, Primitive aggregate, FileLoc loc, bool stochasticLookup)
        {
            if (!parameters.GetOneBool("guiding", false))
            {
                return null;
            }
            // "guidingadaptivetree": the k-d tree of the field is refined where the illumination varies (Zheng et al., "Illumination-Aware
            // Spatial Subdivision for Path Guiding", EGSR 2026: SignatureSTreeBuilder.cs), not where there are many samples.
            // "guidingtreethreshold": the relative difference of the mean radiance of a lookahead cell from its guiding cell that splits
            // the cell; "guidingtreealpha": the probability of a split that the difference does not warrant; "guidingtreeangle": the
            // difference of the mean directions in degrees (1, 2, 3 or 10; 0: not tested); "guidingtreelookahead": the levels of
            // lookahead cells; "guidingtreestart": the first updates of the field, which subdivide by the number of samples.
            openpgl.SignatureSTreeBuilder.Settings adaptiveTree = null;
            if (parameters.GetOneBool("guidingadaptivetree", false))
            {
                adaptiveTree = new openpgl.SignatureSTreeBuilder.Settings();
                adaptiveTree.signatureDistanceThreshold = parameters.GetOneFloat("guidingtreethreshold", 0.05f);
                Float alpha = parameters.GetOneFloat("guidingtreealpha", 0.0001f);
                if (!(alpha > 0 && alpha < 0.5f) || !(adaptiveTree.signatureDistanceThreshold > 0))
                {
                    ErrorExit(loc, "\"guidingtreealpha\" must be in (0, 0.5) and \"guidingtreethreshold\" above 0.");
                }
                adaptiveTree.sufficientCriterionThreshold = openpgl.Signature.PhiInv(1.0f - alpha);
                int angle = parameters.GetOneInt("guidingtreeangle", 3);
                if (angle != 0 && angle != 1 && angle != 2 && angle != 3 && angle != 10)
                {
                    ErrorExit(loc, "\"guidingtreeangle\" is 0 (no test of the mean direction), 1, 2, 3 or 10 degrees: the test reads a table for each.");
                }
                adaptiveTree.enableAngular = angle != 0;
                adaptiveTree.angularDistanceThreshold = angle == 1 ? openpgl.PGL_SPATIAL_ANGULAR_THS.PGL_SPATIAL_ANGULAR_1_DEG
                                                        : (angle == 2 ? openpgl.PGL_SPATIAL_ANGULAR_THS.PGL_SPATIAL_ANGULAR_2_DEG
                                                           : (angle == 10 ? openpgl.PGL_SPATIAL_ANGULAR_THS.PGL_SPATIAL_ANGULAR_10_DEG
                                                              : openpgl.PGL_SPATIAL_ANGULAR_THS.PGL_SPATIAL_ANGULAR_3_DEG));
                adaptiveTree.lookaheadDepth = (uint)parameters.GetOneInt("guidingtreelookahead", 6);
                adaptiveTree.initializingIters = (uint)parameters.GetOneInt("guidingtreestart", 0);
            }
            PathGuiding guiding = new PathGuiding(aggregate.Bounds(), stochasticLookup, parameters.GetOneBool("guidingvspvariance", false), adaptiveTree);
            guiding.vsp = parameters.GetOneBool("guidingvsp", false);
            guiding.vspMix = parameters.GetOneFloat("guidingvspmix", 0.75f);
            if (!(guiding.vspMix >= 0 && guiding.vspMix <= 0.95f))
            {
                ErrorExit(loc, "\"guidingvspmix\" must be in [0, 0.95]: the probability of the transmittance keeps a share, which is what makes the estimate unbiased.");
            }
            if (parameters.GetOneBool("guidingfocal", false))
            {
                guiding.focalFraction = parameters.GetOneFloat("guidingfocalfraction", 0.5f);
                if (!(guiding.focalFraction > 0 && guiding.focalFraction <= 1))
                {
                    ErrorExit(loc, "\"guidingfocalfraction\" must be in (0, 1].");
                }
                guiding.focal = new FocalField(aggregate.Bounds(), parameters.GetOneFloat("guidingfocalthreshold", 0.001f), parameters.GetOneInt("guidingfocaldepth", 14),
                                               parameters.GetOneFloat("guidingfocaldecay", 0.5f));
            }
            guiding.vspCamera = parameters.GetOneBool("guidingvspcamera", true);
            guiding.roulette = parameters.GetOneBool("guidingrr", false);
            guiding.rouletteMin = parameters.GetOneFloat("guidingrrmin", 0.05f);
            guiding.rouletteMax = parameters.GetOneFloat("guidingrrmax", 1);
            if (!(guiding.rouletteMin > 0 && guiding.rouletteMin <= guiding.rouletteMax && guiding.rouletteMax <= 1))
            {
                ErrorExit(loc, "\"guidingrrmin\" must be above 0 and at most \"guidingrrmax\", which is at most 1: a path that could not survive would leave its light out of the image.");
            }
            guiding.surfaceProbability = parameters.GetOneFloat("guidingprobability", 0.5f);
            guiding.volumeProbability = parameters.GetOneFloat("guidingvolumeprobability", 0.5f);
            guiding.trainingSamples = parameters.GetOneInt("guidingtrainingsamples", 128);
            guiding.roughnessThreshold = parameters.GetOneFloat("guidingroughnessthreshold", 0.05f);
            string type = parameters.GetOneString("guidingtype", "mis");
            if (type != "mis" && type != "ris")
            {
                ErrorExit(loc, StringPrintf("\"guidingtype\" \"%s\": the types are \"mis\" (the one-sample mixture of the guide and the scattering function) and \"ris\" (resampling between the two, at the surfaces).", type));
            }
            guiding.ris = type == "ris";
            if (!(guiding.surfaceProbability >= 0 && guiding.surfaceProbability < 1) || !(guiding.volumeProbability >= 0 && guiding.volumeProbability < 1))
            {
                ErrorExit(loc, "\"guidingprobability\" and \"guidingvolumeprobability\" must be in [0, 1): the scattering function keeps a share of the samples.");
            }
            return guiding;
        }

        // The image-space guiding buffer over the pixels of the film, where the roulette or the rays of the camera use it
        public void Attach(Camera camera)
        {
            if (!roulette && !(vsp && vspCamera))
            {
                return;
            }
            Bounds2i pixelBounds = camera.GetFilm().PixelBounds();
            bufferOrigin = pixelBounds.pMin;
            bufferResolution = new openpgl.Vector2i(pixelBounds.pMax.x - pixelBounds.pMin.x, pixelBounds.pMax.y - pixelBounds.pMin.y);
            openpgl.PGLImageSpaceGuidingBufferConfig config = new openpgl.PGLImageSpaceGuidingBufferConfig();
            config.resolution = bufferResolution;
            config.contributionEstimate = roulette;
            config.contributionType = openpgl.PGLContributionTypes.EContribContribution;
            config.vspEstimate = vsp && vspCamera;
            config.vspType = varianceBasedVsp ? openpgl.PGLVSPTypes.EVSPVariance : openpgl.PGLVSPTypes.EVSPContribution;
            buffer = new openpgl.ImageSpaceGuidingBuffer(config);
        }

        private unsafe bool BufferPixel(openpgl.Vector2i* at)
        {
            *at = new openpgl.Vector2i(pixel.x - bufferOrigin.x, pixel.y - bufferOrigin.y);
            return buffer != null && at->x >= 0 && at->y >= 0 && at->x < bufferResolution.x && at->y < bufferResolution.y;
        }

        // One sample of a pixel for the image-space guiding buffer: all the light of the path as one number, and at the first point of the
        // path (a surface, or a point of a medium: `volume`) the albedo and the normal (for a medium, the direction of the ray of the camera)
        public unsafe void PixelSample(Float light, bool volume, Float albedo, Vector3f normal)
        {
            openpgl.Vector2i at;
            if (!BufferPixel(&at) || Float.IsNaN(light) || Float.IsInfinity(light) || light < 0)
            {
                return;
            }
            openpgl.PGLImageSpaceSample sample = openpgl.PGLImageSpaceSample.Create();
            sample.contribution = new openpgl.Vector3(light, light, light);
            sample.albedo = new openpgl.Vector3(albedo, albedo, albedo);
            sample.normal = new openpgl.Vector3(normal.x, normal.y, normal.z);
            sample.SetSurfaceEvent(!volume);
            buffer.addSample(at, sample);
        }

        // The albedo of a surface point as one number, for the samples of the buffer (four directions, as BSDF.rho estimates it)
        public static Float PixelAlbedo(BSDF bsdf, Vector3f wo)
        {
            Float[] uc = AlbedoUc;
            Point2f[] u = AlbedoU;
            Float albedo = bsdf.Unguided().rho(wo, uc, u).Average();
            return Float.IsNaN(albedo) || Float.IsInfinity(albedo) ? 0 : Clamp(albedo, 0, 1);
        }

        private static readonly Float[] AlbedoUc = new Float[] { 0.125f, 0.625f, 0.375f, 0.875f };
        private static readonly Point2f[] AlbedoU = new Point2f[] { new Point2f(0.25f, 0.25f), new Point2f(0.75f, 0.75f), new Point2f(0.25f, 0.75f), new Point2f(0.75f, 0.25f) };

        public bool UsesPixelSamples()
        {
            return buffer != null;
        }

        // The volume scattering probability for the ray of the camera of this pixel, or -1 where the buffer has none yet
        public unsafe Float PixelVolumeScatterProbability()
        {
            openpgl.Vector2i at;
            if (!vsp || !vspCamera || !BufferPixel(&at) || !buffer.isReady())
            {
                return -1;
            }
            Float probability = buffer.getVolumeScatterProbabilityEstimate(at);
            return Float.IsNaN(probability) ? -1 : probability;
        }

        // The probability that a path of this pixel survives the roulette at a point: `adjoint` is the light that the field has leave the
        // point towards where the path came from (-1 where the point has no distribution), `weight` the weight of the path at the point.
        // -1 where there is nothing to decide with, and the roulette of the integrator decides.
        public unsafe Float Survival(Float adjoint, Float weight)
        {
            openpgl.Vector2i at;
            if (!roulette || !(adjoint > 0) || Float.IsInfinity(adjoint) || !(weight > 0) || Float.IsInfinity(weight) || !BufferPixel(&at) || !buffer.isReady())
            {
                return -1;
            }
            openpgl.Vector3 estimate = buffer.getContributionEstimate(at);
            Float pixelEstimate = (estimate.x + estimate.y + estimate.z) / 3;
            if (!(pixelEstimate > 0) || Float.IsInfinity(pixelEstimate))
            {
                return -1;
            }
            Float survival = openpgl.RussianRoulette.GuidedRussianRoulette(new openpgl.Vector3(weight, weight, weight), new openpgl.Vector3(adjoint, adjoint, adjoint),
                                                                           new openpgl.Vector3(pixelEstimate, pixelEstimate, pixelEstimate), rouletteMin, rouletteMax);
            return survival > 0 ? survival : -1;
        }

        // Between the passes: the field takes the samples of the passes since the last update (Cycles: PathTrace::guiding_update_structures)
        public void PreparePass(int pass)
        {
            if (buffer != null && pass >= 4 && (pass & (pass - 1)) == 0)
            {
                // (the buffer is denoised when the number of passes done is a power of two: its estimates change slowly after the first
                // passes, and the paths of a pass all see the same buffer)
                DateTime bufferStart = DateTime.UtcNow;
                buffer.update();
                bufferSeconds += (DateTime.UtcNow - bufferStart).TotalSeconds;
                ++bufferUpdates;
            }
            if (focal != null && pass >= 1 && (pass & (pass - 1)) == 0)
            {
                // (focalguiding.cs: an iteration of the focal fields ends when the number of passes done is a power of two)
                focal.Build();
            }
            training = trainingSamples <= 0 || pass < trainingSamples;
            ulong surface = storage.sizeSurface(), volume = storage.sizeVolume();
            if (surface + volume == 0)
            {
                return;
            }
            DateTime start = DateTime.UtcNow;
            field.updateField(storage.m_surfaceContainer, storage.m_volumeContainer);
            // (as pglSampleStorageClear of the C API: without the last two the zero-value samples would be given to the field again at
            // every update)
            storage.clearSurface();
            storage.clearVolume();
            storage.clearInvalidSurface();
            storage.clearInvalidVolume();
            updateSeconds += (DateTime.UtcNow - start).TotalSeconds;
            ++updates;
            surfaceSamples += surface;
            volumeSamples += volume;
            trained = field.getIteration() > 0;
        }

        public void Report()
        {
            Printf("guiding: %d field updates in %.1f s, %d surface and %d volume samples\n", updates, updateSeconds, (long)surfaceSamples, (long)volumeSamples);
            if (focal != null)
            {
                Printf("guiding: %d iterations of the focal fields in %.1f s, %d and %d nodes, the diverging field takes %.3f of their samples\n", focal.iteration,
                       focal.buildSeconds, focal.converging.NodeCount(), focal.diverging.NodeCount(), focal.divergeProbability);
            }
            if (buffer != null)
            {
                Printf("guiding: %d updates of the image-space buffer in %.1f s\n", bufferUpdates, bufferSeconds);
                string store = Environment.GetEnvironmentVariable("MAGI_GUIDING_BUFFER");
                if (!string.IsNullOrEmpty(store))
                {
                    buffer.store(store);
                }
            }
            if (Environment.GetEnvironmentVariable("MAGI_GUIDING_STATISTICS") == "1")
            {
                Printf("guided Russian roulette: %d decisions, %d paths ended\n", rouletteDecisions, rouletteEnded);
                Printf("volume scattering probability guiding: %d rays in media that are the same everywhere (%d scattered), %d rays in media with a majorant (%d scattered, %d candidates)\n",
                       VolumeScatterGuiding.homogeneousRays, VolumeScatterGuiding.homogeneousCollisions, VolumeScatterGuiding.heterogeneousRays,
                       VolumeScatterGuiding.heterogeneousCollisions, VolumeScatterGuiding.heterogeneousCandidates);
                // (the statistics of a field that never had a sample are not defined)
                Printf("guiding surface field:\n%s\nguiding volume field:\n%s\n", surfaceSamples > 0 ? field.getSurfaceStatistics().toString() : "(none)",
                       volumeSamples > 0 ? field.getVolumeStatistics().toString() : "(none)");
            }
        }

        // The start of a path of this thread
        public GuidedPath Begin()
        {
            GuidedPath path = threadPath;
            if (path == null || path.owner != this)
            {
                path = new GuidedPath();
                path.owner = this;
                path.segments.reserve(MaxSegments);
                path.segments.m_keep_scattered_contribution_of_zero_value_samples = true;
                threadPath = path;
            }
            path.segments.clear();
            path.surfacesUsed = 0;
            path.volumesUsed = 0;
            path.focalSurfacesUsed = 0;
            path.focalVolumesUsed = 0;
            path.record = training;
            path.usable = true;
            path.last = -1;
            path.lastLight = 0;
            path.lastWeight = 0;
            path.survival = -1;
            return path;
        }

        // The scattering function of a surface point with the guiding distribution of the point, or the function itself where there is
        // none (the field has no fit for the point yet, or the function is not one that is guided). u chooses the leaf of the field.
        // sampler: the numbers that resampling needs ("guidingtype" "ris")
        public BSDF Surface(GuidedPath path, BSDF bsdf, SurfaceInteraction isect, Vector3f wo, Float u, Sampler sampler)
        {
            bool focalReady = focal != null && focal.ready;
            if ((!trained && !focalReady) || !(surfaceProbability > 0))
            {
                return bsdf;
            }
            BxDFFlags flags = bsdf.Flags();
            if (!IsNonSpecular(flags))
            {
                return bsdf;
            }
            // (Cycles guides the lobes rougher than the threshold: the mixture has little to give to a nearly specular lobe)
            BxDF bxdf = bsdf.GetBxDF();
            Vector2f roughness = bxdf.OpsrRoughness(0);
            if (!IsDiffuse(flags) && std.max(roughness.x, roughness.y) > 0 && Sqr(std.max(roughness.x, roughness.y)) < roughnessThreshold)
            {
                return bsdf;
            }
            openpgl.ISurfaceSamplingDistribution distribution;
            if (path.surfacesUsed < path.surfaces.Count)
            {
                distribution = path.surfaces[path.surfacesUsed];
            }
            else
            {
                distribution = field.newSurfaceSamplingDistribution();
                path.surfaces.Add(distribution);
            }
            Point3f p = isect.p();
            float sample1D = u;
            bool fitted = trained && field.initSurfaceSamplingDistribution(distribution, new openpgl.Vector3(p.x, p.y, p.z), ref sample1D);
            if (!fitted && !focalReady)
            {
                return bsdf;
            }
            if (fitted)
            {
                ++path.surfacesUsed;
            }
            if (fitted && !IsTransmissive(flags))
            {
                // (the product with the cosine about the shading normal on the side of wo, as Cycles does for the lobes that reflect)
                Normal3f n = FaceForward(isect.shading.n, wo);
                distribution.applyCosineProduct(new openpgl.Vector3(n.x, n.y, n.z));
            }
            if (focalReady)
            {
                distribution = FocalSurface(path, fitted ? distribution : null, p);
            }
            if (ris && bxdf.SamplesInClosedForm() && (flags & BxDFFlags.Specular) == 0)
            {
                Point2f risU2 = sampler.Get2D();
                return bsdf.GuidedRis(distribution, surfaceProbability, risU2, sampler.Get1D());
            }
            return bsdf.Guided(distribution, surfaceProbability);
        }

        // The path of this thread (Begin)
        public static GuidedPath Current
        {
            get { return threadPath; }
        }

        // The same for a vertex of a subpath of a bidirectional integrator, of the camera or of a light: whether the vertex is guided and
        // with what is a function of the vertex alone (not of the path that reached it), so that the density that a camera subpath has at
        // a vertex of a light subpath is known there. The directions of a light subpath are not drawn from the guide (BSDF.Guided: it is
        // for the transport of radiance); its vertices carry it for that density.
        // sampler: the numbers that resampling needs ("guidingtype" "ris"), for a vertex of a camera subpath; null for a vertex of a light
        // subpath, which only answers for the density
        public BSDF WalkSurface(BSDF bsdf, SurfaceInteraction isect, Sampler sampler)
        {
            GuidedPath path = threadPath;
            bool focalReady = focal != null && focal.ready;
            if ((!trained && !focalReady) || !(surfaceProbability > 0) || path == null || path.owner != this)
            {
                return bsdf;
            }
            BxDFFlags flags = bsdf.Flags();
            BxDF bxdf = bsdf.GetBxDF();
            if (!IsNonSpecular(flags) || bxdf is ScEnsembleBxDF || FluorescentBxDF.Of(bsdf) != null ||
                (isect.material != null && (isect.material.HasSubsurfaceScattering() || isect.material.shadowCatcher || isect.material.surfaceHoldout)))
            {
                return bsdf;
            }
            Vector2f roughness = bxdf.OpsrRoughness(0);
            if (!IsDiffuse(flags) && std.max(roughness.x, roughness.y) > 0 && Sqr(std.max(roughness.x, roughness.y)) < roughnessThreshold)
            {
                return bsdf;
            }
            openpgl.ISurfaceSamplingDistribution distribution;
            if (path.surfacesUsed < path.surfaces.Count)
            {
                distribution = path.surfaces[path.surfacesUsed];
            }
            else
            {
                distribution = field.newSurfaceSamplingDistribution();
                path.surfaces.Add(distribution);
            }
            Point3f p = isect.p();
            float sample1D = 0.5f;
            bool fitted = trained && field.initSurfaceSamplingDistribution(distribution, new openpgl.Vector3(p.x, p.y, p.z), ref sample1D);
            if (!fitted && !focalReady)
            {
                return bsdf;
            }
            if (fitted)
            {
                ++path.surfacesUsed;
            }
            if (fitted && !IsTransmissive(flags))
            {
                // (a function that reflects has a value only where the two directions are on one side of the surface: the side of wo is the
                // side of the direction that a subpath of the other kind arrives from, wherever the value is not zero)
                Normal3f n = FaceForward(isect.shading.n, isect.wo);
                distribution.applyCosineProduct(new openpgl.Vector3(n.x, n.y, n.z));
            }
            if (focalReady)
            {
                distribution = FocalSurface(path, fitted ? distribution : null, p);
            }
            if (ris && bxdf.SamplesInClosedForm() && (flags & BxDFFlags.Specular) == 0)
            {
                // (the density of a resampled vertex in the weights of the strategies is half the sum of the two densities, on both subpaths)
                if (sampler == null)
                {
                    return bsdf.GuidedRis(distribution, surfaceProbability, new Point2f(0, 0), 0);
                }
                Point2f risU2 = sampler.Get2D();
                return bsdf.GuidedRis(distribution, surfaceProbability, risU2, sampler.Get1D());
            }
            return bsdf.Guided(distribution, surfaceProbability);
        }

        // (no product with the lobe of the phase function here: it would depend on the direction that the subpath arrives from, which
        // differs for each connection to a vertex of a light subpath)
        public BSDF WalkMedium(BSDF phaseBsdf, Medium medium, PhaseFunction phase, Point3f p)
        {
            GuidedPath path = threadPath;
            bool focalReady = focal != null && focal.ready;
            if ((!trained && !focalReady) || !(volumeProbability > 0) || path == null || path.owner != this || ProductionPathIntegrator.Gathers(medium) ||
                FluorescentVertices.Of(phase, out SpectralMatrix unguidedMatrix))
            {
                return phaseBsdf;
            }
            openpgl.IVolumeSamplingDistribution distribution;
            if (path.volumesUsed < path.volumes.Count)
            {
                distribution = path.volumes[path.volumesUsed];
            }
            else
            {
                distribution = field.newVolumeSamplingDistribution();
                path.volumes.Add(distribution);
            }
            float sample1D = 0.5f;
            bool fitted = trained && field.initVolumeSamplingDistribution(distribution, new openpgl.Vector3(p.x, p.y, p.z), ref sample1D);
            if (!fitted && !focalReady)
            {
                return phaseBsdf;
            }
            if (fitted)
            {
                ++path.volumesUsed;
            }
            if (focalReady)
            {
                distribution = FocalVolume(path, fitted ? distribution : null, p);
            }
            return phaseBsdf.Guided(distribution, volumeProbability);
        }

        // The phase function of a point of a medium with the guiding distribution of the point, or the function itself
        public PhaseFunction Medium(GuidedPath path, PhaseFunction phase, Point3f p, Vector3f wo, Float u)
        {
            bool focalReady = focal != null && focal.ready;
            if ((!trained && !focalReady) || !(volumeProbability > 0))
            {
                return phase;
            }
            openpgl.IVolumeSamplingDistribution distribution;
            if (path.volumesUsed < path.volumes.Count)
            {
                distribution = path.volumes[path.volumesUsed];
            }
            else
            {
                distribution = field.newVolumeSamplingDistribution();
                path.volumes.Add(distribution);
            }
            float sample1D = u;
            bool fitted = trained && field.initVolumeSamplingDistribution(distribution, new openpgl.Vector3(p.x, p.y, p.z), ref sample1D);
            if (!fitted && !focalReady)
            {
                return phase;
            }
            if (fitted)
            {
                ++path.volumesUsed;
            }
            if (fitted && phase is HGPhaseFunction hg && hg.Rayleigh() == 0)
            {
                // (the product with the lobe of the phase function: the direction that the light travels on in is -wo)
                distribution.applySingleLobeHenyeyGreensteinProduct(new openpgl.Vector3(-wo.x, -wo.y, -wo.z), hg.G());
            }
            if (focalReady)
            {
                distribution = FocalVolume(path, fitted ? distribution : null, p);
            }
            return new GuidedPhaseFunction(phase, distribution, volumeProbability);
        }

        // ("guidingrr") At a vertex of a camera subpath of a bidirectional integrator, with its scattering function from WalkSurface or
        // WalkMedium: the probability that the subpath survives the roulette after the vertex (BDPTWalkHook.BeginIteration)
        public void WalkSurvival(BSDF bsdf, Vector3f wo, Float weight)
        {
            GuidedPath path = threadPath;
            if (!roulette || path == null || path.owner != this)
            {
                return;
            }
            path.survival = bsdf.IsGuided() ? Survival(bsdf.GuideOutgoingRadiance(wo), weight) : -1;
        }

        // (ears.cs) The path was split, or survived a roulette, at the point that it is at: its weight changed by the factor without the
        // light that arrives at the points before having changed
        public void Split(GuidedPath path, Float factor)
        {
            path.lastWeight *= factor;
        }

        // (focalguiding.cs) The distribution of a point with the focal fields: the mixture of the distribution of Open PGL's field there
        // (null: none) and the focal fields
        private openpgl.ISurfaceSamplingDistribution FocalSurface(GuidedPath path, openpgl.ISurfaceSamplingDistribution inner, Point3f p)
        {
            FocalSurfaceDistribution distribution;
            if (path.focalSurfacesUsed < path.focalSurfaces.Count)
            {
                distribution = path.focalSurfaces[path.focalSurfacesUsed];
            }
            else
            {
                distribution = new FocalSurfaceDistribution();
                path.focalSurfaces.Add(distribution);
            }
            ++path.focalSurfacesUsed;
            distribution.field = focal;
            distribution.inner = inner;
            distribution.origin = p;
            distribution.fraction = inner != null ? focalFraction : 1;
            return distribution;
        }

        private openpgl.IVolumeSamplingDistribution FocalVolume(GuidedPath path, openpgl.IVolumeSamplingDistribution inner, Point3f p)
        {
            FocalVolumeDistribution distribution;
            if (path.focalVolumesUsed < path.focalVolumes.Count)
            {
                distribution = path.focalVolumes[path.focalVolumesUsed];
            }
            else
            {
                distribution = new FocalVolumeDistribution();
                path.focalVolumes.Add(distribution);
            }
            ++path.focalVolumesUsed;
            distribution.field = focal;
            distribution.inner = inner;
            distribution.origin = p;
            distribution.fraction = inner != null ? focalFraction : 1;
            return distribution;
        }

        // The roughness of a sampled lobe for the segments of the field (Open PGL: the parallax of the light seen through a lobe smoother than
        // 0.3 is carried to the point before; a lobe smoother than 0.01 gives no sample)
        public static Float Roughness(BxDF bxdf, BSDFSample sample)
        {
            if (sample.IsSpecular())
            {
                return 0;
            }
            if (IsDiffuse(sample.flags))
            {
                return 1;
            }
            Vector2f roughness = bxdf.OpsrSampledRoughness(sample);
            Float largest = std.max(roughness.x, roughness.y);
            return largest > 0 ? largest : 1;
        }

        // The weight of a path as one number: what multiplies the light that the path gathers from here on
        public static Float Weight(SampledSpectrum beta, SampledSpectrum r)
        {
            Float divisor = r.Average();
            return divisor > 0 ? beta.Average() / divisor : 0;
        }

        // A point of the path where it scattered (a surface or a medium), for the samples of the field: `light` is what the path has
        // gathered so far (with the next event estimation of this point), weightBefore the weight of the path when it arrived and
        // weightAfter the weight after the scattering.
        //
        // The segments are those of Open PGL (PathSegmentData), filled so that the radiance that arrives at a point from its sampled
        // direction is all that the path gathers after the point over the weight of the path there: the light that the path gathered
        // since the point before, over the weight here, is "scatteredContribution" of this segment; the ratio of the weights across the
        // ray between the two points is "transmittanceWeight" of the segment before and the ratio across the scattering is
        // "scatteringWeight". The light is that of the estimator, with its MIS weights (Cycles: "use MIS weights" and "guide direct light").
        public void Scattered(GuidedPath path, Point3f p, Vector3f wo, Vector3f wi, Normal3f n, bool volume, Float pdf, bool delta, Float roughness,
                              Float eta, Float light, Float weightBefore, Float weightAfter)
        {
            if (!path.record || !path.usable)
            {
                return;
            }
            if (!(weightBefore > 0) || !(weightAfter >= 0) || Float.IsInfinity(weightBefore) || Float.IsNaN(weightAfter) || Float.IsInfinity(weightAfter) ||
                !(pdf > 0) || Float.IsInfinity(pdf) || Float.IsNaN(light) || Float.IsInfinity(light))
            {
                path.usable = false;
                return;
            }
            int index = path.segments.next();
            if (index < 0)
            {
                path.usable = false;
                return;
            }
            if (path.last >= 0)
            {
                ref openpgl.PathSegmentData before = ref path.segments.segment(path.last);
                Float across = path.lastWeight > 0 ? weightBefore / path.lastWeight : 0;
                before.transmittanceWeight = new openpgl.Vector3(across, across, across);
            }
            Float gathered = std.max<Float>(0, light - path.lastLight) / weightBefore;
            Float scattering = weightAfter / weightBefore;
            ref openpgl.PathSegmentData segment = ref path.segments.segment(index);
            segment.position = new openpgl.Vector3(p.x, p.y, p.z);
            segment.directionOut = new openpgl.Vector3(wo.x, wo.y, wo.z);
            segment.directionIn = new openpgl.Vector3(wi.x, wi.y, wi.z);
            segment.normal = new openpgl.Vector3(n.x, n.y, n.z);
            segment.volumeScatter = volume;
            segment.pdfDirectionIn = pdf;
            segment.isDelta = delta;
            segment.scatteringWeight = new openpgl.Vector3(scattering, scattering, scattering);
            segment.transmittanceWeight = new openpgl.Vector3(1.0f, 1.0f, 1.0f);
            segment.directContribution = new openpgl.Vector3(0.0f, 0.0f, 0.0f);
            segment.miWeight = 1.0f;
            segment.scatteredContribution = new openpgl.Vector3(gathered, gathered, gathered);
            segment.russianRouletteSurvivalProbability = 1.0f;
            segment.eta = eta;
            segment.roughness = roughness;
            if (focal != null)
            {
                if (index >= path.focalLight.Length)
                {
                    Array.Resize(ref path.focalLight, std.max(index + 1, path.focalLight.Length * 2));
                }
                path.focalLight[index] = light;
            }
            path.last = index;
            path.lastLight = light;
            path.lastWeight = weightAfter;
        }

        // The end of the path: `end` is where its last ray ended (the point that it hit, or a point far along a ray that left the scene) and
        // `light` all that the path gathered. The samples of the path go to the storage of the field.
        // weightAtEnd: the weight of the path where it arrived at the end, where the caller knows it (else the ray to the end is taken to
        // have changed nothing).
        public void End(GuidedPath path, Point3f end, Float light, bool complete, Float weightAtEnd = 0)
        {
            if (!path.record || !path.usable || !complete || path.last < 0 || Float.IsNaN(light) || Float.IsInfinity(light) ||
                Float.IsNaN(end.x + end.y + end.z) || Float.IsInfinity(end.x + end.y + end.z))
            {
                path.segments.clear();
                return;
            }
            int index = path.segments.next();
            if (index < 0)
            {
                path.segments.clear();
                return;
            }
            Float arrived = path.lastWeight;
            if (weightAtEnd > 0 && path.lastWeight > 0 && !Float.IsInfinity(weightAtEnd))
            {
                ref openpgl.PathSegmentData before = ref path.segments.segment(path.last);
                Float across = weightAtEnd / path.lastWeight;
                before.transmittanceWeight = new openpgl.Vector3(across, across, across);
                arrived = weightAtEnd;
            }
            Float gathered = arrived > 0 ? std.max<Float>(0, light - path.lastLight) / arrived : 0;
            ref openpgl.PathSegmentData segment = ref path.segments.segment(index);
            segment.position = new openpgl.Vector3(end.x, end.y, end.z);
            segment.scatteredContribution = new openpgl.Vector3(gathered, gathered, gathered);
            if (focal != null)
            {
                // (focalguiding.cs) Each segment that left a point other than by a specular bounce, with the light that the pixel got
                // over it: all that the path gathered after its point
                for (int i = 0; i < index; ++i)
                {
                    ref openpgl.PathSegmentData from = ref path.segments.segment(i);
                    if (from.isDelta)
                    {
                        continue;
                    }
                    ref openpgl.PathSegmentData to = ref path.segments.segment(i + 1);
                    Float carried = light - path.focalLight[i];
                    Vector3f along = new Vector3f(to.position.x - from.position.x, to.position.y - from.position.y, to.position.z - from.position.z);
                    Float distance = Length(along);
                    if (!(carried > 0) || !(distance > 0) || Float.IsInfinity(distance))
                    {
                        continue;
                    }
                    bool glossyEnd = i + 1 < index && !to.volumeScatter && (to.isDelta || to.roughness < FocalField.GlossyRoughness);
                    focal.Splat(new Point3f(from.position.x, from.position.y, from.position.z), new Vector3f(from.directionIn.x, from.directionIn.y, from.directionIn.z),
                                distance, carried, glossyEnd);
                }
            }
            // (Cycles: PathTraceWorkCPU::guiding_push_sample_data_to_global_storage, with "guide direct light" and "use MIS weights")
            path.segments.propagateSamples(storage, true, true);
        }

        // The camera subpath of a bidirectional integrator as the segments of the guiding field: the radiance that arrives at a vertex from the direction
        // that the subpath left it in is the light of the strategies that use a later vertex of the subpath (with their MIS weights), over
        // the weight of the subpath after the vertex
        public void RecordCameraSubpath(GuidedPath guidedPath, Vertex[] cameraVertices, int nCamera, Float[] gathered)
        {
            if (nCamera < 3)
            {
                return;
            }
            Float light = 0;
            bool complete = true;
            for (int k = 1; k < nCamera - 1; ++k)
            {
                Vertex v = cameraVertices[k];
                light += gathered[k];
                if (v.subsurfaceExit || (v.type != VertexType.Surface && v.type != VertexType.Medium) || !(v.guidePdf > 0 || v.delta) ||
                    FluorescentBxDF.Of(v.bsdf) != null || (v.type == VertexType.Medium && FluorescentVertices.Of(v.mi.phase, out SpectralMatrix unrecordedMatrix)))
                {
                    complete = false;
                    break;
                }
                Vector3f wo = Normalize(cameraVertices[k - 1].p() - v.p());
                Scattered(guidedPath, v.p(), wo, v.guideWi, v.type == VertexType.Surface ? v.ns() : new Normal3f(0, 0, 1), v.type == VertexType.Medium,
                                      v.delta ? 1 : v.guidePdf, v.delta, v.delta ? 0 : v.guideRoughness, v.guideEta, light, v.beta.Average(), v.guideAfter);
            }
            Vertex last = cameraVertices[nCamera - 1];
            Vertex before = cameraVertices[nCamera - 2];
            Point3f end = last.type == VertexType.Light && last.IsInfiniteLight() ? Far(before.p(), before.guideWi) : last.p();
            End(guidedPath, end, light + gathered[nCamera - 1], complete, last.beta.Average());
        }

        // The point that stands for the end of a ray that left the scene
        public Point3f Far(Point3f origin, Vector3f direction)
        {
            return origin + farDistance * Normalize(direction);
        }
    }

}  // namespace pbrt
