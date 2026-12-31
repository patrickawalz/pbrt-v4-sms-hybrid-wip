// Port of spatial/kdtree/SignatureSTreeBuilder.h of the authors' implementation of "Illumination-Aware Spatial Subdivision for Path
// Guiding" (Zheng, Peters, Herholz, Manzi and Eisemann, EGSR 2026; github.com/JamesZFS/PBRT-v4-spatial-subdiv, a fork of Open PGL
// 0.7.1), on this port of Open PGL 0.8.0.
//
// A guiding cell (a leaf of the k-d tree) is split where the illumination varies inside it, not where it has many samples. Each cell
// has lookahead cells: up to `lookaheadDepth` more levels of cells that store no guiding distribution, only a signature (the mean
// radiance and the mean direction of their samples). When the signature of a lookahead cell differs from that of its guiding cell by
// more than a threshold, with a bounded probability of a false positive, the guiding cell is split by its first candidate split and
// its children take over the lookahead cells below.
//
// Not ported: evaluateRegions (signatures without subdivision, for the authors' viewer), the reprojection of the sample directions
// (Settings.reproject), the serialization, the statistics for the viewer, and the fork's other changes to Open PGL (its choice of
// the stochastic lookup, the second version of the component splitter).
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Threading.Tasks;

namespace openpgl
{
    public class SignatureSTreeBuilder
    {
        public const float PGL_SIGNATURE_MAX_SAMPLES = 8e6f;
        public const ulong PARALLEL_THRESHOLD = 4 * 1024;

        public class Settings
        {
            public uint maxDepth = 32;
            // to ensure the proposed split position is good enough
            public uint minSamplesCandidateSplit = 1000;
            // to ensure the variance of signature estimates are small enough
            public uint minSamplesPromotion = 1000;
            // threshold of OpenPGL's standard subdivision scheme
            public uint sampleCountThreshold = (uint)Config.PGL_TREE_MAX_SAMPLE_PER_LEAF;
            // the number of iterations to use the standard subdivision scheme, after which the signature threshold kicks in
            public uint initializingIters = 0;
            // levels of lookahead
            public uint lookaheadDepth = 6;
            // triggers promotion if the distance between the signatures of the left and right children is greater than this threshold
            public float signatureDistanceThreshold = 0.15f;
            public bool enablePromotion = true;
            // Phi^{-1}(1 - alpha)
            public float sufficientCriterionThreshold = 1e-4f;
            public PGL_SPATIAL_ANGULAR_THS angularDistanceThreshold = PGL_SPATIAL_ANGULAR_THS.PGL_SPATIAL_ANGULAR_3_DEG;
            public bool enableAngular = true;
        }

        public void build(KDTree kdTree, BBox bounds, ContainerInternal<SampleData> samples, ContainerInternal<ZeroValueSampleData> zeroSamples,
                          ConcurrentVector<RegionAndRange> dataStorage, CandidateRegionStorage candidateDataStorage, Settings buildSettings, uint iteration)
        {
            kdTree.init(bounds, 4096);
            dataStorage.resize(1);
            dataStorage[0].first = new Region();
            dataStorage[0].first.regionBounds = bounds;
            dataStorage[0].first.candidate.signature.clear();
            update(kdTree, samples, zeroSamples, dataStorage, candidateDataStorage, buildSettings, iteration);
        }

        public void update(KDTree kdTree, ContainerInternal<SampleData> samples, ContainerInternal<ZeroValueSampleData> zeroSamples,
                           ConcurrentVector<RegionAndRange> dataStorage, CandidateRegionStorage candidateDataStorage, Settings buildSettings, uint iteration)
        {
            int numEstLeafs = (int)(dataStorage.size() + (samples.size() * 2) / buildSettings.sampleCountThreshold + 32);
            kdTree.m_nodes.reserve((ulong)(4 * numEstLeafs));
            dataStorage.reserve((ulong)(2 * numEstLeafs));

            BBox bounds = kdTree.getBounds();

            updateTreeNode(kdTree, 0, 1, bounds, samples, new Range(0, samples.size()), zeroSamples, new Range(0, zeroSamples.size()), dataStorage, candidateDataStorage,
                           buildSettings, iteration);

            if (iteration >= buildSettings.initializingIters)
            {
                Parallel.For(0, (long)dataStorage.size(), (long i) =>
                {
                    Region region = dataStorage[(ulong)i].first;
                    region.candidate.updated = false;
                    if (region.candidate.signature.numSamples > PGL_SIGNATURE_MAX_SAMPLES)
                    {
                        region.candidate.signature.decay(0.5f);
                    }
                });
                Parallel.For(0, (long)candidateDataStorage.size(), (long i) =>
                {
                    ref SubdivisionData candidate = ref candidateDataStorage[(ulong)i];
                    candidate.updated = false;
                    if (candidate.signature.numSamples > PGL_SIGNATURE_MAX_SAMPLES)
                    {
                        candidate.signature.decay(0.5f);
                    }
                });
            }

            kdTree.finalize();
        }

