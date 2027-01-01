// (not in pbrt-v4) texture_horizoncloud.cs
//
// The cloud model of Horizon Zero Dawn: Andrew Schneider and Nathan Vos, "The Real-Time Volumetric Cloudscapes of Horizon: Zero Dawn"
// (SIGGRAPH 2015, Advances in Real-Time Rendering), and Schneider, "Real-Time Volumetric Cloudscapes", GPU Pro 7, chapter 4 (2016): the noise that the
// authors call Perlin-Worley and the density that they build from it, as float textures of Magi. The paper ray marches the density with a fixed number of
// samples (a biased estimate of the transmittance); here the density is a texture, so that a "texture" medium of it is rendered with the unbiased
// trackers of Magi, polarised or not, in every integrator.
//
//     Texture "pw" "float" "perlinworley"   the noise alone: Remap( Perlin fBm, inverted Worley fBm, 1, 0, 1 ), 0 to 1
//     Texture "cloud" "float" "horizoncloud"   the density of SampleCloudDensity()
//     MakeNamedMedium "sky" "string type" "texture" "string density" "cloud" "point3 p0" [...] "point3 p1" [...]
//
// Perlin-Worley (GPU Pro 7: "remapping the Perlin noise using the Worley noise FBM as the minimum value"):
//
//     perlin = fBm of Perlin noise, 0 to 1;   worley = fBm of the inverted Worley noise (1 - F1), 0 to 1
//     perlinworley = saturate( Remap( perlin, worley, 1, 0, 1 ) ),   Remap( v, a, b, c, d ) = c + ( v - a ) / ( b - a ) ( d - c )
//
// Density (the steps of SampleCloudDensity() of the chapter, in its order; every value of the textures is in 0 to 1 as it is when stored in a texture):
//
//     r, g, b, a = the low frequency noise at the point: r the Perlin-Worley, g b a Worley noises at increasing frequencies
//     low_freq_fBm = g 0.625 + b 0.25 + a 0.125
//     base_cloud = Remap( r, -( 1 - low_freq_fBm ), 1, 0, 1 )
//     base_cloud *= density_height_gradient( cloud type, height fraction )
//     base_cloud = Remap( base_cloud, coverage, 1, 0, 1 ) * coverage
//     p.xy += curl.xy ( 1 - height fraction )          (the point of the high frequency lookup)
//     high_freq_fBm = r 0.625 + g 0.25 + b 0.125       (Worley noises at increasing frequencies)
//     high_freq_modifier = mix( high_freq_fBm, 1 - high_freq_fBm, saturate( height fraction 10 ) )
//     density = saturate( Remap( base_cloud, high_freq_modifier 0.2, 1, 0, 1 ) )
//
// What the paper gives and what these textures take from elsewhere. The steps above are those of the chapter. The chapter's text for the other parts
// (the frequencies of the noise textures, the three height gradients) was not available to the port; they are parameters, with defaults that are those
// of the public reproductions of the chapter (the three gradients as smoothstep( a, b, h ) - smoothstep( c, d, h ), blended by the cloud type as
// stratus = 1 - saturate( 2 type ), stratocumulus = 1 - 2 abs( type - 0.5 ), cumulus = 2 saturate( type - 0.5 )), and the frequencies of the
// textures are the ones that "frequency" and "worleyfrequencies" below set.
//
// Parameters, with their defaults:
//
//     "texture perlin"              the Perlin noise of Perlin-Worley (any float texture, 0 to 1 is expected; looked up at the point times the octave frequency);
//                                    default: the Perlin noise of pbrt (0.5 + 0.5 Noise()), "integer perlinoctaves" 4
//     "texture worley"              the inverted Worley noise (any float texture); default: 1 - F1 of the Worley noise of Simplex.h, the octaves
//                                    at "worleyfrequencies" [ 1 2 4 ] with the weights 0.625, 0.25, 0.125
//     "float frequency" 4           the point of the noise textures is this times the point of the texture
//
// For "horizoncloud" also:
//
//     "float density" 1             scale of the result
//     "float basefrequency" 4       of the low frequency noise;   "float detailfrequency" 16   of the high frequency noise
//     "float worleyfrequencies" [ 1 2 4 ]    of the Worley channels g b a (and of the three of the detail), times the frequency
//     "texture coverage" 0.5        the red channel of the weather map (any float texture, looked up at the point of the texture)
//     "texture cloudtype" 0.5       the blue channel: 0 stratus, 0.5 stratocumulus, 1 cumulus
//     "float stratus" [ 0 0.07 0.08 0.15 ], "float stratocumulus" [ 0 0.2 0.42 0.6 ], "float cumulus" [ 0 0.08 0.75 0.98 ]   the gradients (a b c d)
//     "string heightaxis" "y"       x, y or z of the texture, or "radial": the distance from "point3 center" (0 0 0) for a layer on a planet
//     "float minheight" 0, "float maxheight" 1     the layer, in the units of the axis (or the radii)
//     "float curldistortion" 0.1    the size of the distortion of the detail lookup by the curl noise, in the units of the texture;  "float curlfrequency" 8
//     "texture curl"                the potential of the curl noise (any float texture); default: the Perlin noise of pbrt, 2 octaves, curl.xy = ( dpsi/dy, -dpsi/dx )
//
// The derivatives (bump, and the gradient that a medium asks) are closed form for the textures that are: the chain rule is carried through every step
// above with the gradient of the Perlin and Worley noises; the curl noise adds its Hessian, a central difference of the closed form gradient.

