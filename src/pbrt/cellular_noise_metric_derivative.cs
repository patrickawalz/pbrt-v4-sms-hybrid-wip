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

// (not in pbrt-v4) cellular_noise_metric_derivative.cs: cellular_noise_metric.cs with the derivatives: the functions of it with the closest feature point kept, and the gradient and the
// Hessian of the distance of the metric to that point (Euclidean: unit vector and (I - u u^T) / d; squared: 2 e and 2 I; Manhattan: the signs of e, 0; Chebychev: the sign of the largest
// component, 0; Minkowski of exponent p: S^(1/p - 1) a with a = sign(e) |e|^(p - 1), and (1 - p) S^(1/p - 2) a a^T + (p - 1) S^(1/p - 1) diag(|e|^(p - 2)), S the sum of |e|^p).
// The pointer of the Hessian may be null; it is D x D in row-major order.

using System;

namespace pbrt
{
    public static unsafe partial class CellularNoise
    {

        // The gradient (D numbers) and, if the pointer is not null, the Hessian (D x D, row-major) of the distance of the metric at the offset e = query - feature point
        public static void metric_gradient_hessian(in CellularMetric metric, float* e, int dimensions, float distance, float* gradient, float* hessian)
        {
            for (int i = 0; i < dimensions; i++)
            {
                gradient[i] = 0f;
            }
            if (hessian != null)
            {
                for (int i = 0; i < dimensions * dimensions; i++)
                {
                    hessian[i] = 0f;
                }
            }
            switch (metric.Kind)
            {
                case CellularMetricKind.Euclidean:
                    if (distance > 0f)
                    {
                        for (int i = 0; i < dimensions; i++)
                        {
                            gradient[i] = e[i] / distance;
                        }
                        if (hessian != null)
                        {
                            for (int row = 0; row < dimensions; row++)
                            {
                                for (int column = 0; column < dimensions; column++)
                                {
                                    hessian[row * dimensions + column] = ((row == column ? 1f : 0f) - gradient[row] * gradient[column]) / distance;
                                }
                            }
                        }
                    }
                    break;
                case CellularMetricKind.SquaredEuclidean:
                    for (int i = 0; i < dimensions; i++)
                    {
                        gradient[i] = 2f * e[i];
                        if (hessian != null)
                        {
                            hessian[i * dimensions + i] = 2f;
                        }
                    }
                    break;
                case CellularMetricKind.Manhattan:
                    for (int i = 0; i < dimensions; i++)
                    {
                        gradient[i] = e[i] > 0f ? 1f : (e[i] < 0f ? -1f : 0f);
                    }
                    break;
                case CellularMetricKind.Chebychev:
                {
                    int largest = 0;
                    for (int i = 1; i < dimensions; i++)
                    {
                        if (MathF.Abs(e[i]) > MathF.Abs(e[largest]))
                        {
                            largest = i;
                        }
                    }
                    gradient[largest] = e[largest] > 0f ? 1f : (e[largest] < 0f ? -1f : 0f);
                    break;
                }
                default:
                {
                    float p = metric.Exponent;
                    float sum = 0f;
                    for (int i = 0; i < dimensions; i++)
                    {
                        sum += MathF.Pow(MathF.Abs(e[i]), p);
                    }
                    if (sum > 0f)
                    {
                        float* a = stackalloc float[4];
                        for (int i = 0; i < dimensions; i++)
                        {
                            a[i] = e[i] == 0f ? 0f : MathF.Sign(e[i]) * MathF.Pow(MathF.Abs(e[i]), p - 1f);
                            gradient[i] = MathF.Pow(sum, 1f / p - 1f) * a[i];
                        }
                        if (hessian != null)
                        {
                            for (int row = 0; row < dimensions; row++)
                            {
                                for (int column = 0; column < dimensions; column++)
                                {
                                    float entry = (1f - p) * MathF.Pow(sum, 1f / p - 2f) * a[row] * a[column];
                                    if (row == column && e[row] != 0f)
                                    {
                                        entry += (p - 1f) * MathF.Pow(sum, 1f / p - 1f) * MathF.Pow(MathF.Abs(e[row]), p - 2f);
                                    }
                                    hessian[row * dimensions + column] = entry;
                                }
                            }
                        }
                    }
                    break;
                }
            }
        }

