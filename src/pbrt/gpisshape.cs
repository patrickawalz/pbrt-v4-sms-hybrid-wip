// (not in pbrt-v4) gpisshape.cs
//
// Gaussian process implicit surfaces (Seyb, Jarosz et al. 2024, "Gaussian Process Implicit Surfaces", and the adaptive ray marching of
// Zhou, Seyb and Zhao, SIGGRAPH 2026) as a shape.
//
// The surface is the zero set of one realization f of a Gaussian process (f > 0 outside, f < 0 inside, the mean is a signed distance).
// The realization is never built: it is drawn lazily, point by point, given every point of it that has been drawn before it
// (gaussianprocess.cs). A ray that is asked for its first hit is marched (gpisraymarch.cs), every point of the march drawn given all the
// others, and the hit is where the sign changes. At the hit the value 0 and the gradient are drawn and kept, so everything that comes
// later in the path (the next ray from the hit, the shadow rays, the other subpath of a bidirectional connection) is a draw of the
// same realization given what the path has already seen. Averaged over the draws of the realization this is the ensemble-averaged
// transport of the paper with full conditioning (their equation 14); no memory model (renewal, goldfish) is used, so there is no
// bias of that kind. What is left is the tolerance of the march: the probability eta that a step skips a crossing and the position
// tolerance of the root (the root is then taken to be a point of value 0).
//
// Because the hit is a point of a fixed surface with a normal, the hit is an ordinary surface interaction: whatever material the shape is
// given (a conductor for the micro-BRDF of the paper, a dielectric, a diffuse surface) works with every integrator, polarised or not,
// and the densities of the strategies of the bidirectional integrators are the usual ones of a surface (no density of the ensemble
// is needed). The one thing the integrators do is begin a realization for each sample (GpisRealizations.Begin) and end it.
//
//   Shape "gpis" "string kernel" "se"            "se", "rq", "matern52", "matern72", "periodic", "thinplate"
//        "float sigma" 0.05 "float lengthscale" 0.2 ("float alpha" 1 for "rq", "float frequency" for "periodic", "float radius" for "thinplate")
//        "vector3 aniso" [1 1 1]                 the weights of the squared distances along the axes
//        "string mean" "sphere" ("point3 center" [0 0 0] "float radius" 1) | "plane" ("vector3 normal" [0 0 1] "float offset" 0) | "constant"
//                 | "sdf" ("string sdf" "expression" of the shape "sdf", with "point3 pmin" "point3 pmax" where it has no box of its own, "float lipschitz" 1)
//        "point3 boxmin" "point3 boxmax"         the box that holds the surface (default: about the sphere), in the space of the shape
//        "float eta" 1e-4 "float minstep" 1e-3 "float roottolerance" 1e-4 "integer maxpoints" 4096   the settings of the march

using System;
using System.Collections.Generic;

namespace pbrt
{
    // The model of a surface: the mean, the covariance, the bounds of the march and the box. Shared by all the realizations.
    public sealed class GpisModel
    {
        public GpMean mean;
        public GpCovariance covariance;
        public GpStepBounds bounds;
        public GpMarchSettings settings;
        public Vector3<double> boxMin, boxMax;
        // The distance to a vertex of the realization within which a ray is taken to leave that vertex (the value at its origin is then the
        // first order value from the gradient there, not a draw that the jitter of the conditioning could make the wrong sign)
        public double snap;
    }

    // What one realization has drawn so far for one model
    public sealed class GpisState
    {
        public GpConditioner conditioner;
        public readonly List<Vector3<double>> vertexPoints = new List<Vector3<double>>();
        public readonly List<Vector3<double>> vertexGradients = new List<Vector3<double>>();
    }

    // GpisRealizations Definition: the realization of each model for the sample that is being evaluated, by thread. Outside of a sample
    // (no Begin) every query is a realization of its own, whose numbers are a sequence of the hash of its ray: the same ray has the
    // same realization on every thread and in every run.
    public static class GpisRealizations
    {
        [ThreadStatic] private static Dictionary<GpisModel, GpisState> states;
        [ThreadStatic] private static Dictionary<object, uint> seeds;
        [ThreadStatic] private static GpRandom random;
        [ThreadStatic] private static bool active;