using System;
using System.Collections.Generic;

namespace pbrt
{
    using static pbrt;

    // CloudDual Definition: a value and its gradient by the point of the texture
    internal struct CloudDual
    {
        public CloudDual(Float value, Vector3f gradient)
        {
            this.value = value;
            this.gradient = gradient;
        }

        public static CloudDual Constant(Float value)
        {
            return new CloudDual(value, new Vector3f(0, 0, 0));
        }

        public static CloudDual operator +(CloudDual a, CloudDual b)
        {
            return new CloudDual(a.value + b.value, a.gradient + b.gradient);
        }

        public static CloudDual operator -(CloudDual a, CloudDual b)
        {
            return new CloudDual(a.value - b.value, a.gradient - b.gradient);
        }

        public static CloudDual operator *(CloudDual a, CloudDual b)
        {
            return new CloudDual(a.value * b.value, a.gradient * b.value + b.gradient * a.value);
        }

        public static CloudDual operator *(CloudDual a, Float s)
        {
            return new CloudDual(a.value * s, a.gradient * s);
        }

        public static CloudDual operator /(CloudDual a, CloudDual b)
        {
            Float inverse = 1 / b.value;
            return new CloudDual(a.value * inverse, (a.gradient * b.value - b.gradient * a.value) * (inverse * inverse));
        }

        // Remap( v, a, 1, 0, 1 ) with the denominator held away from zero (the numerator is not positive where it is)
        public static CloudDual RemapFrom(CloudDual v, CloudDual a)
        {
            CloudDual denominator = Constant(1) - a;
            if (denominator.value < 1e-6f)
            {
                return Constant(0);
            }
            return (v - a) / denominator;
        }

        public static CloudDual Saturate(CloudDual a)
        {
            if (a.value <= 0)
            {
                return Constant(0);
            }
            if (a.value >= 1)
            {
                return Constant(1);
            }
            return a;
        }

        public static CloudDual Sqrt(CloudDual a)
        {
            Float root = (Float)std.sqrt(a.value);
            return new CloudDual(root, root > 0 ? a.gradient * (0.5f / root) : new Vector3f(0, 0, 0));
        }

        public static CloudDual Absolute(CloudDual a)
        {
            return a.value < 0 ? a * -1f : a;
        }

        // The gamma of PVR (Math::gamma): sign( a ) |a|^( 1 / gamma )
        public static CloudDual Gamma(CloudDual a, Float gamma)
        {
            if (a.value == 0)
            {
                return Constant(0);
            }
            Float exponent = 1 / gamma;
            Float magnitude = (Float)std.pow(std.abs(a.value), exponent);
            Float slope = exponent * (Float)std.pow(std.abs(a.value), exponent - 1);
            return new CloudDual(a.value < 0 ? -magnitude : magnitude, a.gradient * slope);
        }

        // smoothstep( low, high, a ), with the slope 6 t ( 1 - t ) / ( high - low )
        public static CloudDual SmoothStep(Float low, Float high, CloudDual a)
        {
            if (high <= low)
            {
                return Constant(a.value >= high ? 1 : 0);
            }
            Float t = (a.value - low) / (high - low);
            if (t <= 0)
            {
                return Constant(0);
            }
            if (t >= 1)
            {
                return Constant(1);
            }
            Float slope = 6 * t * (1 - t) / (high - low);
            return new CloudDual(t * t * (3 - 2 * t), a.gradient * slope);
        }

