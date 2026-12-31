// Port of nanoflann (https://github.com/jlblancoc/nanoflann), nanoflann.hpp as shipped with Intel Open PGL (third-party/nanoflann): the
// parts that Open PGL uses, which are KDTreeSingleIndexAdaptor over L2_Simple_Adaptor<float> with three dimensions, its build
// (KDTreeBaseClass::divideTree, middleSplit_, planeSplit, computeMinMax), knnSearch (findNeighbors, searchLevel, computeInitialDistances)
// and KNNResultSet. Not ported: the other metrics, the radius search, the dynamic index, the Eigen adaptor, saving and loading.
//
// /***********************************************************************
//  * Software License Agreement (BSD License)
//  *
//  * Copyright 2008-2009  Marius Muja (mariusm@cs.ubc.ca). All rights reserved.
//  * Copyright 2008-2009  David G. Lowe (lowe@cs.ubc.ca). All rights reserved.
//  * Copyright 2011-2022  Jose Luis Blanco (joseluisblancoc@gmail.com).
//  *   All rights reserved.
//  *
//  * THE BSD LICENSE
//  *
//  * Redistribution and use in source and binary forms, with or without
//  * modification, are permitted provided that the following conditions
//  * are met:
//  *
//  * 1. Redistributions of source code must retain the above copyright
//  *    notice, this list of conditions and the following disclaimer.
//  * 2. Redistributions in binary form must reproduce the above copyright
//  *    notice, this list of conditions and the following disclaimer in the
//  *    documentation and/or other materials provided with the distribution.
//  *
//  * THIS SOFTWARE IS PROVIDED BY THE AUTHOR ``AS IS'' AND ANY EXPRESS OR
//  * IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES
//  * OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED.
//  * IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR ANY DIRECT, INDIRECT,
//  * INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT
//  * NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
//  * DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
//  * THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
//  * (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF
//  * THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
//  *************************************************************************/

using System;

namespace nanoflann
{
    // What the index asks of the set of points (the "dataset adaptor" of nanoflann; kdtree_get_bbox returns false in Open PGL and is left out:
    // the index computes the bounding box)
    public interface IDataSource
    {
        ulong kdtree_get_point_count();

        float kdtree_get_pt(ulong idx, ulong dim);
    }

    // KNNResultSet<float, uint32_t>
    public unsafe struct KNNResultSet
    {
        uint* indices;
        float* dists;
        ulong capacity;
        ulong count;

        public KNNResultSet(ulong capacity_)
        {
            indices = null;
            dists = null;
            capacity = capacity_;
            count = 0;
        }

        public void init(uint* indices_, float* dists_)
        {
            indices = indices_;
            dists = dists_;
            count = 0;
            if (capacity != 0)
            {
                dists[capacity - 1] = float.MaxValue;
            }
        }

        public ulong size()
        {
            return count;
        }

        public bool full()
        {
            return count == capacity;
        }

        // Called during search to add an element matching the criteria.
        // return true if the search should be continued, false if the results are sufficient
        public bool addPoint(float dist, uint index)
        {
            ulong i;
            for (i = count; i > 0; --i)
            {
                if (dists[i - 1] > dist)
                {
                    if (i < capacity)
                    {
                        dists[i] = dists[i - 1];
                        indices[i] = indices[i - 1];
                    }
                }
                else
                {
                    break;
                }
            }
            if (i < capacity)
            {
                dists[i] = dist;
                indices[i] = index;
            }
            if (count < capacity)
            {
                count++;
            }

            // tell caller that the search shall continue
            return true;
        }

        public float worstDist()
        {
            return dists[capacity - 1];
        }
    }

    // L2_Simple_Adaptor<float, DataSource>
    public struct L2_Simple_Adaptor
    {
        public IDataSource data_source;

        public L2_Simple_Adaptor(IDataSource _data_source)
        {
            data_source = _data_source;
        }

        public unsafe float evalMetric(float* a, uint b_idx, ulong size)
        {
            float result = 0.0f;
            for (ulong i = 0; i < size; ++i)
            {
                float diff = a[i] - data_source.kdtree_get_pt(b_idx, i);
                result += diff * diff;
            }
            return result;
        }

