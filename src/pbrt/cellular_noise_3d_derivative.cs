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

// (not in pbrt-v4) cellular_noise_3d_derivative.cs: cellular_noise_3d.cs with the derivatives. The functions are those of cellular_noise_3d.cs with the feature point
// that gives the distance kept next to it; the distance is that of the point, so the gradient of the noise is the unit vector from that point to the query point and
// its Hessian is (identity - unit vector times its transpose) / distance. cellular_noise_opti_derivative and cellular_noise_multi_opti_derivative return the same
// distance as cellular_noise_opti and cellular_noise_multi_opti, and the gradient and (if the pointer is not null) the Hessian, 3 x 3 in row-major order.

using System;

namespace pbrt
{
    public static unsafe partial class CellularNoise
    {
        // Evaluate the distance between the given grid square (i, j, k) and the query point (single level fct)
        public static void evaluate_distance_derivative(in Vec3f query_point, in Vec3i square, ref float min_distance, ref Vec3f closest_point)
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
            if (MathF.Max(MathF.Max(d1, d2), d3) < min_distance)
            {
                float candidate = MathF.Sqrt(d1 * d1 + d2 * d2 + d3 * d3);
                if (candidate < min_distance)
                {
                    min_distance = candidate;
                    closest_point = cellPosition;
                }
            }
        }


