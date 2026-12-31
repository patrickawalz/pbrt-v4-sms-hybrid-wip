// (not in pbrt-v4) texture_pyroclastic.cs
//
// The pyroclastic point primitive of PVR (Magnus Wrenninge, "Production Volume Rendering", companion library pvr, libpvr/src/Primitives/Rasterization/PyroclasticPoint.cpp
// and Noise/Noise.cpp), as a float texture: a sphere whose surface is displaced by fractal noise, the density that the primitive writes into a voxel buffer evaluated at
// any point instead, so that a "texture" medium of it is rendered with the trackers of Magi.
//
//     Texture "puff" "float" "pyroclastic" "float scale" 0.5 "float amplitude" 0.6 "float gamma" 1 "integer seed" 3
//
// The sphere is the unit sphere of the texture space (place it with the transformation current at the declaration: translate and scale to the centre and radius, rotate for
// the "orientation" attribute of PVR, which turns the noise and with it the sphere). The steps of getSample() as they are in the library:
//
//     lsP = p; nsP = lsP, normalised if "bool pyroclastic2d" (default true);   nsP += offsetVector( seed )   (Imath::Rand32 of the seed, each coordinate in -100 to 100)
//     fractal = fBm( nsP ), the noise of PVR at nsP / scale summed over "float octaves" (8, the last may be partial) at lacunarity 1.92 and gain 0.5 (the library's defaults)
//     fractal = gamma( fractal, gamma ) * amplitude          gamma( x, g ) = sign( x ) |x|^( 1 / g )
//     pyroclastic:      density = clamp( fit( |lsP| - 1 - fractal, -w, w, 1, 0 ), 0, 1 ),   w = filterwidth / 2
//     not pyroclastic:  density = max( 0, 1 - |lsP| + fractal )
//
// "bool absolutenoise" (default true) takes the absolute value of the noise (the AbsPerlinNoise of the library). The noise is pbrt's Perlin noise, which has the range of the
// library's (-1 to 1). "float filterwidth" is the voxel diagonal over the radius of the library, here the width of the ramp at the surface (default 0.04). "float density" scales the result.
//
// Closed form derivatives by the chain rule (noise gradient, normalisation, gamma, the ramp). The bounds of a region follow from the range of the fractal sum.

using System;

namespace pbrt
{
    using static pbrt;

    public sealed unsafe class PyroclasticTexture : FloatTexture
    {
        public PyroclasticTexture(Transform renderFromTexture, Float scale, Float octaves, Float octaveGain, Float lacunarity, Float amplitude, Float gamma, int seed,
                                  bool pyroclastic, bool pyroclastic2D, bool absoluteNoise, Float filterWidth, Float density)
        {
            this.textureFromRender = Inverse(renderFromTexture);
            this.noise = new CloudNoiseSource(CloudNoiseSource.SourceKind.SignedPerlin, null, renderFromTexture);
            this.scale = scale;
            this.octaves = octaves;
            this.octaveGain = octaveGain;
            this.lacunarity = lacunarity;
            this.amplitude = amplitude;
            this.gamma = gamma;
            this.pyroclastic = pyroclastic;
            this.pyroclastic2D = pyroclastic2D;
            this.absoluteNoise = absoluteNoise;
            this.filterWidth = filterWidth;
            this.density = density;
            OffsetVector(seed, out offsetX, out offsetY, out offsetZ);
        }

        // Math::offsetVector of PVR: Imath::Rand32 of the seed (state = 1664525 state + 1013904223, nextf = the mantissa of the state as a float in [1, 2) minus one),
        // each coordinate l + nextf() ( u - l ) with l = -100 and u = 100
        private static void OffsetVector(int seed, out Float x, out Float y, out Float z)
        {
            uint state = (uint)seed;
            Float[] values = new Float[3];
            for (int i = 0; i < 3; ++i)
            {
                state = 1664525u * state + 1013904223u;
                uint bits = (state & 0x7fffffu) | 0x3f800000u;
                Float next = BitConverter.UInt32BitsToSingle(bits) - 1f;
                values[i] = -100f + next * 200f;
            }
            x = values[0];
            y = values[1];
            z = values[2];
        }

        public override Float MinValue()
        {
            return 0;
        }

        public override Float MaxValue()
        {
            return density * (pyroclastic ? 1 : std.max((Float)0, 1 + Math.Max(Math.Abs(amplitude) * FractalRange(), 0)));
        }

