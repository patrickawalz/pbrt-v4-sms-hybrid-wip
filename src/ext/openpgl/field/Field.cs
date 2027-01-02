// Port of Intel Open Path Guiding Library (Open PGL), openpgl/field/Field.h, as the instance
// Field<8, AdaptiveSplitAndMergeFactory<ParallaxAwareVonMisesFisherMixture<8, 32, true>>, KDTreePartitionBuilder>
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using static openpgl.Common;
using static openpgl.SampleDataFunctions;

namespace openpgl
{
    public class Field
    {
        public const bool USE_PRECOMPUTED_NN = true;

        public class DebugSettings
        {
            public bool fitRegions = true;
        }

        public class SpatialSettings
        {
            public KDTreePartitionBuilder.Settings spatialSubdivBuilderSettings = new KDTreePartitionBuilder.Settings();
            public bool useStochasticNNLookUp = false;
            public bool useISNNLookUp = false;
            public bool deterministic = false;
            public float decayOnSpatialSplit = 0.25f;
            // (OPENPGL_VSP_GUIDING)
            public bool varianceBasedVSP = false;
        }

        public class Settings
        {
            public SpatialSettings settings = new SpatialSettings();
            public AdaptiveSplitAndMergeFactory.Configuration distributionFactorySettings = new AdaptiveSplitAndMergeFactory.Configuration();
            public DebugSettings debugSettings = new DebugSettings();
        }

        public Field()
        {
        }

        public Field(Settings settings)
        {
            m_decayOnSpatialSplit = settings.settings.decayOnSpatialSplit;
            m_deterministic = settings.settings.deterministic;
            m_vspVarianceBased = settings.settings.varianceBasedVSP;
            m_fitRegions = settings.debugSettings.fitRegions;
            m_useStochasticNNLookUp = settings.settings.useStochasticNNLookUp;
            m_useISNNLookUp = settings.settings.useISNNLookUp;
            m_spatialSubdivBuilderSettings = settings.settings.spatialSubdivBuilderSettings;
            if (m_spatialSubdivBuilderSettings.illuminationAware != null)
            {
                m_illuminationAware = true;
                m_signatureBuilderSettings = m_spatialSubdivBuilderSettings.illuminationAware;
            }
            m_distributionFactorySettings = settings.distributionFactorySettings;
            samples_.reserve((ulong)1e6);
        }

        public void setSceneBounds(BBox sceneBounds)
        {
            m_sceneBounds = sceneBounds;
            m_isSceneBoundsSet = true;
        }

        public BBox getSceneBounds()
        {
            return m_sceneBounds;
        }

        public void setIsSurface(bool isSurface)
        {
            m_isSurface = isSurface;
        }

        // (returns null where the C++ returns nullptr)
        public Region getRegion(Vector3 p, ref float sample1D, ref uint id)
        {
            if (m_iteration > 0 && BBox.inside(m_spatialSubdiv.getBounds(), p))
            {
                if (m_useStochasticNNLookUp && sample1D >= 0.0f)
                {
                    if (USE_PRECOMPUTED_NN)
                    {
                        uint32_t regionIdx = getApproximateClosestRegionIdx(m_regionKNNSearchTree, p, ref sample1D, ref id);
                        return m_regionStorageContainer[regionIdx].first;
                    }
                    else
                    {
                        uint32_t regionIdx = getClosestRegionIdx(m_regionKNNSearchTree, p, ref sample1D, ref id);
                        if (regionIdx != ~0u)
                        {
                            return m_regionStorageContainer[regionIdx].first;
                        }
                        else
                        {
                            return null;
                        }
                    }
                }
                else
                {
                    uint32_t dataIdx = m_spatialSubdiv.getDataIdxAtPos(p);
                    OPENPGL_ASSERT(dataIdx < m_regionStorageContainer.size());
                    id = dataIdx;
                    return m_regionStorageContainer[dataIdx].first;
                }
            }
            else
            {
                return null;
            }
        }

