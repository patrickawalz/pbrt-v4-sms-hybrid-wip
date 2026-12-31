// Copyright 2018 OLM Digital Inc.
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

// (not in pbrt-v4) cellular_noise_metric.cs: the Jonchier et al. cellular noise of cellular_noise_Nd.cs with the distance metrics of the Blender Voronoi texture and of the Bercon noise
// (Euclidean, squared Euclidean, Manhattan, Chebychev, Minkowski with an exponent: Bercon's minkowskihalf is the exponent 1/2 and minkowskifour the exponent 4). The functions are those of
// cellular_noise_Nd.cs with the metric as a parameter: the test that skips the square root, and the thresholds of the neighbors and of the children, are in the metric (they are
// distances of the Chebyshev metric, which no metric of these is below; for the squared distance they are squared).
//
// The neighbors visited are those that can hold a point closer than the farthest point of the own cell: for the Euclidean, squared, Chebychev and Minkowski of exponent 2 or more
// it is the neighborhood of the tables of optimal_orders_Nd.cs; for the Manhattan and the Minkowski of an exponent below 2 it is a larger neighborhood (the cells whose gaps
// to the own cell add up to less than the dimension) with its own tables: optimal_orders_3d_l1.cs and optimal_orders_4d_l1.cs (the 2D neighborhood is the same for all).
// For an exponent below 1 the distance of the farthest point of the cell is larger than the neighborhood can hold (as in Blender and in Bercon, which have a window of 3 cells),
// so the noise there is that of the points of the neighborhood.

using System;

namespace pbrt
{
    public static unsafe partial class CellularNoise
    {

        public enum CellularMetricKind
        {
            Euclidean,
            SquaredEuclidean,
            Manhattan,
            Chebychev,
            Minkowski
        }

        public struct CellularMetric
        {
            public CellularMetricKind Kind;
            public float Exponent;

            public CellularMetric(CellularMetricKind kind, float exponent)
            {
                Kind = kind;
                Exponent = exponent;
            }

            // The neighborhood of the tables of the Euclidean distance holds the points that can be closest for the Euclidean, squared, Chebychev and Minkowski of exponent 2 or more
            public bool Wide
            {
                get { return Kind == CellularMetricKind.Manhattan || (Kind == CellularMetricKind.Minkowski && Exponent < 2f); }
            }
        }

        // The distance of the metric of the offsets d1, d2, ... (their absolute values are taken)
        public static float metric_distance(in CellularMetric metric, float d1, float d2)
        {
            d1 = MathF.Abs(d1);
            d2 = MathF.Abs(d2);
            switch (metric.Kind)
            {
                case CellularMetricKind.Euclidean:
                    return MathF.Sqrt(d1 * d1 + d2 * d2);
                case CellularMetricKind.SquaredEuclidean:
                    return d1 * d1 + d2 * d2;
                case CellularMetricKind.Manhattan:
                    return d1 + d2;
                case CellularMetricKind.Chebychev:
                    return MathF.Max(d1, d2);
                default:
                    return MathF.Pow(MathF.Pow(d1, metric.Exponent) + MathF.Pow(d2, metric.Exponent), 1f / metric.Exponent);
            }
        }

        public static float metric_distance(in CellularMetric metric, float d1, float d2, float d3)
        {
            d1 = MathF.Abs(d1);
            d2 = MathF.Abs(d2);
            d3 = MathF.Abs(d3);
            switch (metric.Kind)
            {
                case CellularMetricKind.Euclidean:
                    return MathF.Sqrt(d1 * d1 + d2 * d2 + d3 * d3);
                case CellularMetricKind.SquaredEuclidean:
                    return d1 * d1 + d2 * d2 + d3 * d3;
                case CellularMetricKind.Manhattan:
                    return d1 + d2 + d3;
                case CellularMetricKind.Chebychev:
                    return MathF.Max(MathF.Max(d1, d2), d3);
                default:
                    return MathF.Pow(MathF.Pow(d1, metric.Exponent) + MathF.Pow(d2, metric.Exponent) + MathF.Pow(d3, metric.Exponent), 1f / metric.Exponent);
            }
        }