        public float accum_dist(float a, float b, ulong dim)
        {
            return (a - b) * (a - b);
        }
    }

    // Parameters
    public struct KDTreeSingleIndexAdaptorParams
    {
        public KDTreeSingleIndexAdaptorParams(ulong _leaf_max_size = 10)
        {
            leaf_max_size = _leaf_max_size;
        }

        public ulong leaf_max_size;
    }

    // Search options for KDTreeSingleIndexAdaptor::findNeighbors()
    public struct SearchParams
    {
        public SearchParams(int checks_IGNORED_ = 32, float eps_ = 0, bool sorted_ = true)
        {
            checks = checks_IGNORED_;
            eps = eps_;
            sorted = sorted_;
        }

        public int checks;  // Ignored parameter (Kept for compatibility with the FLANN interface).
        public float eps;  // search for eps-approximate neighbours (default: 0)
        public bool sorted;  // only for radius search, require neighbours sorted by distance (default: true)
    }

    // KDTreeSingleIndexAdaptor<L2_Simple_Adaptor<float, DataSource>, DataSource, 3> with its base class KDTreeBaseClass
    public sealed unsafe class KDTreeSingleIndexAdaptor
    {
        public const int DIM = 3;

        // Array of indices to vectors in the dataset.
        uint[] vAcc = new uint[0];

        // (the union of the C++ node: lr for a leaf, sub for the others)
        sealed class Node
        {
            // Indices of points in leaf node
            public ulong left, right;
            // Dimension used for subdivision.
            public int divfeat;
            // The values used for subdivision.
            public float divlow, divhigh;
            // Child nodes (both=nullptr mean its a leaf node)
            public Node child1, child2;
        }

        struct Interval
        {
            public float low, high;
        }

        // (BoundingBox: std::array<Interval, 3>, copied by value)
        struct BoundingBox
        {
            public Interval i0, i1, i2;

            public Interval this[int i]
            {
                get
                {
                    return i == 0 ? i0 : (i == 1 ? i1 : i2);
                }
                set
                {
                    if (i == 0)
                    {
                        i0 = value;
                    }
                    else if (i == 1)
                    {
                        i1 = value;
                    }
                    else
                    {
                        i2 = value;
                    }
                }
            }

            public void setLow(int i, float low)
            {
                Interval interval = this[i];
                interval.low = low;
                this[i] = interval;
            }

            public void setHigh(int i, float high)
            {
                Interval interval = this[i];
                interval.high = high;
                this[i] = interval;
            }
        }

        Node root_node;

        ulong m_leaf_max_size;

        ulong m_size;  // Number of current points in the dataset
        ulong m_size_at_index_build;  // Number of points in the dataset when the index was built
        int dim;  // Dimensionality of each data point

        // The KD-tree used to find neighbours
        BoundingBox root_bbox;

        // The dataset used by this index
        readonly IDataSource dataset;  // The source of our data

        readonly KDTreeSingleIndexAdaptorParams index_params;

        L2_Simple_Adaptor distance;

        // KDTree constructor
        public KDTreeSingleIndexAdaptor(int dimensionality, IDataSource inputData, KDTreeSingleIndexAdaptorParams params_)
        {
            dataset = inputData;
            index_params = params_;
            distance = new L2_Simple_Adaptor(inputData);
            init(dimensionality, params_);
        }

        void init(int dimensionality, KDTreeSingleIndexAdaptorParams params_)
        {
            root_node = null;
            m_size = dataset.kdtree_get_point_count();
            m_size_at_index_build = m_size;
            dim = dimensionality;
            if (DIM > 0)
            {
                dim = DIM;
            }
            m_leaf_max_size = params_.leaf_max_size;

            buildIndex();
        }

        // Builds the index
        public void buildIndex()
        {
            m_size = dataset.kdtree_get_point_count();
            m_size_at_index_build = m_size;
            init_vind();
            root_node = null;
            m_size_at_index_build = m_size;
            if (m_size == 0)
            {
                return;
            }
            computeBoundingBox(ref root_bbox);
            root_node = divideTree(0, m_size, ref root_bbox);  // construct the tree
        }