        // (the copies of the samples of the storage into the containers of the field: embree::parallel_for over blocks of 4 * 4096)
        void copySamples(SampleDataStorage.SampleContainer samples)
        {
            ulong numSamples = samples.samples.size();
            if (samples_.capacity() < numSamples)
            {
                samples_.reserve(2 * numSamples);
            }
            samples_.resize(numSamples);
            SampleData[] target = samples_.data();
            const long block = 4 * 4096;
            Parallel.For(0, ((long)numSamples + block - 1) / block, (long b) =>
            {
                ulong end = std.min(numSamples, (ulong)((b + 1) * block));
                for (ulong i = (ulong)(b * block); i < end; i++)
                {
                    target[i] = samples.samples[i];
                }
            });

            ulong numZeroValueSamples = samples.zeroValueSamples.size();
            if (zeroValueSamples_.capacity() < numZeroValueSamples)
            {
                zeroValueSamples_.reserve(2 * numZeroValueSamples);
            }
            zeroValueSamples_.resize(numZeroValueSamples);
            ZeroValueSampleData[] zeroTarget = zeroValueSamples_.data();
            Parallel.For(0, ((long)numZeroValueSamples + block - 1) / block, (long b) =>
            {
                ulong end = std.min(numZeroValueSamples, (ulong)((b + 1) * block));
                for (ulong i = (ulong)(b * block); i < end; i++)
                {
                    zeroTarget[i] = samples.zeroValueSamples[i];
                }
            });
        }

        public void buildField(SampleDataStorage.SampleContainer samples)
        {
            m_iteration = 0;
            m_totalSPP = 0;

            if (samples.samples.size() > 0)
            {
                Timer updateAll = new Timer();
                Timer updateStep = new Timer();
                copySamples(samples);
                m_timeLastUpdateCopySamples = (float)(updateStep.elapsed() * 1e-3);

                if (!m_isSceneBoundsSet)
                {
                    estimateSceneBounds(samples_);
                }
                updateStep.reset();
                buildSpatialStructure(m_sceneBounds, samples_);
                m_timeLastUpdateSpatialStructureUpdate = (float)(updateStep.elapsed() * 1e-3);
                updateStep.reset();
                fitRegions(samples_, zeroValueSamples_);
                m_timeLastUpdateDirectionalDistributionUpdate = (float)(updateStep.elapsed() * 1e-3);
                m_timeLastUpdate = (float)(updateAll.elapsed() * 1e-3);
            }
            m_iteration++;
        }

        public void updateField(SampleDataStorage.SampleContainer samples)
        {
            if (samples.samples.size() > 0)
            {
                Timer updateAll = new Timer();
                Timer updateStep = new Timer();
                copySamples(samples);
                m_timeLastUpdateCopySamples = (float)(updateStep.elapsed() * 1e-3);
                updateStep.reset();
                updateSpatialStructure(samples_, zeroValueSamples_);
                m_timeLastUpdateSpatialStructureUpdate = (float)(updateStep.elapsed() * 1e-3);
                updateStep.reset();
                updateRegions(samples_, zeroValueSamples_);
                m_timeLastUpdateDirectionalDistributionUpdate = (float)(updateStep.elapsed() * 1e-3);
                m_timeLastUpdate = (float)(updateAll.elapsed() * 1e-3);
            }
            m_iteration++;
        }

        public void resetField()
        {
            m_iteration = 0;
            m_totalSPP = 0;
            m_isSceneBoundsSet = false;
            m_sceneBounds = BBox.empty();
            m_initialized = false;
            m_spatialSubdiv = new KDTree();
            m_regionStorageContainer.clear();
            m_regionKNNSearchTree.reset();
        }

        public ulong getIteration()
        {
            return m_iteration;
        }