        public static float metric_distance(in CellularMetric metric, float d1, float d2, float d3, float d4)
        {
            d1 = MathF.Abs(d1);
            d2 = MathF.Abs(d2);
            d3 = MathF.Abs(d3);
            d4 = MathF.Abs(d4);
            switch (metric.Kind)
            {
                case CellularMetricKind.Euclidean:
                    return MathF.Sqrt(d1 * d1 + d2 * d2 + d3 * d3 + d4 * d4);
                case CellularMetricKind.SquaredEuclidean:
                    return d1 * d1 + d2 * d2 + d3 * d3 + d4 * d4;
                case CellularMetricKind.Manhattan:
                    return d1 + d2 + d3 + d4;
                case CellularMetricKind.Chebychev:
                    return MathF.Max(MathF.Max(d1, d2), MathF.Max(d3, d4));
                default:
                    return MathF.Pow(MathF.Pow(d1, metric.Exponent) + MathF.Pow(d2, metric.Exponent) + MathF.Pow(d3, metric.Exponent) + MathF.Pow(d4, metric.Exponent), 1f / metric.Exponent);
            }
        }

        // The least the distance of the metric can be for a point at the Chebyshev distance t (every metric here is at least the Chebyshev distance; the squared one is its square)
        public static float metric_lower_bound(in CellularMetric metric, float t)
        {
            return metric.Kind == CellularMetricKind.SquaredEuclidean ? t * t : t;
        }

        // ---------------- 2D ----------------
        //////////////////////////////////////////////////
        /////////////// CELLULAR ALGORITHM ///////////////
        //////////////////////////////////////////////////


        // Evaluate the distance between the given grid square (i, j) and the query point (single level fct)
        public static void evaluate_distance_metric(in Vec2f query_point, in Vec2i square, in CellularMetric metric, ref float min_distance)
        {
            // Cell offset in its square
            uint seed = genSeed(square.x, square.y);
            Vec2f square_offset = generateVec2f(seed);

            // Generation of the square cell position in coord space
            Vec2f cellPosition = new Vec2f(square.x + square_offset.x, square.y + square_offset.y);

            // Infinite distance test to avoid computation of a square root if possible.
            float d1 = MathF.Abs(query_point.x - cellPosition.x);
            float d2 = MathF.Abs(query_point.y - cellPosition.y);
            if (metric_lower_bound(metric, MathF.Max(d1, d2)) < min_distance)
            {
                min_distance = MathF.Min(min_distance, metric_distance(metric, d1, d2));
            }
        }


        // Evaluate the distance between the given grid square (i, j, depth) and the query point (Multi-level grid fct)
        public static void evaluate_distance_metric(in Vec2f query_point, in Vec3i square, in CellularMetric metric, ref float min_distance)
        {
            float square_size = square_size_at_depth(square.z);
            float d1, d2;

            // Cell offset in its square
            uint seed = genSeed(square.x, square.y, square.z);
            Vec2f square_offset = generateVec2f(seed);

            // Generation of the square cell position in coord space
            Vec2f cellPosition = new Vec2f(square.x + square_offset.x, square.y + square_offset.y);
            cellPosition.x *= square_size;
            cellPosition.y *= square_size;

            // Infinite distance test to avoid computation of a square root if possible.
            d1 = MathF.Abs(query_point.x - cellPosition.x);
            d2 = MathF.Abs(query_point.y - cellPosition.y);
            if (metric_lower_bound(metric, MathF.Max(d1, d2)) < min_distance)
            {
                min_distance = MathF.Min(min_distance, metric_distance(metric, d1, d2));
            }
        }