        // ---------------- 2D ----------------
        // Evaluate the distance between the given grid square (i, j) and the query point (single level fct)
        public static void evaluate_distance_metric_derivative(in Vec2f query_point, in Vec2i square, in CellularMetric metric, ref float min_distance, ref Vec2f closest_point)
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
                float candidate = metric_distance(metric, d1, d2);
                if (candidate < min_distance)
                {
                    min_distance = candidate;
                    closest_point = cellPosition;
                }
            }
        }


        // Evaluate the distance between the given grid square (i, j, depth) and the query point (Multi-level grid fct)
        public static void evaluate_distance_metric_derivative(in Vec2f query_point, in Vec3i square, in CellularMetric metric, ref float min_distance, ref Vec2f closest_point)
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
                float candidate = metric_distance(metric, d1, d2);
                if (candidate < min_distance)
                {
                    min_distance = candidate;
                    closest_point = cellPosition;
                }
            }
        }


        // Traverse the childs of 'square' and compute the distances from the query point to their child cells
        public static void depth_traversal_metric_derivative(in Vec2f query_point, in Vec3i square, in CellularMetric metric, Cell_2d[,] depth_orders, int neighborID, ref float distance, ref Vec2f closest_point)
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
                        depth_traversal_metric_derivative(query_point, new Vec3i(offsetX, offsetY, sub_square.z), metric, depth_orders, neighborID, ref distance, ref closest_point);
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
                evaluate_distance_metric_derivative(query_point, square, metric, ref distance, ref closest_point);
            }
        }


        // Cellular noise with optimal neighbor traversal and optimal depth traversal
        public static float cellular_noise_multi_opti_metric_derivative(in Vec2f query_point, in CellularMetric metric, out Vec2f gradient, float* hessian)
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
            Vec2f closest_point = default;
            evaluate_distance_metric_derivative(query_point, square, metric, ref distance, ref closest_point);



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
                        depth_traversal_metric_derivative(query_point, neighbor_square, metric, depth_orders, neighborID, ref distance, ref closest_point);
                    }
                    else
                    {
                        evaluate_distance_metric_derivative(query_point, upper_square, metric, ref distance, ref closest_point);
                    }
                }
                else
                {
                    break;
                }
            }

            // the gradient and Hessian of the distance of the metric to the feature point
            float* offsets = stackalloc float[2];
            offsets[0] = query_point.x - closest_point.x;
            offsets[1] = query_point.y - closest_point.y;
            float* g = stackalloc float[2];
            metric_gradient_hessian(metric, offsets, 2, distance, g, hessian);
            gradient = new Vec2f(g[0], g[1]);
            return distance;
        }


        // Cellular noise with optimal neighbor traversal
        public static float cellular_noise_opti_metric_derivative(in Vec2f query_point, in CellularMetric metric, out Vec2f gradient, float* hessian)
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
            Vec2f closest_point = default;
            evaluate_distance_metric_derivative(query_point, square, metric, ref distance, ref closest_point);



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

                    evaluate_distance_metric_derivative(query_point, neighbor_square, metric, ref distance, ref closest_point);
                }
                else
                {
                    break;
                }
            }

            // the gradient and Hessian of the distance of the metric to the feature point
            float* offsets = stackalloc float[2];
            offsets[0] = query_point.x - closest_point.x;
            offsets[1] = query_point.y - closest_point.y;
            float* g = stackalloc float[2];
            metric_gradient_hessian(metric, offsets, 2, distance, g, hessian);
            gradient = new Vec2f(g[0], g[1]);
            return distance;
        }


        // ---------------- 3D ----------------
        // Evaluate the distance between the given grid square (i, j, k) and the query point (single level fct)
        public static void evaluate_distance_metric_derivative(in Vec3f query_point, in Vec3i square, in CellularMetric metric, ref float min_distance, ref Vec3f closest_point)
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
                float candidate = metric_distance(metric, d1, d2, d3);
                if (candidate < min_distance)
                {
                    min_distance = candidate;
                    closest_point = cellPosition;
                }
            }
        }


        // Evaluate the distance between the given grid square (i, j, k, depth) and the query point (Multi-level grid fct)
        public static void evaluate_distance_metric_derivative(in Vec3f query_point, in Vec4i square, in CellularMetric metric, ref float min_distance, ref Vec3f closest_point)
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
                float candidate = metric_distance(metric, d1, d2, d3);
                if (candidate < min_distance)
                {
                    min_distance = candidate;
                    closest_point = cellPosition;
                }
            }
        }


        // Traverse the childs of 'square' and compute the distances from the query point to their child cells
        public static void depth_traversal_metric_derivative(in Vec3f query_point, in Vec4i square, in CellularMetric metric, Cell_3d[,] depth_orders, int neighborID, ref float distance, ref Vec3f closest_point)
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
                        depth_traversal_metric_derivative(query_point, new Vec4i(offsetX, offsetY, offsetZ, sub_square.w), metric, depth_orders, neighborID, ref distance, ref closest_point);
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
                evaluate_distance_metric_derivative(query_point, square, metric, ref distance, ref closest_point);
            }
        }


        // Cellular noise with optimal neighbor traversal and optimal depth traversal
        public static float cellular_noise_multi_opti_metric_derivative(in Vec3f query_point, in CellularMetric metric, out Vec3f gradient, float* hessian)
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
            Vec3f closest_point = default;
            evaluate_distance_metric_derivative(query_point, square, metric, ref distance, ref closest_point);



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
                        depth_traversal_metric_derivative(query_point, neighbor_square, metric, depth_orders, neighborID, ref distance, ref closest_point);
                    }
                    else
                    {
                        evaluate_distance_metric_derivative(query_point, upper_square, metric, ref distance, ref closest_point);
                    }
                }
                else
                {
                    break;
                }
            }

            // the gradient and Hessian of the distance of the metric to the feature point
            float* offsets = stackalloc float[3];
            offsets[0] = query_point.x - closest_point.x;
            offsets[1] = query_point.y - closest_point.y;
            offsets[2] = query_point.z - closest_point.z;
            float* g = stackalloc float[3];
            metric_gradient_hessian(metric, offsets, 3, distance, g, hessian);
            gradient = new Vec3f(g[0], g[1], g[2]);
            return distance;
        }


        // Cellular noise with optimal neighbor traversal
        public static float cellular_noise_opti_metric_derivative(in Vec3f query_point, in CellularMetric metric, out Vec3f gradient, float* hessian)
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
            Vec3f closest_point = default;
            evaluate_distance_metric_derivative(query_point, square, metric, ref distance, ref closest_point);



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

                    evaluate_distance_metric_derivative(query_point, neighbor_square, metric, ref distance, ref closest_point);
                }
                else
                {
                    break;
                }
            }

            // the gradient and Hessian of the distance of the metric to the feature point
            float* offsets = stackalloc float[3];
            offsets[0] = query_point.x - closest_point.x;
            offsets[1] = query_point.y - closest_point.y;
            offsets[2] = query_point.z - closest_point.z;
            float* g = stackalloc float[3];
            metric_gradient_hessian(metric, offsets, 3, distance, g, hessian);
            gradient = new Vec3f(g[0], g[1], g[2]);
            return distance;
        }


        // ---------------- 4D ----------------
        // Evaluate the distance between the given grid square (i, j, k, l) and the query point (single level fct)
        public static void evaluate_distance_metric_derivative(in Vec4f query_point, in Vec4i square, in CellularMetric metric, ref float min_distance, ref Vec4f closest_point)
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
                float candidate = metric_distance(metric, d1, d2, d3, d4);
                if (candidate < min_distance)
                {
                    min_distance = candidate;
                    closest_point = cellPosition;
                }
            }
        }


        // Evaluate the distance between the given grid square (i, j, k, l, depth) and the query point (Multi-level grid fct)
        public static void evaluate_distance_metric_derivative(in Vec4f query_point, in Vec5i square, in CellularMetric metric, ref float min_distance, ref Vec4f closest_point)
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
                float candidate = metric_distance(metric, d1, d2, d3, d4);
                if (candidate < min_distance)
                {
                    min_distance = candidate;
                    closest_point = cellPosition;
                }
            }
        }


        // Traverse the childs of 'square' and compute the distances from the query point to their child cells
        public static void depth_traversal_metric_derivative(in Vec4f query_point, in Vec5i square, in CellularMetric metric, Cell_4d[,] depth_orders, int neighborID, ref float distance, ref Vec4f closest_point)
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
                        depth_traversal_metric_derivative(query_point, new Vec5i(offsetX, offsetY, offsetZ, offsetW, sub_square.t), metric, depth_orders, neighborID, ref distance, ref closest_point);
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
                evaluate_distance_metric_derivative(query_point, square, metric, ref distance, ref closest_point);
            }
        }


        // Cellular noise with optimal neighbor traversal and optimal depth traversal
        public static float cellular_noise_multi_opti_metric_derivative(in Vec4f query_point, in CellularMetric metric, out Vec4f gradient, float* hessian)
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
            Vec4f closest_point = default;
            evaluate_distance_metric_derivative(query_point, square, metric, ref distance, ref closest_point);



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
                        depth_traversal_metric_derivative(query_point, neighbor_square, metric, depth_orders, neighborID, ref distance, ref closest_point);
                    }
                    else
                    {
                        evaluate_distance_metric_derivative(query_point, upper_square, metric, ref distance, ref closest_point);
                    }
                }
                else
                {
                    break;
                }
            }

            // the gradient and Hessian of the distance of the metric to the feature point
            float* offsets = stackalloc float[4];
            offsets[0] = query_point.x - closest_point.x;
            offsets[1] = query_point.y - closest_point.y;
            offsets[2] = query_point.z - closest_point.z;
            offsets[3] = query_point.w - closest_point.w;
            float* g = stackalloc float[4];
            metric_gradient_hessian(metric, offsets, 4, distance, g, hessian);
            gradient = new Vec4f(g[0], g[1], g[2], g[3]);
            return distance;
        }


        // Cellular noise with optimal neighbor traversal
        public static float cellular_noise_opti_metric_derivative(in Vec4f query_point, in CellularMetric metric, out Vec4f gradient, float* hessian)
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
            Vec4f closest_point = default;
            evaluate_distance_metric_derivative(query_point, square, metric, ref distance, ref closest_point);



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

                    evaluate_distance_metric_derivative(query_point, neighbor_square, metric, ref distance, ref closest_point);
                }
                else
                {
                    break;
                }
            }

            // the gradient and Hessian of the distance of the metric to the feature point
            float* offsets = stackalloc float[4];
            offsets[0] = query_point.x - closest_point.x;
            offsets[1] = query_point.y - closest_point.y;
            offsets[2] = query_point.z - closest_point.z;
            offsets[3] = query_point.w - closest_point.w;
            float* g = stackalloc float[4];
            metric_gradient_hessian(metric, offsets, 4, distance, g, hessian);
            gradient = new Vec4f(g[0], g[1], g[2], g[3]);
            return distance;
        }

    }
}
