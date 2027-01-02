// Port of Intel Open Path Guiding Library (Open PGL), openpgl/directional/vmm/VMMVolumeSamplingDistribution.h, as the instance
// VMMVolumeSamplingDistribution<ParallaxAwareVonMisesFisherMixture<8, 32, true>, true>
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using static openpgl.Common;

namespace openpgl
{
    public class VMMVolumeSamplingDistribution : IVolumeSamplingDistribution
    {
        public const int MaxNumProductDistributions = VMMSingleLobeHenyeyGreensteinOracle.OPENPGL_VMM_NUM_PHASE_COMP;

        /// the region's Li distribution with applied parallax-compensation
        public ParallaxAwareVonMisesFisherMixture m_liDistribution = ParallaxAwareVonMisesFisherMixture.Create();

        /// product guiding distribution (may be invalid)
        public ParallaxAwareVonMisesFisherMixture[] m_distributions = new ParallaxAwareVonMisesFisherMixture[MaxNumProductDistributions];

        /// distribution sampling weights, sum up to 1.0f
        public float[] m_weights = new float[MaxNumProductDistributions];

        /// when 0 use the non-product distribution instead
        public uint m_numDistributions = 0;

        /// guiding cosine/BSDF product integral (= irradiance/flux, for cosine)
        public float m_productIntegral = 0.0f;

        public IRegion m_region = null;

        public override void init(in ParallaxAwareVonMisesFisherMixture distribution, Vector3 samplePosition)
        {
            m_liDistribution = distribution;

            // prespare sampling distribution
            Vector3 pivotPosition = this.m_liDistribution._pivotPosition;
            this.m_liDistribution.performRelativeParallaxShift(pivotPosition - samplePosition);

            this.m_distributions[0] = m_liDistribution;
            this.m_weights[0] = 1.0f;
            this.m_numDistributions = 1;
            this.m_productIntegral = 1.0f;
        }

        public override void applySingleLobeHenyeyGreensteinProduct(Vector3 dir, float meanCosine)
        {
            float sumWeights = 0.0f;
            VMMPhaseFunctionRepresentation pfRep = VMMSingleLobeHenyeyGreensteinOracle.getPhaseFunctionRepresentation(meanCosine);
            for (int i = 0; i < pfRep.K; i++)
            {
                this.m_distributions[i] = m_liDistribution;
                Vector3 outDir = meanCosine * pfRep.meanCosines[i] > 0.0f ? dir : -dir;
                this.m_weights[i] = this.m_distributions[i].product(pfRep.weights[i], outDir, pfRep.kappas[i], pfRep.normalizations[i]);
                sumWeights += this.m_weights[i];
            }

            for (int i = 0; i < pfRep.K; i++)
            {
                this.m_weights[i] /= sumWeights;
            }
            this.m_numDistributions = (uint)pfRep.K;
            this.m_productIntegral = sumWeights;
        }

        public override bool supportsApplySingleLobeHenyeyGreensteinProduct()
        {
            return true;
        }

        public override Vector3 sample(Vector2 sample)
        {
            OPENPGL_ASSERT(m_numDistributions > 0);

            float weight = 0.0f;

            uint i = 0;
            for (; i < m_numDistributions - 1; ++i)
            {
                float nextWeight = weight + m_weights[i];
                if (nextWeight > sample.x)
                {
                    break;
                }
                weight = nextWeight;
            }

            Vector3 dir = m_distributions[i].sample(new Vector2((sample.x - weight) / m_weights[i], sample.y));
            return new Vector3(dir[0], dir[1], dir[2]);
        }

        public override float pdf(Vector3 dir)
        {
            OPENPGL_ASSERT(m_numDistributions > 0);

            float pdf = 0.0f;
            for (uint32_t i = 0; i < m_numDistributions; ++i)
            {
                pdf += m_weights[i] * m_distributions[i].pdf(dir);
            }
            return pdf;
        }

        public override float samplePdf(Vector2 sample, out Vector3 dir)
        {
            dir = this.sample(sample);
            return pdf(dir);
        }

        public override float pdfLi(Vector3 dir)
        {
            return m_liDistribution.pdf(dir);
        }

        public override Vector3 incomingRadiance(Vector3 dir, bool directLightMIS)
        {
            return m_liDistribution.incomingRadiance(dir, directLightMIS);
        }

        public override Vector3 outgoingRadiance(Vector3 dir)
        {
            return ((Region)getRegion()).getOutgoingRadiance(dir);
        }

        public override Vector3 inScatteredRadiance(Vector3 dir, float meanCosine, bool directLightMIS)
        {
            VMMPhaseFunctionRepresentation pfRep = VMMSingleLobeHenyeyGreensteinOracle.getPhaseFunctionRepresentation(meanCosine);

            Vector3 inscatteredRad = new Vector3(0.0f);
            for (int i = 0; i < pfRep.K; i++)
            {
                Vector3 outDir = meanCosine * pfRep.meanCosines[i] > 0.0f ? dir : -dir;
                inscatteredRad += pfRep.weights[i] * m_liDistribution.inscatteredRadiance(outDir, pfRep.meanCosines[i], directLightMIS);
            }
            return inscatteredRad;
        }

        public override Vector3 fluence(bool directLightMIS)
        {
            return m_liDistribution.fluence(directLightMIS);
        }

        public override float volumeScatterProbability(Vector3 dir)
        {
            return m_liDistribution.volumeScatterProbability(dir);
        }

        public override bool validate()
        {
            return m_numDistributions > 0;
        }

        public override void clear()
        {
            m_numDistributions = 0;
        }

        public override string toString()
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            string oss = "GuidingData [\n";
            for (uint32_t i = 0; i < m_numDistributions; ++i)
            {
                oss += "[" + i + "]: " + m_distributions[i].toString() + '\n' + "weight: " + m_weights[i].ToString(c) + '\n';
            }
            oss += "product: " + m_productIntegral.ToString(c) + '\n' + ']';
            return oss;
        }

        public override IRegion getRegion()
        {
            return m_region;
        }

        public override void setRegion(IRegion region)
        {
            m_region = region;
        }
    }
}
