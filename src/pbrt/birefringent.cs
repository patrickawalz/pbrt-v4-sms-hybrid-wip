// (not in pbrt-v4) birefringent.cs
//
// Birefringence: crystals whose index depends on the polarisation and the direction of the light (calcite, quartz, rutile, sapphire, mica,
// cellophane and stressed plastic). The crystals are uniaxial: a dielectric tensor with the index n_o for fields at right angles to an
// optic axis a and n_e along it. A wave in the crystal is one of two modes:
//   ordinary         n = n_o, the field E at right angles to the plane of the wave vector and the axis, the energy goes along the wave vector;
//   extraordinary    1/n^2 = cos^2(theta) / n_o^2 + sin^2(theta) / n_e^2 (theta: the angle of the wave vector to the axis), the electric
//                    displacement D in the plane of the wave vector and the axis, and the energy (the Poynting vector E x H) goes in
//                    another direction than the wave vector: the walk-off, the second image of a calcite.
// UniaxialInterface solves the boundary of such a crystal with an isotropic medium exactly: the tangential wave vector is conserved, the
// two modes of the crystal and the two (s and p) of the medium are the waves, and the tangential E and H are continuous (a 4 x 4 complex
// system). That gives the amplitudes of the reflected and transmitted waves for any axis and any angle, including total reflection
// (the evanescent waves have a complex normal wave vector) and the reflection that converts one mode into the other. The waves are
// normalised to a unit flux through the surface, so that the square of an amplitude is a share of the power.
//
//   Material "birefringentplate"   a thin plate (a wave plate, a stressed film): the light goes straight through and the Jones matrix of
//                                  the whole plate is exact: refraction in, the phase of each mode through the thickness, refraction out.
//   Material "birefringentcrystal" the surface of a solid crystal (a closed mesh): it refracts into the ordinary or the extraordinary
//                                  mode, the extraordinary ray walks off, and the modes cross the faces and reflect in the crystal.
//
// Parameters of both (the first group describes the crystal):
//   "string preset" "calcite" | "quartz" | "sapphire" | "mgf2" | "rutile"   the indices as Sellmeier laws of the wavelength (published fits)
//   "float ordinaryeta", "float extraordinaryeta"   the ordinary and the extraordinary index (a number, or any index spectrum: "ordinarycauchy", "ordinarysellmeier"...), replacing the preset
//   "float delta"                         extraordinary = ordinary + delta (a film: "ordinaryeta" 1.52 "delta" 0.004), when "extraordinaryeta" is not given
//   "float axisazimuth" 0                 the direction of the optic axis in the surface frame: the azimuth from the tangent dpdu, counterclockwise
//                                         about the normal, in degrees, and "float axisinclination" 0 the angle from the tangent plane (90: along the
//                                         normal). For the crystal the frame is the one of the surface that is hit, the axis of a mesh is in its tangent
//                                         frame: use "vector3 axis" (a direction in the scene, the same for every face) for a block
//   "float outside" 1                     the index of the medium around the crystal
//   "spectrum absorptionordinary", "absorptionextraordinary" (1/mm)   the absorption of each mode (tourmaline: dichroism)
// The plate also has "float thickness" (mm); its two modes are coherent (the retardance is the phase between them).
//
// What the plate leaves out: the lateral shift between the two modes in the plate (it is of the order of the thickness times the walk-off
// angle, small for the plates of films and wave plates; use a solid crystal for a thick one), and the polarisation of the light that
// reflects back and forth inside the plate (an intensity that adds 1 to 4 % to the transmitted and reflected light: it is a scalar).
using System;
using System.Collections.Generic;
using System.Numerics;
using static pbrt.pbrt;
using Attenuation = pbrt.PolarisedLightSystem.Attenuation;

namespace pbrt
{
    // A plane wave of the interface problem
    public sealed class UniaxialWave
    {
        public Complex[] K = new Complex[3];
        public Complex[] E = new Complex[3];
        public Complex[] H = new Complex[3];
        // The unit vector of the Poynting vector (the direction of the ray) of a propagating wave
        public double[] Direction = new double[3];
        public bool Propagating;
        // The mode of the wave: 0 and 1 are s and p in an isotropic medium, ordinary and extraordinary in the crystal
        public int Mode;
    }