        // Traverse the childs of 'square' and compute the distances from the query point to their child cells
        public static void depth_traversal_metric(in Vec2f query_point, in Vec3i square, in CellularMetric metric, Cell_2d[,] depth_orders, int neighborID, ref float distance)
        {
            if (does_square_split(square) && square.z < MAX_DEPTH)
            {
                Vec3i sub_square = new Vec3i(square.x * 2, square.y * 2, square.z + 1);
                float sub_square_size = square_size_at_depth(sub_square.z);

                for (int i = 0; i < 4; i++)
                {
                    Cell_2d sub_cell = depth_orders[neighborID, i];
                    int offsetX = sub_square.x + sub_cell.i;
                    int offsetY = sub_square.y + sub_cell.j;

                    float d1 = ((float)offsetX * sub_square_size) - query_point.x;
                    float d2 = ((float)offsetY * sub_square_size) - query_point.y;
                    d1 = (d1 < 0) ? (query_point.x - ((float)(offsetX + 1) * sub_square_size)) : d1;
                    d2 = (d2 < 0) ? (query_point.y - ((float)(offsetY + 1) * sub_square_size)) : d2;

                    float temp_threshold = MathF.Max(d1, d2);

                    // updated threshold for sub square traversal
                    if (distance > metric_lower_bound(metric, temp_threshold))
                    {
                        depth_traversal_metric(query_point, new Vec3i(offsetX, offsetY, sub_square.z), metric, depth_orders, neighborID, ref distance);
                    }
                    else if (i >= 2)
                    {
                        // Optimisation used to avoid testing sub-neighbors
                        break;
                    }
                }
            }
            else
            {
                evaluate_distance_metric(query_point, square, metric, ref distance);
            }
        }


        // Cellular noise with optimal neighbor traversal and optimal depth traversal
        public static float cellular_noise_multi_opti_metric(in Vec2f query_point, in CellularMetric metric)
        {
            Vec3i square = get_square_from_sample(query_point);

            // Sample floating position within its square
            float u = (query_point.x * (1 << square.z) - (float)square.x);
            float v = (query_point.y * (1 << square.z) - (float)square.y);

            // Gathering optimal traversal id
            int traversalID = traversal_id_2(u, v);

            Cell_2d[] neighbors = neighbors_2d;
            int[,] orders = orders_2d;
            Cell_2d[,] depth_orders = depth_orders_2d;
            int neighbor_count = 20;
            int primary_count = 8;
            float* lower_bounds = stackalloc float[8];
            fill_lower_bounds_2d(u, v, lower_bounds);

            int neighborID;
            float lower_bound = 0f;
            float distance = float.MaxValue;
            evaluate_distance_metric(query_point, square, metric, ref distance);



            //For each of the neighbors
            for (int i = 0; i < neighbor_count; i++)
            {
                neighborID = orders[traversalID, i];

                // Threshold computation
                lower_bound = 0f;
                if (neighborID < primary_count)
                {
                    lower_bound = lower_bounds[neighborID];
                }
                else
                {
                    lower_bound = 0f;
                }

                lower_bound /= (float)(1 << square.z);

                if (metric_lower_bound(metric, lower_bound) < distance)
                {
                    Cell_2d neighbor_position = neighbors[neighborID];
                    Vec3i neighbor_square = new Vec3i(square.x + neighbor_position.i, square.y + neighbor_position.j, square.z);

                    Vec3i upper_square = get_upper_level_square(neighbor_square);
                    if (upper_square.z >= square.z)
                    {
                        depth_traversal_metric(query_point, neighbor_square, metric, depth_orders, neighborID, ref distance);
                    }
                    else
                    {
                        evaluate_distance_metric(query_point, upper_square, metric, ref distance);
                    }
                }
                else
                {
                    break;
                }
            }
            return distance;
        }