        // The rays of the renewal memory models each have a realization of their own, and the integrator that has the ensemble BxDF of scgpis.cs (the volume path
        // tracer) says so when it begins a sample: the other integrators ask for the global realization of the sample, whatever the memory of the shape says
        [ThreadStatic] private static bool ensembleAllowed;
        [ThreadStatic] private static GpRandom renewal;
        [ThreadStatic] private static bool pendingValid;
        [ThreadStatic] private static ScGpisModel pendingModel;
        [ThreadStatic] private static Vector3<double> pendingPosition, pendingGradient;
        private static readonly object renewalKey = new object();

        public static bool EnsembleAllowed
        {
            get { return active && ensembleAllowed; }
        }

        // The seed of the realization of the next ray of a renewal model: a stream of the sample
        public static uint NextSeed()
        {
            if (renewal == null)
            {
                renewal = new GpRngRandom(GetSeed(renewalKey, default));
            }
            return (uint)(renewal.Uniform() * 4294967296.0);
        }

        // The vertex that the next ray from the point `position` of a model leaves: the gradient that its realization is conditioned on there
        public static void SetPending(ScGpisModel model, Vector3<double> position, Vector3<double> gradient)
        {
            pendingValid = true;
            pendingModel = model;
            pendingPosition = position;
            pendingGradient = gradient;
        }

        // The vertex, if the ray that starts at `origin` (render space) is the one that leaves it (within `tolerance`): it is used once
        public static bool TakePending(ScGpisModel model, Vector3<double> origin, double tolerance, out Vector3<double> position, out Vector3<double> gradient)
        {
            position = pendingPosition;
            gradient = pendingGradient;
            if (!pendingValid || pendingModel != model)
            {
                return false;
            }
            Vector3<double> offset = origin - pendingPosition;
            if (Length(offset) > tolerance)
            {
                return false;
            }
            pendingValid = false;
            return true;
        }

        public static void Begin(Sampler sampler)
        {
            Begin(sampler, false);
        }

        // A sample begins: its realizations are new, and they draw from the numbers of its sampler
        public static void Begin(Sampler sampler, bool allowEnsemble)
        {
            ensembleAllowed = allowEnsemble;
            renewal = null;
            pendingValid = false;
            if (states == null)
            {
                states = new Dictionary<GpisModel, GpisState>();
            }
            states.Clear();
            if (seeds == null)
            {
                seeds = new Dictionary<object, uint>();
            }
            seeds.Clear();
            random = new GpSamplerRandom(sampler);
            active = true;
        }

        // The seed of the realization of a model that is made of a seed alone (the sparse convolution noise of scgpis.cs): one per sample, drawn from its sampler
        public static uint GetSeed(object model, Ray ray)
        {
            if (!active)
            {
                return (uint)Hash(ray.o, ray.d);
            }
            uint seed;
            if (!seeds.TryGetValue(model, out seed))
            {
                seed = (uint)(random.Uniform() * 4294967296.0);
                seeds[model] = seed;
            }
            return seed;
        }

        public static void End()
        {
            if (states != null)
            {
                states.Clear();
            }
            if (seeds != null)
            {
                seeds.Clear();
            }
            active = false;
            random = null;
            ensembleAllowed = false;
            renewal = null;
            pendingValid = false;
        }

        public static GpisState Get(GpisModel model, Ray ray, out GpRandom source)
        {
            if (!active)
            {
                source = new GpRngRandom(Hash(ray.o, ray.d));
                return Fresh(model);
            }
            source = random;
            GpisState state;
            if (!states.TryGetValue(model, out state))
            {
                state = Fresh(model);
                states[model] = state;
            }
            return state;
        }

