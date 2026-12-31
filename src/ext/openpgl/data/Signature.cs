// Port of data/Signature.h of the authors' implementation of "Illumination-Aware Spatial Subdivision for Path Guiding" (Zheng, Peters,
// Herholz, Manzi and Eisemann, EGSR 2026; github.com/JamesZFS/PBRT-v4-spatial-subdiv, a fork of Open PGL 0.7.1): the signature of a
// lookahead cell, its mean radiance (fluence) and mean direction, and the tests that decide whether two signatures differ.
// Not ported: the members that the builder does not call (getKappa, the confidence cone, getAngularDistance, the series of
// getAngularSplitConfidence, the conversion to PGLDirectionalSignature) and the reprojection of the directions (Settings.reproject,
// off in the authors' scenes): the signature takes the directions of the samples as they are.
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System;

namespace openpgl
{
    public enum PGL_SPATIAL_ANGULAR_THS
    {
        PGL_SPATIAL_ANGULAR_1_DEG = 0,
        PGL_SPATIAL_ANGULAR_2_DEG,
        PGL_SPATIAL_ANGULAR_3_DEG,
        PGL_SPATIAL_ANGULAR_10_DEG,
    }

    [Flags]
    public enum PGL_SPATIAL_SPLIT_KIND
    {
        PGL_SPATIAL_SPLIT_NONE = 0,
        PGL_SPATIAL_SPLIT_SAMPLE_COUNT = 0b001,
        PGL_SPATIAL_SPLIT_FLUENCE = 0b010,
        PGL_SPATIAL_SPLIT_ANGULAR = 0b100,
    }

    // Directional signature
    public partial struct Signature
    {
        public float totalWeight;
        public float totalWeight2;
        public float numSamples;
        // Directional statistics
        public float dirSumX, dirSumY, dirSumZ;

        // CDF of standard normal distribution
        public static float Phi(float x)
        {
            return 0.5f * ((float)pbrt.pbrt.Erf(x / MathF.Sqrt(2)) + 1);
        }

        // y in (0, 1)
        public static float PhiInv(float y)
        {
            float lo = -1e5f, hi = +1e5f;
            while (hi - lo > 1e-3f)
            {
                float mi = (lo + hi) / 2.0f;
                if (Phi(mi) <= y)
                {
                    lo = mi;
                }
                else
                {
                    hi = mi;
                }
            }
            return lo;
        }

        public void clear()
        {
            dirSumX = 0;
            dirSumY = 0;
            dirSumZ = 0;
            totalWeight = 0;
            totalWeight2 = 0;
            numSamples = 0;
        }

        public void decay(float decayFactor)
        {
            dirSumX *= decayFactor;
            dirSumY *= decayFactor;
            dirSumZ *= decayFactor;
            totalWeight *= decayFactor;
            totalWeight2 *= decayFactor;
            numSamples *= decayFactor;
        }

        public void addSamples(SampleData[] samples, ulong begin, ulong end)
        {
            for (ulong i = begin; i < end; ++i)
            {
                Vector3 dir = samples[i].direction;
                float w = samples[i].weight;
                dirSumX += w * dir.x;
                dirSumY += w * dir.y;
                dirSumZ += w * dir.z;
                totalWeight += w;
                totalWeight2 += w * w;
            }
            numSamples += end - begin;
        }

        public void addZeroSamples(ulong numZeroSamples)
        {
            numSamples += (float)numZeroSamples;
        }

        public float getFluence()
        {
            return totalWeight / numSamples;
        }

        public float getFluenceVar()
        {
            float mu = totalWeight / numSamples;
            float var = totalWeight2 / numSamples - mu * mu;
            return var / numSamples;
        }

        // [0, +inf]
        public static float getFluenceSplitConfidence(in Signature A, in Signature B, float T)
        {
            // D is A - B
            float D_numSamples = A.numSamples - B.numSamples;
            float D_mean = (A.totalWeight - B.totalWeight) / D_numSamples;
            float D_s2 = ((A.totalWeight2 - B.totalWeight2) / D_numSamples - D_mean * D_mean) / D_numSamples;
            float B_mean = B.totalWeight / B.numSamples;
            float B_s2 = (B.totalWeight2 / B.numSamples - B_mean * B_mean) / B.numSamples;
            float wB_n = +(1 - T) * B.numSamples - A.numSamples, wD_n = +(1 - T) * D_numSamples;
            float wB_p = -(1 + T) * B.numSamples + A.numSamples, wD_p = -(1 + T) * D_numSamples;
            float criterion_n = (wB_n * B_mean + wD_n * D_mean) / MathF.Sqrt(wB_n * wB_n * B_s2 + wD_n * wD_n * D_s2);
            float criterion_p = (wB_p * B_mean + wD_p * D_mean) / MathF.Sqrt(wB_p * wB_p * B_s2 + wD_p * wD_p * D_s2);
            // (std::max(a, b) is a where the comparison with a NaN fails)
            return criterion_n < criterion_p ? criterion_p : criterion_n;
        }

        // Normalized mean direction
        public Vector3 getMeanDir()
        {
            float norm = MathF.Sqrt(dirSumX * dirSumX + dirSumY * dirSumY + dirSumZ * dirSumZ);
            return norm == 0 ? new Vector3(0, 0, 0) : new Vector3(dirSumX / norm, dirSumY / norm, dirSumZ / norm);
        }