        public Float value;
        public Vector3f gradient;
    }

    // CloudNoiseSource Definition: the noise of one channel, a function of a point with its gradient: the Perlin noise of pbrt, the inverted Worley noise,
    // or any float texture (looked up at the point of the render space that the texture-space point is, with the gradient laid on the axes of the texture space)
    internal sealed unsafe class CloudNoiseSource
    {
        public enum SourceKind
        {
            Perlin,
            SignedPerlin,
            InvertedWorley,
            Texture
        }

        public CloudNoiseSource(SourceKind kind, FloatTexture texture, Transform renderFromTexture)
        {
            this.kind = kind;
            this.texture = texture;
            this.renderFromTexture = renderFromTexture;
            if (kind == SourceKind.InvertedWorley)
            {
                // The classic Worley noise (a feature point at a random place of each cell, the distance to the nearest of the 27 around the point), which
                // the Voronoi F1 of Cycles is with full randomness; the worleyNoise of the simplex library puts the point of a cell on the cell's diagonal,
                // and shows the cell grid
                worleyParameters = new CyclesVoronoiParameters(3, CyclesVoronoiFeature.F1, CyclesVoronoiMetric.Euclidean, 1f, 0f, 0.5f, 2f, 0f, 1f, 1f, false);
            }
        }

        // The value (0 to 1 except for the signed Perlin noise) at the point, and its gradient by the point
        public Float Sample(Float x, Float y, Float z, out Vector3f gradient)
        {
            gradient = new Vector3f(0, 0, 0);
            switch (kind)
            {
                case SourceKind.Perlin:
                case SourceKind.SignedPerlin:
                {
                    Vector3f slope;
                    Float noise = pbrt.Noise(new Point3f(x, y, z), &slope);
                    if (kind == SourceKind.SignedPerlin)
                    {
                        gradient = slope;
                        return noise;
                    }
                    Float value = 0.5f + 0.5f * noise;
                    if (value <= 0 || value >= 1)
                    {
                        return value <= 0 ? 0 : 1;
                    }
                    gradient = slope * 0.5f;
                    return value;
                }
                case SourceKind.InvertedWorley:
                {
                    CyclesVoronoiOutput nearest = CyclesVoronoi.F1(worleyParameters, new SimplexPoint(x, y, z, 0f), true);
                    Float distance = nearest.Distance;
                    SimplexPoint slope = nearest.DistanceGradient;
                    Float value = 1 - distance;
                    if (value <= 0 || value >= 1)
                    {
                        return value <= 0 ? 0 : 1;
                    }
                    gradient = new Vector3f(-slope.x, -slope.y, -slope.z);
                    return value;
                }
                default:
                {
                    TextureEvalContext at = new TextureEvalContext();
                    at.p = renderFromTexture.Apply(new Point3f(x, y, z));
                    Float value = texture.Evaluate(at);
                    Vector3f render = texture.Gradient(at);
                    for (int axis = 0; axis < 3; ++axis)
                    {
                        Vector3f unit = new Vector3f(axis == 0 ? 1 : 0, axis == 1 ? 1 : 0, axis == 2 ? 1 : 0);
                        Vector3f along = renderFromTexture.Apply(unit);
                        gradient[axis] = render.x * along.x + render.y * along.y + render.z * along.z;
                    }
                    return value;
                }
            }
        }

        // The value at a point that is itself a value with a gradient
        public CloudDual Sample(CloudDual x, CloudDual y, CloudDual z)
        {
            Float value = Sample(x.value, y.value, z.value, out Vector3f slope);
            return new CloudDual(value, x.gradient * slope.x + y.gradient * slope.y + z.gradient * slope.z);
        }

        public Float MinValue()
        {
            if (kind == SourceKind.SignedPerlin)
            {
                return -1;
            }
            return kind == SourceKind.Texture ? texture.MinValue() : 0;
        }

        public Float MaxValue()
        {
            if (kind == SourceKind.SignedPerlin)
            {
                return 1;
            }
            return kind == SourceKind.Texture ? texture.MaxValue() : 1;
        }

        private SourceKind kind;
        private FloatTexture texture;
        private Transform renderFromTexture;
        private CyclesVoronoiParameters worleyParameters;
    }

