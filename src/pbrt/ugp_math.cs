// (not in pbrt-v4) ugp_math.cs
//
// Unified Gaussian Primitives (Zhou, Wu and Yan, "Unified Gaussian Primitives for Scene Representation and Rendering", ACM TOG 46(1), 2026),
// the port of the released CPU renderer (github.com/MangoSister/gaussian-scene-rep, src/ and src/ks/). This file is the small linear
// algebra and sampling support of the port: 3 vectors and 3x3 matrices in double precision, an orthonormal frame, the sampling routines
// and the Fresnel terms that the released code takes from its support library "ks". The names follow the released code.

using System;
using System.Collections.Generic;

namespace pbrt
{
    // UgpMatrix Definition: a 3x3 matrix, row major
    public struct UgpMatrix
    {
        public double m00, m01, m02, m10, m11, m12, m20, m21, m22;

        public static UgpMatrix FromRows(Vector3<double> r0, Vector3<double> r1, Vector3<double> r2)
        {
            UgpMatrix m = new UgpMatrix();
            m.m00 = r0.x; m.m01 = r0.y; m.m02 = r0.z;
            m.m10 = r1.x; m.m11 = r1.y; m.m12 = r1.z;
            m.m20 = r2.x; m.m21 = r2.y; m.m22 = r2.z;
            return m;
        }

        public static UgpMatrix FromColumns(Vector3<double> c0, Vector3<double> c1, Vector3<double> c2)
        {
            return FromRows(c0, c1, c2).Transposed();
        }

        public static UgpMatrix Diagonal(double a, double b, double c)
        {
            UgpMatrix m = new UgpMatrix();
            m.m00 = a;
            m.m11 = b;
            m.m22 = c;
            return m;
        }

        public static UgpMatrix Identity { get { return Diagonal(1, 1, 1); } }

        public Vector3<double> Row(int i)
        {
            return i == 0 ? new Vector3<double>(m00, m01, m02) : (i == 1 ? new Vector3<double>(m10, m11, m12) : new Vector3<double>(m20, m21, m22));
        }

        public Vector3<double> Column(int j)
        {
            return j == 0 ? new Vector3<double>(m00, m10, m20) : (j == 1 ? new Vector3<double>(m01, m11, m21) : new Vector3<double>(m02, m12, m22));
        }

        public double this[int i, int j]
        {
            get { return Row(i)[j]; }
        }

        public static Vector3<double> operator *(UgpMatrix m, Vector3<double> v)
        {
            return new Vector3<double>(m.m00 * v.x + m.m01 * v.y + m.m02 * v.z, m.m10 * v.x + m.m11 * v.y + m.m12 * v.z, m.m20 * v.x + m.m21 * v.y + m.m22 * v.z);
        }

        public static UgpMatrix operator *(UgpMatrix a, UgpMatrix b)
        {
            return FromRows(new Vector3<double>(Dot(a.Row(0), b.Column(0)), Dot(a.Row(0), b.Column(1)), Dot(a.Row(0), b.Column(2))),
                            new Vector3<double>(Dot(a.Row(1), b.Column(0)), Dot(a.Row(1), b.Column(1)), Dot(a.Row(1), b.Column(2))),
                            new Vector3<double>(Dot(a.Row(2), b.Column(0)), Dot(a.Row(2), b.Column(1)), Dot(a.Row(2), b.Column(2))));
        }

        public UgpMatrix Transposed() { return FromRows(Column(0), Column(1), Column(2)); }

        public double Determinant()
        {
            return m00 * (m11 * m22 - m12 * m21) - m01 * (m10 * m22 - m12 * m20) + m02 * (m10 * m21 - m11 * m20);
        }
    }

    // UgpFrame Definition: an orthonormal frame around a normal
    public struct UgpFrame
    {
        public Vector3<double> t, b, n;

        public UgpFrame(Vector3<double> n)
        {
            this.n = n;
            UgpMath.OrthonormalBasis(n, out t, out b);
        }

