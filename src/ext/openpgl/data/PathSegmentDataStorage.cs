// Port of Intel Open Path Guiding Library (Open PGL), openpgl/data/PathSegmentDataStorage.h
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System;
using static openpgl.Common;
using static openpgl.PathSegmentDataFunctions;
using static openpgl.SampleDataFunctions;

namespace openpgl
{
    public class PathSegmentDataStorage
    {
        float m_max_distance = 1e6f;

        PathSegmentData[] m_segmentStorage = null;
        int m_seg_idx = -1;
        int m_max_seg_size = 0;

        SampleData[] m_sampleStorage = null;
        int m_sample_idx = -1;
        int m_max_sample_size = 0;

        // (OPENPGL_RADIANCE_CACHES)
        bool m_track_zero_value_samples = true;
        // (not in Open PGL) The C++ makes a zero-value sample of a segment whose incoming radiance is zero, and with it counts the radiance
        // that leaves the segment as zero for the outgoing radiance histogram, although the segment may have scattered light of its own
        // ("scatteredContribution": its next event estimation). The histogram then reads far too low wherever most of the light of a point is
        // its direct light. With this set, the zero-value sample carries that radiance to the histogram; the directional fit sees the sample
        // as before. Off, the storage does what the C++ does.
        public bool m_keep_scattered_contribution_of_zero_value_samples = false;
        ZeroValueSampleData[] m_zeroValueSampleStorage = null;
        int m_zero_value_sample_idx = -1;
        int m_max_zero_value_sample_size = 0;

        public void reserve(ulong size)
        {
            if ((uint)m_max_sample_size == size)
            {
                return;
            }

            m_segmentStorage = new PathSegmentData[size];
            m_seg_idx = -1;
            m_max_seg_size = (int)size;

            m_sampleStorage = new SampleData[size];
            m_sample_idx = -1;
            m_max_sample_size = (int)size;

            m_zeroValueSampleStorage = new ZeroValueSampleData[size];
            m_zero_value_sample_idx = -1;
            m_max_zero_value_sample_size = (int)size;
        }

        public ulong size()
        {
            return (ulong)(m_seg_idx + 1);
        }

        public void clear()
        {
            m_seg_idx = -1;
            m_sample_idx = -1;
            m_zero_value_sample_idx = -1;
        }

        // The index of the next segment, set to its defaults (the C++ returns the pointer to it), or -1 when the storage is full (nullptr).
        // segment(idx) gives the reference to it.
        public int next()
        {
            if (m_seg_idx + 1 < m_max_seg_size)
            {
                m_seg_idx++;
                m_segmentStorage[m_seg_idx] = PathSegmentData.Create();
                return m_seg_idx;
            }
            else
            {
                return -1;
            }
        }

        public ref PathSegmentData segment(int idx)
        {
            return ref m_segmentStorage[idx];
        }

        public void addSegment(in PathSegmentData segment)
        {
            if (m_seg_idx + 1 < m_max_seg_size)
            {
                m_seg_idx++;
                m_segmentStorage[m_seg_idx] = segment;
            }
        }

        public void push_back(in PathSegmentData psData)
        {
            if (m_seg_idx + 1 < m_max_seg_size)
            {
                m_seg_idx++;
                m_segmentStorage[m_seg_idx] = psData;
            }
        }

        public float getMaxDistance()
        {
            return m_max_distance;
        }

        public int getNumSegments()
        {
            return m_seg_idx + 1;
        }

        public void setMaxDistance(float maxDistance)
        {
            m_max_distance = maxDistance;
        }