    // PerlinWorleyNoise Definition: the noise of the chapter
    internal sealed class PerlinWorleyNoise
    {
        public PerlinWorleyNoise(CloudNoiseSource perlin, CloudNoiseSource worley, int perlinOctaves, Float[] worleyFrequencies)
        {
            this.perlin = perlin;
            this.worley = worley;
            this.perlinOctaves = perlinOctaves;
            this.worleyFrequencies = worleyFrequencies;
        }

        // Remap( perlin fBm, worley fBm, 1, 0, 1 ), saturated, at the point
        public CloudDual Evaluate(CloudDual x, CloudDual y, CloudDual z)
        {
            CloudDual perlinFBm = CloudDual.Constant(0);
            Float amplitude = 1, sumOfAmplitudes = 0, frequency = 1;
            for (int octave = 0; octave < perlinOctaves; ++octave)
            {
                perlinFBm = perlinFBm + perlin.Sample(x * frequency, y * frequency, z * frequency) * amplitude;
                sumOfAmplitudes += amplitude;
                amplitude *= 0.5f;
                frequency *= 2;
            }
            perlinFBm = perlinFBm * (1 / sumOfAmplitudes);
            CloudDual worleyFBm = WorleyFBm(worley, x, y, z, worleyFrequencies);
            return CloudDual.Saturate(CloudDual.RemapFrom(perlinFBm, worleyFBm));
        }

        // The Worley noises at increasing frequencies, weighted 0.625, 0.25, 0.125 (as the chapter combines the g, b and a channels)
        public static CloudDual WorleyFBm(CloudNoiseSource source, CloudDual x, CloudDual y, CloudDual z, Float[] frequencies)
        {
            CloudDual sum = CloudDual.Constant(0);
            for (int channel = 0; channel < 3; ++channel)
            {
                Float f = frequencies[channel];
                sum = sum + source.Sample(x * f, y * f, z * f) * WorleyWeights[channel];
            }
            return sum;
        }

        public static readonly Float[] WorleyWeights = { 0.625f, 0.25f, 0.125f };

        private CloudNoiseSource perlin, worley;
        private int perlinOctaves;
        private Float[] worleyFrequencies;
    }

    // FloatPerlinWorleyTexture Definition
    public sealed unsafe class FloatPerlinWorleyTexture : FloatTexture
    {
        public FloatPerlinWorleyTexture(Transform renderFromTexture, FloatTexture perlin, FloatTexture worley, int perlinOctaves, Float[] worleyFrequencies,
                                        Float frequency)
        {
            this.textureFromRender = Inverse(renderFromTexture);
            CloudNoiseSource perlinSource = perlin != null ? new CloudNoiseSource(CloudNoiseSource.SourceKind.Texture, perlin, renderFromTexture)
                                                           : new CloudNoiseSource(CloudNoiseSource.SourceKind.Perlin, null, renderFromTexture);
            CloudNoiseSource worleySource = worley != null ? new CloudNoiseSource(CloudNoiseSource.SourceKind.Texture, worley, renderFromTexture)
                                                           : new CloudNoiseSource(CloudNoiseSource.SourceKind.InvertedWorley, null, renderFromTexture);
            this.noise = new PerlinWorleyNoise(perlinSource, worleySource, perlinOctaves, worleyFrequencies);
            this.frequency = frequency;
        }

        public override Float MinValue()
        {
            return 0;
        }

        public override Float MaxValue()
        {
            return 1;
        }

        public override Float Evaluate(TextureEvalContext ctx)
        {
            return Dual(textureFromRender.Apply(ctx.p)).value;
        }

        public override bool HasAnalyticDerivatives()
        {
            return true;
        }

        protected override Float ValueAndDerivatives(TextureEvalContext ctx, TextureDirections directions, Float* dfdu, Float* dfdv)
        {
            CloudDual result = Dual(textureFromRender.Apply(ctx.p));
            if (dfdu != null)
            {
                *dfdu = Dot(result.gradient, textureFromRender.Apply(directions.dpdu));
            }
            if (dfdv != null)
            {
                *dfdv = Dot(result.gradient, textureFromRender.Apply(directions.dpdv));
            }
            return result.value;
        }