        static void invoke(bool parallel, Action f, Action g)
        {
            if (parallel)
            {
                Parallel.Invoke(f, g);
            }
            else
            {
                f();
                g();
            }
        }

        void updateTreeNode(KDTree kdTree, ulong nodeIdx, uint depth, BBox bounds, ContainerInternal<SampleData> samples, Range sampleRange,
                            ContainerInternal<ZeroValueSampleData> zeroSamples, Range zeroSampleRange, ConcurrentVector<RegionAndRange> dataStorage,
                            CandidateRegionStorage candidateDataStorage, Settings settings, uint iteration)
        {
            OPENPGL_ASSERT(depth <= settings.maxDepth);
            if (sampleRange.size() == 0)
            {
                return;
            }

            byte splitDim = 3;
            float splitPos = 0;
            SampleData[] sampleData = samples.data();
            ZeroValueSampleData[] zeroData = zeroSamples.data();
            bool parallel = sampleRange.size() >= PARALLEL_THRESHOLD;

            if (kdTree.getNode(nodeIdx).isLeaf())
            {
                uint dataIdx = kdTree.getNode(nodeIdx).getDataIdx();
                Region region = dataStorage[dataIdx].first;

                SampleStatistics mergedStats = region.sampleStatistics;
                mergedStats.merge(computeStats(sampleData, sampleRange.m_begin, sampleRange.m_end));

                uint nodeIdLeft = 0;
                bool triggersSplit = false;

                if (depth + 1 <= settings.maxDepth && iteration < settings.initializingIters && mergedStats.getNumSamples() > settings.sampleCountThreshold)
                {
                    // standard subdivision scheme
                    triggersSplit = true;
                    OPENPGL_ASSERT(!region.candidate.hasSplit());
                    proposeSplit(mergedStats, out splitDim, out splitPos);
                    OPENPGL_ASSERT(splitDim < 3);

                    RegionAndRange right = dataStorage[dataIdx].copy();
                    right.second = new Range();
                    Region regionRight = right.first;
                    for (int c = 0; c < 2; ++c)
                    {
                        Region child = c == 0 ? region : regionRight;
                        clearSignatures(ref child.candidate, candidateDataStorage);
                        child.numSplits = 1;
                        child.splitKind = PGL_SPATIAL_SPLIT_KIND.PGL_SPATIAL_SPLIT_SAMPLE_COUNT;
                        if (c == 0)
                        {
                            child.regionBounds.upper[splitDim] = splitPos;
                        }
                        else
                        {
                            child.regionBounds.lower[splitDim] = splitPos;
                        }
                        child.sampleStatistics.clear();
                        // initialize the mean
                        child.sampleStatistics.mean = child.regionBounds.center();
                    }
                    ulong rightDataIdx = dataStorage.grow_by(1);
                    dataStorage[rightDataIdx] = right;

                    nodeIdLeft = kdTree.addChildrenPair();
                    kdTree.getNode(nodeIdx).setToInnerNode(splitDim, splitPos, nodeIdLeft);
                    kdTree.getNode(nodeIdLeft).setDataNodeIdx(dataIdx);
                    kdTree.getNode(nodeIdLeft + 1).setDataNodeIdx((uint)rightDataIdx);
                }
                else if (depth + 1 <= settings.maxDepth && iteration >= settings.initializingIters)
                {
                    // signature based subdivision scheme
                    PGL_SPATIAL_SPLIT_KIND splitKind = updateCandidateRegionsOnePromotion(depth, 0, region, ref region.candidate, sampleData, sampleRange.m_begin,
                                                                                         sampleRange.m_end, zeroData, zeroSampleRange.m_begin, zeroSampleRange.m_end,
                                                                                         candidateDataStorage, settings);
                    if (splitKind != PGL_SPATIAL_SPLIT_KIND.PGL_SPATIAL_SPLIT_NONE)
                    {
                        OPENPGL_ASSERT(region.candidate.hasSplit());
                        splitDim = region.candidate.dim;
                        splitPos = region.candidate.pivot;
                        triggersSplit = true;

                        RegionAndRange right = dataStorage[dataIdx].copy();
                        right.second = new Range();
                        Region regionRight = right.first;
                        uint lChildIdx = region.candidate.lChildIdx;
                        for (int c = 0; c < 2; ++c)
                        {
                            Region child = c == 0 ? region : regionRight;
                            child.candidate = candidateDataStorage[lChildIdx + (ulong)c];
                            clearSignatures(ref child.candidate, candidateDataStorage);
                            child.numSplits += 1;
                            child.splitKind = splitKind;
                            if (c == 0)
                            {
                                child.regionBounds.upper[splitDim] = splitPos;
                            }
                            else
                            {
                                child.regionBounds.lower[splitDim] = splitPos;
                            }
                            child.sampleStatistics.clear();
                            // initialize the mean
                            child.sampleStatistics.mean = child.regionBounds.center();
                        }
                        ulong rightDataIdx = dataStorage.grow_by(1);
                        dataStorage[rightDataIdx] = right;

                        nodeIdLeft = kdTree.addChildrenPair();
                        kdTree.getNode(nodeIdx).setToInnerNode(splitDim, splitPos, nodeIdLeft);
                        kdTree.getNode(nodeIdLeft).setDataNodeIdx(dataIdx);
                        kdTree.getNode(nodeIdLeft + 1).setDataNodeIdx((uint)rightDataIdx);
                    }
                }

                if (triggersSplit)
                {
                    ulong samplesMid = pivotSplitSamples(sampleData, sampleRange.m_begin, sampleRange.m_end, splitDim, splitPos);
                    ulong zeroSamplesMid = pivotSplitSamples(zeroData, zeroSampleRange.m_begin, zeroSampleRange.m_end, splitDim, splitPos);
                    BBox boundsLeft = bounds, boundsRight = bounds;
                    boundsRight.lower[splitDim] = splitPos;
                    boundsLeft.upper[splitDim] = splitPos;
                    uint left = nodeIdLeft;
                    invoke(parallel,
                        () => updateTreeNode(kdTree, left, depth + 1, boundsLeft, samples, new Range(sampleRange.m_begin, samplesMid), zeroSamples,
                                             new Range(zeroSampleRange.m_begin, zeroSamplesMid), dataStorage, candidateDataStorage, settings, iteration),
                        () => updateTreeNode(kdTree, left + 1, depth + 1, boundsRight, samples, new Range(samplesMid, sampleRange.m_end), zeroSamples,
                                             new Range(zeroSamplesMid, zeroSampleRange.m_end), dataStorage, candidateDataStorage, settings, iteration));
                }
                else
                {
                    region.sampleStatistics = mergedStats;
                    Range range = sampleRange;
                    // (OPENPGL_RADIANCE_CACHES)
                    range.m_is_begin = zeroSampleRange.m_begin;
                    range.m_is_end = zeroSampleRange.m_end;
                    dataStorage[dataIdx].second = range;
                    region.numZeroValueSamples = zeroSampleRange.size();
                    // (Open PGL 0.8.0, KDTreeBuilder::insertTreeNode)
                    region.sampleStatistics.addNumZeroValueSamples((int)zeroSampleRange.size());
                }
            }
            else
            {
                uint nodeIdLeft = kdTree.getNode(nodeIdx).getLeftChildIdx();
                splitDim = kdTree.getNode(nodeIdx).getSplitDim();
                splitPos = kdTree.getNode(nodeIdx).getSplitPivot();
                BBox boundsLeft = bounds, boundsRight = bounds;
                boundsRight.lower[splitDim] = splitPos;
                boundsLeft.upper[splitDim] = splitPos;
                ulong samplesMid = pivotSplitSamples(sampleData, sampleRange.m_begin, sampleRange.m_end, splitDim, splitPos);
                ulong zeroSamplesMid = pivotSplitSamples(zeroData, zeroSampleRange.m_begin, zeroSampleRange.m_end, splitDim, splitPos);
                invoke(parallel,
                    () => updateTreeNode(kdTree, nodeIdLeft, depth + 1, boundsLeft, samples, new Range(sampleRange.m_begin, samplesMid), zeroSamples,
                                         new Range(zeroSampleRange.m_begin, zeroSamplesMid), dataStorage, candidateDataStorage, settings, iteration),
                    () => updateTreeNode(kdTree, nodeIdLeft + 1, depth + 1, boundsRight, samples, new Range(samplesMid, sampleRange.m_end), zeroSamples,
                                         new Range(zeroSamplesMid, zeroSampleRange.m_end), dataStorage, candidateDataStorage, settings, iteration));
            }
        }

