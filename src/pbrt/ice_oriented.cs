// (not in pbrt-v4) ice_oriented.cs
//
// The phase function of ice crystals that are oriented (plates with the axis vertical, columns with the axis horizontal, columns in the Parry orientation): the sun dogs,
// the tangent arcs, the upper and the lower sun pillar's source, the Parry arc, the circumscribed halo, from the direct sun.
//
// The sunlight that the crystals scatter depends on the direction of the sun and on the direction of the scattered light together, and the crystals are not
// symmetric about the direction of the light: the function of two directions has no table of a size that startup can pay (and no sampling that the integrators
// can use). The table made here is that of the sunlight alone, in the direction that the medium is given ("vector3 sun"): when one of the two directions
// of the phase function is that of the sun (the direct light: the next event estimate, the light subpath of a distant light) the value is that of the oriented
// crystals, and for all other directions (the scattered light that scatters again, the sky) the phase function is that of the same crystals in random
// orientation. The directions are sampled from the random orientation, which is the exact density of the part of the phase function that is not the sun.
//
// "string orientation" "plate" | "column" | "parry"; "vector3 sun" [x y z] (toward the sun, z up: the direction of the "distant" light's `from` minus its `to`);
// "float tilt" (degrees, the standard deviation of the tilt of the axis of the crystal, 1 for plates and 3 for columns by default);
// "integer orientations" (2000000); "float aspect"; "float diffraction" (0.5 degrees); "float wavelengthstep" (40 nm).
//
// What it leaves out: the sunlight that another light than the one in the direction "sun" sends (a second sun; the sky only makes the halos of random
// orientation); crystals of mixed orientations in one medium (two media are two sets of crystals); and as with the halos the P22 and P44 elements.

using System;
using PAttenuation = pbrt.PolarisedLightSystem.Attenuation;

namespace pbrt
{
    public sealed unsafe class OrientedCrystalPhase : PhaseFunction
    {
        readonly AtmospherePhase diffuse;
        readonly IceHalo.OrientedTable table;
        readonly double[] lambdas = new double[NSpectrumSamples];
        const double sunCosine = 0.99998;   // 0.36 degrees

        public OrientedCrystalPhase(AtmospherePhase diffuse, IceHalo.OrientedTable table, SampledWavelengths lambda)
        {
            this.diffuse = diffuse;
            this.table = table;
            for (int i = 0; i < NSpectrumSamples; ++i)
            {
                lambdas[i] = lambda[i];
            }
        }

        public override string ToString()
        {
            return "[ OrientedCrystalPhase ]";
        }

        public override bool WavelengthDependent()
        {
            return true;
        }

        public override bool DependsOnAngleOnly()
        {
            return false;
        }

        // Whether one of the directions is that of the sunlight, and the direction of travel of the other light
        bool Sun(Vector3f wo, Vector3f wi, double* x, double* y, double* z)
        {
            // incident light travels along -wi, scattered light along -wo; the phase function is reciprocal
            if (-(double)(wi.x * table.d0x + wi.y * table.d0y + wi.z * table.d0z) > sunCosine)
            {
                *x = -wo.x; *y = -wo.y; *z = -wo.z;
                return true;
            }
            if (-(double)(wo.x * table.d0x + wo.y * table.d0y + wo.z * table.d0z) > sunCosine)
            {
                *x = -wi.x; *y = -wi.y; *z = -wi.z;
                return true;
            }
            *x = *y = *z = 0;
            return false;
        }

        public override Float p(Vector3f wo, Vector3f wi)
        {
            double x, y, z;
            if (Sun(wo, wi, &x, &y, &z))
            {
                return (Float)table.Value(table.p11, lambdas[0], x, y, z);
            }
            return diffuse.p(wo, wi);
        }

        public override SampledSpectrum pSpectral(Vector3f wo, Vector3f wi)
        {
            double x, y, z;
            if (Sun(wo, wi, &x, &y, &z))
            {
                SampledSpectrum result = new SampledSpectrum(0f);
                for (int i = 0; i < NSpectrumSamples; ++i)
                {
                    result[i] = (Float)table.Value(table.p11, lambdas[i], x, y, z);
                }
                return result;
            }
            return diffuse.pSpectral(wo, wi);
        }

        public override Float PDF(Vector3f wo, Vector3f wi)
        {
            return diffuse.PDF(wo, wi);
        }

        public override pstd.optional<PhaseFunctionSample> Sample_p(Vector3f wo, Point2f u)
        {
            return diffuse.Sample_p(wo, u);
        }

        // The Mueller matrix of the scattering with the first element divided out (in the convention of AtmospherePhase)
        public bool MuellerMatrix(Vector3f wo, Vector3f wi, bool fromCamera, out PAttenuation attenuation)
        {
            double x, y, z;
            SampledSpectrum s12, s33, s34;
            if (Sun(wo, wi, &x, &y, &z))
            {
                s12 = new SampledSpectrum(0f);
                s33 = new SampledSpectrum(0f);
                s34 = new SampledSpectrum(0f);
                for (int i = 0; i < NSpectrumSamples; ++i)
                {
                    double p11 = table.Value(table.p11, lambdas[i], x, y, z);
                    if (p11 > 0)
                    {
                        s12[i] = (Float)std.max(-1.0, std.min(1.0, table.Value(table.p12, lambdas[i], x, y, z) / p11));
                        s33[i] = (Float)std.max(-1.0, std.min(1.0, table.Value(table.p33, lambdas[i], x, y, z) / p11));
                        s34[i] = (Float)std.max(-1.0, std.min(1.0, table.Value(table.p34, lambdas[i], x, y, z) / p11));
                    }
                }
            }
            else
            {
                diffuse.MuellerRatios(-(double)Dot(wo, wi), &s12, &s33, &s34);
            }
            attenuation = PAttenuation.Spherical(-1f * s12, s33, s34);
            attenuation = attenuation.Scattered(wo, wi, fromCamera);
            return true;
        }
    }
}  // namespace pbrt