        private CloudDual Dual(Point3f p)
        {
            CloudDual x = new CloudDual(p.x * frequency, new Vector3f(frequency, 0, 0));
            CloudDual y = new CloudDual(p.y * frequency, new Vector3f(0, frequency, 0));
            CloudDual z = new CloudDual(p.z * frequency, new Vector3f(0, 0, frequency));
            return noise.Evaluate(x, y, z);
        }

        public override string ToString()
        {
            return StringPrintf("[ FloatPerlinWorleyTexture frequency: %f ]", frequency);
        }

        public static FloatPerlinWorleyTexture Create(Transform renderFromTexture, TextureParameterDictionary parameters, FileLoc loc)
        {
            return new FloatPerlinWorleyTexture(renderFromTexture, parameters.GetFloatTextureOrNull("perlin"), parameters.GetFloatTextureOrNull("worley"),
                                                parameters.GetOneInt("perlinoctaves", 4), HorizonCloudTexture.ReadFrequencies(parameters, "worleyfrequencies"),
                                                parameters.GetOneFloat("frequency", 4));
        }

        private Transform textureFromRender;
        private PerlinWorleyNoise noise;
        private Float frequency;
    }

    // HorizonCloudTexture Definition
    public sealed unsafe class HorizonCloudTexture : FloatTexture
    {
        public enum HeightAxis
        {
            X,
            Y,
            Z,
            Radial
        }

        internal HorizonCloudTexture(Transform renderFromTexture, PerlinWorleyNoise perlinWorley, CloudNoiseSource worley, CloudNoiseSource curlPotential,
                                     FloatTexture coverage, FloatTexture cloudType, Float density, Float baseFrequency, Float detailFrequency,
                                     Float[] worleyFrequencies, Float[][] gradients, HeightAxis axis, Point3f center, Float minimumHeight, Float maximumHeight,
                                     Float curlDistortion, Float curlFrequency)
        {
            this.renderFromTexture = renderFromTexture;
            this.textureFromRender = Inverse(renderFromTexture);
            this.perlinWorley = perlinWorley;
            this.worley = worley;
            this.curlPotential = curlPotential;
            this.coverage = coverage;
            this.cloudType = cloudType;
            this.density = density;
            this.baseFrequency = baseFrequency;
            this.detailFrequency = detailFrequency;
            this.worleyFrequencies = worleyFrequencies;
            this.gradients = gradients;
            this.axis = axis;
            this.center = center;
            this.minimumHeight = minimumHeight;
            this.maximumHeight = maximumHeight;
            this.curlDistortion = curlDistortion;
            this.curlFrequency = curlFrequency;
        }

        public override Float MinValue()
        {
            return 0;
        }

        public override Float MaxValue()
        {
            return density;
        }

        public override Float Evaluate(TextureEvalContext ctx)
        {
            return Density(ctx, textureFromRender.Apply(ctx.p)).value;
        }

        public override bool HasAnalyticDerivatives()
        {
            return true;
        }

        protected override Float ValueAndDerivatives(TextureEvalContext ctx, TextureDirections directions, Float* dfdu, Float* dfdv)
        {
            CloudDual result = Density(ctx, textureFromRender.Apply(ctx.p));
            if (dfdu != null)
            {
                *dfdu = Dot(result.gradient, textureFromRender.Apply(directions.dpdu));
            }
            if (dfdv != null)
            {
                *dfdv = Dot(result.gradient, textureFromRender.Apply(directions.dpdv));
            }
            return result.value;
        }

        // The weather map channel at the point of the texture
        private CloudDual Weather(FloatTexture texture, TextureEvalContext ctx, Point3f p)
        {
            TextureEvalContext at = ctx;
            at.p = renderFromTexture.Apply(p);
            Float value = texture.Evaluate(at);
            Vector3f render = texture.Gradient(at);
            Vector3f gradient = new Vector3f(0, 0, 0);
            for (int axisIndex = 0; axisIndex < 3; ++axisIndex)
            {
                Vector3f unit = new Vector3f(axisIndex == 0 ? 1 : 0, axisIndex == 1 ? 1 : 0, axisIndex == 2 ? 1 : 0);
                Vector3f along = renderFromTexture.Apply(unit);
                gradient[axisIndex] = render.x * along.x + render.y * along.y + render.z * along.z;
            }
            return CloudDual.Saturate(new CloudDual(value, gradient));
        }