        private static GpisState Fresh(GpisModel model)
        {
            GpisState state = new GpisState();
            state.conditioner = new GpConditioner(model.mean, model.covariance);
            return state;
        }
    }

    // GpisShape Definition
    public sealed unsafe class GpisShape : Shape
    {
        private readonly GpisModel model;
        private readonly Transform renderFromObject, objectFromRender;
        private readonly bool reverseOrientation, transformSwapsHandedness;
        private readonly Bounds3f bounds;
        private readonly double size;

        public GpisShape(GpisModel model, Transform renderFromObject, Transform objectFromRender, bool reverseOrientation)
        {
            this.model = model;
            this.renderFromObject = renderFromObject;
            this.objectFromRender = objectFromRender;
            this.reverseOrientation = reverseOrientation;
            transformSwapsHandedness = renderFromObject.SwapsHandedness();
            Bounds3f result = new Bounds3f();
            for (int corner = 0; corner < 8; ++corner)
            {
                Point3f point = renderFromObject.Apply(new Point3f((Float)((corner & 1) != 0 ? model.boxMax.x : model.boxMin.x),
                                                                   (Float)((corner & 2) != 0 ? model.boxMax.y : model.boxMin.y),
                                                                   (Float)((corner & 4) != 0 ? model.boxMax.z : model.boxMin.z)));
                result = corner == 0 ? new Bounds3f(point) : pbrt.Union(result, point);
            }
            Vector3f pad = new Vector3f(1e-4f, 1e-4f, 1e-4f) * pbrt.Length(result.pMax - result.pMin);
            bounds = new Bounds3f(result.pMin - pad, result.pMax + pad);
            size = Length(model.boxMax - model.boxMin);
        }

        public override string ToString()
        {
            return pbrt.StringPrintf("[ GpisShape box: %s ]", bounds);
        }

        public override Bounds3f Bounds()
        {
            return bounds;
        }

        public override DirectionCone NormalBounds()
        {
            return DirectionCone.EntireSphere();
        }

        public override Float Area()
        {
            return 0;
        }

        public override pstd.optional<ShapeSample> Sample(Point2f u)
        {
            return default;
        }

        public override Float PDF(Interaction intr)
        {
            return 0;
        }

        public override pstd.optional<ShapeSample> Sample(ShapeSampleContext ctx, Point2f u)
        {
            return default;
        }

        public override Float PDF(ShapeSampleContext ctx, Vector3f wi)
        {
            return 0;
        }

        // The ray in the space of the shape with a direction of length 1, the length of the render direction in that space, and the part of
        // the ray inside of the box that is not past tMax
        private bool Prepare(Ray ray, Float tMax, out Vector3<double> origin, out Vector3<double> direction, out double scale, out double tStart, out double tEnd)
        {
            Point3f o = objectFromRender.Apply(ray.o);
            Vector3f d = objectFromRender.Apply(ray.d);
            double length = std.sqrt((double)d.x * d.x + (double)d.y * d.y + (double)d.z * d.z);
            origin = new Vector3<double>(o.x, o.y, o.z);
            direction = default;
            scale = length;
            tStart = 0;
            tEnd = 0;
            if (!(length > 0))
            {
                return false;
            }
            direction = new Vector3<double>(d.x / length, d.y / length, d.z / length);
            double limit = pbrt.IsInf(tMax) ? double.PositiveInfinity : (double)tMax * length;
            double lo = 0, hi = limit;
            for (int axis = 0; axis < 3; ++axis)
            {
                double dir = direction[axis], org = origin[axis];
                double a = model.boxMin[axis], b = model.boxMax[axis];
                if (std.abs(dir) < 1e-300)
                {
                    if (org < a || org > b)
                    {
                        return false;
                    }
                    continue;
                }
                double t0 = (a - org) / dir, t1 = (b - org) / dir;
                if (t0 > t1)
                {
                    double swap = t0;
                    t0 = t1;
                    t1 = swap;
                }
                lo = std.max(lo, t0);
                hi = std.min(hi, t1);
                if (!(lo < hi))
                {
                    return false;
                }
            }
            tStart = lo;
            tEnd = hi;
            return tEnd > tStart;
        }

