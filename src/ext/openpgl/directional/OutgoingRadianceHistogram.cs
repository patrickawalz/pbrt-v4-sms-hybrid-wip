// Port of Intel Open Path Guiding Library (Open PGL), openpgl/directional/OutgoingRadianceHistogram.h (OPENPGL_RADIANCE_CACHES)
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Runtime.CompilerServices;
using static openpgl.Common;

namespace openpgl
{
    [InlineArray(OutgoingRadianceHistogram.OPENPGL_HISTOGRAM_SIZE)]
    public struct HistogramVectors
    {
        Vector3 e0;
    }

    [InlineArray(OutgoingRadianceHistogram.OPENPGL_HISTOGRAM_SIZE)]
    public struct HistogramFloats
    {
        float e0;
    }

    // (a value, as in the C++: a region is copied with its histogram)
    public struct OutgoingRadianceHistogram
    {
        public const int OPENPGL_HISTOGRAM_RESOLUTION = 8;
        public const int OPENPGL_HISTOGRAM_SIZE = OPENPGL_HISTOGRAM_RESOLUTION * OPENPGL_HISTOGRAM_RESOLUTION;

        HistogramVectors data;
        HistogramFloats numSamples;

        public Vector3 getOugoingRadiance(Vector3 dir)
        {
            Vector2 p = dirToCanonical(dir);
            const int res = OPENPGL_HISTOGRAM_RESOLUTION;
            int histIdx = Math.Min((int)(p.x * res), res - 1) + Math.Min((int)(p.y * res), res - 1) * res;
            return data[histIdx];
        }

        public void addSample(Vector3 dir, Vector3 sample)
        {
            Vector2 p = dirToCanonical(dir);
            const int res = OPENPGL_HISTOGRAM_RESOLUTION;
            int histIdx = Math.Min((int)(p.x * res), res - 1) + Math.Min((int)(p.y * res), res - 1) * res;
            numSamples[histIdx] += 1.0f;
            data[histIdx] += (sample - data[histIdx]) / numSamples[histIdx];
        }

        public void addZeroValueSample(Vector3 dir)
        {
            Vector2 p = dirToCanonical(dir);
            const int res = OPENPGL_HISTOGRAM_RESOLUTION;
            int histIdx = Math.Min((int)(p.x * res), res - 1) + Math.Min((int)(p.y * res), res - 1) * res;
            numSamples[histIdx] += 1.0f;
            data[histIdx] -= data[histIdx] / numSamples[histIdx];
        }

        public void decay(float alpha)
        {
            for (int i = 0; i < OPENPGL_HISTOGRAM_SIZE; i++)
            {
                numSamples[i] *= alpha;
            }
        }

        Vector2 dirToCanonical(Vector3 d)
        {
            if (!float.IsFinite(d.x) || !float.IsFinite(d.y) || !float.IsFinite(d.z))
            {
                return new Vector2(0, 0);
            }

            float cosTheta = MathF.Min(MathF.Max(d.z, -1.0f), 1.0f);
            float phi = MathF.Atan2(d.y, d.x);
            while (phi < 0)
            {
                phi += 2.0f * M_PI_F;
            }

            return new Vector2((cosTheta + 1.0f) / 2.0f, phi / (2.0f * M_PI_F));
        }

        public void update(ReadOnlySpan<SampleData> samples, ReadOnlySpan<ZeroValueSampleData> zeroValueSamples)
        {
            for (int n = 0; n < samples.Length; n++)
            {
                addSample(samples[n].directionOut, samples[n].radianceOut);
            }

            for (int n = 0; n < zeroValueSamples.Length; n++)
            {
                // (not in Open PGL: a zero-value sample that carries what its segment scattered of its own,
                // PathSegmentDataStorage.m_keep_scattered_contribution_of_zero_value_samples)
                Vector3 kept = zeroValueSamples[n].radianceOut;
                if (kept.x > 0.0f || kept.y > 0.0f || kept.z > 0.0f)
                {
                    addSample(zeroValueSamples[n].directionOut, kept);
                }
                else
                {
                    addZeroValueSample(zeroValueSamples[n].directionOut);
                }
            }
        }

        public void serialize(BinaryWriter stream)
        {
            for (int i = 0; i < OPENPGL_HISTOGRAM_SIZE; i++)
            {
                write(stream, data[i]);
            }
            for (int i = 0; i < OPENPGL_HISTOGRAM_SIZE; i++)
            {
                stream.Write(numSamples[i]);
            }
        }

        public void deserialize(BinaryReader stream)
        {
            for (int i = 0; i < OPENPGL_HISTOGRAM_SIZE; i++)
            {
                data[i] = readVector3(stream);
            }
            for (int i = 0; i < OPENPGL_HISTOGRAM_SIZE; i++)
            {
                numSamples[i] = stream.ReadSingle();
            }
        }
    }
}