        public Vector3<double> ToLocal(Vector3<double> w) { return new Vector3<double>(Dot(t, w), Dot(b, w), Dot(n, w)); }
        public Vector3<double> ToWorld(Vector3<double> w) { return t * w.x + b * w.y + n * w.z; }
    }

    // UgpRandom Definition: the random numbers of one path (a PCG32 generator)
    public sealed class UgpRandom
    {
        public UgpRandom(ulong seed, ulong sequence)
        {
            state = 0;
            increment = (sequence << 1) | 1;
            NextUInt();
            state += seed;
            NextUInt();
        }

        public uint NextUInt()
        {
            ulong old = state;
            state = old * 6364136223846793005UL + increment;
            uint xorshifted = (uint)(((old >> 18) ^ old) >> 27);
            int rotation = (int)(old >> 59);
            return (xorshifted >> rotation) | (xorshifted << ((-rotation) & 31));
        }

        // A number in [0, 1)
        public double Next()
        {
            return std.min((NextUInt() >> 8) * (1.0 / 16777216.0), 0.99999999999);
        }

        private ulong state, increment;
    }

    // UgpMath Definition
    public static class UgpMath
    {
        public const double InversePi = 0.31830988618379067154;
        public const double TwoPi = 6.28318530717958647693;
        public const double HalfPi = 1.57079632679489661923;

        public static bool IsZero(Vector3<double> v)
        {
            return v.x == 0 && v.y == 0 && v.z == 0;
        }

        public static bool AllFinite(Vector3<double> v)
        {
            return double.IsFinite(v.x) && double.IsFinite(v.y) && double.IsFinite(v.z);
        }

        public static double Square(double x) { return x * x; }
        public static double Saturate(double x) { return std.min(std.max(x, 0.0), 1.0); }
        public static double Lerp(double a, double b, double t) { return a + t * (b - a); }
        public static double SafeSqrt(double x) { return std.sqrt(std.max(x, 0.0)); }
        public static double Luminance(Vector3<double> rgb) { return 0.212671 * rgb.x + 0.715160 * rgb.y + 0.072169 * rgb.z; }

        // power_heur<1> of the released code: f / (f + g)
        public static double BalanceHeuristic(double f, double g)
        {
            double sum = f + g;
            return sum > 0.0 ? f / sum : 0.0;
        }

        public static double PowerHeuristic(double f, double g)
        {
            if (double.IsPositiveInfinity(f))
            {
                return 1.0;
            }
            double ff = f * f;
            double sum = ff + g * g;
            return sum > 0.0 ? ff / sum : 0.0;
        }

        // The branchless basis of Duff et al.
        public static void OrthonormalBasis(Vector3<double> n, out Vector3<double> x, out Vector3<double> y)
        {
            double sign = n.z >= 0 ? 1.0 : -1.0;
            double a = -1.0 / (sign + n.z);
            double b = n.x * n.y * a;
            x = new Vector3<double>(1.0 + sign * n.x * n.x * a, sign * b, -sign * n.x);
            y = new Vector3<double>(b, sign + n.y * n.y * a, -n.y);
        }

        public static Vector3<double> Reflect(Vector3<double> w, Vector3<double> n)
        {
            return 2.0 * Dot(n, w) * n - w;
        }

        // eta = eta_i / eta_t; w and n on the same side
        public static bool Refract(Vector3<double> wi, Vector3<double> n, double eta, out Vector3<double> wt)
        {
            double cosine = Dot(n, wi);
            double k = 1.0 - eta * eta * (1.0 - cosine * cosine);
            if (k < 0.0)
            {
                wt = new Vector3<double>(0, 0, 0);
                return false;
            }
            wt = -eta * wi + (eta * cosine - std.sqrt(k)) * n;
            return true;
        }

        // eta = eta_i / eta_t
        public static double FresnelDielectric(double cosineI, double eta)
        {
            double sineTSquared = eta * eta * (1.0 - cosineI * cosineI);
            if (sineTSquared > 1.0)
            {
                return 1.0;
            }
            double cosineT = std.sqrt(std.max(1.0 - sineTSquared, 0.0));
            double rs = (eta * cosineT - cosineI) / (eta * cosineT + cosineI);
            double rp = (eta * cosineI - cosineT) / (eta * cosineI + cosineT);
            return 0.5 * (rs * rs + rp * rp);
        }

