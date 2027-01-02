// Port of Intel Open Path Guiding Library (Open PGL), openpgl/spatial/kdtree/KDTree.h
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using static openpgl.Common;

namespace openpgl
{
    public struct KDNode
    {
        public const int ESPlitDimX = 0;
        public const int ESPlitDimY = 1;
        public const int ESPlitDimZ = 2;
        public const int ELeafNode = 3;

        public float splitPosition;
        public uint splitDimAndNodeIdx;

        /////////////////////////////
        // Child node functions
        /////////////////////////////
        public bool isChild()
        {
            return (splitDimAndNodeIdx >> 30) < ELeafNode;
        }

        public void setLeftChildIdx(uint32_t idx)
        {
            OPENPGL_ASSERT(idx < (1U << 31));
            OPENPGL_ASSERT((splitDimAndNodeIdx & (3U << 30)) != (3U << 30));
            OPENPGL_ASSERT((splitDimAndNodeIdx >> 30) != 3);
            OPENPGL_ASSERT(!isLeaf());

            splitDimAndNodeIdx = ((splitDimAndNodeIdx >> 30) << 30) | idx;
            OPENPGL_ASSERT(idx == getLeftChildIdx());
        }

        public uint getLeftChildIdx()
        {
            OPENPGL_ASSERT((splitDimAndNodeIdx & (3U << 30)) != (3U << 30));
            OPENPGL_ASSERT((splitDimAndNodeIdx >> 30) != 3);
            OPENPGL_ASSERT(!isLeaf());

            return (splitDimAndNodeIdx << 2) >> 2;
        }

        /////////////////////////////
        // Inner node functions
        /////////////////////////////
        public void setToInnerNode(uint8_t _splitDim, float _splitPos, uint32_t _leftChildIdx)
        {
            splitPosition = _splitPos;
            splitDimAndNodeIdx = 0;
            splitDimAndNodeIdx = ((uint32_t)_splitDim << 30);
            splitDimAndNodeIdx = ((splitDimAndNodeIdx >> 30) << 30) | _leftChildIdx;
            OPENPGL_ASSERT(_splitDim == getSplitDim());
            OPENPGL_ASSERT(_leftChildIdx == getLeftChildIdx());
        }

        /////////////////////////////
        // Leaf node functions
        /////////////////////////////
        public void setLeaf()
        {
            splitDimAndNodeIdx = (3U << 30);
            OPENPGL_ASSERT(isLeaf());
        }

        public bool isLeaf()
        {
            return (splitDimAndNodeIdx >> 30) == 3;
        }

        public void setChildNodeIdx(uint32_t idx)
        {
            OPENPGL_ASSERT(idx < (1U << 31));
            OPENPGL_ASSERT((splitDimAndNodeIdx & (3U << 30)) != (3U << 30));
            OPENPGL_ASSERT((splitDimAndNodeIdx >> 30) != 3);
            OPENPGL_ASSERT(!isLeaf());

            splitDimAndNodeIdx = ((splitDimAndNodeIdx >> 30) << 30) | idx;
            OPENPGL_ASSERT(idx == getLeftChildIdx());
        }

        public void setDataNodeIdx(uint32_t idx)
        {
            OPENPGL_ASSERT(idx < (1U << 31));  // checks if the idx is in the right range
            setLeaf();
            splitDimAndNodeIdx = ((splitDimAndNodeIdx >> 30) << 30) | idx;
            OPENPGL_ASSERT(isLeaf());
            OPENPGL_ASSERT(getDataIdx() == idx);
        }

        public uint getDataIdx()
        {
            OPENPGL_ASSERT(isLeaf());
            return (splitDimAndNodeIdx << 2) >> 2;
        }

        /////////////////////////////
        // Split dimension functions
        /////////////////////////////
        public byte getSplitDim()
        {
            return (byte)(splitDimAndNodeIdx >> 30);
        }