        // The value of the realization at the start of the march: from the gradient of the vertex that the ray leaves (the first order value),
        // or drawn given all that was drawn
        private double StartValue(GpisState state, GpConditioner conditioner, Vector3<double> p, GpRandom random)
        {
            double nearest = model.snap;
            int found = -1;
            for (int i = state.vertexPoints.Count - 1; i >= 0; --i)
            {
                double distance = Length(p - state.vertexPoints[i]);
                if (distance < nearest)
                {
                    nearest = distance;
                    found = i;
                }
            }
            if (found >= 0)
            {
                double value = Dot(state.vertexGradients[found], p - state.vertexPoints[found]);
                if (value == 0)
                {
                    value = 1e-12;
                }
                return value;
            }
            return conditioner.Sample(GpObservation.Value(p), random);
        }

        public override pstd.optional<ShapeIntersection> Intersect(Ray ray, Float tMax = Infinity)
        {
            Vector3<double> origin, direction;
            double scale, tStart, tEnd;
            if (!Prepare(ray, tMax, out origin, out direction, out scale, out tStart, out tEnd))
            {
                return default;
            }
            GpRandom random;
            GpisState state = GpisRealizations.Get(model, ray, out random);
            GpConditioner conditioner = state.conditioner;
            double value = StartValue(state, conditioner, origin + tStart * direction, random);
            GpMarchHit hit = GpRayMarcher.March(conditioner, model.bounds, model.settings, origin, direction, tStart, tEnd, value, random, false);
            if (!hit.hit)
            {
                return default;
            }
            Vector3<double> p = origin + hit.t * direction;
            Vector3<double> gradient = GpRayMarcher.SampleGradient(conditioner, p, random);
            state.vertexPoints.Add(p);
            state.vertexGradients.Add(gradient);
            SurfaceInteraction intr = InteractionFromPoint(p, gradient, -ray.d, ray.time);
            return new ShapeIntersection(intr, (Float)(hit.t / scale));
        }

        public override bool IntersectP(Ray ray, Float tMax = Infinity)
        {
            Vector3<double> origin, direction;
            double scale, tStart, tEnd;
            if (!Prepare(ray, tMax, out origin, out direction, out scale, out tStart, out tEnd))
            {
                return false;
            }
            GpRandom random;
            GpisState state = GpisRealizations.Get(model, ray, out random);
            // (the visibility is drawn given everything that the sample has drawn, and is not kept: the answer is no part of what later
            // points of the path are conditioned on, which is how the expectation of each of its terms is right; see the header)
            GpConditioner conditioner = state.conditioner.Clone();
            double value = StartValue(state, conditioner, origin + tStart * direction, random);
            GpMarchHit hit = GpRayMarcher.March(conditioner, model.bounds, model.settings, origin, direction, tStart, tEnd, value, random, false);
            return hit.hit;
        }

        // The surface interaction at a point of the surface with the outward normal of the gradient (f > 0 outside)
        private SurfaceInteraction InteractionFromPoint(Vector3<double> p, Vector3<double> gradient, Vector3f wo, Float time)
        {
            double l = Length(gradient);
            Vector3<double> n = l > 0 ? gradient / l : new Vector3<double>(0, 0, 1);
            double ax = std.abs(n.z) < 0.9 ? 0 : 1, ay = 0, az = std.abs(n.z) < 0.9 ? 1 : 0;
            double ux = ay * n.z - az * n.y, uy = az * n.x - ax * n.z, uz = ax * n.y - ay * n.x;
            double ul = std.sqrt(ux * ux + uy * uy + uz * uz);
            ux *= size / ul;
            uy *= size / ul;
            uz *= size / ul;
            double vx = n.y * uz - n.z * uy, vy = n.z * ux - n.x * uz, vz = n.x * uy - n.y * ux;
            Point3f pr = renderFromObject.Apply(new Point3f((Float)p.x, (Float)p.y, (Float)p.z));
            Vector3f pu = renderFromObject.Apply(new Vector3f((Float)ux, (Float)uy, (Float)uz));
            Vector3f pv = renderFromObject.Apply(new Vector3f((Float)vx, (Float)vy, (Float)vz));
            bool flipNormal = reverseOrientation ^ transformSwapsHandedness;
            Vector3f pError = pbrt.gamma(8) * pbrt.Abs(new Vector3f(pr.x, pr.y, pr.z));
            return new SurfaceInteraction(new Point3fi(pr, pError), new Point2f(0, 0), wo, pu, pv, new Normal3f(0, 0, 0), new Normal3f(0, 0, 0), time, flipNormal, 0);
        }
    }