        public void serialize(BinaryWriter os)
        {
            os.Write(m_isSurface);
            os.Write(m_decayOnSpatialSplit);
            os.Write(m_iteration);
            os.Write(m_totalSPP);
            os.Write(m_deterministic);
            os.Write(m_vspVarianceBased);
            os.Write(m_fitRegions);
            os.Write(m_isSceneBoundsSet);
            write(os, m_sceneBounds);
            os.Write(m_initialized);

            os.Write(m_timeLastUpdate);
            os.Write(m_timeLastUpdateCopySamples);
            os.Write(m_timeLastUpdateSpatialStructureUpdate);
            os.Write(m_timeLastUpdateDirectionalDistributionUpdate);

            m_distributionFactorySettings.serialize(os);

            m_spatialSubdivBuilderSettings.serialize(os);
            m_spatialSubdiv.serialize(os);

            ulong size = m_regionStorageContainer.size();
            os.Write(size);
            for (ulong i = 0; i < size; i++)
            {
                m_regionStorageContainer[i].first.serialize(os);
                m_regionStorageContainer[i].second.serialize(os);
            }

            os.Write(m_useStochasticNNLookUp);
            os.Write(m_useISNNLookUp);
            m_regionKNNSearchTree.serialize(os);
        }

        public void deserialize(BinaryReader stream)
        {
            m_isSurface = stream.ReadBoolean();
            m_decayOnSpatialSplit = stream.ReadSingle();
            m_iteration = stream.ReadUInt64();
            m_totalSPP = stream.ReadUInt64();
            m_deterministic = stream.ReadBoolean();
            m_vspVarianceBased = stream.ReadBoolean();
            m_fitRegions = stream.ReadBoolean();
            m_isSceneBoundsSet = stream.ReadBoolean();
            m_sceneBounds = readBBox(stream);
            m_initialized = stream.ReadBoolean();

            m_timeLastUpdate = stream.ReadSingle();
            m_timeLastUpdateCopySamples = stream.ReadSingle();
            m_timeLastUpdateSpatialStructureUpdate = stream.ReadSingle();
            m_timeLastUpdateDirectionalDistributionUpdate = stream.ReadSingle();

            m_distributionFactorySettings.deserialize(stream);

            m_spatialSubdivBuilderSettings.deserialize(stream);
            m_spatialSubdiv.deserialize(stream);

            ulong size = stream.ReadUInt64();
            m_regionStorageContainer.clear();
            m_regionStorageContainer.reserve(size);
            for (ulong i = 0; i < size; i++)
            {
                RegionAndRange regionStorage = new RegionAndRange();
                regionStorage.first = new Region();
                regionStorage.first.deserialize(stream);
                regionStorage.second.deserialize(stream);
                m_regionStorageContainer.push_back(regionStorage);
            }

            m_useStochasticNNLookUp = stream.ReadBoolean();
            m_useISNNLookUp = stream.ReadBoolean();
            m_regionKNNSearchTree.deserialize(stream);
            if (m_useStochasticNNLookUp && USE_PRECOMPUTED_NN && m_regionKNNSearchTree.isBuild())
            {
                m_regionKNNSearchTree.buildRegionNeighbours();
            }
        }

        public bool isValid()
        {
            bool valid = true;
            ulong nGuidingRegions = m_regionStorageContainer.size();
            for (uint32_t n = 0; n < nGuidingRegions; n++)
            {
                valid = valid && m_regionStorageContainer[n].first.isValid() && m_regionStorageContainer[n].first.valid;
                valid = valid && m_regionStorageContainer[n].second.isValid();
            }
            return valid;
        }

        public bool isInitialized()
        {
            return m_initialized;
        }

        void estimateSceneBounds(ContainerInternal<SampleData> samples)
        {
            m_sceneBounds.lower = new Vector3(float.MaxValue);
            m_sceneBounds.upper = new Vector3(-float.MaxValue);
            m_isSceneBoundsSet = false;
            if (samples.size() > 0)
            {
                // TODO parallize this part (also use some stats?)
                SampleData[] data = samples.data();
                for (ulong i = 0; i < samples.size(); i++)
                {
                    m_sceneBounds.extend(data[i].position);
                }
                Vector3 center = m_sceneBounds.center();
                m_sceneBounds.lower = center + 3.0f * (m_sceneBounds.lower - center);
                m_sceneBounds.upper = center + 3.0f * (m_sceneBounds.upper - center);
                m_isSceneBoundsSet = true;
            }
        }

