// Port of Intel Open Path Guiding Library (Open PGL), openpgl/directional/ISurfaceSamplingDistribution.h
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

namespace openpgl
{
    public abstract class ISurfaceSamplingDistribution
    {
        // (const void *distribution in the C++)
        public abstract void init(in ParallaxAwareVonMisesFisherMixture distribution, Vector3 samplePosition);

        public abstract void applyCosineProduct(Vector3 normal);

        public abstract bool supportsApplyCosineProduct();

        public abstract Vector3 sample(Vector2 sample);

        public abstract float pdf(Vector3 dir);

        public abstract float samplePdf(Vector2 sample, out Vector3 dir);

        public abstract float pdfLi(Vector3 dir);

        public abstract float volumeScatterProbability(Vector3 dir);

        // (OPENPGL_RADIANCE_CACHES)
        public abstract Vector3 incomingRadiance(Vector3 dir, bool directLightMIS);

        public abstract Vector3 outgoingRadiance(Vector3 dir);

        public abstract Vector3 irradiance(Vector3 normal, bool directLightMIS);

        public abstract bool validate();

        public abstract void clear();

        public abstract string toString();

        public uint getId()
        {
            return m_id;
        }

        public void setId(uint32_t id)
        {
            m_id = id;
        }

        public abstract void setRegion(IRegion region);

        public abstract IRegion getRegion();

        protected uint m_id = 0;
    }
}
