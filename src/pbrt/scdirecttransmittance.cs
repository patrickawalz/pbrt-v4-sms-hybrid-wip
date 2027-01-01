// (not in pbrt-v4) scdirecttransmittance.cs
//
// The estimators of directtransmittance.cs (Seyb 2026) for the shadow rays of the "scgpis" shape with a renewal "memory":
// "string transmittance" "direct" on the shape. A shadow ray of a renewal model has a realization of its own, and what the
// connection needs of it is the probability that the ray meets no zero of the field, which the march answers with 0 or 1 for
// one realization and these estimators with an unbiased estimate of the probability itself (it can be below 0 and above 1).
//
// The shape cannot answer with a number (a shape is hit or it is not), so while the volume path tracer traces a piece of a
// shadow ray the shape lets the ray through and leaves a record of the segment that the ray has in its box, and the tracer
// multiplies the transmittance of the piece by the estimates of the records (up to the surface that the piece ended at).
//
// The march takes any zero of the field for a hit, whatever the side that the ray starts on, so the probability is
//   a ray that starts anywhere (its realization is not conditioned):  P[X(0) > 0] T(X) + P[X(0) < 0] T(-X), of which one of the two
//       terms is drawn with its probability, T(X) = P[X > 0 on the segment | X(0) > 0] (DirectTransmittance.FreeSpace);
//   a ray that leaves a vertex of the surface with the gradient of its scattering ("renewalplus"): T of the field, or of its
//       negative where the ray leaves into the side below, with the value 0 and the slope along the ray known
//       (DirectTransmittance.FromVertex). Of the gradient of the vertex only the slope along the ray bears on the field along
//       the ray (the covariance of the field on the ray with the gradient at its origin is along M^T M d).
//
// The estimators are those of a Gaussian process. The field of the shape is sparse convolution noise, which is Gaussian in the
// limit of many impulses: with the impulses of a scene the two differ by what the noise is short of a Gaussian process
// (measured in ScDirectTransmittance.* of the tests).

using System;

namespace pbrt
{
    // ScDirectShadow Definition
    public static class ScDirectShadow
    {
        // ScDirectShadow Public Methods
        public static bool Recording
        {
            get { return recording; }
        }

        // A piece of a shadow ray begins
        public static void Begin()
        {
            recording = true;
            count = 0;
        }

        // The segment [tStart, tEnd] (lengths of the object space from `origin` along the unit `direction`; `scale` of them are one
        // unit of the parameter of the ray) that the ray of a shape has in its box; `gradient` is that of the vertex it leaves
        public static void Record(ScGpisModel model, Vector3<double> origin, Vector3<double> direction, double scale, double tStart, double tEnd, bool fromVertex,
                                  Vector3<double> gradient)
        {
            if (records == null)
            {
                records = new Segment[4];
            }
            if (count == records.Length)
            {
                Array.Resize(ref records, 2 * count);
            }
            Segment segment = new Segment();
            segment.model = model;
            segment.origin = origin;
            segment.direction = direction;
            segment.scale = scale;
            segment.tStart = tStart;
            segment.tEnd = tEnd;
            segment.fromVertex = fromVertex;
            segment.gradient = gradient;
            records[count++] = segment;
        }

        // The piece ended at the parameter tHit of its ray: the product of the estimates of its records
        public static double End(double tHit)
        {
            recording = false;
            double product = 1;
            for (int i = 0; i < count && product != 0; ++i)
            {
                Segment segment = records[i];
                double end = std.min(segment.tEnd, tHit * segment.scale);
                if (!(end > segment.tStart))
                {
                    continue;
                }
                DirectTransmittanceRandom rng = new DirectTransmittanceRandom(((ulong)GpisRealizations.NextSeed() << 32) | GpisRealizations.NextSeed());
                product *= Estimate(segment.model, segment.origin, segment.direction, segment.tStart, end, segment.fromVertex, segment.gradient, ref rng);
            }
            count = 0;
            return product;
        }

        // The kernel of the estimators for a shape, and the lengths of the kernel that a length of the object space along the unit
        // direction d is
        public static bool Kernel(ScProcess process, Vector3<double> origin, Vector3<double> direction, out DirectTransmittanceKernel kernel, out double rate)
        {
            ScCovariance covariance = process.covariance;
            double stretch = Length(covariance.worldToKernel.Scaled(1 / covariance.lengthScaleField.At(origin)).Multiply(direction));
            kernel = DirectTransmittanceKernel.SquaredExponential;
            rate = 0;
            if (covariance.kernel is ScSquaredExponentialKernel)
            {
                // exp(-x^2 / 4) of the shape is exp(-t^2 / 2) with t = x / sqrt 2
                rate = stretch / std.sqrt(2.0);
                return true;
            }
            if (covariance.kernel is ScMaternKernel matern && matern.Order == 2.5)
            {
                kernel = DirectTransmittanceKernel.Matern52;
                rate = std.sqrt(5.0) * stretch / matern.LengthScale;
                return true;
            }
            return false;
        }

        // The estimate of the probability that the field of a fresh realization has no zero on the segment
        public static double Estimate(ScGpisModel model, Vector3<double> origin, Vector3<double> direction, double tStart, double tEnd, bool fromVertex,
                                      Vector3<double> gradient, ref DirectTransmittanceRandom rng)
        {
            ScProcess process = model.process;
            Vector3<double> start = origin + tStart * direction;
            if (!Kernel(process, start, direction, out DirectTransmittanceKernel kernel, out double rate) || !(rate > 0))
            {
                return 1;
            }
            double sigma = process.covariance.AmplitudeAt(start);
            GpMean mean = process.mean;
            double mean0 = mean.Value(start) / sigma;
            double meanSlope = Dot(mean.Gradient(start), direction) / (sigma * rate);
            double sign;
            if (fromVertex)
            {
                double slope = Dot(gradient, direction) / (sigma * rate);
                if (slope == 0)
                {
                    return 0;
                }
                sign = slope > 0 ? 1 : -1;
                DirectTransmittanceRayField field = new DirectTransmittanceRayField();
                field.kernel = kernel;
                field.length = (tEnd - tStart) * rate;
                field.mean = (double t) => sign * mean.Value(start + (t / rate) * direction) / sigma;
                field.meanSlope = sign * meanSlope;
                return DirectTransmittance.FromVertex(field, 0, true, sign * slope, ref rng);
            }
            // One of the two sides that the ray can start on, with its probability
            double above = 0.5 * pbrt.Erfc(-mean0 / std.sqrt(2.0));
            sign = rng.Uniform() < above ? 1 : -1;
            DirectTransmittanceRayField free = new DirectTransmittanceRayField();
            free.kernel = kernel;
            free.length = (tEnd - tStart) * rate;
            free.mean = (double t) => sign * mean.Value(start + (t / rate) * direction) / sigma;
            return DirectTransmittance.FreeSpace(free, ref rng);
        }

        // ScDirectShadow Private Members
        private struct Segment
        {
            public ScGpisModel model;
            public Vector3<double> origin, direction, gradient;
            public double scale, tStart, tEnd;
            public bool fromVertex;
        }

        [ThreadStatic] private static bool recording;
        [ThreadStatic] private static Segment[] records;
        [ThreadStatic] private static int count;
    }
}