        public void setSplitDim(uint8_t splitAxis)
        {
            OPENPGL_ASSERT(splitAxis < ELeafNode);
            splitDimAndNodeIdx = ((uint32_t)splitAxis << 30);
            OPENPGL_ASSERT(splitAxis == getSplitDim());
        }

        public float getSplitPivot()
        {
            return splitPosition;
        }

        public void setSplitPivot(float pos)
        {
            splitPosition = pos;
        }

        public void serialize(BinaryWriter stream)
        {
            stream.Write(splitPosition);
            stream.Write(splitDimAndNodeIdx);
        }

        public void deserialize(BinaryReader stream)
        {
            splitPosition = stream.ReadSingle();
            splitDimAndNodeIdx = stream.ReadUInt32();
        }

        public bool Equals(KDNode b)
        {
            bool equal = true;
            if (splitPosition != b.splitPosition || isLeaf() != b.isLeaf())
            {
                equal = false;
            }
            if (!isLeaf())
            {
                if (getSplitDim() != b.getSplitDim() || getLeftChildIdx() != b.getLeftChildIdx())
                {
                    equal = false;
                }
            }
            else
            {
                if (getDataIdx() != b.getDataIdx())
                {
                    equal = false;
                }
            }
            return equal;
        }
    }

    // (struct KDTreeLet { KDNode nodes[8]; }: the tree lets are kept in one array of nodes, eight to a tree let)
    public class KDTree
    {
        public const int TreeLetSize = 8;

        public void init(BBox bounds, ulong numNodesReseve = 0)
        {
            m_bounds = bounds;
            m_nodes.clear();
            if (numNodesReseve > 0)
            {
                m_nodes.reserve(numNodesReseve);
            }
            clear();
            m_isInit = true;
        }

        public void clear()
        {
            m_nodes.resize(1);
            m_nodes[0].setLeaf();
            m_nodes[0].setDataNodeIdx(0);
        }

        public ref KDNode getRoot()
        {
            return ref getNode(0);
        }

        public ref KDNode getNode(ulong idx)
        {
            // OPENPGL_ASSERT( m_isInit );
            OPENPGL_ASSERT(m_nodes.size() > idx);
            return ref m_nodes[idx];
        }

        public ulong getNumNodes()
        {
            return m_nodes.size();
        }

        public uint addChildrenPair()
        {
            return (uint)m_nodes.grow_by(2);
        }

        public BBox getBounds()
        {
            return m_bounds;
        }

        public void rearrangeNodeForCompare(KDNode node, int idx, List<KDNode> newNodes, List<uint32_t> dataStorageIndices)
        {
            if (!node.isLeaf())
            {
                uint32_t leftIdx = node.getLeftChildIdx();
                KDNode nodeLeft = m_nodes[leftIdx];
                KDNode nodeRight = m_nodes[leftIdx + 1];
                uint newIdx = (uint)newNodes.Count;
                KDNode changed = newNodes[idx];
                changed.setLeftChildIdx(newIdx);
                newNodes[idx] = changed;
                newNodes.Add(nodeLeft);
                newNodes.Add(nodeRight);
                rearrangeNodeForCompare(nodeLeft, (int)newIdx, newNodes, dataStorageIndices);
                rearrangeNodeForCompare(nodeRight, (int)newIdx + 1, newNodes, dataStorageIndices);
            }
            else
            {
                uint32_t dataIdx = node.getDataIdx();
                uint newDataIdx = (uint)dataStorageIndices.Count;
                dataStorageIndices.Add(dataIdx);
                KDNode changed = newNodes[idx];
                changed.setDataNodeIdx(newDataIdx);
                newNodes[idx] = changed;
            }
        }

        public void rearrangeNodesForCompare(List<KDNode> newNodes, List<uint32_t> dataStorageIndices)
        {
            if (m_nodes.size() > 0)
            {
                KDNode root = m_nodes[0];
                newNodes.Add(root);
                rearrangeNodeForCompare(root, 0, newNodes, dataStorageIndices);
            }
        }