        public ulong prepareSamples(bool useNEEMiWeights = false, bool guideDirectLight = false, bool rrAffectsDirectContribution = true)
        {
            // clamping thresholds to avoid generating extremly strong fireflies that
            // could mess-up the fitting of the distributions
            const float minPDF = 0.01f;
            Vector3 maxThroughput = new Vector3(10.0f);

            int numSegments = m_seg_idx + 1;
            float lastDistance = 0.0f;
            // go revese from the start vertex of the last path segment (the end vertex of 2nd last segment)
            // towards the vertex of the first path segment
            for (int i = numSegments - 2; i >= 0; --i)
            {
                ref PathSegmentData currentPathSegment = ref m_segmentStorage[i];
                float currentDistance = length(m_segmentStorage[i + 1].position - currentPathSegment.position);
                // calcualte the distance to the source
                float distance = MathF.Min(currentDistance + lastDistance, 2.0f * m_max_distance);

                ////// Calculating/updating the distance to the source of the incident radiance for the next vertex
                // if the current vertex is not a delta intercation or rough we reset the previous distacne
                // TODO: double check the roughness threshold at some point
                if (!currentPathSegment.isDelta && currentPathSegment.roughness >= 0.3f)
                {
                    lastDistance = 0.0f;
                }
                // else if the curent vetex is a dirac/delta interaction update the previous distance
                else
                {
                    lastDistance = distance;
                    if (currentPathSegment.eta != 1.0f)
                    {
                        float cosThetaI = dot(currentPathSegment.normal, currentPathSegment.directionOut);
                        float cosThetaO = dot(currentPathSegment.normal, currentPathSegment.directionIn);
                        lastDistance *= MathF.Abs(cosThetaI / (cosThetaO * currentPathSegment.eta));
                    }
                }

                // we only collect samples on non delta surfaces and which are generated
                // using a non-direct (delta) sampling method
                if (!currentPathSegment.isDelta && currentPathSegment.roughness > 0.01f)
                {
                    // prepare the current pos, direction, distance, pdf at the current
                    // path vertex
                    Vector3 pos = currentPathSegment.position;
                    // using the direction directly is numerically more stable than recalcuating
                    // it using position of the next segment when the distance is small.
                    Vector3 dir = currentPathSegment.directionIn;
                    // (OPENPGL_RADIANCE_CACHES)
                    Vector3 dirOut = currentPathSegment.directionOut;
                    Vector3 scatteringWeight = currentPathSegment.scatteringWeight;
                    Vector3 scatteredContribution = currentPathSegment.scatteredContribution;
                    float pdf = MathF.Max(minPDF, currentPathSegment.pdfDirectionIn);
                    uint flags = 0;
                    bool insideVolume = currentPathSegment.volumeScatter;
                    if (insideVolume)
                    {
                        flags |= (uint)SampleData_Flags.EInsideVolume;
                    }
                    if (m_segmentStorage[i + 1].volumeScatter)
                    {
                        flags |= (uint)SampleData_Flags.ENextEventVolume;
                    }
                    bool directLightSample = false;
                    // evalaute the incident radiance the incident
                    Vector3 throughput = new Vector3(1.0f);
                    Vector3 contribution = new Vector3(0.0f);
                    float misWeight = 1.0f;
                    float previousRRSurvivalProb = 1.0f;
                    for (int j = i + 1; j < numSegments; ++j)
                    {
                        ref PathSegmentData nextPathSegment = ref m_segmentStorage[j];
                        throughput = throughput * m_segmentStorage[j - 1].transmittanceWeight;
                        OPENPGL_ASSERT(isvalid(throughput));
                        OPENPGL_ASSERT(throughput[0] >= 0.0f && throughput[1] >= 0.0f && throughput[2] >= 0.0f);
                        Vector3 clampedThroughput = min(throughput, maxThroughput);
                        contribution += clampedThroughput * nextPathSegment.scatteredContribution;
                        OPENPGL_ASSERT(isvalid(contribution));
                        OPENPGL_ASSERT(contribution[0] >= 0.0f && contribution[1] >= 0.0f && contribution[2] >= 0.0f);
                        Vector3 directContribution = nextPathSegment.directContribution;
                        // Todo: need explanation
                        if (!rrAffectsDirectContribution)
                        {
                            directContribution = directContribution * previousRRSurvivalProb;
                        }
                        if (directContribution[0] > 0.0f || directContribution[1] > 0.0f || directContribution[2] > 0.0f)
                        {
                            if (j == i + 1)
                            {
                                if (contribution[0] > 0.0f || contribution[1] > 0.0f || contribution[2] > 0.0f)
                                {
                                }
                                else
                                {
                                    directLightSample = true;
                                }

                                if (guideDirectLight)
                                {
                                    if (!useNEEMiWeights)
                                    {
                                        contribution += clampedThroughput * directContribution;
                                        OPENPGL_ASSERT(isvalid(contribution));
                                        OPENPGL_ASSERT(contribution[0] >= 0.0f && contribution[1] >= 0.0f && contribution[2] >= 0.0f);
                                    }
                                    else
                                    {
                                        contribution += clampedThroughput * nextPathSegment.miWeight * directContribution;
                                        misWeight = nextPathSegment.miWeight;
                                        OPENPGL_ASSERT(isvalid(contribution));
                                        OPENPGL_ASSERT(contribution[0] >= 0.0f && contribution[1] >= 0.0f && contribution[2] >= 0.0f);
                                    }
                                }
                            }
                            else
                            {
                                contribution += clampedThroughput * nextPathSegment.miWeight * directContribution;
                                OPENPGL_ASSERT(isvalid(contribution));
                                OPENPGL_ASSERT(contribution[0] >= 0.0f && contribution[1] >= 0.0f && contribution[2] >= 0.0f);
                            }
                        }
                        throughput = throughput * nextPathSegment.scatteringWeight;
                        if (nextPathSegment.russianRouletteSurvivalProbability > 0.0f)
                        {
                            throughput = throughput / nextPathSegment.russianRouletteSurvivalProbability;
                        }
                        else
                        {
                            throughput = new Vector3(0.0f);
                        }
                        previousRRSurvivalProb = nextPathSegment.russianRouletteSurvivalProbability;
                        OPENPGL_ASSERT(isvalid(throughput));
                        OPENPGL_ASSERT(throughput[0] >= 0.0f && throughput[1] >= 0.0f && throughput[2] >= 0.0f);
                    }

                    if (directLightSample)
                    {
                        flags |= (uint)SampleData_Flags.EDirectLight;
                    }
                    OPENPGL_ASSERT(isvalid(contribution));
                    OPENPGL_ASSERT(contribution[0] >= 0.0f && contribution[1] >= 0.0f && contribution[2] >= 0.0f);
                    if (contribution[0] > 0.0f || contribution[1] > 0.0f || contribution[2] > 0.0f)
                    {
                        OPENPGL_ASSERT(isvalid(distance));
                        if (distance > 0)
                        {
                            float weight = OPENPGL_SPECTRUM_TO_FLOAT(contribution) / pdf;
                            OPENPGL_ASSERT(isvalid(weight));
                            OPENPGL_ASSERT(weight >= 0.0f);

                            SampleData dsd = new SampleData();
                            dsd.position = pos;
                            dsd.direction = dir;
                            dsd.weight = weight;
                            dsd.pdf = pdf;
                            dsd.distance = distance;
                            dsd.flags = flags;
                            dsd.directionOut = dirOut;
                            Vector3 colorOut = new Vector3(scatteredContribution.x + scatteringWeight.x * contribution[0],
                                                           scatteredContribution.y + scatteringWeight.y * contribution[1],
                                                           scatteredContribution.z + scatteringWeight.z * contribution[2]);
                            dsd.radianceOut = colorOut;
                            dsd.radianceIn = contribution;
                            dsd.radianceInMISWeight = misWeight;
                            // (the C++ tests "m_sample_idx + 1 <= m_max_sample_size", which lets it write one element past the end of the array)
                            if (m_sample_idx + 1 < m_max_sample_size)
                            {
                                m_sample_idx++;
                                m_sampleStorage[m_sample_idx] = dsd;
                            }
                        }
                    }
                    else if (m_track_zero_value_samples)
                    {
                        ZeroValueSampleData isd = new ZeroValueSampleData();
                        isd.position = pos;
                        isd.direction = dir;
                        isd.flags = flags;
                        isd.directionOut = dirOut;
                        isd.radianceOut = m_keep_scattered_contribution_of_zero_value_samples ? scatteredContribution : new Vector3(0.0f);
                        if (m_zero_value_sample_idx + 1 < m_max_zero_value_sample_size)
                        {
                            m_zero_value_sample_idx++;
                            m_zeroValueSampleStorage[m_zero_value_sample_idx] = isd;
                        }
                    }
                }
            }
            return (ulong)(m_sample_idx + 1);
        }