        uint32_t getClosestRegionIdx(KNearestRegionsSearchTree knnTree, Vector3 p, ref float sample, ref uint32_t id)
        {
            OPENPGL_ASSERT(knnTree.isBuild());
            uint32_t regionIdx = knnTree.sampleClosestRegionIdx(p, ref sample);
            id = regionIdx;
            return regionIdx;
        }

        uint32_t getApproximateClosestRegionIdx(KNearestRegionsSearchTree knnTree, Vector3 p, ref float sample, ref uint32_t id)
        {
            OPENPGL_ASSERT(knnTree.isBuildNeighbours());
            uint32_t dataIdx = m_spatialSubdiv.getDataIdxAtPos(p);
            OPENPGL_ASSERT(dataIdx < m_regionStorageContainer.size());
            id = dataIdx;
            if (m_useISNNLookUp)
            {
                return knnTree.sampleApproximateClosestRegionIdxIS(dataIdx, p, ref sample);
            }
            else
            {
                return knnTree.sampleApproximateClosestRegionIdx(dataIdx, p, ref sample);
            }
        }

        void buildSpatialStructure(BBox bounds, ContainerInternal<SampleData> samples)
        {
            if (m_illuminationAware)
            {
                // (illumination-aware subdivision: the builder sorts the zero-value samples into the cells too)
                m_signatureBuilder.build(m_spatialSubdiv, bounds, samples, zeroValueSamples_, m_regionStorageContainer, m_candidateRegionStorageContainer,
                                         m_signatureBuilderSettings, (uint)m_iteration);
            }
            else
            {
                m_spatialSubdivBuilder.build(m_spatialSubdiv, bounds, samples, m_regionStorageContainer, m_spatialSubdivBuilderSettings);
            }

            if (m_useStochasticNNLookUp)
            {
                m_regionKNNSearchTree.buildRegionSearchTree(m_regionStorageContainer);
                if (USE_PRECOMPUTED_NN)
                {
                    m_regionKNNSearchTree.buildRegionNeighbours();
                }
            }
        }

        void updateSpatialStructure(ContainerInternal<SampleData> samples, ContainerInternal<ZeroValueSampleData> zeroValueSamples)
        {
            if (m_illuminationAware)
            {
                m_signatureBuilder.update(m_spatialSubdiv, samples, zeroValueSamples, m_regionStorageContainer, m_candidateRegionStorageContainer,
                                          m_signatureBuilderSettings, (uint)m_iteration);
            }
            else
            {
                m_spatialSubdivBuilder.updateTree(m_spatialSubdiv, samples, m_regionStorageContainer, m_spatialSubdivBuilderSettings);
                m_spatialSubdivBuilder.insertTree(m_spatialSubdiv, zeroValueSamples, m_regionStorageContainer);
            }
            if (m_useStochasticNNLookUp)
            {
                m_regionKNNSearchTree.reset();
                m_regionKNNSearchTree.buildRegionSearchTree(m_regionStorageContainer);
                if (USE_PRECOMPUTED_NN)
                {
                    m_regionKNNSearchTree.buildRegionNeighbours();
                }
            }
        }

        static readonly Comparer<SampleData> sampleDataLess = Comparer<SampleData>.Create(SampleDataCompare);