        static void updateCell(ref SubdivisionData region, SampleData[] samples, ulong samplesBegin, ulong samplesEnd, ulong numZeroSamples)
        {
            if (!region.updated)
            {
                // (the C++ would overwrite the candidate split, which shares its memory with the statistics)
                if (!region.hasSplit())
                {
                    region.sampleStatistics.merge(computeStats(samples, samplesBegin, samplesEnd));
                }
                region.updated = true;
            }
            region.signature.addSamples(samples, samplesBegin, samplesEnd);
            region.signature.addZeroSamples(numZeroSamples);
        }

        // Updates the lookahead cells of a guiding cell with its samples and reports the first promotion: the kind of difference between
        // the signature of the guiding cell (`root`) and that of a lookahead cell
        PGL_SPATIAL_SPLIT_KIND updateCandidateRegionsOnePromotion(uint depth, uint lookaheadLevel, Region root, ref SubdivisionData current, SampleData[] samples,
                                                                  ulong samplesBegin, ulong samplesEnd, ZeroValueSampleData[] zeroSamples, ulong zeroSamplesBegin,
                                                                  ulong zeroSamplesEnd, CandidateRegionStorage candidateDataStorage, Settings settings)
        {
            OPENPGL_ASSERT(depth <= settings.maxDepth);
            OPENPGL_ASSERT(lookaheadLevel <= settings.lookaheadDepth);

            if (lookaheadLevel == 0)
            {
                // at the root
                updateCell(ref current, samples, samplesBegin, samplesEnd, zeroSamplesEnd - zeroSamplesBegin);
            }

            if (!current.hasSplit() && lookaheadLevel + 1 <= settings.lookaheadDepth && depth + 1 <= settings.maxDepth &&
                current.sampleStatistics.getNumSamples() >= settings.minSamplesCandidateSplit)
            {
                // Initializing a candidate split
                proposeSplit(current.sampleStatistics, out byte proposedDim, out float proposedPos);
                current.setSplit(proposedDim, proposedPos);
                current.lChildIdx = (uint)candidateDataStorage.add_pair();
            }

            if (current.hasSplit())
            {
                ulong samplesMid = pivotSplitSamples(samples, samplesBegin, samplesEnd, current.dim, current.pivot);
                ulong zeroSamplesMid = pivotSplitSamples(zeroSamples, zeroSamplesBegin, zeroSamplesEnd, current.dim, current.pivot);
                ulong leftIdx = current.lChildIdx, rightIdx = current.lChildIdx + 1UL;
                updateCell(ref candidateDataStorage[leftIdx], samples, samplesBegin, samplesMid, zeroSamplesMid - zeroSamplesBegin);
                updateCell(ref candidateDataStorage[rightIdx], samples, samplesMid, samplesEnd, zeroSamplesEnd - zeroSamplesMid);

                PGL_SPATIAL_SPLIT_KIND splitKind = checkPromotion(root.candidate, candidateDataStorage[leftIdx], candidateDataStorage[rightIdx], settings);
                if (splitKind != PGL_SPATIAL_SPLIT_KIND.PGL_SPATIAL_SPLIT_NONE)
                {
                    return splitKind;
                }

                if (lookaheadLevel + 1 < settings.lookaheadDepth)
                {
                    PGL_SPATIAL_SPLIT_KIND promotionLeft = PGL_SPATIAL_SPLIT_KIND.PGL_SPATIAL_SPLIT_NONE, promotionRight = PGL_SPATIAL_SPLIT_KIND.PGL_SPATIAL_SPLIT_NONE;
                    invoke(samplesEnd - samplesBegin >= PARALLEL_THRESHOLD,
                        () => promotionLeft = updateCandidateRegionsOnePromotion(depth + 1, lookaheadLevel + 1, root, ref candidateDataStorage[leftIdx], samples, samplesBegin,
                                                                                 samplesMid, zeroSamples, zeroSamplesBegin, zeroSamplesMid, candidateDataStorage, settings),
                        () => promotionRight = updateCandidateRegionsOnePromotion(depth + 1, lookaheadLevel + 1, root, ref candidateDataStorage[rightIdx], samples, samplesMid,
                                                                                  samplesEnd, zeroSamples, zeroSamplesMid, zeroSamplesEnd, candidateDataStorage, settings));
                    return promotionLeft | promotionRight;
                }
            }
            return PGL_SPATIAL_SPLIT_KIND.PGL_SPATIAL_SPLIT_NONE;
        }