        // Cellular noise with optimal neighbor traversal
        public static float cellular_noise_opti_metric(in Vec2f query_point, in CellularMetric metric)
        {
            Vec2i square = new Vec2i(query_point);

            // Sample floating position within its square
            float u = (query_point.x - (float)square.x);
            float v = (query_point.y - (float)square.y);

            // Gathering optimal traversal id
            int traversalID = traversal_id_2(u, v);

            Cell_2d[] neighbors = neighbors_2d;
            int[,] orders = orders_2d;
            Cell_2d[,] depth_orders = depth_orders_2d;
            int neighbor_count = 20;
            int primary_count = 8;
            float* lower_bounds = stackalloc float[8];
            fill_lower_bounds_2d(u, v, lower_bounds);

            int neighborID;
            float lower_bound = 0f;
            float distance = float.MaxValue;
            evaluate_distance_metric(query_point, square, metric, ref distance);



            //For each of the neighbors
            for (int i = 0; i < neighbor_count; i++)
            {
                neighborID = orders[traversalID, i];

                // Threshold computation
                lower_bound = neighborID < primary_count ? lower_bounds[neighborID] : 0f;

                if (distance > metric_lower_bound(metric, lower_bound))
                {
                    Cell_2d neighbor_position = neighbors[neighborID];
                    Vec2i neighbor_square = new Vec2i(square.x + neighbor_position.i, square.y + neighbor_position.j);

                    evaluate_distance_metric(query_point, neighbor_square, metric, ref distance);
                }
                else
                {
                    break;
                }
            }
            return distance;
        }


        // ---------------- 3D ----------------
        //////////////////////////////////////////////////
        /////////////// CELLULAR ALGORITHM ///////////////
        //////////////////////////////////////////////////


        // Evaluate the distance between the given grid square (i, j, k) and the query point (single level fct)
        public static void evaluate_distance_metric(in Vec3f query_point, in Vec3i square, in CellularMetric metric, ref float min_distance)
        {
            // Cell offset in its square
            uint seed = genSeed(square.x, square.y, square.z);
            Vec3f square_offset = generateVec3f(seed);

            // Generation of the square cell position in coord space
            Vec3f cellPosition = new Vec3f(square.x + square_offset.x, square.y + square_offset.y, square.z + square_offset.z);

            // Infinite distance test to avoid computation of a square root if possible.
            float d1 = MathF.Abs(query_point.x - cellPosition.x);
            float d2 = MathF.Abs(query_point.y - cellPosition.y);
            float d3 = MathF.Abs(query_point.z - cellPosition.z);
            if (metric_lower_bound(metric, MathF.Max(MathF.Max(d1, d2), d3)) < min_distance)
            {
                min_distance = MathF.Min(min_distance, metric_distance(metric, d1, d2, d3));
            }
        }


        // Evaluate the distance between the given grid square (i, j, k, depth) and the query point (Multi-level grid fct)
        public static void evaluate_distance_metric(in Vec3f query_point, in Vec4i square, in CellularMetric metric, ref float min_distance)
        {
            float square_size = square_size_at_depth(square.w);
            float d1, d2, d3;

            // Cell offset in its square
            uint seed = genSeed(square.x, square.y, square.z, square.w);
            Vec3f square_offset = generateVec3f(seed);

            // Generation of the square cell position in coord space
            Vec3f cellPosition = new Vec3f(square.x + square_offset.x, square.y + square_offset.y, square.z + square_offset.z);
            cellPosition.x *= square_size;
            cellPosition.y *= square_size;
            cellPosition.z *= square_size;

            // Infinite distance test to avoid computation of a square root if possible.
            d1 = MathF.Abs(query_point.x - cellPosition.x);
            d2 = MathF.Abs(query_point.y - cellPosition.y);
            d3 = MathF.Abs(query_point.z - cellPosition.z);
            if (metric_lower_bound(metric, MathF.Max(MathF.Max(d1, d2), d3)) < min_distance)
            {
                min_distance = MathF.Min(min_distance, metric_distance(metric, d1, d2, d3));
            }
        }