        void fitRegions(ContainerInternal<SampleData> samples, ContainerInternal<ZeroValueSampleData> zeroValueSamples)
        {
            int nGuidingRegions = (int)m_regionStorageContainer.size();
            SampleData[] data = samples.data();
            ZeroValueSampleData[] zeroData = zeroValueSamples.data();
            Parallel.For(0, nGuidingRegions, (int n) =>
            {
                ref RegionAndRange regionStorage = ref m_regionStorageContainer[(ulong)n];
                Region region = regionStorage.first;

                // TODO: replace with the region pivot for consistency
                Vector3 sampleMean = region.sampleStatistics.getMean();
                if (regionStorage.second.size() > 0)
                {
                    int begin = (int)regionStorage.second.m_begin;
                    int count = (int)(regionStorage.second.m_end - regionStorage.second.m_begin);
                    if (m_deterministic)
                    {
                        Array.Sort(data, begin, count, sampleDataLess);
                    }
                    if (m_fitRegions)
                    {
                        AdaptiveSplitAndMergeFactory.FittingStatistics fittingStats = new AdaptiveSplitAndMergeFactory.FittingStatistics();
                        m_distributionFactory.prepareSamples(data.AsSpan(begin, count), region.sampleStatistics, m_distributionFactorySettings);
                        m_distributionFactory.fit(ref region.distribution, ref region.trainingStatistics, data.AsSpan(begin, count), m_distributionFactorySettings, ref fittingStats);
                        m_distributionFactory.updateFluenceEstimate(ref region.distribution, data.AsSpan(begin, count), region.numZeroValueSamples, region.sampleStatistics);
                        region.outRadianceHist.update(data.AsSpan(begin, count),
                            zeroData == null ? ReadOnlySpan<ZeroValueSampleData>.Empty
                                             : zeroData.AsSpan((int)regionStorage.second.m_is_begin, (int)(regionStorage.second.m_is_end - regionStorage.second.m_is_begin)));
                        m_distributionFactory.updateVolumeScatterProbability(ref region.distribution, ref region.trainingStatistics, data.AsSpan(begin, count),
                            zeroData == null ? ReadOnlySpan<ZeroValueSampleData>.Empty
                                             : zeroData.AsSpan((int)regionStorage.second.m_is_begin, (int)(regionStorage.second.m_is_end - regionStorage.second.m_is_begin)),
                            m_vspVarianceBased);
                        // TODO: we should move setting the pivot to the factory
                        region.distribution._pivotPosition = sampleMean;
                        region.valid = region.distribution.isValid();
                    }

                    region.numSplits = 0;
                    region.initialized = true;
                }
                else
                {
                    region.valid = true;
                    region.initialized = false;
                    region.numSplits = 0;
                }
                regionStorage.second.reset();
                OPENPGL_ASSERT(region.isValid());
            });

            m_initialized = true;
            OPENPGL_ASSERT(this.isValid());
        }