    // Gpis Definition: the parameters of the shape
    public static class Gpis
    {
        public static pstd.vector<Shape> Create(Transform renderFromObject, Transform objectFromRender, bool reverseOrientation, ParameterDictionary parameters,
                                         FileLoc loc)
        {
            GpisModel model = CreateModel(parameters, loc);
            if (model == null)
            {
                return null;
            }
            pstd.vector<Shape> shapes = new pstd.vector<Shape>();
            shapes.push_back(new GpisShape(model, renderFromObject, objectFromRender, reverseOrientation));
            return shapes;
        }

        // The model of the parameters (null after an error)
        public static GpisModel CreateModel(ParameterDictionary parameters, FileLoc loc)
        {
            double sigma = parameters.GetOneFloat("sigma", 0.05f);
            double lengthScale = parameters.GetOneFloat("lengthscale", 0.2f);
            if (!(sigma > 0) || !(lengthScale > 0))
            {
                pbrt.ErrorExit(loc, "\"gpis\": \"sigma\" and \"lengthscale\" must be positive.");
            }
            Vector3f anisoGiven = parameters.GetOneVector3f("aniso", new Vector3f(1, 1, 1));
            Vector3<double> aniso = new Vector3<double>(anisoGiven.x, anisoGiven.y, anisoGiven.z);
            string kernel = parameters.GetOneString("kernel", "se");
            GpCovariance covariance;
            if (kernel == "se")
            {
                covariance = new GpSquaredExponential(sigma, lengthScale, aniso);
            }
            else if (kernel == "rq")
            {
                covariance = new GpRationalQuadratic(sigma, lengthScale, parameters.GetOneFloat("alpha", 1f), aniso);
            }
            else if (kernel == "matern52")
            {
                covariance = new GpMatern(sigma, lengthScale, 5, aniso);
            }
            else if (kernel == "matern72")
            {
                covariance = new GpMatern(sigma, lengthScale, 7, aniso);
            }
            else if (kernel == "periodic")
            {
                covariance = new GpPeriodic(sigma, lengthScale, parameters.GetOneFloat("frequency", 1f), aniso);
            }
            else if (kernel == "thinplate")
            {
                covariance = new GpThinPlate(sigma, parameters.GetOneFloat("radius", 1f), aniso);
            }
            else
            {
                pbrt.ErrorExit(loc, "\"gpis\": \"kernel\" is \"se\", \"rq\", \"matern52\", \"matern72\", \"periodic\" or \"thinplate\".");
                return null;
            }
            GpMean mean;
            Vector3<double> boxMin, boxMax;
            mean = ParseMean(parameters, loc, "gpis", sigma, out boxMin, out boxMax);
            if (mean == null)
            {
                return null;
            }
            Point3f givenMin = parameters.GetOnePoint3f("boxmin", new Point3f((Float)boxMin.x, (Float)boxMin.y, (Float)boxMin.z));
            Point3f givenMax = parameters.GetOnePoint3f("boxmax", new Point3f((Float)boxMax.x, (Float)boxMax.y, (Float)boxMax.z));
            boxMin = new Vector3<double>(givenMin.x, givenMin.y, givenMin.z);
            boxMax = new Vector3<double>(givenMax.x, givenMax.y, givenMax.z);

            GpisModel model = new GpisModel();
            model.mean = mean;
            model.covariance = covariance;
            model.settings = new GpMarchSettings();
            model.settings.eta = parameters.GetOneFloat("eta", 1e-4f);
            model.settings.minStepFraction = parameters.GetOneFloat("minstep", 1e-3f);
            model.settings.rootTolerance = parameters.GetOneFloat("roottolerance", 1e-4f);
            model.settings.maxPoints = parameters.GetOneInt("maxpoints", 4096);
            // ("fixedstep": the ray is marched with this step in length scales instead of the adaptive one; the reference of the adaptive step)
            model.settings.fixedStepLengths = parameters.GetOneFloat("fixedstep", 0f);
            model.bounds = new GpStepBounds(mean, covariance, model.settings.eta);
            model.boxMin = boxMin;
            model.boxMax = boxMax;
            model.snap = 1e-2 * model.bounds.LengthScale;
            CheckBox(model, loc);
            return model;
        }