        // Returns number of points in dataset
        public ulong size()
        {
            return m_size;
        }

        // Helper accessor to the dataset points
        float dataset_get(uint element, int component)
        {
            return dataset.kdtree_get_pt(element, (ulong)component);
        }

        void computeMinMax(ulong ind, ulong count, int element, out float min_elem, out float max_elem)
        {
            min_elem = dataset_get(vAcc[ind], element);
            max_elem = min_elem;
            for (ulong i = 1; i < count; ++i)
            {
                float val = dataset_get(vAcc[ind + i], element);
                if (val < min_elem)
                {
                    min_elem = val;
                }
                if (val > max_elem)
                {
                    max_elem = val;
                }
            }
        }

        // Create a tree node that subdivides the list of vecs from vind[first] to vind[last]. The routine is called recursively on each sublist.
        Node divideTree(ulong left, ulong right, ref BoundingBox bbox)
        {
            Node node = new Node();

            /* If too few exemplars remain, then make this a leaf node. */
            if ((right - left) <= m_leaf_max_size)
            {
                node.child1 = node.child2 = null; /* Mark as leaf node. */
                node.left = left;
                node.right = right;

                // compute bounding-box of leaf points
                for (int i = 0; i < DIM; ++i)
                {
                    bbox.setLow(i, dataset_get(vAcc[left], i));
                    bbox.setHigh(i, dataset_get(vAcc[left], i));
                }
                for (ulong k = left + 1; k < right; ++k)
                {
                    for (int i = 0; i < DIM; ++i)
                    {
                        if (bbox[i].low > dataset_get(vAcc[k], i))
                        {
                            bbox.setLow(i, dataset_get(vAcc[k], i));
                        }
                        if (bbox[i].high < dataset_get(vAcc[k], i))
                        {
                            bbox.setHigh(i, dataset_get(vAcc[k], i));
                        }
                    }
                }
            }
            else
            {
                ulong idx;
                int cutfeat;
                float cutval;
                middleSplit_(left, right - left, out idx, out cutfeat, out cutval, bbox);

                node.divfeat = cutfeat;

                BoundingBox left_bbox = bbox;
                left_bbox.setHigh(cutfeat, cutval);
                node.child1 = divideTree(left, left + idx, ref left_bbox);

                BoundingBox right_bbox = bbox;
                right_bbox.setLow(cutfeat, cutval);
                node.child2 = divideTree(left + idx, right, ref right_bbox);

                node.divlow = left_bbox[cutfeat].high;
                node.divhigh = right_bbox[cutfeat].low;

                for (int i = 0; i < DIM; ++i)
                {
                    bbox.setLow(i, MathF.Min(left_bbox[i].low, right_bbox[i].low));
                    bbox.setHigh(i, MathF.Max(left_bbox[i].high, right_bbox[i].high));
                }
            }

            return node;
        }

        void middleSplit_(ulong ind, ulong count, out ulong index, out int cutfeat, out float cutval, BoundingBox bbox)
        {
            const float EPS = 0.00001f;
            float max_span = bbox[0].high - bbox[0].low;
            for (int i = 1; i < DIM; ++i)
            {
                float span = bbox[i].high - bbox[i].low;
                if (span > max_span)
                {
                    max_span = span;
                }
            }
            float max_spread = -1;
            cutfeat = 0;
            for (int i = 0; i < DIM; ++i)
            {
                float span = bbox[i].high - bbox[i].low;
                if (span > (1 - EPS) * max_span)
                {
                    float min_elem_, max_elem_;
                    computeMinMax(ind, count, i, out min_elem_, out max_elem_);
                    float spread = max_elem_ - min_elem_;
                    if (spread > max_spread)
                    {
                        cutfeat = i;
                        max_spread = spread;
                    }
                }
            }
            // split in the middle
            float split_val = (bbox[cutfeat].low + bbox[cutfeat].high) / 2;
            float min_elem, max_elem;
            computeMinMax(ind, count, cutfeat, out min_elem, out max_elem);

            if (split_val < min_elem)
            {
                cutval = min_elem;
            }
            else if (split_val > max_elem)
            {
                cutval = max_elem;
            }
            else
            {
                cutval = split_val;
            }

            ulong lim1, lim2;
            planeSplit(ind, count, cutfeat, ref cutval, out lim1, out lim2);

            if (lim1 > count / 2)
            {
                index = lim1;
            }
            else if (lim2 < count / 2)
            {
                index = lim2;
            }
            else
            {
                index = count / 2;
            }
        }