        void updateRegions(ContainerInternal<SampleData> samples, ContainerInternal<ZeroValueSampleData> zeroValueSamples)
        {
            int nGuidingRegions = (int)m_regionStorageContainer.size();
            SampleData[] data = samples.data();
            ZeroValueSampleData[] zeroData = zeroValueSamples.data();
            Parallel.For(0, nGuidingRegions, (int n) =>
            {
                ref RegionAndRange regionStorage = ref m_regionStorageContainer[(ulong)n];
                Region region = regionStorage.first;
                if (region.numSplits > 0)
                {
                    float splitDecay = powf(this.m_decayOnSpatialSplit, (float)region.numSplits);
                    region.distribution.decay(splitDecay);
                    region.trainingStatistics.decay(splitDecay);
                    region.outRadianceHist.decay(splitDecay);
                    region.numSplits = 0;
                }
                // TODO: replace with the region pivot for consistency
                Vector3 sampleMean = region.sampleStatistics.getMean();
                if (regionStorage.second.size() > 0)
                {
                    int begin = (int)regionStorage.second.m_begin;
                    int count = (int)(regionStorage.second.m_end - regionStorage.second.m_begin);
                    if (m_deterministic)
                    {
                        Array.Sort(data, begin, count, sampleDataLess);
                    }
                    if (m_fitRegions)
                    {
                        // TODO: we should move applying the paralax comp to the Distribution to the factory
                        if (region.initialized && ParallaxAwareVonMisesFisherMixture.ParallaxCompensation)
                        {
                            region.trainingStatistics.sufficientStatistics.applyParallaxShift(region.distribution, region.distribution._pivotPosition - sampleMean);
                            region.distribution.performRelativeParallaxShift(region.distribution._pivotPosition - sampleMean);
                            OPENPGL_ASSERT(region.distribution.isValid());
                            OPENPGL_ASSERT(region.trainingStatistics.sufficientStatistics.isValid());
                        }
                        AdaptiveSplitAndMergeFactory.FittingStatistics fittingStats = new AdaptiveSplitAndMergeFactory.FittingStatistics();
                        m_distributionFactory.prepareSamples(data.AsSpan(begin, count), region.sampleStatistics, m_distributionFactorySettings);
                        if (region.initialized)
                        {
                            m_distributionFactory.update(ref region.distribution, ref region.trainingStatistics, data.AsSpan(begin, count), m_distributionFactorySettings,
                                                         ref fittingStats);
                        }
                        else
                        {
                            m_distributionFactory.fit(ref region.distribution, ref region.trainingStatistics, data.AsSpan(begin, count), m_distributionFactorySettings, ref fittingStats);
                            region.initialized = true;
                        }
                        m_distributionFactory.updateFluenceEstimate(ref region.distribution, data.AsSpan(begin, count), region.numZeroValueSamples, region.sampleStatistics);
                        region.outRadianceHist.update(data.AsSpan(begin, count),
                            zeroData == null ? ReadOnlySpan<ZeroValueSampleData>.Empty
                                             : zeroData.AsSpan((int)regionStorage.second.m_is_begin, (int)(regionStorage.second.m_is_end - regionStorage.second.m_is_begin)));
                        m_distributionFactory.updateVolumeScatterProbability(ref region.distribution, ref region.trainingStatistics, data.AsSpan(begin, count),
                            zeroData == null ? ReadOnlySpan<ZeroValueSampleData>.Empty
                                             : zeroData.AsSpan((int)regionStorage.second.m_is_begin, (int)(regionStorage.second.m_is_end - regionStorage.second.m_is_begin)),
                            m_vspVarianceBased);

                        region.valid = region.isValid();
                    }
                }
                else
                {
                    if (region.numSplits > 0)
                    {
                        float splitDecay = powf(this.m_decayOnSpatialSplit, (float)region.numSplits);
                        region.trainingStatistics.decay(splitDecay);
                        region.distribution.decay(splitDecay);
                        region.numSplits = 0;
                    }
                }
                regionStorage.second.reset();
                OPENPGL_ASSERT(region.isValid());
            });
            OPENPGL_ASSERT(this.isValid());
        }

        static void storeInvalidRegionData(string fileName, Region regionBeforeUpdate, List<SampleData> samples, AdaptiveSplitAndMergeFactory.Configuration factorySettings)
        {
            using (BinaryWriter dumpStream = new BinaryWriter(File.Create(fileName)))
            {
                factorySettings.serialize(dumpStream);
                ulong numSamples = (ulong)samples.Count;
                dumpStream.Write(numSamples);
                for (int i = 0; i < samples.Count; i++)
                {
                    samples[i].serialize(dumpStream);
                }
                regionBeforeUpdate.serialize(dumpStream);
            }
        }

        public static void loadInvalidRegionData(string fileName, Region regionBeforeUpdate, List<SampleData> samples, AdaptiveSplitAndMergeFactory.Configuration factorySettings)
        {
            using (BinaryReader dumpIStream = new BinaryReader(File.OpenRead(fileName)))
            {
                factorySettings.deserialize(dumpIStream);
                samples.Clear();
                ulong numSamples = dumpIStream.ReadUInt64();
                for (ulong i = 0; i < numSamples; i++)
                {
                    SampleData dsd = new SampleData();
                    dsd.deserialize(dumpIStream);
                    samples.Add(dsd);
                }
                regionBeforeUpdate.deserialize(dumpIStream);
            }
        }