        public static double FresnelSchlick(double cosineI)
        {
            double schlick = Saturate(1.0 - cosineI);
            double schlickSquared = schlick * schlick;
            return schlickSquared * schlickSquared * schlick;
        }

        public static double HenyeyGreenstein(double cosine, double g)
        {
            double denominator = 1.0 + g * g - 2.0 * g * cosine;
            return ((1.0 - g * g) / std.pow(std.max(denominator, 0.0), 1.5)) * (InversePi * 0.25);
        }

        public static Vector3<double> SampleHenyeyGreenstein(Vector3<double> d, double g, double u, double v, out double pdf)
        {
            double cosine;
            if (std.abs(g) < 1e-3)
            {
                cosine = 1.0 - 2.0 * u;
                pdf = InversePi * 0.25;
            }
            else
            {
                double k = (1.0 - g * g) / (1.0 - g + 2.0 * g * u);
                cosine = (1.0 + g * g - k * k) / (2.0 * g);
                pdf = HenyeyGreenstein(cosine, g);
            }
            double sine = SafeSqrt(1.0 - cosine * cosine);
            double phi = TwoPi * v;
            Vector3<double> t, b;
            OrthonormalBasis(d, out t, out b);
            return t * (sine * std.cos(phi)) + b * (sine * std.sin(phi)) + d * cosine;
        }

        public static void SampleDisk(double u0, double u1, out double x, out double y)
        {
            double a = 2.0 * u0 - 1.0, b = 2.0 * u1 - 1.0;
            if (a == 0.0 && b == 0.0)
            {
                x = 0;
                y = 0;
                return;
            }
            double r, phi;
            if (a * a > b * b)
            {
                r = a;
                phi = 0.25 * Math.PI * (b / a);
            }
            else
            {
                r = b;
                phi = HalfPi - 0.25 * Math.PI * (a / b);
            }
            x = r * std.cos(phi);
            y = r * std.sin(phi);
        }

        public static Vector3<double> SampleCosineHemisphere(double u0, double u1)
        {
            double x, y;
            SampleDisk(u0, u1, out x, out y);
            return new Vector3<double>(x, y, std.sqrt(std.max(0.0, 1.0 - x * x - y * y)));
        }

        // The direction around n of the released code's sample_cosine_hemisphere(u, n): the normal of a flake whose projection onto the
        // hemisphere of n is cosine distributed, as a direction of the sphere (the point on the unit sphere of n + a unit vector)
        public static Vector3<double> SampleCosineAround(double u0, double u1, Vector3<double> n)
        {
            double a = 1.0 - 2.0 * u0;
            double b = SafeSqrt(1.0 - a * a);
            a *= 0.999;
            b *= 0.999;
            double phi = TwoPi * u1;
            return Normalize(new Vector3<double>(n.x + b * std.cos(phi), n.y + b * std.sin(phi), n.z + a));
        }

        public static Vector3<double> SampleUniformSphere(double u0, double u1)
        {
            double z = 1.0 - 2.0 * u1;
            double r = SafeSqrt(1.0 - z * z);
            double phi = TwoPi * u0;
            return new Vector3<double>(r * std.cos(phi), r * std.sin(phi), z);
        }

        // The index chosen among weights; `remapped` is the random number scaled to the chosen weight
        public static int SampleSmallDistribution(double[] weights, double u, out double remapped)
        {
            double sum = 0;
            int lastPositive = 0;
            for (int i = 0; i < weights.Length; ++i)
            {
                sum += weights[i];
                if (weights[i] > 0)
                {
                    lastPositive = i;
                }
            }
            double inverseSum = 1.0 / sum;
            double cdf = 0;
            remapped = 0;
            for (int i = 0; i < weights.Length; ++i)
            {
                double next = cdf + weights[i] * inverseSum;
                if (u < next)
                {
                    remapped = (u - cdf) / (next - cdf);
                    return i;
                }
                cdf = next;
            }
            return lastPositive;
        }