        public void finalize()
        {
            m_nodesPtr = null;
            ulong nNodes = m_nodes.size();
            if (nNodes > 0)
            {
                m_nodesPtr = new KDNode[nNodes];
                for (uint32_t n = 0; n < nNodes; n++)
                {
                    m_nodesPtr[n] = m_nodes[n];
                }
                buildTreeLets();
            }
        }

        public void buildTreeLets()
        {
            m_treeLets = null;
            m_numTreeLets = 0;

            List<KDNode> treeLets = new List<KDNode>();
            addTreeLet(treeLets);
            insertNode(m_nodesPtr[0], 0, 0, 0, treeLets);

            m_numTreeLets = treeLets.Count / TreeLetSize;
            m_treeLets = treeLets.ToArray();
        }

        // (treeLets.push_back(KDTreeLet()))
        static void addTreeLet(List<KDNode> treeLets)
        {
            for (int i = 0; i < TreeLetSize; i++)
            {
                treeLets.Add(new KDNode());
            }
        }

        static void setTreeLetLeftChildIdx(List<KDNode> treeLets, uint treeLetIdx, uint nodeIdx, uint idx)
        {
            int at = (int)(treeLetIdx * TreeLetSize + nodeIdx);
            KDNode changed = treeLets[at];
            changed.setLeftChildIdx(idx);
            treeLets[at] = changed;
        }

        public uint32_t insertNode(KDNode node, uint32_t nodeIdx, uint32_t treeLetIdx, uint32_t treeDepth, List<KDNode> treeLets)
        {
            uint32_t treeLetLevel = treeDepth % 3;
            uint32_t globalNodeId = (treeLetIdx * 8) + nodeIdx;
            treeLets[(int)(treeLetIdx * TreeLetSize + nodeIdx)] = node;
            if (!node.isLeaf())
            {
                if (treeLetLevel == 0)
                {
                    uint32_t childIdx = node.getLeftChildIdx();
                    uint32_t newChildIdx = insertNode(m_nodesPtr[childIdx], 1, treeLetIdx, treeDepth + 1, treeLets);
                    insertNode(m_nodesPtr[childIdx + 1], 2, treeLetIdx, treeDepth + 1, treeLets);
                    setTreeLetLeftChildIdx(treeLets, treeLetIdx, nodeIdx, newChildIdx);
                }
                else if (treeLetLevel == 1)
                {
                    if (nodeIdx == 1)
                    {
                        uint32_t childIdx = node.getLeftChildIdx();
                        uint32_t newChildIdx = insertNode(m_nodesPtr[childIdx], 3, treeLetIdx, treeDepth + 1, treeLets);
                        insertNode(m_nodesPtr[childIdx + 1], 4, treeLetIdx, treeDepth + 1, treeLets);
                        setTreeLetLeftChildIdx(treeLets, treeLetIdx, nodeIdx, newChildIdx);
                    }
                    else if (nodeIdx == 2)
                    {
                        uint32_t childIdx = node.getLeftChildIdx();
                        uint32_t newChildIdx = insertNode(m_nodesPtr[childIdx], 5, treeLetIdx, treeDepth + 1, treeLets);
                        insertNode(m_nodesPtr[childIdx + 1], 6, treeLetIdx, treeDepth + 1, treeLets);
                        setTreeLetLeftChildIdx(treeLets, treeLetIdx, nodeIdx, newChildIdx);
                    }
                    else
                    {
                        OPENPGL_ASSERT(false);
                    }
                }
                else
                {
                    uint32_t childIdx = node.getLeftChildIdx();
                    addTreeLet(treeLets);
                    addTreeLet(treeLets);
                    uint leftTreeLetIdx = (uint)(treeLets.Count / TreeLetSize) - 2;
                    insertNode(m_nodesPtr[childIdx], 0, leftTreeLetIdx, treeDepth + 1, treeLets);
                    insertNode(m_nodesPtr[childIdx + 1], 0, leftTreeLetIdx + 1, treeDepth + 1, treeLets);
                    setTreeLetLeftChildIdx(treeLets, treeLetIdx, nodeIdx, leftTreeLetIdx);
                }
            }
            return globalNodeId;
        }