        // Subdivide the list of points by a plane perpendicular on axe corresponding to the 'cutfeat' dimension at 'cutval' position.
        //
        // On return:
        // dataset[ind[0..lim1-1]][cutfeat]<cutval
        // dataset[ind[lim1..lim2-1]][cutfeat]==cutval
        // dataset[ind[lim2..count]][cutfeat]>cutval
        void planeSplit(ulong ind, ulong count, int cutfeat, ref float cutval, out ulong lim1, out ulong lim2)
        {
            /* Move vector indices for left subtree to front of list. */
            ulong left = 0;
            ulong right = count - 1;
            for (;;)
            {
                while (left <= right && dataset_get(vAcc[ind + left], cutfeat) < cutval)
                {
                    ++left;
                }
                while (right != 0 && left <= right && dataset_get(vAcc[ind + right], cutfeat) >= cutval)
                {
                    --right;
                }
                if (left > right || right == 0)
                {
                    break;  // "!right" was added to support unsigned Index types
                }
                uint swapped = vAcc[ind + left];
                vAcc[ind + left] = vAcc[ind + right];
                vAcc[ind + right] = swapped;
                ++left;
                --right;
            }
            /* If either list is empty, it means that all remaining features
             * are identical. Split in the middle to maintain a balanced tree.
             */
            lim1 = left;
            right = count - 1;
            for (;;)
            {
                while (left <= right && dataset_get(vAcc[ind + left], cutfeat) <= cutval)
                {
                    ++left;
                }
                while (right != 0 && left <= right && dataset_get(vAcc[ind + right], cutfeat) > cutval)
                {
                    --right;
                }
                if (left > right || right == 0)
                {
                    break;  // "!right" was added to support unsigned Index types
                }
                uint swapped = vAcc[ind + left];
                vAcc[ind + left] = vAcc[ind + right];
                vAcc[ind + right] = swapped;
                ++left;
                --right;
            }
            lim2 = left;
        }

        float computeInitialDistances(float* vec, float* dists)
        {
            float distsq = 0.0f;

            for (int i = 0; i < DIM; ++i)
            {
                if (vec[i] < root_bbox[i].low)
                {
                    dists[i] = distance.accum_dist(vec[i], root_bbox[i].low, (ulong)i);
                    distsq += dists[i];
                }
                if (vec[i] > root_bbox[i].high)
                {
                    dists[i] = distance.accum_dist(vec[i], root_bbox[i].high, (ulong)i);
                    distsq += dists[i];
                }
            }
            return distsq;
        }

        // Find set of nearest neighbors to vec[0:dim-1]. Their indices are stored inside the result object.
        // return True if the requested neighbors could be found.
        public bool findNeighbors(ref KNNResultSet result, float* vec, SearchParams searchParams)
        {
            if (size() == 0)
            {
                return false;
            }
            if (root_node == null)
            {
                throw new InvalidOperationException("[nanoflann] findNeighbors() called before building the index.");
            }
            float epsError = 1 + searchParams.eps;

            float* dists = stackalloc float[DIM];
            for (int i = 0; i < DIM; ++i)
            {
                dists[i] = 0;  // Fill it with zeros.
            }
            float distsq = computeInitialDistances(vec, dists);
            searchLevel(ref result, vec, root_node, distsq, dists, epsError);
            return result.full();
        }