        // GetHeightFractionForPoint(): ( height - minimum ) / ( maximum - minimum ), saturated
        private CloudDual HeightFraction(Point3f p)
        {
            Float extent = maximumHeight - minimumHeight;
            Float height;
            Vector3f slope;
            if (axis == HeightAxis.Radial)
            {
                Vector3f offset = p - center;
                height = Length(offset);
                slope = height > 0 ? offset / height : new Vector3f(0, 0, 0);
            }
            else
            {
                int index = axis == HeightAxis.X ? 0 : (axis == HeightAxis.Y ? 1 : 2);
                height = p[index];
                slope = new Vector3f(index == 0 ? 1 : 0, index == 1 ? 1 : 0, index == 2 ? 1 : 0);
            }
            return CloudDual.Saturate(new CloudDual((height - minimumHeight) / extent, slope * (1 / extent)));
        }

        // The density-height gradient of a cloud type: smoothstep( a, b, h ) - smoothstep( c, d, h ) of each of the three, blended by the type
        private CloudDual HeightGradient(CloudDual type, CloudDual heightFraction)
        {
            CloudDual stratus = CloudDual.Saturate(CloudDual.Constant(1) - type * 2);
            CloudDual stratocumulus = CloudDual.Constant(1) - CloudDualAbsolute(type - CloudDual.Constant(0.5f)) * 2;
            CloudDual cumulus = CloudDual.Saturate(type - CloudDual.Constant(0.5f)) * 2;
            CloudDual sum = stratus * GradientShape(gradients[0], heightFraction) + stratocumulus * GradientShape(gradients[1], heightFraction) +
                            cumulus * GradientShape(gradients[2], heightFraction);
            return sum;
        }

        private static CloudDual CloudDualAbsolute(CloudDual a)
        {
            return a.value < 0 ? a * -1f : a;
        }

        private static CloudDual GradientShape(Float[] g, CloudDual heightFraction)
        {
            CloudDual shape = CloudDual.SmoothStep(g[0], g[1], heightFraction) - CloudDual.SmoothStep(g[2], g[3], heightFraction);
            return shape.value <= 0 ? CloudDual.Constant(0) : shape;
        }

        // The curl noise at the point (x, y): ( dpsi/dy, -dpsi/dx ) of the potential at the lookup point, with the gradient by the point of the texture:
        // the Hessian of the potential, a central difference of its closed form gradient
        private void Curl(Point3f p, CloudDual* curlX, CloudDual* curlY)
        {
            Float qx = p.x * curlFrequency, qy = p.y * curlFrequency, qz = 0.5f;
            curlPotential.Sample(qx, qy, qz, out Vector3f slope);
            const Float step = 1e-3f;
            curlPotential.Sample(qx + step, qy, qz, out Vector3f gradientPlusX);
            curlPotential.Sample(qx - step, qy, qz, out Vector3f gradientMinusX);
            curlPotential.Sample(qx, qy + step, qz, out Vector3f gradientPlusY);
            curlPotential.Sample(qx, qy - step, qz, out Vector3f gradientMinusY);
            Float dxx = (gradientPlusX.x - gradientMinusX.x) / (2 * step), dyx = (gradientPlusX.y - gradientMinusX.y) / (2 * step);
            Float dxy = (gradientPlusY.x - gradientMinusY.x) / (2 * step), dyy = (gradientPlusY.y - gradientMinusY.y) / (2 * step);
            *curlX = new CloudDual(slope.y, new Vector3f(dyx * curlFrequency, dyy * curlFrequency, 0));
            *curlY = new CloudDual(-slope.x, new Vector3f(-dxx * curlFrequency, -dxy * curlFrequency, 0));
        }