        public static float getFluenceEnergy(in Signature a, in Signature b, Settings settings)
        {
            return Signature.getFluenceSplitConfidence(a, b, settings.signatureDistanceThreshold);
        }

        static PGL_SPATIAL_SPLIT_KIND checkPromotion(in SubdivisionData root, in SubdivisionData left, in SubdivisionData right, Settings settings)
        {
            if (!settings.enablePromotion)
            {
                return PGL_SPATIAL_SPLIT_KIND.PGL_SPATIAL_SPLIT_NONE;
            }
            float energyLeft = getFluenceEnergy(root.signature, left.signature, settings), energyRight = getFluenceEnergy(root.signature, right.signature, settings);
            // (std::max(a, b) is a where the comparison with a NaN fails)
            float fluenceEnergy = energyLeft < energyRight ? energyRight : energyLeft;
            PGL_SPATIAL_SPLIT_KIND ret = PGL_SPATIAL_SPLIT_KIND.PGL_SPATIAL_SPLIT_NONE;
            if (left.signature.numSamples > settings.minSamplesPromotion && right.signature.numSamples > settings.minSamplesPromotion)
            {
                if (fluenceEnergy > settings.sufficientCriterionThreshold)
                {
                    ret |= PGL_SPATIAL_SPLIT_KIND.PGL_SPATIAL_SPLIT_FLUENCE;
                }
                if (settings.enableAngular && (Signature.getAngularSplitDecision(root.signature, left.signature, settings.angularDistanceThreshold) ||
                                               Signature.getAngularSplitDecision(root.signature, right.signature, settings.angularDistanceThreshold)))
                {
                    ret |= PGL_SPATIAL_SPLIT_KIND.PGL_SPATIAL_SPLIT_ANGULAR;
                }
            }
            return ret;
        }