        // The mean of a shape with a surface of a process, with the box that holds its surface: "sphere", "plane", "sdf" or "constant" (null after an error)
        // gradientDeviation: the deviation of the gradient of an isotropic stationary process over that of its value (1 / its correlation
        // length), for the mean "density" (gpisinverse.cs); 0 where the process of the caller has none to give
        public static GpMean ParseMean(ParameterDictionary parameters, FileLoc loc, string shapeName, double sigma, out Vector3<double> boxMin, out Vector3<double> boxMax,
                                       double meanSigma = 0, double gradientDeviation = 0)
        {
            GpMean mean;
            string meanName = parameters.GetOneString("mean", "sphere");
            double margin = 7 * sigma;
            if (meanName == "sphere")
            {
                Point3f c = parameters.GetOnePoint3f("center", new Point3f(0, 0, 0));
                double radius = parameters.GetOneFloat("radius", 1f);
                mean = new GpSphereMean(new Vector3<double>(c.x, c.y, c.z), radius);
                double half = radius + margin;
                boxMin = new Vector3<double>(c.x - half, c.y - half, c.z - half);
                boxMax = new Vector3<double>(c.x + half, c.y + half, c.z + half);
            }
            else if (meanName == "plane")
            {
                Vector3f nGiven = parameters.GetOneVector3f("normal", new Vector3f(0, 0, 1));
                Vector3<double> normal = SafeNormalize(new Vector3<double>(nGiven.x, nGiven.y, nGiven.z));
                mean = new GpLinearMean(normal, parameters.GetOneFloat("offset", 0f));
                boxMin = new Vector3<double>(-1, -1, -1);
                boxMax = new Vector3<double>(1, 1, 1);
            }
            else if (meanName == "sdf")
            {
                // (the field of "string sdf", as the shape "sdf" reads it: negative inside; the box is its own, with the margin that the process needs)
                SdfNode field = SdfExpression.Parse(parameters, loc, "gpis", out Vector3f fieldLower, out Vector3f fieldUpper);
                if (parameters.GetOneBool("compile", true))
                {
                    field = SdfCompiledNode.Compile(field);
                }
                if (!field.IsRigorous())
                {
                    pbrt.Warning(loc, "\"" + shapeName + "\": the Lipschitz bound of the field is not proven: the steps of the march are as long as the bound says. " +
                                      "\"float lipschitz\" (1) multiplies it.");
                }
                mean = new GpSdfMean(field, 1, parameters.GetOneFloat("lipschitz", 1f));
                boxMin = new Vector3<double>(fieldLower.x - margin, fieldLower.y - margin, fieldLower.z - margin);
                boxMax = new Vector3<double>(fieldUpper.x + margin, fieldUpper.y + margin, fieldUpper.z + margin);
            }
            else if (meanName == "constant")
            {
                mean = new GpConstantMean(parameters.GetOneFloat("offset", 0f));
                boxMin = new Vector3<double>(-1, -1, -1);
                boxMax = new Vector3<double>(1, 1, 1);
            }
            else if (meanName == "density")
            {
                // (the mean whose process is a medium of the extinction of a grid, under the local-conditioning approximation)
                if (!(gradientDeviation > 0))
                {
                    pbrt.ErrorExit(loc, "\"" + shapeName + "\": the mean \"density\" is for an isotropic stationary kernel (\"scgpis\" and the medium \"gpis\", \"aniso\" [1 1 1]).");
                }
                Float[] density;
                int nx, ny, nz;
                string filename = parameters.GetOneString("filename", "");
                if (filename.Length != 0)
                {
                    density = GpDensityMean.ReadNanoVdb(pbrt.ResolveFilename(filename), parameters.GetOneString("gridname", "density"), loc, out nx, out ny, out nz,
                                                        out boxMin, out boxMax);
                }
                else
                {
                    density = parameters.GetFloatArray("density").ToArray();
                    nx = parameters.GetOneInt("nx", 1);
                    ny = parameters.GetOneInt("ny", 1);
                    nz = parameters.GetOneInt("nz", 1);
                    if (density.Length == 0 || density.Length != nx * ny * nz)
                    {
                        pbrt.ErrorExit(loc, "\"" + shapeName + "\": \"density\" has nx ny nz values.");
                    }
                    Point3f p0 = parameters.GetOnePoint3f("p0", new Point3f(-1, -1, -1)), p1 = parameters.GetOnePoint3f("p1", new Point3f(1, 1, 1));
                    boxMin = new Vector3<double>(p0.x, p0.y, p0.z);
                    boxMax = new Vector3<double>(p1.x, p1.y, p1.z);
                }
                mean = new GpDensityMean(density, nx, ny, nz, boxMin, boxMax, parameters.GetOneFloat("densityscale", 1f), meanSigma, gradientDeviation);
            }
            else
            {
                pbrt.ErrorExit(loc, "\"" + shapeName + "\": \"mean\" is \"sphere\", \"plane\", \"sdf\", \"constant\" or \"density\".");
                boxMin = default;
                boxMax = default;
                return null;
            }
            return mean;
        }