        public bool Equals(Field b)
        {
            bool equal = true;

            if (!m_initialized && !b.m_initialized)
            {
                return true;
            }

            if (m_isSurface != b.m_isSurface || m_decayOnSpatialSplit != b.m_decayOnSpatialSplit || m_iteration != b.m_iteration || m_totalSPP != b.m_totalSPP ||
                m_deterministic != b.m_deterministic || m_fitRegions != b.m_fitRegions || m_isSceneBoundsSet != b.m_isSceneBoundsSet ||
                m_sceneBounds.lower.x != b.m_sceneBounds.lower.x || m_sceneBounds.lower.y != b.m_sceneBounds.lower.y || m_sceneBounds.lower.z != b.m_sceneBounds.lower.z ||
                m_sceneBounds.upper.x != b.m_sceneBounds.upper.x || m_sceneBounds.upper.y != b.m_sceneBounds.upper.y || m_sceneBounds.upper.z != b.m_sceneBounds.upper.z ||
                m_initialized != b.m_initialized || !m_distributionFactorySettings.Equals(b.m_distributionFactorySettings) ||
                !m_spatialSubdivBuilderSettings.Equals(b.m_spatialSubdivBuilderSettings) || m_useStochasticNNLookUp != b.m_useStochasticNNLookUp)
            {
                equal = false;
            }

            List<uint> dataStorageIndicesA = new List<uint>();
            List<KDNode> treeNodesA = new List<KDNode>();
            m_spatialSubdiv.rearrangeNodesForCompare(treeNodesA, dataStorageIndicesA);

            List<uint> dataStorageIndicesB = new List<uint>();
            List<KDNode> treeNodesB = new List<KDNode>();
            b.m_spatialSubdiv.rearrangeNodesForCompare(treeNodesB, dataStorageIndicesB);

            if (dataStorageIndicesA.Count != dataStorageIndicesB.Count || treeNodesA.Count != treeNodesB.Count || m_regionStorageContainer.size() != b.m_regionStorageContainer.size())
            {
                equal = false;
                return equal;
            }

            for (int n = 0; n < treeNodesA.Count; n++)
            {
                if (!treeNodesA[n].Equals(treeNodesB[n]))
                {
                    equal = false;
                }
            }

            for (int n = 0; n < dataStorageIndicesA.Count; n++)
            {
                ulong idxA = dataStorageIndicesA[n];
                ulong idxB = dataStorageIndicesB[n];

                if (!m_regionStorageContainer[idxA].second.Equals(b.m_regionStorageContainer[idxB].second) ||
                    !m_regionStorageContainer[idxA].first.Equals(b.m_regionStorageContainer[idxB].first))
                {
                    equal = false;
                }
            }

            return equal;
        }

        public unsafe FieldStatistics getStatistics()
        {
            FieldStatistics stats = new FieldStatistics();

            ulong sizeOfRegionStorage = (ulong)(sizeof(ParallaxAwareVonMisesFisherMixture) + sizeof(AdaptiveSplitAndMergeFactory.Statistics) + sizeof(SampleStatistics) + sizeof(BBox) +
                                                sizeof(Vector3) + sizeof(Range) + 16);
            stats.numCacheRegions = m_regionStorageContainer.size();
            stats.numCacheRegionsReserved = m_regionStorageContainer.capacity();
            stats.sizePerCacheRegions = sizeOfRegionStorage;
            stats.sizeAllCacheRegionsUsed = sizeOfRegionStorage * m_regionStorageContainer.size();
            stats.sizeAllCacheRegionsReserved = sizeOfRegionStorage * m_regionStorageContainer.capacity();

            stats.timeLastUpdate = m_timeLastUpdate;
            stats.timeLastUpdateCopySamples = m_timeLastUpdateCopySamples;
            stats.timeLastUpdateSpatialStructureUpdate = m_timeLastUpdateSpatialStructureUpdate;
            stats.timeLastUpdateDirectionalDistributionUpdate = m_timeLastUpdateDirectionalDistributionUpdate;

            stats.spatialStructureStatistics = m_spatialSubdiv.getStatistics();

            stats.directionalDistributionStatistics.sizePerDistribution = (ulong)sizeof(ParallaxAwareVonMisesFisherMixture);
            stats.directionalDistributionStatistics.minNumberOfComponents = 1e10f;
            stats.directionalDistributionStatistics.maxNumberOfComponents = 0.0f;
            stats.directionalDistributionStatistics.averageNumberOfComponents = 0.0f;
            stats.directionalDistributionStatistics.secondMomentNumberOfComponents = 0.0f;

            int numDistributions = (int)m_regionStorageContainer.size();
            for (int i = 0; i < numDistributions; i++)
            {
                int numDistributionComponents = (int)m_regionStorageContainer[(ulong)i].first.distribution.getNumComponents();
                stats.directionalDistributionStatistics.minNumberOfComponents = std.min(stats.directionalDistributionStatistics.minNumberOfComponents, (float)numDistributionComponents);
                stats.directionalDistributionStatistics.maxNumberOfComponents = std.max(stats.directionalDistributionStatistics.maxNumberOfComponents, (float)numDistributionComponents);
                stats.directionalDistributionStatistics.averageNumberOfComponents += numDistributionComponents;
                stats.directionalDistributionStatistics.secondMomentNumberOfComponents += numDistributionComponents * numDistributionComponents;
            }
            stats.directionalDistributionStatistics.averageNumberOfComponents /= (float)numDistributions;
            stats.directionalDistributionStatistics.secondMomentNumberOfComponents /= (float)numDistributions;
            stats.directionalDistributionStatistics.secondMomentNumberOfComponents = std.sqrt(stats.directionalDistributionStatistics.secondMomentNumberOfComponents);
            return stats;
        }