        // The largest value of the fractal sum after the gamma and the amplitude, 0 or more: the sum of the octave contributions times the largest of the noise (1)
        private Float FractalRange()
        {
            Float sum = 0, contribution = 1, remaining = octaves;
            for (; remaining > 1; remaining -= 1)
            {
                sum += contribution;
                contribution *= octaveGain;
            }
            if (remaining > 0)
            {
                sum += contribution * remaining;
            }
            return (Float)Math.Pow(sum, 1 / gamma);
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

        // fBm::eval of PVR at the point (the point over "scale", octaves of the gain and the lacunarity, a partial last octave)
        private CloudDual FractalSum(CloudDual x, CloudDual y, CloudDual z)
        {
            x = x * (1 / scale);
            y = y * (1 / scale);
            z = z * (1 / scale);
            CloudDual result = CloudDual.Constant(0);
            Float contribution = 1, remaining = octaves;
            for (; remaining > 1; remaining -= 1)
            {
                result = result + OctaveNoise(x, y, z) * contribution;
                contribution *= octaveGain;
                x = x * lacunarity;
                y = y * lacunarity;
                z = z * lacunarity;
            }
            if (remaining > 0)
            {
                result = result + OctaveNoise(x, y, z) * (contribution * remaining);
            }
            return result;
        }

        private CloudDual OctaveNoise(CloudDual x, CloudDual y, CloudDual z)
        {
            CloudDual value = noise.Sample(x, y, z);
            return absoluteNoise ? CloudDual.Absolute(value) : value;
        }

        private CloudDual Dual(Point3f p)
        {
            CloudDual x = new CloudDual(p.x, new Vector3f(1, 0, 0));
            CloudDual y = new CloudDual(p.y, new Vector3f(0, 1, 0));
            CloudDual z = new CloudDual(p.z, new Vector3f(0, 0, 1));
            CloudDual length = CloudDual.Sqrt(x * x + y * y + z * z);
            CloudDual nx = x, ny = y, nz = z;
            if (pyroclastic && pyroclastic2D && length.value > 0)
            {
                nx = x / length;
                ny = y / length;
                nz = z / length;
            }
            nx = nx + CloudDual.Constant(offsetX);
            ny = ny + CloudDual.Constant(offsetY);
            nz = nz + CloudDual.Constant(offsetZ);
            CloudDual fractal = CloudDual.Gamma(FractalSum(nx, ny, nz), gamma) * amplitude;
            if (pyroclastic)
            {
                // pyroclastic(): clamp( fit( distance - noise, -w, w, 1, 0 ), 0, 1 )
                Float width = filterWidth * 0.5f;
                CloudDual argument = length - CloudDual.Constant(1) - fractal;
                CloudDual ramp = (CloudDual.Constant(width) - argument) * (1 / (2 * width));
                return CloudDual.Saturate(ramp) * density;
            }
            CloudDual distance = CloudDual.Constant(1) - length + fractal;
            return (distance.value > 0 ? distance : CloudDual.Constant(0)) * density;
        }

        public override void RegionBounds(Bounds3f region, out Float lo, out Float hi)
        {
            Bounds3f box = new Bounds3f();
            for (int i = 0; i < 8; ++i)
            {
                Point3f corner = textureFromRender.Apply(region.Corner(i));
                box = (i == 0) ? new Bounds3f(corner) : pbrt.Union(box, corner);
            }
            Point3f nearest = new Point3f(Clamp((Float)0, box.pMin.x, box.pMax.x), Clamp((Float)0, box.pMin.y, box.pMax.y), Clamp((Float)0, box.pMin.z, box.pMax.z));
            Float nearestDistance = Length(new Vector3f(nearest.x, nearest.y, nearest.z));
            Float displacement = Math.Abs(amplitude) * FractalRange();
            lo = 0;
            if (pyroclastic)
            {
                // zero where the surface (at most 1 + displacement + the ramp) is further than the box is near
                hi = nearestDistance > 1 + displacement + filterWidth * 0.5f ? 0 : density;
            }
            else
            {
                hi = std.max((Float)0, 1 - nearestDistance + displacement) * density;
            }
        }

        public override string ToString()
        {
            return StringPrintf("[ PyroclasticTexture scale: %f octaves: %f amplitude: %f gamma: %f ]", scale, octaves, amplitude, gamma);
        }

        public static PyroclasticTexture Create(Transform renderFromTexture, TextureParameterDictionary parameters, FileLoc loc)
        {
            return new PyroclasticTexture(renderFromTexture, parameters.GetOneFloat("scale", 1), parameters.GetOneFloat("octaves", 8), parameters.GetOneFloat("octave_gain", 0.5f),
                                          parameters.GetOneFloat("lacunarity", 1.92f), parameters.GetOneFloat("amplitude", 1), parameters.GetOneFloat("gamma", 1),
                                          parameters.GetOneInt("seed", 1), parameters.GetOneBool("pyroclastic", true), parameters.GetOneBool("pyroclastic2d", true),
                                          parameters.GetOneBool("absolutenoise", true), parameters.GetOneFloat("filterwidth", 0.04f), parameters.GetOneFloat("density", 1));
        }

        private Transform textureFromRender;
        private CloudNoiseSource noise;
        private Float scale, octaves, octaveGain, lacunarity, amplitude, gamma, filterWidth, density, offsetX, offsetY, offsetZ;
        private bool pyroclastic, pyroclastic2D, absoluteNoise;
    }
}