        // The surface is taken to be inside of the box: the process is positive on its faces, with a margin of several standard
        // deviations (a ray that starts there does not draw a value that is negative). The mean is checked on a grid of each face with
        // the Lipschitz constant of the mean for what is between the points.
        private static void CheckBox(GpisModel model, FileLoc loc)
        {
            double sigma0 = model.covariance.ValueStdDev();
            double lowest = double.PositiveInfinity;
            int n = 48;
            Vector3<double> size = model.boxMax - model.boxMin;
            for (int face = 0; face < 6; ++face)
            {
                int axis = face / 2;
                int u = (axis + 1) % 3, v = (axis + 2) % 3;
                for (int i = 0; i <= n; ++i)
                {
                    for (int j = 0; j <= n; ++j)
                    {
                        double[] c = new double[3];
                        c[axis] = (face % 2 == 0 ? model.boxMin[axis] : model.boxMax[axis]);
                        c[u] = model.boxMin[u] + size[u] * i / n;
                        c[v] = model.boxMin[v] + size[v] * j / n;
                        lowest = std.min(lowest, model.mean.Value(new Vector3<double>(c[0], c[1], c[2])));
                    }
                }
            }
            double cell = 0.5 * std.sqrt(std.pow(size[0] / n, 2) + std.pow(size[1] / n, 2) + std.pow(size[2] / n, 2));
            double guaranteed = lowest - model.mean.Lipschitz() * cell;
            if (!(guaranteed >= 5 * sigma0))
            {
                pbrt.Warning(loc, "\"gpis\": the mean is not above 5 standard deviations (" + (5 * sigma0) + ") on the faces of the box (" + guaranteed +
                                  "): the surface is not inside of the box with that margin, and rays that start on its faces are taken to be outside. " +
                                  "Give a larger \"boxmin\" and \"boxmax\".");
            }
        }
    }
}