        bool m_isSurface = true;
        float m_decayOnSpatialSplit = 0.25f;
        ulong m_iteration = 0;
        ulong m_totalSPP = 0;

        // flag to deactivate the training of the directional distributions (i.e., for benchmarking the spatial structure build)
        bool m_fitRegions = true;

        // if the fitting process should be deterministic (i.e, samples are sorted before training)
        bool m_deterministic = false;
        bool m_vspVarianceBased = false;

        bool m_isSceneBoundsSet = false;
        BBox m_sceneBounds = BBox.empty();

        bool m_initialized = false;

        AdaptiveSplitAndMergeFactory m_distributionFactory = new AdaptiveSplitAndMergeFactory();
        AdaptiveSplitAndMergeFactory.Configuration m_distributionFactorySettings = new AdaptiveSplitAndMergeFactory.Configuration();

        /////////////////////////////////////////////////////////
        ///////// Spatial Structure        //////////////////////
        /////////////////////////////////////////////////////////
        KDTreePartitionBuilder m_spatialSubdivBuilder = new KDTreePartitionBuilder();
        KDTreePartitionBuilder.Settings m_spatialSubdivBuilderSettings = new KDTreePartitionBuilder.Settings();
        // (illumination-aware subdivision, SignatureSTreeBuilder.cs)
        public bool m_illuminationAware = false;
        public SignatureSTreeBuilder.Settings m_signatureBuilderSettings = new SignatureSTreeBuilder.Settings();
        SignatureSTreeBuilder m_signatureBuilder = new SignatureSTreeBuilder();
        CandidateRegionStorage m_candidateRegionStorageContainer = new CandidateRegionStorage();

        KDTree m_spatialSubdiv = new KDTree();
        ConcurrentVector<RegionAndRange> m_regionStorageContainer = new ConcurrentVector<RegionAndRange>();

        bool m_useStochasticNNLookUp = false;
        bool m_useISNNLookUp = false;
        KNearestRegionsSearchTree m_regionKNNSearchTree = new KNearestRegionsSearchTree();

        ContainerInternal<SampleData> samples_ = new ContainerInternal<SampleData>();
        ContainerInternal<ZeroValueSampleData> zeroValueSamples_ = new ContainerInternal<ZeroValueSampleData>();

        float m_timeLastUpdate = 0.0f;
        float m_timeLastUpdateCopySamples = 0.0f;
        float m_timeLastUpdateSpatialStructureUpdate = 0.0f;
        float m_timeLastUpdateDirectionalDistributionUpdate = 0.0f;
    }
}
