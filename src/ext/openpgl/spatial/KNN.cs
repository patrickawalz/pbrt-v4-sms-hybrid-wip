// Port of Intel Open Path Guiding Library (Open PGL), openpgl/spatial/KNN.h, for the vector width 8 (RegionNeighbours<8>)
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0
//
// The k nearest region pivots are found with nanoflann's KDTreeSingleIndexAdaptor (L2_Simple, leaves of 10 points), as in the C++: the port of
// nanoflann is src/ext/nanoflann/nanoflann.cs.

using System;
using System.IO;
using System.Runtime.Intrinsics;
using System.Threading.Tasks;
using static openpgl.Common;

namespace openpgl
{
    public class KNearestRegionsSearchTree : nanoflann.IDataSource
    {
        public const int NUM_KNN = 4;
        public const int NUM_KNN_NEIGHBOURS = 8;

        public static uint32_t draw(ref float sample, uint32_t size)
        {
            size = std.min((uint32_t)NUM_KNN, size);
            uint selected = (uint)(sample * size);
            sample = (sample - (float)selected / size) * size;
            OPENPGL_ASSERT(sample >= 0.0f && sample < 1.0f);
            return std.min(selected, size - 1);
        }

        // RegionNeighbours<8>
        public struct RegionNeighbours
        {
            public Vector256<uint> ids;
            public Vec3v points;
            public uint size;

            public void set(uint32_t i, uint32_t id, float x, float y, float z)
            {
                ids = ids.WithElement((int)i, id);
                points.x[(int)i] = x;
                points.y[(int)i] = y;
                points.z[(int)i] = z;
            }

            public (uint32_t, float, float, float) get(uint32_t i)
            {
                return (ids.GetElement((int)i), points.x[(int)i], points.y[(int)i], points.z[(int)i]);
            }

            public unsafe uint sampleApproximateClosestRegionIdx(Vector3 p, ref float sample)
            {
                uint32_t selected = draw(ref sample, size);

                Vec3v _p = new Vec3v(new vfloat(p[0]), new vfloat(p[1]), new vfloat(p[2]));
                Vec3v d = points - _p;
                vfloat distances = embree.dot(d, d);
                // distances = distances & mask | ids; (the three least significant bits of the mantissa store the array ids)
                // distances = select(this->ids != ~0, distances, inf); distances = sort_ascending(distances);
                float* sorted = stackalloc float[8];
                for (int i = 0; i < 8; i++)
                {
                    int bits = (BitConverter.SingleToInt32Bits(distances[i]) & ~7) | i;
                    sorted[i] = ids.GetElement(i) != ~0u ? BitConverter.Int32BitsToSingle(bits) : float.PositiveInfinity;
                }
                for (int i = 1; i < 8; i++)
                {
                    float key = sorted[i];
                    int j = i - 1;
                    while (j >= 0 && sorted[j] > key)
                    {
                        sorted[j + 1] = sorted[j];
                        j--;
                    }
                    sorted[j + 1] = key;
                }

                return ids.GetElement(BitConverter.SingleToInt32Bits(sorted[selected]) & 7);
            }

            public uint sampleApproximateClosestRegionIdxIS(Vector3 p, ref float sample)
            {
                Vec3v _p = new Vec3v(new vfloat(p[0]), new vfloat(p[1]), new vfloat(p[2]));
                Vec3v d = points - _p;
                vfloat dist = embree.dot(d, d);
                float maxDist = embree.reduce_max(dist);
                float sigma = std.sqrt(maxDist) / 4.0f;
                dist = embree.fastapprox_exp(new vfloat(-0.5f) * dist / new vfloat(sigma * sigma));
                vfloat cdfs = embree.vinclusive_prefix_sum(dist);
                float sumDist = cdfs[7];
                float searched = sample * sumDist;
                int idx = embree.select_min(cdfs >= new vfloat(searched), cdfs);
                float sumCDF = idx > 0 ? cdfs[idx - 1] : 0.0f;
                sample = std.min(1 - 1.1920929e-7f, (searched - sumCDF) / dist[idx]);
                return ids.GetElement(idx);
            }
        }

        public void buildRegionSearchTree(ConcurrentVector<RegionAndRange> regionStorage)
        {
            num_points = (uint)regionStorage.size();
            points = new Vector3[num_points];
            for (uint i = 0; i < num_points; i++)
            {
                Region region = regionStorage[i].first;
                Vector3 distributionPivot = region.regionPivot;
                points[i] = new Vector3(distributionPivot[0], distributionPivot[1], distributionPivot[2]);
            }
            index = new nanoflann.KDTreeSingleIndexAdaptor(3, this, new nanoflann.KDTreeSingleIndexAdaptorParams(10));
            _isBuild = true;
            _isBuildNeighbours = false;
        }