        public uint32_t getDataIdxAtPos(Vector3 pos)
        {
            OPENPGL_ASSERT(m_isInit);

            KDNode[] treeLets = m_treeLets;
            uint treeIdx = 0;
            uint nodeIdx = 0;
            uint depth = 0;
            uint treeLet = treeIdx * TreeLetSize;
            while (!treeLets[treeLet + nodeIdx].isLeaf())
            {
                uint8_t splitDim = treeLets[treeLet + nodeIdx].getSplitDim();
                uint32_t childIdx = treeLets[treeLet + nodeIdx].getLeftChildIdx();
                float pivot = treeLets[treeLet + nodeIdx].getSplitPivot();

                if (depth % 3 == 2)
                {
                    nodeIdx = 0;
                    treeIdx = childIdx;
                    treeIdx += pos[splitDim] >= pivot ? 1u : 0u;
                    treeLet = treeIdx * TreeLetSize;
                }
                else
                {
                    nodeIdx = childIdx - (treeIdx * 8);
                    nodeIdx += pos[splitDim] >= pivot ? 1u : 0u;
                }
                depth++;
            }
            return treeLets[treeLet + nodeIdx].getDataIdx();
        }

        public uint32_t getMaxNodeDepth(KDNode node)
        {
            if (node.isLeaf())
            {
                return 1;
            }
            else
            {
                uint32_t leftNodeId = node.getLeftChildIdx();
                uint32_t leftMaxNodeDepth = getMaxNodeDepth(m_nodes[leftNodeId]);
                uint32_t rightMaxNodeDepth = getMaxNodeDepth(m_nodes[leftNodeId + 1]);
                return 1 + std.max(leftMaxNodeDepth, rightMaxNodeDepth);
            }
        }

        public uint getMaxTreeDepth()
        {
            if (m_nodes.size() > 0)
            {
                return getMaxNodeDepth(m_nodes[0]);
            }
            return 0;
        }

        static string boundsString(BBox b)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            return "[(" + b.lower.x.ToString("G5", c) + ", " + b.lower.y.ToString("G5", c) + ", " + b.lower.z.ToString("G5", c) + "); (" + b.upper.x.ToString("G5", c) + ", " +
                   b.upper.y.ToString("G5", c) + ", " + b.upper.z.ToString("G5", c) + ")]";
        }

        public string toString()
        {
            string ss = "KDTree::\n";
            ss += "  isInit: " + (m_isInit ? "1" : "0") + "\n";
            ss += "  bounds: " + boundsString(m_bounds) + "\n";
            ss += "  maxDepth: " + getMaxTreeDepth() + "\n";
            ss += "  numNodes: " + m_nodes.size() + "\n";
            return ss;
        }

        public void exportKDTreeStructureToObj(string objFileName)
        {
            using (StreamWriter objFile = new StreamWriter(objFileName))
            {
                BBox rootBBox = m_bounds;
                KDNode root = getRoot();
                uint vertexOffset = 0;
                exportKDNodeToObj(objFile, root, rootBBox, ref vertexOffset);
            }
        }

        static void writeBox(StreamWriter objFile, BBox bbox, ref uint vertexIDOffset)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            string lx = bbox.lower[0].ToString(c), ly = bbox.lower[1].ToString(c), lz = bbox.lower[2].ToString(c);
            string ux = bbox.upper[0].ToString(c), uy = bbox.upper[1].ToString(c), uz = bbox.upper[2].ToString(c);
            objFile.Write("v " + lx + "\t" + ly + "\t" + lz + "\n");
            objFile.Write("v " + lx + "\t" + uy + "\t" + lz + "\n");
            objFile.Write("v " + ux + "\t" + uy + "\t" + lz + "\n");
            objFile.Write("v " + ux + "\t" + ly + "\t" + lz + "\n");