        public Vector3 calculatePixelEstimate(bool rrAffectsDirectContribution = true)
        {
            int numSegments = m_seg_idx + 1;
            Vector3 finalColor = new Vector3(0.0f, 0.0f, 0.0f);
            if (numSegments == 0)
            {
                return finalColor;
            }

            // evalaute the incident radiance the incident
            Vector3 throughput = new Vector3(1.0f);
            Vector3 contribution = new Vector3(0.0f);
            float previousRRSurvivalProb = m_segmentStorage[0].russianRouletteSurvivalProbability;

            for (int j = 0 + 1; j < numSegments; ++j)
            {
                ref PathSegmentData nextPathSegment = ref m_segmentStorage[j];
                throughput = throughput * m_segmentStorage[j - 1].transmittanceWeight;
                OPENPGL_ASSERT(isvalid(throughput));
                OPENPGL_ASSERT(throughput[0] >= 0.0f && throughput[1] >= 0.0f && throughput[2] >= 0.0f);
                contribution += throughput * nextPathSegment.scatteredContribution;
                OPENPGL_ASSERT(isvalid(contribution));
                OPENPGL_ASSERT(contribution[0] >= 0.0f && contribution[1] >= 0.0f && contribution[2] >= 0.0f);
                Vector3 directContribution = nextPathSegment.directContribution;
                if (!rrAffectsDirectContribution)
                {
                    directContribution = directContribution * previousRRSurvivalProb;
                }
                contribution += throughput * nextPathSegment.miWeight * directContribution;
                OPENPGL_ASSERT(isvalid(contribution));
                OPENPGL_ASSERT(contribution[0] >= 0.0f && contribution[1] >= 0.0f && contribution[2] >= 0.0f);
                throughput = throughput * nextPathSegment.scatteringWeight;
                if (nextPathSegment.russianRouletteSurvivalProbability > 0.0f)
                {
                    throughput = throughput / nextPathSegment.russianRouletteSurvivalProbability;
                }
                else
                {
                    throughput = new Vector3(0.0f);
                }
                previousRRSurvivalProb = nextPathSegment.russianRouletteSurvivalProbability;
                OPENPGL_ASSERT(isvalid(throughput));
                OPENPGL_ASSERT(throughput[0] >= 0.0f && throughput[1] >= 0.0f && throughput[2] >= 0.0f);
            }

            OPENPGL_ASSERT(isvalid(contribution));
            OPENPGL_ASSERT(contribution[0] >= 0.0f && contribution[1] >= 0.0f && contribution[2] >= 0.0f);
            ref PathSegmentData first = ref m_segmentStorage[0];
            if (first.russianRouletteSurvivalProbability > 0.0f)
            {
                finalColor.x = first.directContribution.x + first.scatteredContribution.x + first.scatteringWeight.x * contribution[0] / first.russianRouletteSurvivalProbability;
                finalColor.y = first.directContribution.y + first.scatteredContribution.y + first.scatteringWeight.y * contribution[1] / first.russianRouletteSurvivalProbability;
                finalColor.z = first.directContribution.z + first.scatteredContribution.z + first.scatteringWeight.z * contribution[2] / first.russianRouletteSurvivalProbability;
            }
            else
            {
                finalColor.x = first.directContribution.x + first.scatteredContribution.x + first.scatteringWeight.x * contribution[0];
                finalColor.y = first.directContribution.y + first.scatteredContribution.y + first.scatteringWeight.y * contribution[1];
                finalColor.z = first.directContribution.z + first.scatteredContribution.z + first.scatteringWeight.z * contribution[2];
            }
            if (numSegments == 1)
            {
                finalColor.x = first.directContribution.x + first.scatteredContribution.x;
                finalColor.y = first.directContribution.y + first.scatteredContribution.y;
                finalColor.z = first.directContribution.z + first.scatteredContribution.z;
            }
            return finalColor;
        }