        // SampleCloudDensity() of the chapter
        private CloudDual Density(TextureEvalContext ctx, Point3f p)
        {
            CloudDual px = new CloudDual(p.x, new Vector3f(1, 0, 0));
            CloudDual py = new CloudDual(p.y, new Vector3f(0, 1, 0));
            CloudDual pz = new CloudDual(p.z, new Vector3f(0, 0, 1));
            CloudDual heightFraction = HeightFraction(p);

            // The low frequency noise: the Perlin-Worley (r) and the Worley fBm (g, b, a)
            CloudDual bx = px * baseFrequency, by = py * baseFrequency, bz = pz * baseFrequency;
            CloudDual r = perlinWorley.Evaluate(bx, by, bz);
            CloudDual lowFrequencyFBm = PerlinWorleyNoise.WorleyFBm(worley, bx, by, bz, worleyFrequencies);
            CloudDual baseCloud = CloudDual.RemapFrom(r, lowFrequencyFBm - CloudDual.Constant(1));
            baseCloud = CloudDual.Saturate(baseCloud);

            // The height function from the cloud type
            CloudDual type = Weather(cloudType, ctx, p);
            baseCloud = baseCloud * HeightGradient(type, heightFraction);

            // The coverage
            CloudDual cloudCoverage = Weather(coverage, ctx, p);
            CloudDual baseWithCoverage = CloudDual.RemapFrom(baseCloud, cloudCoverage) * cloudCoverage;
            if (baseWithCoverage.value <= 0)
            {
                return CloudDual.Constant(0);
            }

            // The detail: the point moved by the curl noise, less toward the top of the cloud
            CloudDual curlY;
            CloudDual curlX;
            Curl(p, &curlX, &curlY);
            CloudDual fade = CloudDual.Constant(1) - heightFraction;
            CloudDual dx = px + curlX * fade * curlDistortion;
            CloudDual dy = py + curlY * fade * curlDistortion;
            CloudDual dz = pz;
            CloudDual detailFBm = PerlinWorleyNoise.WorleyFBm(worley, dx * detailFrequency, dy * detailFrequency, dz * detailFrequency, worleyFrequencies);
            CloudDual blend = CloudDual.Saturate(heightFraction * 10);
            CloudDual modifier = detailFBm * (CloudDual.Constant(1) - blend) + (CloudDual.Constant(1) - detailFBm) * blend;
            CloudDual result = CloudDual.Saturate(CloudDual.RemapFrom(baseWithCoverage, modifier * 0.2f)) * density;
            return result;
        }

        public override void RegionBounds(Bounds3f region, out Float lo, out Float hi)
        {
            // The box of the points of the texture that the region maps to
            Bounds3f box = new Bounds3f();
            for (int i = 0; i < 8; ++i)
            {
                Point3f corner = textureFromRender.Apply(region.Corner(i));
                box = (i == 0) ? new Bounds3f(corner) : pbrt.Union(box, corner);
            }
            // The range of the height fraction over the box
            Float low, high;
            if (axis == HeightAxis.Radial)
            {
                Point3f nearest = new Point3f(Clamp(center.x, box.pMin.x, box.pMax.x), Clamp(center.y, box.pMin.y, box.pMax.y), Clamp(center.z, box.pMin.z, box.pMax.z));
                low = Length(nearest - center);
                high = 0;
                for (int i = 0; i < 8; ++i)
                {
                    high = std.max(high, Length(box.Corner(i) - center));
                }
            }
            else
            {
                int index = axis == HeightAxis.X ? 0 : (axis == HeightAxis.Y ? 1 : 2);
                low = box.pMin[index];
                high = box.pMax[index];
            }
            Float extent = maximumHeight - minimumHeight;
            Float h0 = Clamp((low - minimumHeight) / extent, 0, 1), h1 = Clamp((high - minimumHeight) / extent, 0, 1);
            // The density is at most the height gradient (every step after it only lowers the value: a remap from a minimum at or above zero, a product
            // with the coverage below one), and the gradient is a convex combination of the three types: its largest over the types bounds it. Each type
            // is smoothstep( a, b, h ) - smoothstep( c, d, h ), at most the first at h1 minus the second at h0 (both increase with h).
            Float largest = 0;
            for (int type = 0; type < 3; ++type)
            {
                Float[] g = gradients[type];
                Float first = CloudDual.SmoothStep(g[0], g[1], CloudDual.Constant(h1)).value;
                Float second = CloudDual.SmoothStep(g[2], g[3], CloudDual.Constant(h0)).value;
                largest = std.max(largest, first - second);
            }
            lo = 0;
            hi = std.min((Float)1, std.max((Float)0, largest)) * density;
            if (hi > 0)
            {
                hi = std.min(density, hi + 1e-6f);
            }
        }

        public override string ToString()
        {
            return StringPrintf("[ HorizonCloudTexture density: %f basefrequency: %f detailfrequency: %f ]", density, baseFrequency, detailFrequency);
        }

        // The frequencies of the three Worley channels
        internal static Float[] ReadFrequencies(TextureParameterDictionary parameters, string name)
        {
            List<Float> values = parameters.GetFloatArray(name);
            if (values == null || values.Count == 0)
            {
                return new Float[] { 1, 2, 4 };
            }
            if (values.Count != 3)
            {
                ErrorExit(StringPrintf("\"%s\": three frequencies are needed.", name));
            }
            return new Float[] { values[0], values[1], values[2] };
        }