            objFile.Write("v " + lx + "\t" + ly + "\t" + uz + "\n");
            objFile.Write("v " + lx + "\t" + uy + "\t" + uz + "\n");
            objFile.Write("v " + ux + "\t" + uy + "\t" + uz + "\n");
            objFile.Write("v " + ux + "\t" + ly + "\t" + uz + "\n");

            uint o = vertexIDOffset + 1;
            objFile.Write("f " + (o + 0) + "\t" + (o + 1) + "\t" + (o + 2) + "\t" + (o + 3) + "\n");
            objFile.Write("f " + (o + 7) + "\t" + (o + 6) + "\t" + (o + 5) + "\t" + (o + 4) + "\n");

            objFile.Write("f " + (o + 0) + "\t" + (o + 3) + "\t" + (o + 7) + "\t" + (o + 4) + "\n");
            objFile.Write("f " + (o + 5) + "\t" + (o + 6) + "\t" + (o + 2) + "\t" + (o + 1) + "\n");

            objFile.Write("f " + (o + 5) + "\t" + (o + 1) + "\t" + (o + 0) + "\t" + (o + 4) + "\n");
            objFile.Write("f " + (o + 7) + "\t" + (o + 3) + "\t" + (o + 2) + "\t" + (o + 6) + "\n");