        // Traverse the childs of 'square' and compute the distances from the query point to their child cells
        public static void depth_traversal_metric(in Vec3f query_point, in Vec4i square, in CellularMetric metric, Cell_3d[,] depth_orders, int neighborID, ref float distance)
        {
            if (does_square_split(square) && square.w < MAX_DEPTH)
            {
                Vec4i sub_square = new Vec4i(square.x * 2, square.y * 2, square.z * 2, square.w + 1);
                float sub_square_size = square_size_at_depth(sub_square.w);

                for (int i = 0; i < 8; i++)
                {
                    Cell_3d sub_cell = depth_orders[neighborID, i];
                    int offsetX = sub_square.x + sub_cell.i;
                    int offsetY = sub_square.y + sub_cell.j;
                    int offsetZ = sub_square.z + sub_cell.k;

                    float d1 = ((float)offsetX * sub_square_size) - query_point.x;
                    float d2 = ((float)offsetY * sub_square_size) - query_point.y;
                    float d3 = ((float)offsetZ * sub_square_size) - query_point.z;
                    d1 = (d1 < 0) ? (query_point.x - ((float)(offsetX + 1) * sub_square_size)) : d1;
                    d2 = (d2 < 0) ? (query_point.y - ((float)(offsetY + 1) * sub_square_size)) : d2;
                    d3 = (d3 < 0) ? (query_point.z - ((float)(offsetZ + 1) * sub_square_size)) : d3;

                    float temp_threshold = MathF.Max(MathF.Max(d1, d2), d3);

                    // updated threshold for sub square traversal
                    if (distance > metric_lower_bound(metric, temp_threshold))
                    {
                        depth_traversal_metric(query_point, new Vec4i(offsetX, offsetY, offsetZ, sub_square.w), metric, depth_orders, neighborID, ref distance);
                    }
                    else if (i >= 4)
                    {
                        // Optimisation used to avoid testing sub-neighbors
                        break;
                    }
                }
            }
            else
            {
                evaluate_distance_metric(query_point, square, metric, ref distance);
            }
        }


        // Cellular noise with optimal neighbor traversal and optimal depth traversal
        public static float cellular_noise_multi_opti_metric(in Vec3f query_point, in CellularMetric metric)
        {
            Vec4i square = get_square_from_sample(query_point);

            // Sample floating position within its square
            float u = (query_point.x * (1 << square.w) - (float)square.x);
            float v = (query_point.y * (1 << square.w) - (float)square.y);
            float w = (query_point.z * (1 << square.w) - (float)square.z);

            // Gathering optimal traversal id
            int traversalID = traversal_id_3(u, v, w);

            bool wide = metric.Wide;
            Cell_3d[] neighbors = wide ? neighbors_3d_l1 : neighbors_3d;
            int[,] orders = wide ? orders_3d_l1 : orders_3d;
            Cell_3d[,] depth_orders = wide ? depth_orders_3d_l1 : depth_orders_3d;
            int neighbor_count = wide ? 170 : 116;
            int primary_count = wide ? 18 : 12;
            float* lower_bounds = stackalloc float[18];
            if (wide)
            {
                fill_lower_bounds_3d_l1(u, v, w, lower_bounds);
            }
            else
            {
                fill_lower_bounds_3d(u, v, w, lower_bounds);
            }

            int neighborID;
            float lower_bound = 0f;
            float distance = float.MaxValue;
            evaluate_distance_metric(query_point, square, metric, ref distance);



            //For each of the neighbors
            for (int i = 0; i < neighbor_count; i++)
            {
                neighborID = orders[traversalID, i];

                // Threshold computation
                lower_bound = 0f;
                if (neighborID < primary_count)
                {
                    lower_bound = lower_bounds[neighborID];
                }
                else
                {
                    lower_bound = 0f;
                }

                lower_bound /= (float)(1 << square.w);

                if (metric_lower_bound(metric, lower_bound) < distance)
                {
                    Cell_3d neighbor_position = neighbors[neighborID];
                    Vec4i neighbor_square = new Vec4i(square.x + neighbor_position.i, square.y + neighbor_position.j, square.z + neighbor_position.k, square.w);

                    Vec4i upper_square = get_upper_level_square(neighbor_square);
                    if (upper_square.w >= square.w)
                    {
                        depth_traversal_metric(query_point, neighbor_square, metric, depth_orders, neighborID, ref distance);
                    }
                    else
                    {
                        evaluate_distance_metric(query_point, upper_square, metric, ref distance);
                    }
                }
                else
                {
                    break;
                }
            }
            return distance;
        }