        public SampleData[] getSamples()
        {
            return m_sampleStorage;
        }

        public int getNumSamples()
        {
            return m_sample_idx + 1;
        }

        public void addSample(in SampleData sampleData)
        {
            OPENPGL_ASSERT(isValid(sampleData));
            OPENPGL_ASSERT(sampleData.distance > 0);
            OPENPGL_ASSERT(isvalid(sampleData.distance));
            if (m_sample_idx + 1 < m_max_sample_size)
            {
                m_sample_idx++;
                m_sampleStorage[m_sample_idx] = sampleData;
            }
        }

        public bool validateSamples()
        {
            bool valid = true;
            int nSamples = m_sample_idx + 1;
            for (int s = 0; s < nSamples; s++)
            {
                SampleData sample = m_sampleStorage[s];
                valid = valid && isValid(sample);
                OPENPGL_ASSERT(valid);
            }
            return valid;
        }

        public bool validateSegments()
        {
            int numSegments = m_seg_idx + 1;
            bool valid = true;
            for (int s = 0; s < numSegments; s++)
            {
                PathSegmentData psd = m_segmentStorage[s];
                valid = valid && isValid(psd);
                OPENPGL_ASSERT(valid);
            }
            return valid;
        }

        public string toString()
        {
            int numSegments = m_seg_idx + 1;
            string ss = "PathSegmentDataStorage:\n";
            ss += "segment storage: size = " + numSegments + "\n";
            for (int s = 0; s < numSegments; s++)
            {
                PathSegmentData psd = m_segmentStorage[s];
                ss += "seg[" + s + "]: " + PathSegmentDataFunctions.toString(psd);
                ss += "\t valid = " + (isValid(psd) ? "1" : "0");
                ss += "\n";
            }
            int nSamples = m_sample_idx + 1;
            for (int s = 0; s < nSamples; s++)
            {
                SampleData sample = m_sampleStorage[s];
                ss += "sample[" + s + "]: " + SampleDataFunctions.toString(sample);
                ss += "\t valid = " + (isValid(sample) ? "1" : "0");
                ss += "\n";
            }
            return ss;
        }

        public void propagateSamples(SampleDataStorage sampleDataStorage, bool guideDirectLight = false, bool useNEEMiWeights = false, bool rrAffectsDirectContribution = true)
        {
            prepareSamples(useNEEMiWeights, guideDirectLight, rrAffectsDirectContribution);
            sampleDataStorage.addSamples(m_sampleStorage, m_sample_idx + 1);
            if (m_track_zero_value_samples)
            {
                sampleDataStorage.addZeroValueSamples(m_zeroValueSampleStorage, m_zero_value_sample_idx + 1);
            }
            clear();
        }

        public ZeroValueSampleData[] getZeroValueSamples()
        {
            return m_zeroValueSampleStorage;
        }

        public int getNumZeroValueSamples()
        {
            return m_zero_value_sample_idx + 1;
        }
    }
}
