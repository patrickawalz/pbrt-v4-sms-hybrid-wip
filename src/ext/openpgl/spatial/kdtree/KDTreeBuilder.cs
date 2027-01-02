// Port of Intel Open Path Guiding Library (Open PGL), openpgl/spatial/kdtree/KDTreeBuilder.h, with serial_partitioning of embree's
// common/algorithms/parallel_partition.h
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0
//
// Where the C++ calls embree::parallel_partitioning for ranges of PARALLEL_THRESHOLD samples and more, this port partitions serially (the two halves
// of the tree are still built in parallel, as with tbb::parallel_invoke). The partition is the same set of samples on each side; only their order
// within a side differs, as it does between runs of the parallel partition.

using System;
using System.IO;
using System.Threading.Tasks;
using static openpgl.Common;

namespace openpgl
{
    // std::pair<TRegion, Range>
    public struct RegionAndRange
    {
        public Region first;
        public Range second;

        // (the copy of the pair: the region is a value in the C++)
        public RegionAndRange copy()
        {
            RegionAndRange c = new RegionAndRange();
            c.first = first.copy();
            c.second = second;
            return c;
        }
    }

    public class KDTreePartitionBuilder
    {
        public const PGL_SPATIAL_STRUCTURE_TYPE SPATIAL_STRUCTURE_TYPE = PGL_SPATIAL_STRUCTURE_TYPE.PGL_SPATIAL_STRUCTURE_KDTREE;

        public const ulong PARALLEL_THRESHOLD = 4 * 1024;
        public const ulong PARALLEL_PARTITION_BLOCK_SIZE = 4 * 1024;

        public class Settings
        {
            public ulong minSamples = 100;
            public ulong maxSamples = Config.PGL_TREE_MAX_SAMPLE_PER_LEAF;
            public ulong maxDepth = 32;
            // (SignatureSTreeBuilder.cs) the settings of the illumination-aware subdivision, where the field uses it
            public SignatureSTreeBuilder.Settings illuminationAware = null;

            public void serialize(BinaryWriter stream)
            {
                stream.Write(minSamples);
                stream.Write(maxSamples);
                stream.Write(maxDepth);
            }

            public void deserialize(BinaryReader stream)
            {
                minSamples = stream.ReadUInt64();
                maxSamples = stream.ReadUInt64();
                maxDepth = stream.ReadUInt64();
            }

            public string toString()
            {
                string ss = "KDTreePartitionBuilder::Settings:\n";
                ss += "  minSamples: " + minSamples + "\n";
                ss += "  maxSamples: " + maxSamples + "\n";
                ss += "  maxDepth: " + maxDepth + "\n";
                return ss;
            }

            public bool Equals(Settings b)
            {
                bool equal = true;
                if (minSamples != b.minSamples || maxSamples != b.maxSamples || maxDepth != b.maxDepth)
                {
                    equal = false;
                }
                return equal;
            }
        }

        public void build(KDTree kdTree, BBox bounds, ContainerInternal<SampleData> samples, ConcurrentVector<RegionAndRange> dataStorage, Settings buildSettings)
        {
            kdTree.init(bounds, 4096);
            dataStorage.resize(1);
            dataStorage[0].first = new Region();
            dataStorage[0].first.regionBounds = bounds;
            updateTree(kdTree, samples, dataStorage, buildSettings);
        }

        public void updateTree(KDTree kdTree, ContainerInternal<SampleData> samples, ConcurrentVector<RegionAndRange> dataStorage, Settings buildSettings)
        {
            int numEstLeafs = (int)(dataStorage.size() + (samples.size() * 2) / buildSettings.maxSamples + 32);
            kdTree.m_nodes.reserve((ulong)(4 * numEstLeafs));
            dataStorage.reserve((ulong)(2 * numEstLeafs));
            ref KDNode root = ref kdTree.getRoot();
            SampleStatistics sampleStats = SampleStatistics.Create();
            sampleStats.clear();

            BBox bounds = kdTree.getBounds();
            Range sampleRange = new Range();
            sampleRange.m_begin = 0;
            sampleRange.m_end = samples.size();

            ulong depth = 1;
            if (root.isLeaf())
            {
                // (embree::parallel_reduce over the samples; the integer statistics do not depend on the order of the samples)
                SampleData[] data = samples.data();
                long n = (long)samples.size();
                object mergeLock = new object();
                IntegerSampleStatistics iSampleStats = new IntegerSampleStatistics(bounds);
                Parallel.For<IntegerSampleStatistics>(
                    0, (n + 4095) / 4096, () => new IntegerSampleStatistics(bounds),
                    (long block, ParallelLoopState state, IntegerSampleStatistics stats) =>
                    {
                        long end = std.min(n, (block + 1) * 4096);
                        for (long i = block * 4096; i < end; i++)
                        {
                            stats.addSample(data[i].position);
                        }
                        return stats;
                    },
                    (IntegerSampleStatistics stats) =>
                    {
                        lock (mergeLock)
                        {
                            iSampleStats = IntegerSampleStatistics.merge(iSampleStats, stats);
                        }
                    });
                sampleStats = iSampleStats.getSampleStatistics();
            }
            updateTreeNode(kdTree, 0, 0, depth, bounds, samples, sampleRange, sampleStats, dataStorage, buildSettings);
            kdTree.finalize();
        }