        // Find the "num_closest" nearest neighbors to the query_point[0:dim-1]. Their indices are stored inside the result object.
        // return Number `N` of valid points in the result set. Only the first `N` entries in `out_indices` and `out_distances_sq` will be
        // valid. Return may be less than `num_closest` only if the number of elements in the tree is less than `num_closest`.
        public ulong knnSearch(float* query_point, ulong num_closest, uint* out_indices, float* out_distances_sq)
        {
            KNNResultSet resultSet = new KNNResultSet(num_closest);
            resultSet.init(out_indices, out_distances_sq);
            findNeighbors(ref resultSet, query_point, new SearchParams());
            return resultSet.size();
        }

        // Make sure the auxiliary list vind has the same size than the current dataset, and re-generate if size has changed.
        void init_vind()
        {
            // Create a permutable array of indices to the input vectors.
            m_size = dataset.kdtree_get_point_count();
            if ((ulong)vAcc.Length != m_size)
            {
                Array.Resize(ref vAcc, (int)m_size);
            }
            for (ulong i = 0; i < m_size; i++)
            {
                vAcc[i] = (uint)i;
            }
        }

        void computeBoundingBox(ref BoundingBox bbox)
        {
            ulong N = dataset.kdtree_get_point_count();
            if (N == 0)
            {
                throw new InvalidOperationException("[nanoflann] computeBoundingBox() called but no data points found.");
            }
            for (int i = 0; i < DIM; ++i)
            {
                bbox.setLow(i, dataset_get(vAcc[0], i));
                bbox.setHigh(i, dataset_get(vAcc[0], i));
            }
            for (ulong k = 1; k < N; ++k)
            {
                for (int i = 0; i < DIM; ++i)
                {
                    if (dataset_get(vAcc[k], i) < bbox[i].low)
                    {
                        bbox.setLow(i, dataset_get(vAcc[k], i));
                    }
                    if (dataset_get(vAcc[k], i) > bbox[i].high)
                    {
                        bbox.setHigh(i, dataset_get(vAcc[k], i));
                    }
                }
            }
        }

        // Performs an exact search in the tree starting from a node.
        // return true if the search should be continued, false if the results are sufficient
        bool searchLevel(ref KNNResultSet result_set, float* vec, Node node, float mindistsq, float* dists, float epsError)
        {
            /* If this is a leaf node, then do check and return. */
            if ((node.child1 == null) && (node.child2 == null))
            {
                float worst_dist = result_set.worstDist();
                for (ulong i = node.left; i < node.right; ++i)
                {
                    uint accessor = vAcc[i];  // reorder... : i;
                    float dist = distance.evalMetric(vec, accessor, DIM);
                    if (dist < worst_dist)
                    {
                        if (!result_set.addPoint(dist, vAcc[i]))
                        {
                            // the resultset doesn't want to receive any more points, we're done searching!
                            return false;
                        }
                    }
                }
                return true;
            }

            /* Which child branch should be taken first? */
            int idx = node.divfeat;
            float val = vec[idx];
            float diff1 = val - node.divlow;
            float diff2 = val - node.divhigh;

            Node bestChild;
            Node otherChild;
            float cut_dist;
            if ((diff1 + diff2) < 0)
            {
                bestChild = node.child1;
                otherChild = node.child2;
                cut_dist = distance.accum_dist(val, node.divhigh, (ulong)idx);
            }
            else
            {
                bestChild = node.child2;
                otherChild = node.child1;
                cut_dist = distance.accum_dist(val, node.divlow, (ulong)idx);
            }

            /* Call recursively to search next level down. */
            if (!searchLevel(ref result_set, vec, bestChild, mindistsq, dists, epsError))
            {
                // the resultset doesn't want to receive any more points, we're done searching!
                return false;
            }

            float dst = dists[idx];
            mindistsq = mindistsq + cut_dist - dst;
            dists[idx] = cut_dist;
            if (mindistsq * epsError <= result_set.worstDist())
            {
                if (!searchLevel(ref result_set, vec, otherChild, mindistsq, dists, epsError))
                {
                    // the resultset doesn't want to receive any more points, we're done searching!
                    return false;
                }
            }
            dists[idx] = dst;
            return true;
        }
    }
}