        // Cellular noise with optimal neighbor traversal
        public static float cellular_noise_opti_metric(in Vec3f query_point, in CellularMetric metric)
        {
            Vec3i square = new Vec3i(query_point);

            // Sample floating position within its square
            float u = (query_point.x - (float)square.x);
            float v = (query_point.y - (float)square.y);
            float w = (query_point.z - (float)square.z);

            // Gathering optimal traversal id
            int traversalID = traversal_id_3(u, v, w);

            bool wide = metric.Wide;
            Cell_3d[] neighbors = wide ? neighbors_3d_l1 : neighbors_3d;
            int[,] orders = wide ? orders_3d_l1 : orders_3d;
            Cell_3d[,] depth_orders = wide ? depth_orders_3d_l1 : depth_orders_3d;
            int neighbor_count = wide ? 170 : 116;
            int primary_count = wide ? 18 : 12;
            float* lower_bounds = stackalloc float[18];
            if (wide)
            {
                fill_lower_bounds_3d_l1(u, v, w, lower_bounds);
            }
            else
            {
                fill_lower_bounds_3d(u, v, w, lower_bounds);
            }

            int neighborID;
            float lower_bound = 0f;
            float distance = float.MaxValue;
            evaluate_distance_metric(query_point, square, metric, ref distance);



            //For each of the neighbors
            for (int i = 0; i < neighbor_count; i++)
            {
                neighborID = orders[traversalID, i];

                // Threshold computation
                lower_bound = neighborID < primary_count ? lower_bounds[neighborID] : 0f;

                if (distance > metric_lower_bound(metric, lower_bound))
                {
                    Cell_3d neighbor_position = neighbors[neighborID];
                    Vec3i neighbor_square = new Vec3i(square.x + neighbor_position.i, square.y + neighbor_position.j, square.z + neighbor_position.k);

                    evaluate_distance_metric(query_point, neighbor_square, metric, ref distance);
                }
                else
                {
                    break;
                }
            }
            return distance;
        }


        // ---------------- 4D ----------------
        //////////////////////////////////////////////////
        /////////////// CELLULAR ALGORITHM ///////////////
        //////////////////////////////////////////////////


        // Evaluate the distance between the given grid square (i, j, k, l) and the query point (single level fct)
        public static void evaluate_distance_metric(in Vec4f query_point, in Vec4i square, in CellularMetric metric, ref float min_distance)
        {
            // Cell offset in its square
            uint seed = genSeed(square.x, square.y, square.z, square.w);
            Vec4f square_offset = generateVec4f(seed);

            // Generation of the square cell position in coord space
            Vec4f cellPosition = new Vec4f(square.x + square_offset.x, square.y + square_offset.y, square.z + square_offset.z, square.w + square_offset.w);

            // Infinite distance test to avoid computation of a square root if possible.
            float d1 = MathF.Abs(query_point.x - cellPosition.x);
            float d2 = MathF.Abs(query_point.y - cellPosition.y);
            float d3 = MathF.Abs(query_point.z - cellPosition.z);
            float d4 = MathF.Abs(query_point.w - cellPosition.w);
            if (metric_lower_bound(metric, MathF.Max(MathF.Max(MathF.Max(d1, d2), d3), d4)) < min_distance)
            {
                min_distance = MathF.Min(min_distance, metric_distance(metric, d1, d2, d3, d4));
            }
        }