        // Evaluate the distance between the given grid square (i, j, k, depth) and the query point (Multi-level grid fct)
        public static void evaluate_distance_derivative(in Vec3f query_point, in Vec4i square, ref float min_distance, ref Vec3f closest_point)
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
            if (MathF.Max(MathF.Max(d1, d2), d3) < min_distance)
            {
                float candidate = MathF.Sqrt(d1 * d1 + d2 * d2 + d3 * d3);
                if (candidate < min_distance)
                {
                    min_distance = candidate;
                    closest_point = cellPosition;
                }
            }
        }


        // Traverse the childs of 'square' and compute the distances from the query point to their child cells
        public static void depth_traversal_derivative(in Vec3f query_point, in Vec4i square, int neighborID, ref float distance, ref Vec3f closest_point)
        {
            if (does_square_split(square) && square.w < MAX_DEPTH)
            {
                Vec4i sub_square = new Vec4i(square.x * 2, square.y * 2, square.z * 2, square.w + 1);
                float sub_square_size = square_size_at_depth(sub_square.w);

                for (int i = 0; i < 8; i++)
                {
                    Cell_3d sub_cell = depth_orders_3d[neighborID, i];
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
                    if (distance > temp_threshold)
                    {
                        depth_traversal_derivative(query_point, new Vec4i(offsetX, offsetY, offsetZ, sub_square.w), neighborID, ref distance, ref closest_point);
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
                evaluate_distance_derivative(query_point, square, ref distance, ref closest_point);
            }
        }


        // Cellular noise with optimal neighbor traversal and optimal depth traversal
        public static float cellular_noise_multi_opti_derivative(in Vec3f query_point, out Vec3f gradient, float* hessian)
        {
            Vec4i square = get_square_from_sample(query_point);

            // Sample floating position within its square
            float u = (query_point.x * (1 << square.w) - (float)square.x);
            float v = (query_point.y * (1 << square.w) - (float)square.y);
            float w = (query_point.z * (1 << square.w) - (float)square.z);

            // Gathering optimal traversal id
            int traversalID = traversal_id_3(u, v, w);

            float* lower_bounds = stackalloc float[12];
            fill_lower_bounds_3d(u, v, w, lower_bounds);

            int neighborID;
            float lower_bound = 0f;
            float distance = float.MaxValue;
            Vec3f closest_point = default;
            evaluate_distance_derivative(query_point, square, ref distance, ref closest_point);



            //For each of the 116 neighbors
            for (int i = 0; i < 116; i++)
            {
                neighborID = orders_3d[traversalID, i];

                // Threshold computation
                lower_bound = 0f;
                if (neighborID < 12)
                {
                    lower_bound = lower_bounds[neighborID];
                }
                else
                {
                    lower_bound = 0f;
                }

                lower_bound /= (float)(1 << square.w);

                if (lower_bound < distance)
                {
                    Cell_3d neighbor_position = neighbors_3d[neighborID];
                    Vec4i neighbor_square = new Vec4i(square.x + neighbor_position.i, square.y + neighbor_position.j, square.z + neighbor_position.k, square.w);

                    Vec4i upper_square = get_upper_level_square(neighbor_square);
                    if (upper_square.w >= square.w)
                    {
                        depth_traversal_derivative(query_point, neighbor_square, neighborID, ref distance, ref closest_point);
                    }
                    else
                    {
                        evaluate_distance_derivative(query_point, upper_square, ref distance, ref closest_point);
                    }
                }
                else
                {
                    break;
                }
            }

            // the gradient and Hessian of the distance to the feature point
            float e1 = query_point.x - closest_point.x;
            float e2 = query_point.y - closest_point.y;
            float e3 = query_point.z - closest_point.z;
            if (distance > 0f)
            {
                float inverse = 1f / distance;
                float n1 = e1 * inverse;
                float n2 = e2 * inverse;
                float n3 = e3 * inverse;
                gradient = new Vec3f(n1, n2, n3);
                if (hessian != null)
                {
                    float* unit = stackalloc float[3];
                    unit[0] = n1;
                    unit[1] = n2;
                    unit[2] = n3;
                    for (int row = 0; row < 3; row++)
                    {
                        for (int column = 0; column < 3; column++)
                        {
                            hessian[row * 3 + column] = ((row == column ? 1f : 0f) - unit[row] * unit[column]) * inverse;
                        }
                    }
                }
            }
            else
            {
                gradient = default;
                if (hessian != null)
                {
                    for (int entry = 0; entry < 9; entry++)
                    {
                        hessian[entry] = 0f;
                    }
                }
            }
            return distance;
        }


        // Cellular noise with optimal neighbor traversal
        public static float cellular_noise_opti_derivative(in Vec3f query_point, out Vec3f gradient, float* hessian)
        {
            Vec3i square = new Vec3i(query_point);

            // Sample floating position within its square
            float u = (query_point.x - (float)square.x);
            float v = (query_point.y - (float)square.y);
            float w = (query_point.z - (float)square.z);

            // Gathering optimal traversal id
            int traversalID = traversal_id_3(u, v, w);

            float* lower_bounds = stackalloc float[12];
            fill_lower_bounds_3d(u, v, w, lower_bounds);

            int neighborID;
            float lower_bound = 0f;
            float distance = float.MaxValue;
            Vec3f closest_point = default;
            evaluate_distance_derivative(query_point, square, ref distance, ref closest_point);



            //For each of the 116 neighbors
            for (int i = 0; i < 116; i++)
            {
                neighborID = orders_3d[traversalID, i];

                // Threshold computation
                lower_bound = neighborID < 12 ? lower_bounds[neighborID] : 0f;

                if (distance > lower_bound)
                {
                    Cell_3d neighbor_position = neighbors_3d[neighborID];
                    Vec3i neighbor_square = new Vec3i(square.x + neighbor_position.i, square.y + neighbor_position.j, square.z + neighbor_position.k);

                    evaluate_distance_derivative(query_point, neighbor_square, ref distance, ref closest_point);
                }
                else
                {
                    break;
                }
            }

            // the gradient and Hessian of the distance to the feature point
            float e1 = query_point.x - closest_point.x;
            float e2 = query_point.y - closest_point.y;
            float e3 = query_point.z - closest_point.z;
            if (distance > 0f)
            {
                float inverse = 1f / distance;
                float n1 = e1 * inverse;
                float n2 = e2 * inverse;
                float n3 = e3 * inverse;
                gradient = new Vec3f(n1, n2, n3);
                if (hessian != null)
                {
                    float* unit = stackalloc float[3];
                    unit[0] = n1;
                    unit[1] = n2;
                    unit[2] = n3;
                    for (int row = 0; row < 3; row++)
                    {
                        for (int column = 0; column < 3; column++)
                        {
                            hessian[row * 3 + column] = ((row == column ? 1f : 0f) - unit[row] * unit[column]) * inverse;
                        }
                    }
                }
            }
            else
            {
                gradient = default;
                if (hessian != null)
                {
                    for (int entry = 0; entry < 9; entry++)
                    {
                        hessian[entry] = 0f;
                    }
                }
            }
            return distance;
        }

    }
}