    public sealed class UniaxialInterface
    {
        // The crystal is at z < 0 and the medium of the index outside at z > 0. axis is a unit vector in that frame.
        public UniaxialInterface(double outside, double ordinary, double extraordinary, double[] axis)
        {
            this.outside = outside;
            this.ordinary = ordinary;
            this.extraordinary = extraordinary;
            this.axis = new double[] { axis[0], axis[1], axis[2] };
            double length = Math.Sqrt(axis[0] * axis[0] + axis[1] * axis[1] + axis[2] * axis[2]);
            for (int k = 0; k < 3; ++k)
            {
                this.axis[k] /= length;
            }
        }

        public double Outside { get { return outside; } }
        public double Ordinary { get { return ordinary; } }
        public double Extraordinary { get { return extraordinary; } }
        public double[] Axis { get { return axis; } }

        // ---- complex vector helpers ----
        private static Complex[] Cross(Complex[] a, Complex[] b)
        {
            return new Complex[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
        }

        private static Complex Dot(Complex[] a, Complex[] b)
        {
            return a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        }

        private static Complex[] Scale(Complex[] a, Complex s)
        {
            return new Complex[] { a[0] * s, a[1] * s, a[2] * s };
        }

        private static Complex[] Real(double[] a)
        {
            return new Complex[] { a[0], a[1], a[2] };
        }

        private static Complex[] Sub(Complex[] a, Complex[] b)
        {
            return new Complex[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
        }

        private static Complex[] Add(Complex[] a, Complex[] b)
        {
            return new Complex[] { a[0] + b[0], a[1] + b[1], a[2] + b[2] };
        }

        // The tangent direction at right angles to the plane of incidence (the s field of an isotropic wave)
        private static double[] SideAxis(double[] kt)
        {
            double length = Math.Sqrt(kt[0] * kt[0] + kt[1] * kt[1]);
            if (length < 1e-12)
            {
                return new double[] { 1, 0, 0 };
            }
            return new double[] { -kt[1] / length, kt[0] / length, 0 };
        }

        private static Complex NormalWave(double index, double[] kt, int sigma)
        {
            double kz2 = index * index - (kt[0] * kt[0] + kt[1] * kt[1]);
            return kz2 >= 0 ? new Complex(sigma * Math.Sqrt(kz2), 0) : new Complex(0, sigma * Math.Sqrt(-kz2));
        }

        // Normalises the field of a wave: a propagating wave to a unit flux through the surface, an evanescent one to E . E = 1
        private static void Finish(UniaxialWave w)
        {
            w.H = Cross(w.K, w.E);
            bool real = true;
            for (int k = 0; k < 3; ++k)
            {
                if (w.K[k].Imaginary != 0 || w.E[k].Imaginary != 0)
                {
                    real = false;
                }
            }
            if (real)
            {
                double[] e = { w.E[0].Real, w.E[1].Real, w.E[2].Real };
                double[] h = { w.H[0].Real, w.H[1].Real, w.H[2].Real };
                double[] s = { e[1] * h[2] - e[2] * h[1], e[2] * h[0] - e[0] * h[2], e[0] * h[1] - e[1] * h[0] };
                double length = Math.Sqrt(s[0] * s[0] + s[1] * s[1] + s[2] * s[2]);
                if (Math.Abs(s[2]) > 1e-12 * length && length > 0)
                {
                    double scale = 1 / Math.Sqrt(Math.Abs(s[2]));
                    w.E = Scale(w.E, scale);
                    w.H = Scale(w.H, scale);
                    for (int k = 0; k < 3; ++k)
                    {
                        w.Direction[k] = s[k] / length;
                    }
                    w.Propagating = true;
                    return;
                }
            }
            Complex norm = Complex.Sqrt(Dot(w.E, w.E));
            if (norm.Magnitude > 0)
            {
                w.E = Scale(w.E, 1 / norm);
                w.H = Cross(w.K, w.E);
            }
            w.Propagating = false;
        }

        // ---- the waves ----

        // A wave of the isotropic medium (mode 0: s, 1: p) with the tangential wave vector kt. sigma is the sign of the normal wave
        // vector (the direction the wave goes in z); an evanescent wave decays away from the interface.
        public UniaxialWave IsotropicWave(double[] kt, int sigma, int mode)
        {
            UniaxialWave w = new UniaxialWave();
            w.Mode = mode;
            w.K = new Complex[] { kt[0], kt[1], NormalWave(outside, kt, sigma) };
            double[] s = SideAxis(kt);
            Complex[] es = Real(s);
            w.E = mode == 0 ? es : Scale(Cross(w.K, es), 1.0 / outside);
            Finish(w);
            return w;
        }

        public UniaxialWave CrystalWave(double[] kt, int sigma, int mode)
        {
            return mode == 0 ? OrdinaryWave(kt, sigma) : ExtraordinaryWave(kt, sigma);
        }

        private UniaxialWave OrdinaryWave(double[] kt, int sigma)
        {
            UniaxialWave w = new UniaxialWave();
            w.Mode = 0;
            w.K = new Complex[] { kt[0], kt[1], NormalWave(ordinary, kt, sigma) };
            Complex[] e = Cross(w.K, Real(axis));
            Complex magnitude = Complex.Sqrt(Dot(e, e));
            w.E = magnitude.Magnitude < 1e-9 ? Real(SideAxis(kt)) : Scale(e, 1 / magnitude);
            Finish(w);
            return w;
        }

        // The field of the extraordinary wave with the wave vector K: D in the plane of K and the axis, E = D / epsilon
        private UniaxialWave ExtraordinaryAt(double[] kt, Complex kz)
        {
            UniaxialWave w = new UniaxialWave();
            w.Mode = 1;
            w.K = new Complex[] { kt[0], kt[1], kz };
            Complex[] a = Real(axis);
            Complex kk = Dot(w.K, w.K);
            Complex ak = Dot(a, w.K);
            Complex[] d = Sub(a, Scale(w.K, ak / kk));
            Complex magnitude = Complex.Sqrt(Dot(d, d));
            if (magnitude.Magnitude < 1e-9)
            {
                // (the wave vector along the axis: the two modes are the same wave, the displacement at right angles to the ordinary field)
                d = Cross(w.K, Real(SideAxis(kt)));
                magnitude = Complex.Sqrt(Dot(d, d));
            }
            d = Scale(d, 1 / magnitude);
            Complex along = Dot(d, a);
            w.E = Add(Scale(Sub(d, Scale(a, along)), 1.0 / (ordinary * ordinary)), Scale(a, along / (extraordinary * extraordinary)));
            Finish(w);
            return w;
        }

        private UniaxialWave ExtraordinaryWave(double[] kt, int sigma)
        {
            double delta = 1 / (ordinary * ordinary) - 1 / (extraordinary * extraordinary);
            double axisZ = axis[2];
            double q = kt[0] * axis[0] + kt[1] * axis[1];
            double c2 = axisZ * axisZ * delta + 1 / (extraordinary * extraordinary);
            double c1 = 2 * q * axisZ * delta;
            double c0 = q * q * delta + (kt[0] * kt[0] + kt[1] * kt[1]) / (extraordinary * extraordinary) - 1;
            double discriminant = c1 * c1 - 4 * c2 * c0;
            if (discriminant >= 0)
            {
                double root = Math.Sqrt(discriminant);
                UniaxialWave first = ExtraordinaryAt(kt, new Complex((-c1 + root) / (2 * c2), 0));
                UniaxialWave second = ExtraordinaryAt(kt, new Complex((-c1 - root) / (2 * c2), 0));
                if (first.Propagating && second.Propagating)
                {
                    return Math.Sign(first.Direction[2]) == sigma ? first : second;
                }
                // (a root at the edge, the wave goes along the surface: the one that is propagating, else the first)
                return first.Propagating ? first : second;
            }
            double imaginary = Math.Sqrt(-discriminant) / (2 * c2);
            return ExtraordinaryAt(kt, new Complex(-c1 / (2 * c2), sigma * imaginary));
        }

        // ---- the boundary ----

        private static Complex[] Tangential(UniaxialWave w)
        {
            return new Complex[] { w.E[0], w.E[1], w.H[0], w.H[1] };
        }

        // Solves  incident + sum r_j reflected_j = sum t_j transmitted_j  for the tangential E and H.
        private static void Solve(UniaxialWave incident, UniaxialWave[] reflected, UniaxialWave[] transmitted, out Complex[] r, out Complex[] t)
        {
            Complex[,] m = new Complex[4, 5];
            Complex[] c0 = Tangential(reflected[0]), c1 = Tangential(reflected[1]), c2 = Tangential(transmitted[0]), c3 = Tangential(transmitted[1]);
            Complex[] rhs = Tangential(incident);
            for (int row = 0; row < 4; ++row)
            {
                m[row, 0] = c0[row];
                m[row, 1] = c1[row];
                m[row, 2] = -c2[row];
                m[row, 3] = -c3[row];
                m[row, 4] = -rhs[row];
            }
            for (int col = 0; col < 4; ++col)
            {
                int pivot = col;
                for (int row = col + 1; row < 4; ++row)
                {
                    if (m[row, col].Magnitude > m[pivot, col].Magnitude)
                    {
                        pivot = row;
                    }
                }
                if (pivot != col)
                {
                    for (int k = 0; k < 5; ++k)
                    {
                        Complex swap = m[col, k];
                        m[col, k] = m[pivot, k];
                        m[pivot, k] = swap;
                    }
                }
                Complex diagonal = m[col, col];
                if (diagonal.Magnitude < 1e-300)
                {
                    r = new Complex[2];
                    t = new Complex[2];
                    return;
                }
                for (int row = 0; row < 4; ++row)
                {
                    if (row == col)
                    {
                        continue;
                    }
                    Complex factor = m[row, col] / diagonal;
                    for (int k = col; k < 5; ++k)
                    {
                        m[row, k] -= factor * m[col, k];
                    }
                }
            }
            r = new Complex[] { m[0, 4] / m[0, 0], m[1, 4] / m[1, 1] };
            t = new Complex[] { m[2, 4] / m[2, 2], m[3, 4] / m[3, 3] };
        }

        // The waves of the light that comes from the medium outside, on the mode (0: s, 1: p) with the tangential wave vector kt
        public void FromOutside(double[] kt, int mode, out UniaxialWave incident, out UniaxialWave[] reflected, out UniaxialWave[] transmitted, out Complex[] r, out Complex[] t)
        {
            incident = IsotropicWave(kt, -1, mode);
            reflected = new UniaxialWave[] { IsotropicWave(kt, 1, 0), IsotropicWave(kt, 1, 1) };
            transmitted = new UniaxialWave[] { CrystalWave(kt, -1, 0), CrystalWave(kt, -1, 1) };
            Solve(incident, reflected, transmitted, out r, out t);
        }

        // The light that comes from inside the crystal on the mode (0: ordinary, 1: extraordinary), going up
        public void FromInside(double[] kt, int mode, out UniaxialWave incident, out UniaxialWave[] reflected, out UniaxialWave[] transmitted, out Complex[] r, out Complex[] t)
        {
            incident = CrystalWave(kt, 1, mode);
            reflected = new UniaxialWave[] { CrystalWave(kt, -1, 0), CrystalWave(kt, -1, 1) };
            transmitted = new UniaxialWave[] { IsotropicWave(kt, 1, 0), IsotropicWave(kt, 1, 1) };
            Solve(incident, reflected, transmitted, out r, out t);
        }

        // The power of an amplitude of a wave
        public static double Power(Complex amplitude, UniaxialWave w)
        {
            return w.Propagating ? amplitude.Real * amplitude.Real + amplitude.Imaginary * amplitude.Imaginary : 0;
        }

        // The tangential wave vector of the wave of the mode in the crystal whose Poynting vector has the direction s (unit): the ordinary
        // wave goes along its wave vector, the extraordinary one is the normal of the ellipsoid of the rays at the point in the direction s
        public double[] WaveVectorOfRay(double[] s, int mode)
        {
            if (mode == 0)
            {
                return new double[] { ordinary * s[0], ordinary * s[1], ordinary * s[2] };
            }
            double cosPsi = s[0] * axis[0] + s[1] * axis[1] + s[2] * axis[2];
            double[] side = { s[0] - cosPsi * axis[0], s[1] - cosPsi * axis[1], s[2] - cosPsi * axis[2] };
            double sinPsi = Math.Sqrt(side[0] * side[0] + side[1] * side[1] + side[2] * side[2]);
            double[] k = new double[3];
            for (int c = 0; c < 3; ++c)
            {
                k[c] = ordinary * ordinary * cosPsi * axis[c] + (sinPsi > 1e-12 ? extraordinary * extraordinary * side[c] : 0);
            }
            double length = Math.Sqrt(k[0] * k[0] + k[1] * k[1] + k[2] * k[2]);
            double cosTheta = (k[0] * axis[0] + k[1] * axis[1] + k[2] * axis[2]) / length;
            double index = 1 / Math.Sqrt(cosTheta * cosTheta / (ordinary * ordinary) + (1 - cosTheta * cosTheta) / (extraordinary * extraordinary));
            for (int c = 0; c < 3; ++c)
            {
                k[c] *= index / length;
            }
            return k;
        }

        private readonly double outside, ordinary, extraordinary;
        private readonly double[] axis;
    }

    // The indices of the crystals as functions of the wavelength (Sellmeier laws: the published fits, the wavelength in micrometres)
    public static class CrystalIndices
    {
        public static readonly string[] Names = new string[] { "calcite", "quartz", "sapphire", "mgf2", "rutile" };

        private static double Law(double lambda2, double a, double[] b, double[] c)
        {
            double n2 = a;
            for (int k = 0; k < b.Length; ++k)
            {
                n2 += b[k] * lambda2 / (lambda2 - c[k]);
            }
            return n2;
        }

        // The ordinary and the extraordinary index at the wavelength in nanometres
        public static bool Lookup(string name, double nanometres, out double no, out double ne)
        {
            double l2 = (nanometres * 1e-3) * (nanometres * 1e-3);
            switch (name)
            {
                case "calcite":
                    no = Math.Sqrt(Law(l2, 1, new double[] { 0.8559, 0.8391, 0.0009, 0.6845 }, new double[] { 0.0588 * 0.0588, 0.141 * 0.141, 0.197 * 0.197, 7.005 * 7.005 }));
                    ne = Math.Sqrt(Law(l2, 1, new double[] { 1.0856, 0.0988, 0.317 }, new double[] { 0.07897 * 0.07897, 0.142 * 0.142, 11.468 * 11.468 }));
                    return true;
                case "quartz":
                    no = Math.Sqrt(Law(l2, 1.28604141, new double[] { 1.07044083, 1.10202242 }, new double[] { 1.00585997e-2, 100 }));
                    ne = Math.Sqrt(Law(l2, 1.28851804, new double[] { 1.09509924, 1.15662475 }, new double[] { 1.02101864e-2, 100 }));
                    return true;
                case "sapphire":
                    no = Math.Sqrt(Law(l2, 1, new double[] { 1.4313493, 0.65054713, 5.3414021 }, new double[] { 0.0726631 * 0.0726631, 0.1193242 * 0.1193242, 18.028251 * 18.028251 }));
                    ne = Math.Sqrt(Law(l2, 1, new double[] { 1.5039759, 0.55069141, 6.5927379 }, new double[] { 0.0740288 * 0.0740288, 0.1216529 * 0.1216529, 20.072248 * 20.072248 }));
                    return true;
                case "mgf2":
                    no = Math.Sqrt(Law(l2, 1, new double[] { 0.48755108, 0.39875031, 2.3120353 }, new double[] { 0.04338408 * 0.04338408, 0.09461442 * 0.09461442, 23.793604 * 23.793604 }));
                    ne = Math.Sqrt(Law(l2, 1, new double[] { 0.41344023, 0.50497499, 2.4904862 }, new double[] { 0.03684262 * 0.03684262, 0.09076162 * 0.09076162, 23.771995 * 23.771995 }));
                    return true;
                case "rutile":
                    no = Math.Sqrt(5.913 + 0.2441 / (l2 - 0.0803));
                    ne = Math.Sqrt(7.197 + 0.3322 / (l2 - 0.0843));
                    return true;
            }
            no = ne = 0;
            return false;
        }
    }
}