        // Evaluate the distance between the given grid square (i, j, k, l, depth) and the query point (Multi-level grid fct)
        public static void evaluate_distance_metric(in Vec4f query_point, in Vec5i square, in CellularMetric metric, ref float min_distance)
        {
            float square_size = square_size_at_depth(square.t);
            float d1, d2, d3, d4;

            // Cell offset in its square
            uint seed = genSeed(square.x, square.y, square.z, square.w, square.t);
            Vec4f square_offset = generateVec4f(seed);

            // Generation of the square cell position in coord space
            Vec4f cellPosition = new Vec4f(square.x + square_offset.x, square.y + square_offset.y, square.z + square_offset.z, square.w + square_offset.w);
            cellPosition.x *= square_size;
            cellPosition.y *= square_size;
            cellPosition.z *= square_size;
            cellPosition.w *= square_size;

            // Infinite distance test to avoid computation of a square root if possible.
            d1 = MathF.Abs(query_point.x - cellPosition.x);
            d2 = MathF.Abs(query_point.y - cellPosition.y);
            d3 = MathF.Abs(query_point.z - cellPosition.z);
            d4 = MathF.Abs(query_point.w - cellPosition.w);
            if (metric_lower_bound(metric, MathF.Max(MathF.Max(MathF.Max(d1, d2), d3), d4)) < min_distance)
            {
                min_distance = MathF.Min(min_distance, metric_distance(metric, d1, d2, d3, d4));
            }
        }


        // Traverse the childs of 'square' and compute the distances from the query point to their child cells
        public static void depth_traversal_metric(in Vec4f query_point, in Vec5i square, in CellularMetric metric, Cell_4d[,] depth_orders, int neighborID, ref float distance)
        {
            if (does_square_split(square) && square.t < MAX_DEPTH)
            {
                Vec5i sub_square = new Vec5i(square.x * 2, square.y * 2, square.z * 2, square.w * 2, square.t + 1);
                float sub_square_size = square_size_at_depth(sub_square.t);

                for (int i = 0; i < 16; i++)
                {
                    Cell_4d sub_cell = depth_orders[neighborID, i];
                    int offsetX = sub_square.x + sub_cell.i;
                    int offsetY = sub_square.y + sub_cell.j;
                    int offsetZ = sub_square.z + sub_cell.k;
                    int offsetW = sub_square.w + sub_cell.l;

                    float d1 = ((float)offsetX * sub_square_size) - query_point.x;
                    float d2 = ((float)offsetY * sub_square_size) - query_point.y;
                    float d3 = ((float)offsetZ * sub_square_size) - query_point.z;
                    float d4 = ((float)offsetW * sub_square_size) - query_point.w;
                    d1 = (d1 < 0) ? (query_point.x - ((float)(offsetX + 1) * sub_square_size)) : d1;
                    d2 = (d2 < 0) ? (query_point.y - ((float)(offsetY + 1) * sub_square_size)) : d2;
                    d3 = (d3 < 0) ? (query_point.z - ((float)(offsetZ + 1) * sub_square_size)) : d3;
                    d4 = (d4 < 0) ? (query_point.w - ((float)(offsetW + 1) * sub_square_size)) : d4;

                    float temp_threshold = MathF.Max(MathF.Max(MathF.Max(d1, d2), d3), d4);

                    // updated threshold for sub square traversal
                    if (distance > metric_lower_bound(metric, temp_threshold))
                    {
                        depth_traversal_metric(query_point, new Vec5i(offsetX, offsetY, offsetZ, offsetW, sub_square.t), metric, depth_orders, neighborID, ref distance);
                    }
                    else if (i >= 8)
                    {
                        // Optimisation used to avoid testing sub-neighbors
                        break;
                    }
                }
            }
            else
            {
                evaluate_distance_metric(query_point, square, metric, ref distance);
            }
        }