        public float get_R_bar2()
        {
            if (totalWeight == 0)
            {
                return 0;
            }
            float x = dirSumX / totalWeight, y = dirSumY / totalWeight, z = dirSumZ / totalWeight;
            return x * x + y * y + z * z;
        }

        /// Returns a numerical approximation of the non-negative solution to x*coth(x)=y.
        /// The maximal relative error in x is 1.46e-4.
        public static float invert_x_coth_x(float y)
        {
            float num = ((y + 1.69934861f) * y + 5.38753272f) * y + 9.85021305f;
            num = num * y - num;
            float den = (y + 0.67453491f) * y + 4.31180006f;
            return MathF.Sqrt(num / den);
        }

        // approximate 1 / sigma^2 without using Comoment
        public float getKappaEff()
        {
            float R2 = get_R_bar2();
            float k_coth_k = R2 * (3 - R2) / MathF.Max(1.0f - R2, 1e-6f) * (totalWeight * totalWeight) / totalWeight2 + 1;
            return invert_x_coth_x(k_coth_k);
        }

        // Stores the precomputed (1/sqrt(kappa), max cos(theta)) pairs
        public const int LUTSIZE = 256;

        /// Make angular split decision by querying the LookUp Table that stores the pairs of (1/sqrt(kappa), max cos(theta)).
        /// Specifically, for an input effective kappa, we take the inverse, find the nearest pair in the LUT.
        /// Then, we compare the cosine of the two signature angles against that from the LUT.
        /// Smaller or equal => split. Else => no split.
        /// Interpolation is applied whenever possible
        static bool _getAngularSplitDecision(float[] lutStd, float[] lutCos, float k, float z)
        {
            float std = 1.0f / MathF.Sqrt(k);
            // Find i such that lut[i].first <= std < lut[i+1].first
            float position = (std - lutStd[0]) / (lutStd[LUTSIZE - 1] - lutStd[0]) * LUTSIZE;
            // (a NaN is no index; the C++ reads lut[i + 1] one past the table for i = LUTSIZE - 1: no split there)
            if (!(position >= 0) || !(position < LUTSIZE - 1))
            {
                // std < 0 or lut[-1].first <= std, meaning K is too small, we don't split
                return false;
            }
            int i = (int)position;
            float std0 = lutStd[i], z0 = lutCos[i];
            float std1 = lutStd[i + 1], z1 = lutCos[i + 1];
            float z_interp = z0 + (z1 - z0) * (std - std0) / (std1 - std0);
            return z <= z_interp;
        }

        public static bool getAngularSplitDecision(in Signature A, in Signature B, PGL_SPATIAL_ANGULAR_THS deltaTheta)
        {
            // Assuming alpha set to 1e-4
            Signature a = A, b = B;
            Vector3 muA = a.getMeanDir(), muB = b.getMeanDir();
            float z = muA.x * muB.x + muA.y * muB.y + muA.z * muB.z;
            z = Math.Clamp(z, -1.0f, 1.0f);
            float kappaA = a.getKappaEff();
            float kappaB = b.getKappaEff();
            float kappa = kappaA * kappaB / (kappaA + kappaB);  // effective kappa
            switch (deltaTheta)
            {
                case PGL_SPATIAL_ANGULAR_THS.PGL_SPATIAL_ANGULAR_1_DEG:
                    return _getAngularSplitDecision(AngularLUT1DegStd, AngularLUT1DegCos, kappa, z);
                case PGL_SPATIAL_ANGULAR_THS.PGL_SPATIAL_ANGULAR_2_DEG:
                    return _getAngularSplitDecision(AngularLUT2DegStd, AngularLUT2DegCos, kappa, z);
                case PGL_SPATIAL_ANGULAR_THS.PGL_SPATIAL_ANGULAR_3_DEG:
                    return _getAngularSplitDecision(AngularLUT3DegStd, AngularLUT3DegCos, kappa, z);
                default:
                    return _getAngularSplitDecision(AngularLUT10DegStd, AngularLUT10DegCos, kappa, z);
            }
        }
    }

    // (spatial/Region.h of the fork) What a guiding cell and a lookahead cell keep for the subdivision: the signature, and either the
    // statistics of the positions of its samples (before a candidate split) or the candidate split (the C++ keeps the two in a union)
    public struct SubdivisionData
    {
        public Signature signature;
        public SampleStatistics sampleStatistics;
        public float pivot;
        public byte dim;
        // index into the candidate region storage
        public uint lChildIdx;
        public bool split;
        // flag to indicate if this split has seen the latest samples
        public bool updated;

        public static SubdivisionData Create()
        {
            SubdivisionData data = new SubdivisionData();
            data.sampleStatistics = SampleStatistics.Create();
            return data;
        }

        public bool hasSplit()
        {
            return split;
        }

        public void setSplit(byte dim, float pivot)
        {
            this.dim = dim;
            this.pivot = pivot;
            split = true;
        }
    }

    public class CandidateRegionStorage
    {
        public ConcurrentVector<SubdivisionData> m_data = new ConcurrentVector<SubdivisionData>();

        public ulong size()
        {
            return m_data.size();
        }

        public ref SubdivisionData this[ulong idx]
        {
            get { return ref m_data[idx]; }
        }

        public ulong add_pair()
        {
            ulong first = m_data.grow_by(2);
            m_data[first] = SubdivisionData.Create();
            m_data[first + 1] = SubdivisionData.Create();
            return first;
        }
    }
}
