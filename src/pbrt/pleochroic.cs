// (not in pbrt-v4) pleochroic.cs
//
// Pleochroism: the colour of a crystal that depends on the direction in which the light goes through it. Alexandrite, tourmaline, cordierite and andalusite show
// different colours along their three optical axes because they absorb light of one polarisation, along one axis, more than another.
//
//   MakeNamedMedium "gem" "string type" "homogeneous" "string pleochroic" "true"
//       "rgb sigma_a_x" [ ... ] "rgb sigma_a_y" [ ... ] "rgb sigma_a_z" [ ... ] "vector3 axis_x" [1 0 0] "vector3 axis_z" [0 0 1] "rgb sigma_s" [0 0 0]
//
// The absorption of a polarisation e (unit, across the direction d of the light) is the form  a(e) = sum_i sigma_a_i (e . axis_i)^2  of the three principal absorptions
// (one for a uniaxial crystal: give sigma_a_x = sigma_a_y). The two polarisations that go through undisturbed, for light along d, are the
// eigenvectors of that form restricted to the plane across d, and they have the absorptions of its two eigenvalues l1, l2: the transmittance for a length t is exp(-l1 t) and
// exp(-l2 t). The light that enters the crystal is unpolarised: the half of it is of each polarisation, and the transmittance is (exp(-l1 t) + exp(-l2 t)) / 2
// (which is not exp(-(l1 + l2) t / 2): a thick crystal is the sum of two coloured lights, the one of them dark).
//
// The two modes are chosen the way that the transmittance (exp(-l1 t) + exp(-l2 t)) / 2 asks: every straight segment of a path (a line of space and a direction) has one of
// the two, picked by a hash of its line; the walk through the segment is that of an ordinary absorbing medium with that absorption, so every integrator tracks it as it tracks
// any medium and the mean of the two modes is what the pixel gets. The modes of two segments of one path are independent (a facet that
// reflects or refracts mixes the two polarisations, which the average over the facets of a cut stone is near to).
//
// What it leaves out: the polarisation that the dichroic absorption leaves in the light that went through (the light that comes out is taken as unpolarised
// light of the surviving half, and the polarised paths carry the same Stokes vector as through a grey medium), and the double refraction of the two modes (put the
// stone in a "birefringentcrystal" boundary for that; the absorption inside is this medium's).

using System;

namespace pbrt
{
    public sealed class PleochroicData
    {
        public DenselySampledSpectrum[] absorption = new DenselySampledSpectrum[3];
        public Vector3f[] axes = new Vector3f[3];

        public static PleochroicData Create(ParameterDictionary parameters, Transform renderFromMedium, FileLoc loc)
        {
            if (parameters.GetOneString("pleochroic", "") != "true")
            {
                return null;
            }
            PleochroicData data = new PleochroicData();
            string[] names = { "sigma_a_x", "sigma_a_y", "sigma_a_z" };
            for (int i = 0; i < 3; ++i)
            {
                Spectrum s = parameters.GetOneSpectrum(names[i], null, SpectrumType.Unbounded);
                if (s == null)
                {
                    ErrorExit(loc, "\"pleochroic\": give \"sigma_a_x\", \"sigma_a_y\" and \"sigma_a_z\" (the absorptions along the three axes).");
                }
                data.absorption[i] = new DenselySampledSpectrum(s);
            }
            Vector3f x = parameters.GetOneVector3f("axis_x", new Vector3f(1, 0, 0));
            Vector3f z = parameters.GetOneVector3f("axis_z", new Vector3f(0, 0, 1));
            x = Normalize(renderFromMedium.Apply(x));
            z = renderFromMedium.Apply(z);
            // z made perpendicular to x, y the third
            z = Normalize(z - Dot(z, x) * x);
            Vector3f y = Cross(z, x);
            if (Length(z) == 0 || Length(y) == 0)
            {
                ErrorExit(loc, "\"pleochroic\": \"axis_x\" and \"axis_z\" must differ in direction.");
            }
            data.axes[0] = x;
            data.axes[1] = y;
            data.axes[2] = z;
            return data;
        }

        public void Scale(Float s)
        {
            for (int i = 0; i < 3; ++i)
            {
                absorption[i].Scale(s);
            }
        }

        // The two absorptions of light that travels along d: the larger and the smaller eigenvalue of the form on the plane across d, at each wavelength
        public unsafe void Modes(Vector3f d, SampledWavelengths lambda, SampledSpectrum* larger, SampledSpectrum* smaller)
        {
            // an orthonormal basis (u, v) across d
            Vector3f u = std.abs(d.x) > 0.9f ? new Vector3f(0, 1, 0) : new Vector3f(1, 0, 0);
            u = Normalize(u - Dot(u, d) * d);
            Vector3f v = Cross(d, u);
            *larger = new SampledSpectrum(0f);
            *smaller = new SampledSpectrum(0f);
            SampledSpectrum[] a = { absorption[0].Sample(lambda), absorption[1].Sample(lambda), absorption[2].Sample(lambda) };
            Float[] uu = new Float[3], vv = new Float[3];
            for (int i = 0; i < 3; ++i)
            {
                uu[i] = Dot(u, axes[i]);
                vv[i] = Dot(v, axes[i]);
            }
            for (int k = 0; k < NSpectrumSamples; ++k)
            {
                double p = 0, q = 0, r = 0;
                for (int i = 0; i < 3; ++i)
                {
                    p += a[i][k] * uu[i] * uu[i];
                    q += a[i][k] * uu[i] * vv[i];
                    r += a[i][k] * vv[i] * vv[i];
                }
                double mean = 0.5 * (p + r), spread = std.sqrt(0.25 * (p - r) * (p - r) + q * q);
                (*larger)[k] = (Float)(mean + spread);
                (*smaller)[k] = (Float)std.max(0.0, mean - spread);
            }
        }

        // The mode of the segment on a line: a bit that is a hash of the direction and of the line's offset from the origin, to a quantum that the rounding of the walk
        // does not cross
        public static bool UpperMode(Point3f p, Vector3f d)
        {
            Float along = Dot(new Vector3f(p.x, p.y, p.z), d);
            Float qx = p.x - along * d.x, qy = p.y - along * d.y, qz = p.z - along * d.z;
            const Float quantum = 1e-4f;
            ulong h = 1469598103934665603UL;
            foreach (Float c in new Float[] { d.x, d.y, d.z })
            {
                h = (h ^ (ulong)BitConverter.SingleToInt32Bits(c)) * 1099511628211UL;
            }
            foreach (Float c in new Float[] { qx, qy, qz })
            {
                h = (h ^ (ulong)(long)Math.Round(c / quantum)) * 1099511628211UL;
            }
            h ^= h >> 33;
            h *= 0xff51afd7ed558ccdUL;
            h ^= h >> 33;
            return (h & 1UL) != 0;
        }
    }
}