        // Cellular noise with optimal neighbor traversal and optimal depth traversal
        public static float cellular_noise_multi_opti_metric(in Vec4f query_point, in CellularMetric metric)
        {
            Vec5i square = get_square_from_sample(query_point);

            // Sample floating position within its square
            float u = (query_point.x * (1 << square.t) - (float)square.x);
            float v = (query_point.y * (1 << square.t) - (float)square.y);
            float w = (query_point.z * (1 << square.t) - (float)square.z);
            float t = (query_point.w * (1 << square.t) - (float)square.w);

            // Gathering optimal traversal id
            int traversalID = traversal_id_4(u, v, w, t);

            bool wide = metric.Wide;
            Cell_4d[] neighbors = wide ? neighbors_4d_l1 : neighbors_4d;
            int[,] orders = wide ? orders_4d_l1 : orders_4d;
            Cell_4d[,] depth_orders = wide ? depth_orders_4d_l1 : depth_orders_4d;
            int neighbor_count = wide ? 1472 : 608;
            int primary_count = wide ? 32 : 16;
            float* lower_bounds = stackalloc float[32];
            if (wide)
            {
                fill_lower_bounds_4d_l1(u, v, w, t, lower_bounds);
            }
            else
            {
                fill_lower_bounds_4d(u, v, w, t, lower_bounds);
            }

            int neighborID;
            float lower_bound = 0f;
            float distance = float.MaxValue;
            evaluate_distance_metric(query_point, square, metric, ref distance);



            //For each of the neighbors
            for (int i = 0; i < neighbor_count; i++)
            {
                neighborID = orders[traversalID, i];

                // Threshold computation
                lower_bound = 0f;
                if (neighborID < primary_count)
                {
                    lower_bound = lower_bounds[neighborID];
                }
                else
                {
                    lower_bound = 0f;
                }

                lower_bound /= (float)(1 << square.t);

                if (metric_lower_bound(metric, lower_bound) < distance)
                {
                    Cell_4d neighbor_position = neighbors[neighborID];
                    Vec5i neighbor_square = new Vec5i(square.x + neighbor_position.i, square.y + neighbor_position.j, square.z + neighbor_position.k, square.w + neighbor_position.l, square.t);

                    Vec5i upper_square = get_upper_level_square(neighbor_square);
                    if (upper_square.t >= square.t)
                    {
                        depth_traversal_metric(query_point, neighbor_square, metric, depth_orders, neighborID, ref distance);
                    }
                    else
                    {
                        evaluate_distance_metric(query_point, upper_square, metric, ref distance);
                    }
                }
                else
                {
                    break;
                }
            }
            return distance;
        }


        // Cellular noise with optimal neighbor traversal
        public static float cellular_noise_opti_metric(in Vec4f query_point, in CellularMetric metric)
        {
            Vec4i square = new Vec4i(query_point);

            // Sample floating position within its square
            float u = (query_point.x - (float)square.x);
            float v = (query_point.y - (float)square.y);
            float w = (query_point.z - (float)square.z);
            float t = (query_point.w - (float)square.w);

            // Gathering optimal traversal id
            int traversalID = traversal_id_4(u, v, w, t);

            bool wide = metric.Wide;
            Cell_4d[] neighbors = wide ? neighbors_4d_l1 : neighbors_4d;
            int[,] orders = wide ? orders_4d_l1 : orders_4d;
            Cell_4d[,] depth_orders = wide ? depth_orders_4d_l1 : depth_orders_4d;
            int neighbor_count = wide ? 1472 : 608;
            int primary_count = wide ? 32 : 16;
            float* lower_bounds = stackalloc float[32];
            if (wide)
            {
                fill_lower_bounds_4d_l1(u, v, w, t, lower_bounds);
            }
            else
            {
                fill_lower_bounds_4d(u, v, w, t, lower_bounds);
            }

            int neighborID;
            float lower_bound = 0f;
            float distance = float.MaxValue;
            evaluate_distance_metric(query_point, square, metric, ref distance);



            //For each of the neighbors
            for (int i = 0; i < neighbor_count; i++)
            {
                neighborID = orders[traversalID, i];

                // Threshold computation
                lower_bound = neighborID < primary_count ? lower_bounds[neighborID] : 0f;

                if (distance > metric_lower_bound(metric, lower_bound))
                {
                    Cell_4d neighbor_position = neighbors[neighborID];
                    Vec4i neighbor_square = new Vec4i(square.x + neighbor_position.i, square.y + neighbor_position.j, square.z + neighbor_position.k, square.w + neighbor_position.l);

                    evaluate_distance_metric(query_point, neighbor_square, metric, ref distance);
                }
                else
                {
                    break;
                }
            }
            return distance;
        }

    }
}