        void clearSignatures(ref SubdivisionData current, CandidateRegionStorage candidateDataStorage)
        {
            current.signature.clear();
            if (current.hasSplit())
            {
                clearSignatures(ref candidateDataStorage[current.lChildIdx], candidateDataStorage);
                clearSignatures(ref candidateDataStorage[current.lChildIdx + 1UL], candidateDataStorage);
            }
        }

        static byte maxDimension(Vector3 v)
        {
            float largestOfFirstTwo = v.y > v.x ? v.y : v.x;
            return largestOfFirstTwo > v.z ? (byte)(v.y > v.x ? 1 : 0) : (byte)2;
        }

        // Propose a split position based on the sample statistics, returns the split dimension and position
        void proposeSplit(in SampleStatistics stats, out byte splitDim, out float splitPos)
        {
            SampleStatistics s = stats;
            splitDim = maxDimension(s.getVariance());
            splitPos = s.getMean()[splitDim];
        }

        static SampleStatistics computeStats(SampleData[] samples, ulong begin, ulong end)
        {
            SampleStatistics sampleStats = SampleStatistics.Create();
            for (ulong i = begin; i < end; ++i)
            {
                sampleStats.addSample(samples[i].position);
            }
            return sampleStats;
        }

        // (std::partition: the samples below the pivot first; returns the index of the first of the others)
        static ulong pivotSplitSamples(SampleData[] samples, ulong begin, ulong end, byte splitDimension, float pivot)
        {
            ulong first = begin;
            for (ulong i = begin; i < end; ++i)
            {
                if (samples[i].position[splitDimension] < pivot)
                {
                    SampleData moved = samples[i];
                    samples[i] = samples[first];
                    samples[first] = moved;
                    ++first;
                }
            }
            return first;
        }

        static ulong pivotSplitSamples(ZeroValueSampleData[] samples, ulong begin, ulong end, byte splitDimension, float pivot)
        {
            ulong first = begin;
            for (ulong i = begin; i < end; ++i)
            {
                if (samples[i].position[splitDimension] < pivot)
                {
                    ZeroValueSampleData moved = samples[i];
                    samples[i] = samples[first];
                    samples[first] = moved;
                    ++first;
                }
            }
            return first;
        }

        static void OPENPGL_ASSERT(bool condition)
        {
            System.Diagnostics.Debug.Assert(condition);
        }
    }
}