        public unsafe void buildRegionNeighbours()
        {
            OPENPGL_ASSERT(_isBuild);
            neighbours = new RegionNeighbours[num_points];

            Parallel.For(0, (int)num_points, (int n) =>
            {
                Vector3 point = points[n];
                uint* ret_index = stackalloc uint[NUM_KNN_NEIGHBOURS];
                float* ret_dist_sqr = stackalloc float[NUM_KNN_NEIGHBOURS];
                float* query_pt = stackalloc float[3];
                query_pt[0] = point.x;
                query_pt[1] = point.y;
                query_pt[2] = point.z;
                int num_results = (int)index.knnSearch(query_pt, NUM_KNN_NEIGHBOURS, ret_index, ret_dist_sqr);

                bool selfIsIn = false;
                ref RegionNeighbours nh = ref neighbours[n];
                nh.size = (uint)num_results;
                uint i = 0;
                for (; i < num_results; i++)
                {
                    uint idx = ret_index[i];
                    selfIsIn = selfIsIn || idx == (uint32_t)n;
                    nh.set(i, idx, points[idx].x, points[idx].y, points[idx].z);
                }
                for (; i < NUM_KNN_NEIGHBOURS; i++)
                {
                    nh.set(i, ~0u, 0, 0, 0);
                }

                OPENPGL_ASSERT(selfIsIn);
            });
            _isBuildNeighbours = true;
        }

        public unsafe uint sampleClosestRegionIdx(Vector3 p, ref float sample)
        {
            OPENPGL_ASSERT(_isBuild);

            uint* ret_index = stackalloc uint[NUM_KNN];
            float* ret_dist_sqr = stackalloc float[NUM_KNN];
            float* query_pt = stackalloc float[3];
            query_pt[0] = p.x;
            query_pt[1] = p.y;
            query_pt[2] = p.z;
            int num_results = (int)index.knnSearch(query_pt, NUM_KNN, ret_index, ret_dist_sqr);

            if (num_results == 0)
            {
                return ~0u;
            }

            return ret_index[draw(ref sample, (uint)num_results)];
        }

        public uint sampleApproximateClosestRegionIdx(uint regionIdx, Vector3 p, ref float sample)
        {
            OPENPGL_ASSERT(_isBuildNeighbours);
            return neighbours[regionIdx].sampleApproximateClosestRegionIdx(p, ref sample);
        }

        public uint sampleApproximateClosestRegionIdxIS(uint regionIdx, Vector3 p, ref float sample)
        {
            OPENPGL_ASSERT(_isBuildNeighbours);
            return neighbours[regionIdx].sampleApproximateClosestRegionIdxIS(p, ref sample);
        }

        public bool isBuild()
        {
            return _isBuild;
        }

        public bool isBuildNeighbours()
        {
            return _isBuildNeighbours;
        }

        public uint numRegions()
        {
            return num_points;
        }

        public void serialize(BinaryWriter stream)
        {
            stream.Write(_isBuild);
            if (_isBuild)
            {
                stream.Write(num_points);
                for (uint32_t n = 0; n < num_points; n++)
                {
                    // (embree::Vec3fa: three floats and a fourth for the alignment)
                    write(stream, points[n]);
                    stream.Write(0.0f);
                }
            }
        }

        public void reset()
        {
            points = null;
            num_points = 0;
            neighbours = null;
            _isBuildNeighbours = false;
            _isBuild = false;
        }

        public void deserialize(BinaryReader stream)
        {
            _isBuild = stream.ReadBoolean();
            if (_isBuild)
            {
                num_points = stream.ReadUInt32();
                points = new Vector3[num_points];
                for (uint32_t n = 0; n < num_points; n++)
                {
                    points[n] = readVector3(stream);
                    stream.ReadSingle();
                }
                index = new nanoflann.KDTreeSingleIndexAdaptor(3, this, new nanoflann.KDTreeSingleIndexAdaptorParams(10));
            }
        }

        public string toString()
        {
            string ss = "KNearestRegionsSearchTree:\n";
            ss += "  num_points: " + num_points + "\n";
            ss += "  _isBuild: " + (_isBuild ? "1" : "0") + "\n";
            return ss;
        }

        Vector3[] points = null;
        uint num_points = 0;
        nanoflann.KDTreeSingleIndexAdaptor index;

        // (the dataset adaptor of nanoflann)
        public ulong kdtree_get_point_count()
        {
            return num_points;
        }

        public float kdtree_get_pt(ulong idx, ulong dim)
        {
            return points[idx][(int)dim];
        }

        RegionNeighbours[] neighbours = null;
        bool _isBuild = false;
        bool _isBuildNeighbours = false;
    }
}