            vertexIDOffset += 8;
        }

        public void exportKDNodeToObj(StreamWriter objFile, KDNode node, BBox bbox, ref uint32_t vertexIDOffset)
        {
            if (!node.isLeaf())
            {
                uint32_t leftNodeId = node.getLeftChildIdx();
                uint8_t splitDim = node.getSplitDim();
                float splitPosition = node.getSplitPivot();

                BBox bboxLeft = bbox;
                bboxLeft.upper[splitDim] = splitPosition;
                BBox bboxRight = bbox;
                bboxRight.lower[splitDim] = splitPosition;

                KDNode nodeLeft = m_nodes[leftNodeId];
                KDNode nodeRight = m_nodes[leftNodeId + 1];

                exportKDNodeToObj(objFile, nodeLeft, bboxLeft, ref vertexIDOffset);
                exportKDNodeToObj(objFile, nodeRight, bboxRight, ref vertexIDOffset);
            }
            else
            {
                uint32_t leafNodeId = node.getDataIdx();
                objFile.Write("# KDLeafNode" + leafNodeId + "\n");
                writeBox(objFile, bbox, ref vertexIDOffset);
            }
        }

        // (exportSampleBoundsToObj and exportSampleBoundToObj: `sampleBound` gives the bounds of the samples of the region of a leaf)
        public void exportSampleBoundsToObj(string objFileName, Func<uint, BBox> sampleBound)
        {
            using (StreamWriter objFile = new StreamWriter(objFileName))
            {
                BBox rootBBox = m_bounds;
                KDNode root = getRoot();
                uint vertexOffset = 0;
                exportSampleBoundToObj(objFile, root, rootBBox, ref vertexOffset, sampleBound);
            }
        }

        public void exportSampleBoundToObj(StreamWriter objFile, KDNode node, BBox bbox, ref uint vertexIDOffset, Func<uint, BBox> sampleBound)
        {
            if (!node.isLeaf())
            {
                uint32_t leftNodeId = node.getLeftChildIdx();
                uint8_t splitDim = node.getSplitDim();
                float splitPosition = node.getSplitPivot();

                BBox bboxLeft = bbox;
                bboxLeft.upper[splitDim] = splitPosition;
                BBox bboxRight = bbox;
                bboxRight.lower[splitDim] = splitPosition;

                KDNode nodeLeft = m_nodes[leftNodeId];
                KDNode nodeRight = m_nodes[leftNodeId + 1];

                exportSampleBoundToObj(objFile, nodeLeft, bboxLeft, ref vertexIDOffset, sampleBound);
                exportSampleBoundToObj(objFile, nodeRight, bboxRight, ref vertexIDOffset, sampleBound);
            }
            else
            {
                uint32_t leafNodeId = node.getDataIdx();
                objFile.Write("# SampleBound" + leafNodeId + "\n");
                writeBox(objFile, sampleBound(leafNodeId), ref vertexIDOffset);
            }
        }

        public void serialize(BinaryWriter stream)
        {
            stream.Write(m_isInit);
            write(stream, m_bounds);
            ulong num_nodes = m_nodes.size();
            stream.Write(num_nodes);
            for (ulong n = 0; n < num_nodes; n++)
            {
                m_nodes[n].serialize(stream);
            }
        }

        public void deserialize(BinaryReader stream)
        {
            m_isInit = stream.ReadBoolean();
            m_bounds = readBBox(stream);
            ulong num_nodes = stream.ReadUInt64();
            m_nodes.reserve(num_nodes);
            m_nodesPtr = new KDNode[num_nodes];
            for (ulong n = 0; n < num_nodes; n++)
            {
                KDNode node = new KDNode();
                node.deserialize(stream);
                m_nodes.push_back(node);
                m_nodesPtr[n] = node;
            }
            if (num_nodes > 0)
            {
                buildTreeLets();
            }
        }

        public bool Equals(KDTree b)
        {
            bool equal = true;
            if (m_isInit != b.m_isInit || m_bounds.lower.x != b.m_bounds.lower.x || m_bounds.lower.y != b.m_bounds.lower.y || m_bounds.lower.z != b.m_bounds.lower.z ||
                m_bounds.upper.x != b.m_bounds.upper.x || m_bounds.upper.y != b.m_bounds.upper.y || m_bounds.upper.z != b.m_bounds.upper.z || m_numTreeLets != b.m_numTreeLets)
            {
                equal = false;
            }

            if (m_nodes.size() == b.m_nodes.size())
            {
                for (uint32_t n = 0; n < m_nodes.size(); n++)
                {
                    if (!m_nodes[n].Equals(b.m_nodes[n]))
                    {
                        equal = false;
                    }
                }
            }
            else
            {
                equal = false;
            }

            return equal;
        }

        public int calculateMaxDepth(KDNode node)
        {
            if (node.isLeaf())
            {
                return 1;
            }
            else
            {
                int childIdxLeft = (int)node.getLeftChildIdx();
                int depthLeft = calculateMaxDepth(m_nodes[(ulong)childIdxLeft]);
                int depthRight = calculateMaxDepth(m_nodes[(ulong)childIdxLeft + 1]);
                return 1 + std.max(depthLeft, depthRight);
            }
        }

        public KDTreeStatistics getStatistics()
        {
            KDTreeStatistics treeStats = new KDTreeStatistics();
            treeStats.maxDepth = (ulong)calculateMaxDepth(m_nodes[0]);
            treeStats.numberOfNodes = m_nodes.size();
            treeStats.sizePerNode = 8;
            treeStats.numberOfReservedNodes = m_nodes.capacity();
            treeStats.sizeAllNodesUsed = m_nodes.size() * 8;
            treeStats.sizeAllNodesReserved = m_nodes.capacity() * 8;
            return treeStats;
        }

        public bool m_isInit = false;

        // bounds of the spatial region covered by the KDTree (embree::empty)
        public BBox m_bounds = new BBox(new Vector3(float.PositiveInfinity), new Vector3(float.NegativeInfinity));

        // node storage used during build
        public ConcurrentVector<KDNode> m_nodes = new ConcurrentVector<KDNode>();

        // node storage used during querying
        public KDNode[] m_nodesPtr = null;

        public KDNode[] m_treeLets = null;
        public int m_numTreeLets = 0;
    }
}