        public void insertTree(KDTree kdTree, ContainerInternal<ZeroValueSampleData> samples, ConcurrentVector<RegionAndRange> dataStorage)
        {
            Range sampleRange = new Range();
            sampleRange.m_begin = 0;
            sampleRange.m_end = samples.size();

            ulong depth = 1;
            insertTreeNode(kdTree, 0, depth, samples, sampleRange, dataStorage);
        }

        public string toString()
        {
            return "KDTreePartitionBuilder\n";
        }

        // embree::serial_partitioning(array, begin, end, is_left)
        ulong pivotSplitSamplesParallel(SampleData[] samples, ulong begin, ulong end, uint8_t splitDimension, float pivot)
        {
            long l = (long)begin;
            long r = (long)end - 1;
            while (true)
            {
                while (l <= r && samples[l].position[splitDimension] < pivot)
                {
                    ++l;
                }
                while (l <= r && !(samples[r].position[splitDimension] < pivot))
                {
                    --r;
                }
                if (r < l)
                {
                    break;
                }
                SampleData tmp = samples[l];
                samples[l] = samples[r];
                samples[r] = tmp;
                l++;
                r--;
            }
            return (ulong)l;
        }

        ulong pivotSplitSamplesParallel(ZeroValueSampleData[] samples, ulong begin, ulong end, uint8_t splitDimension, float pivot)
        {
            long l = (long)begin;
            long r = (long)end - 1;
            while (true)
            {
                while (l <= r && samples[l].position[splitDimension] < pivot)
                {
                    ++l;
                }
                while (l <= r && !(samples[r].position[splitDimension] < pivot))
                {
                    --r;
                }
                if (r < l)
                {
                    break;
                }
                ZeroValueSampleData tmp = samples[l];
                samples[l] = samples[r];
                samples[r] = tmp;
                l++;
                r--;
            }
            return (ulong)l;
        }

        // embree::serial_partitioning(array, begin, end, leftReduction, rightReduction, is_left, reduction_t)
        ulong pivotSplitSamplesWithIntegerStatsParallel(BBox bounds, SampleData[] samples, ulong begin, ulong end, uint8_t splitDimension, float pivot, ref SampleStatistics statsLeft,
                                                        ref SampleStatistics statsRight)
        {
            IntegerSampleStatistics iStatsLeft = new IntegerSampleStatistics(bounds);
            IntegerSampleStatistics iStatsRight = new IntegerSampleStatistics(bounds);
            long l = (long)begin;
            long r = (long)end - 1;
            while (true)
            {
                while (l <= r && samples[l].position[splitDimension] < pivot)
                {
                    iStatsLeft.addSample(samples[l].position);
                    ++l;
                }
                while (l <= r && !(samples[r].position[splitDimension] < pivot))
                {
                    iStatsRight.addSample(samples[r].position);
                    --r;
                }
                if (r < l)
                {
                    break;
                }
                iStatsLeft.addSample(samples[r].position);
                iStatsRight.addSample(samples[l].position);
                SampleData tmp = samples[l];
                samples[l] = samples[r];
                samples[r] = tmp;
                l++;
                r--;
            }
            statsLeft = iStatsLeft.getSampleStatistics();
            statsRight = iStatsRight.getSampleStatistics();
            return (ulong)l;
        }

        static uint8_t maxDimension(Vector3 v)
        {
            return v[v[1] > v[0] ? 1 : 0] > v[2] ? (byte)(v[1] > v[0] ? 1 : 0) : (byte)2;
        }