        public static double Erf(double x)
        {
            return BeckmannNormalDistribution.Erf(x);
        }

        public static double ErfInverse(double y)
        {
            return BeckmannNormalDistribution.ErfInverse(y);
        }

        // log of the gamma function (Lanczos, g = 7)
        public static double LogGamma(double x)
        {
            double[] c =
            {
                0.99999999999980993, 676.5203681218851, -1259.1392167224028, 771.32342877765313, -176.61502916214059,
                12.507343278686905, -0.13857109526572012, 9.9843695780195716e-6, 1.5056327351493116e-7
            };
            if (x < 0.5)
            {
                return std.log(Math.PI / std.abs(std.sin(Math.PI * x))) - LogGamma(1.0 - x);
            }
            x -= 1.0;
            double a = c[0];
            double t = x + 7.5;
            for (int i = 1; i < 9; ++i)
            {
                a += c[i] / (x + i);
            }
            return 0.5 * std.log(2.0 * Math.PI) + (x + 0.5) * std.log(t) - t + std.log(a);
        }

        public static double Beta(double a, double b)
        {
            return std.exp(LogGamma(a) + LogGamma(b) - LogGamma(a + b));
        }

        // The eigen decomposition of a symmetric 3x3 matrix by Jacobi rotations: eigenvalues ascending, eigenvectors as columns
        public static void SymmetricEigen(UgpMatrix a, out Vector3<double> values, out UgpMatrix vectors)
        {
            double[,] m = new double[3, 3];
            double[,] v = new double[3, 3];
            for (int i = 0; i < 3; ++i)
            {
                for (int j = 0; j < 3; ++j)
                {
                    m[i, j] = a[i, j];
                    v[i, j] = i == j ? 1.0 : 0.0;
                }
            }
            for (int sweep = 0; sweep < 32; ++sweep)
            {
                double off = std.abs(m[0, 1]) + std.abs(m[0, 2]) + std.abs(m[1, 2]);
                if (off < 1e-300)
                {
                    break;
                }
                for (int p = 0; p < 2; ++p)
                {
                    for (int q = p + 1; q < 3; ++q)
                    {
                        if (std.abs(m[p, q]) < 1e-300)
                        {
                            continue;
                        }
                        double theta = (m[q, q] - m[p, p]) / (2.0 * m[p, q]);
                        double t = Math.Sign(theta == 0 ? 1.0 : theta) / (std.abs(theta) + std.sqrt(theta * theta + 1.0));
                        double c = 1.0 / std.sqrt(t * t + 1.0), s = t * c;
                        for (int k = 0; k < 3; ++k)
                        {
                            double mkp = m[k, p], mkq = m[k, q];
                            m[k, p] = c * mkp - s * mkq;
                            m[k, q] = s * mkp + c * mkq;
                        }
                        for (int k = 0; k < 3; ++k)
                        {
                            double mpk = m[p, k], mqk = m[q, k];
                            m[p, k] = c * mpk - s * mqk;
                            m[q, k] = s * mpk + c * mqk;
                        }
                        for (int k = 0; k < 3; ++k)
                        {
                            double vkp = v[k, p], vkq = v[k, q];
                            v[k, p] = c * vkp - s * vkq;
                            v[k, q] = s * vkp + c * vkq;
                        }
                    }
                }
            }
            int[] order = { 0, 1, 2 };
            Array.Sort(order, (i, j) => m[i, i].CompareTo(m[j, j]));
            values = new Vector3<double>(m[order[0], order[0]], m[order[1], order[1]], m[order[2], order[2]]);
            vectors = UgpMatrix.FromColumns(new Vector3<double>(v[0, order[0]], v[1, order[0]], v[2, order[0]]),
                                            new Vector3<double>(v[0, order[1]], v[1, order[1]], v[2, order[1]]),
                                            new Vector3<double>(v[0, order[2]], v[1, order[2]], v[2, order[2]]));
        }
    }
}