        private static Float[] ReadGradient(TextureParameterDictionary parameters, string name, Float[] defaults)
        {
            List<Float> values = parameters.GetFloatArray(name);
            if (values == null || values.Count == 0)
            {
                return defaults;
            }
            if (values.Count != 4)
            {
                ErrorExit(StringPrintf("\"%s\": four numbers (a b c d) are needed.", name));
            }
            return new Float[] { values[0], values[1], values[2], values[3] };
        }

        public static HorizonCloudTexture Create(Transform renderFromTexture, TextureParameterDictionary parameters, FileLoc loc)
        {
            FloatTexture perlin = parameters.GetFloatTextureOrNull("perlin");
            FloatTexture worley = parameters.GetFloatTextureOrNull("worley");
            FloatTexture curl = parameters.GetFloatTextureOrNull("curl");
            Float[] worleyFrequencies = ReadFrequencies(parameters, "worleyfrequencies");
            CloudNoiseSource perlinSource = perlin != null ? new CloudNoiseSource(CloudNoiseSource.SourceKind.Texture, perlin, renderFromTexture)
                                                           : new CloudNoiseSource(CloudNoiseSource.SourceKind.Perlin, null, renderFromTexture);
            CloudNoiseSource worleySource = worley != null ? new CloudNoiseSource(CloudNoiseSource.SourceKind.Texture, worley, renderFromTexture)
                                                           : new CloudNoiseSource(CloudNoiseSource.SourceKind.InvertedWorley, null, renderFromTexture);
            CloudNoiseSource curlSource = curl != null ? new CloudNoiseSource(CloudNoiseSource.SourceKind.Texture, curl, renderFromTexture)
                                                       : new CloudNoiseSource(CloudNoiseSource.SourceKind.SignedPerlin, null, renderFromTexture);
            PerlinWorleyNoise noise = new PerlinWorleyNoise(perlinSource, worleySource, parameters.GetOneInt("perlinoctaves", 4), worleyFrequencies);
            Float[][] gradients = new Float[][]
            {
                ReadGradient(parameters, "stratus", new Float[] { 0, 0.07f, 0.08f, 0.15f }),
                ReadGradient(parameters, "stratocumulus", new Float[] { 0, 0.2f, 0.42f, 0.6f }),
                ReadGradient(parameters, "cumulus", new Float[] { 0, 0.08f, 0.75f, 0.98f })
            };
            string axisName = parameters.GetOneString("heightaxis", "y");
            HeightAxis axis = axisName == "x" ? HeightAxis.X : (axisName == "z" ? HeightAxis.Z : (axisName == "radial" ? HeightAxis.Radial : HeightAxis.Y));
            if (axisName != "x" && axisName != "y" && axisName != "z" && axisName != "radial")
            {
                ErrorExit(loc, "\"heightaxis\" is x, y, z or radial.");
            }
            Float frequency = parameters.GetOneFloat("frequency", 4);
            FloatTexture coverage = parameters.GetFloatTexture("coverage", 0.5f);
            FloatTexture cloudType = parameters.GetFloatTexture("cloudtype", 0.5f);
            return new HorizonCloudTexture(renderFromTexture, noise, worleySource, curlSource, coverage, cloudType, parameters.GetOneFloat("density", 1),
                                           parameters.GetOneFloat("basefrequency", frequency), parameters.GetOneFloat("detailfrequency", 4 * frequency),
                                           worleyFrequencies, gradients, axis, parameters.GetOnePoint3f("center", new Point3f(0, 0, 0)),
                                           parameters.GetOneFloat("minheight", 0), parameters.GetOneFloat("maxheight", 1), parameters.GetOneFloat("curldistortion", 0.1f),
                                           parameters.GetOneFloat("curlfrequency", 8));
        }

        private Transform renderFromTexture, textureFromRender;
        private PerlinWorleyNoise perlinWorley;
        private CloudNoiseSource worley, curlPotential;
        private FloatTexture coverage, cloudType;
        private Float density, baseFrequency, detailFrequency, curlDistortion, curlFrequency, minimumHeight, maximumHeight;
        private Float[] worleyFrequencies;
        private Float[][] gradients;
        private HeightAxis axis;
        private Point3f center;
    }
}