        void getSplitDimensionAndPosition(in SampleStatistics sampleStats, ref uint8_t splitDim, ref float splitPos)
        {
            Vector3 sampleVariance = sampleStats.variance;
            Vector3 sampleMean = sampleStats.mean;
            Vector3 sampleBoundExtend = sampleStats.sampleBounds.upper - sampleStats.sampleBounds.lower;

            // Spliting the tree node on the axis with the highes sample position variance.
            // In case all three variance dimensions are the same (e.g., [0,0,0]) we perform a split based ont the
            // sample bound extend or in a round robin fashion
            if (sampleVariance[0] == sampleVariance[1] && sampleVariance[1] == sampleVariance[2])
            {
                if (sampleBoundExtend[0] == sampleBoundExtend[1] && sampleBoundExtend[1] == sampleBoundExtend[2])
                {
                    splitDim = (byte)((splitDim + 1) % 3);
                    splitPos = sampleMean[splitDim];
                }
                else
                {
                    splitDim = maxDimension(sampleBoundExtend);
                    splitPos = sampleMean[splitDim];
                }
            }
            else
            {
                splitDim = maxDimension(sampleVariance);
                splitPos = sampleMean[splitDim];
            }
        }

        // (`nodeIdx` is the index of the node in the tree where the C++ has the reference to it)
        void updateTreeNode(KDTree kdTree, ulong nodeIdx, uint8_t parentSplitDim, ulong depth, BBox bounds, ContainerInternal<SampleData> samples, Range sampleRange,
                            SampleStatistics sampleStats, ConcurrentVector<RegionAndRange> dataStorage, Settings buildSettings)
        {
            if (sampleRange.size() <= 0)
            {
                return;
            }

            ref KDNode node = ref kdTree.getNode(nodeIdx);
            byte splitDim = 0;
            float splitPos = 0.0f;

            uint nodeIdsLeft, nodeIdsRight;
            SampleStatistics sampleStatsLeft = SampleStatistics.Create();
            SampleStatistics sampleStatsRight = SampleStatistics.Create();

            // sample bounds for the splitting of a leaf node
            BBox tmpBounds = bounds;

            if (node.isLeaf())
            {
                uint32_t dataIdx = node.getDataIdx();
                ref RegionAndRange regionAndRangeData = ref dataStorage[dataIdx];
                SampleStatistics mergedSampleStats = regionAndRangeData.first.sampleStatistics;
                mergedSampleStats.merge(sampleStats);
                bool validBoundRange = mergedSampleStats.hasValidBoundRange();
                if (validBoundRange && depth < buildSettings.maxDepth && regionAndRangeData.first.sampleStatistics.getNumSamples() + sampleRange.size() > buildSettings.maxSamples)
                {
                    splitDim = parentSplitDim;
                    getSplitDimensionAndPosition(mergedSampleStats, ref splitDim, ref splitPos);

                    // update the sample bound to the measured sampled bound of the current and previous leaf node samples
                    tmpBounds = mergedSampleStats.getSampleBounds();

                    RegionAndRange regionAndRangeDataRight = regionAndRangeData.copy();
                    regionAndRangeData.first.sampleStatistics.clear();
                    regionAndRangeDataRight.first.sampleStatistics.clear();
                    regionAndRangeData.first.numSplits++;
                    regionAndRangeDataRight.first.numSplits++;
                    regionAndRangeData.first.regionBounds.upper[splitDim] = splitPos;
                    regionAndRangeDataRight.first.regionBounds.lower[splitDim] = splitPos;
                    uint rightDataIdx = (uint)dataStorage.grow_by(1);
                    dataStorage[rightDataIdx] = regionAndRangeDataRight;

                    // we need to split the leaf node
                    nodeIdsLeft = kdTree.addChildrenPair();
                    nodeIdsRight = nodeIdsLeft + 1;
                    node.setToInnerNode(splitDim, splitPos, nodeIdsLeft);
                    kdTree.getNode(nodeIdsLeft).setDataNodeIdx(dataIdx);
                    kdTree.getNode(nodeIdsRight).setDataNodeIdx(rightDataIdx);
                    OPENPGL_ASSERT(kdTree.getNode(nodeIdsLeft).isLeaf());
                    OPENPGL_ASSERT(kdTree.getNode(nodeIdsRight).isLeaf());
                }
                else
                {
                    regionAndRangeData.first.sampleStatistics = mergedSampleStats;
                    regionAndRangeData.first.regionPivot = mergedSampleStats.getMean();
                    regionAndRangeData.second = sampleRange;
                    return;
                }
            }
            else
            {
                splitDim = node.getSplitDim();
                splitPos = node.getSplitPivot();
                nodeIdsLeft = node.getLeftChildIdx();
                nodeIdsRight = nodeIdsLeft + 1;
            }

            OPENPGL_ASSERT(!node.isLeaf());
            OPENPGL_ASSERT(sampleRange.size() > 0);

            // TODO: update sample stats
            sampleStatsLeft.clear();
            sampleStatsRight.clear();

            BBox bondsLeft = tmpBounds;
            BBox bondsRight = tmpBounds;
            bondsLeft.upper[splitDim] = splitPos;
            bondsRight.lower[splitDim] = splitPos;

            ulong rPivotItr = 0;
            if (kdTree.getNode(nodeIdsLeft).isLeaf() || kdTree.getNode(nodeIdsRight).isLeaf())
            {
                rPivotItr = pivotSplitSamplesWithIntegerStatsParallel(tmpBounds, samples.data(), sampleRange.m_begin, sampleRange.m_end, splitDim, splitPos, ref sampleStatsLeft,
                                                                      ref sampleStatsRight);
            }
            else
            {
                rPivotItr = pivotSplitSamplesParallel(samples.data(), sampleRange.m_begin, sampleRange.m_end, splitDim, splitPos);
            }
            Range sampleRangeLeft = new Range(sampleRange.m_begin, rPivotItr);
            Range sampleRangeRight = new Range(rPivotItr, sampleRange.m_end);

            // (tbb::parallel_invoke)
            if (sampleRange.size() >= PARALLEL_THRESHOLD)
            {
                SampleStatistics statsLeft = sampleStatsLeft;
                SampleStatistics statsRight = sampleStatsRight;
                Parallel.Invoke(
                    () =>
                    {
                        updateTreeNode(kdTree, nodeIdsLeft, splitDim, depth + 1, bondsLeft, samples, sampleRangeLeft, statsLeft, dataStorage, buildSettings);
                    },
                    () =>
                    {
                        updateTreeNode(kdTree, nodeIdsRight, splitDim, depth + 1, bondsRight, samples, sampleRangeRight, statsRight, dataStorage, buildSettings);
                    });
            }
            else
            {
                updateTreeNode(kdTree, nodeIdsLeft, splitDim, depth + 1, bondsLeft, samples, sampleRangeLeft, sampleStatsLeft, dataStorage, buildSettings);
                updateTreeNode(kdTree, nodeIdsRight, splitDim, depth + 1, bondsRight, samples, sampleRangeRight, sampleStatsRight, dataStorage, buildSettings);
            }
        }

        void insertTreeNode(KDTree kdTree, ulong nodeIdx, ulong depth, ContainerInternal<ZeroValueSampleData> samples, Range sampleRange, ConcurrentVector<RegionAndRange> dataStorage)
        {
            if (sampleRange.size() == 0)
            {
                return;
            }

            ref KDNode node = ref kdTree.getNode(nodeIdx);
            byte splitDim = 0;
            float splitPos = 0.0f;

            uint nodeIdsLeft, nodeIdsRight;

            if (node.isLeaf())
            {
                uint32_t dataIdx = node.getDataIdx();
                ref RegionAndRange regionAndRangeData = ref dataStorage[dataIdx];
                regionAndRangeData.first.sampleStatistics.addNumZeroValueSamples((int)sampleRange.size());
                regionAndRangeData.first.numZeroValueSamples = sampleRange.size();
                // (OPENPGL_RADIANCE_CACHES)
                regionAndRangeData.second.m_is_begin = sampleRange.m_begin;
                regionAndRangeData.second.m_is_end = sampleRange.m_end;
                return;
            }
            else
            {
                splitDim = node.getSplitDim();
                splitPos = node.getSplitPivot();
                nodeIdsLeft = node.getLeftChildIdx();
                nodeIdsRight = nodeIdsLeft + 1;
            }

            OPENPGL_ASSERT(!node.isLeaf());
            OPENPGL_ASSERT(sampleRange.size() > 0);

            ulong rPivotItr = pivotSplitSamplesParallel(samples.data(), sampleRange.m_begin, sampleRange.m_end, splitDim, splitPos);
            Range sampleRangeLeft = new Range(sampleRange.m_begin, rPivotItr);
            Range sampleRangeRight = new Range(rPivotItr, sampleRange.m_end);

            if (sampleRange.size() >= PARALLEL_THRESHOLD)
            {
                Parallel.Invoke(
                    () =>
                    {
                        insertTreeNode(kdTree, nodeIdsLeft, depth + 1, samples, sampleRangeLeft, dataStorage);
                    },
                    () =>
                    {
                        insertTreeNode(kdTree, nodeIdsRight, depth + 1, samples, sampleRangeRight, dataStorage);
                    });
            }
            else
            {
                insertTreeNode(kdTree, nodeIdsLeft, depth + 1, samples, sampleRangeLeft, dataStorage);
                insertTreeNode(kdTree, nodeIdsRight, depth + 1, samples, sampleRangeRight, dataStorage);
            }
        }
    }
}
