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

// (not in pbrt-v4) cellular_noise_2d_derivative.cs: cellular_noise_2d.cs with the derivatives. The functions are those of cellular_noise_2d.cs with the feature point
// that gives the distance kept next to it; the distance is that of the point, so the gradient of the noise is the unit vector from that point to the query point and
// its Hessian is (identity - unit vector times its transpose) / distance. cellular_noise_opti_derivative and cellular_noise_multi_opti_derivative return the same
// distance as cellular_noise_opti and cellular_noise_multi_opti, and the gradient and (if the pointer is not null) the Hessian, 2 x 2 in row-major order.

using System;

namespace pbrt
{
    public static unsafe partial class CellularNoise
    {
        // Evaluate the distance between the given grid square (i, j) and the query point (single level fct)
        public static void evaluate_distance_derivative(in Vec2f query_point, in Vec2i square, ref float min_distance, ref Vec2f closest_point)
        {
            // Cell offset in its square
            uint seed = genSeed(square.x, square.y);
            Vec2f square_offset = generateVec2f(seed);

            // Generation of the square cell position in coord space
            Vec2f cellPosition = new Vec2f(square.x + square_offset.x, square.y + square_offset.y);

            // Infinite distance test to avoid computation of a square root if possible.
            float d1 = MathF.Abs(query_point.x - cellPosition.x);
            float d2 = MathF.Abs(query_point.y - cellPosition.y);
            if (MathF.Max(d1, d2) < min_distance)
            {
                float candidate = MathF.Sqrt(d1 * d1 + d2 * d2);
                if (candidate < min_distance)
                {
                    min_distance = candidate;
                    closest_point = cellPosition;
                }
            }
        }


        // Evaluate the distance between the given grid square (i, j, depth) and the query point (Multi-level grid fct)
        public static void evaluate_distance_derivative(in Vec2f query_point, in Vec3i square, ref float min_distance, ref Vec2f closest_point)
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
            if (MathF.Max(d1, d2) < min_distance)
            {
                float candidate = MathF.Sqrt(d1 * d1 + d2 * d2);
                if (candidate < min_distance)
                {
                    min_distance = candidate;
                    closest_point = cellPosition;
                }
            }
        }


        // Traverse the childs of 'square' and compute the distances from the query point to their child cells
        public static void depth_traversal_derivative(in Vec2f query_point, in Vec3i square, int neighborID, ref float distance, ref Vec2f closest_point)
        {
            if (does_square_split(square) && square.z < MAX_DEPTH)
            {
                Vec3i sub_square = new Vec3i(square.x * 2, square.y * 2, square.z + 1);
                float sub_square_size = square_size_at_depth(sub_square.z);

                for (int i = 0; i < 4; i++)
                {
                    Cell_2d sub_cell = depth_orders_2d[neighborID, i];
                    int offsetX = sub_square.x + sub_cell.i;
                    int offsetY = sub_square.y + sub_cell.j;

                    float d1 = ((float)offsetX * sub_square_size) - query_point.x;
                    float d2 = ((float)offsetY * sub_square_size) - query_point.y;
                    d1 = (d1 < 0) ? (query_point.x - ((float)(offsetX + 1) * sub_square_size)) : d1;
                    d2 = (d2 < 0) ? (query_point.y - ((float)(offsetY + 1) * sub_square_size)) : d2;

                    float temp_threshold = MathF.Max(d1, d2);

                    // updated threshold for sub square traversal
                    if (distance > temp_threshold)
                    {
                        depth_traversal_derivative(query_point, new Vec3i(offsetX, offsetY, sub_square.z), neighborID, ref distance, ref closest_point);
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
                evaluate_distance_derivative(query_point, square, ref distance, ref closest_point);
            }
        }


        // Cellular noise with optimal neighbor traversal and optimal depth traversal
        public static float cellular_noise_multi_opti_derivative(in Vec2f query_point, out Vec2f gradient, float* hessian)
        {
            Vec3i square = get_square_from_sample(query_point);

            // Sample floating position within its square
            float u = (query_point.x * (1 << square.z) - (float)square.x);
            float v = (query_point.y * (1 << square.z) - (float)square.y);

            // Gathering optimal traversal id
            int traversalID = traversal_id_2(u, v);

            float* lower_bounds = stackalloc float[8];
            fill_lower_bounds_2d(u, v, lower_bounds);

            int neighborID;
            float lower_bound = 0f;
            float distance = float.MaxValue;
            Vec2f closest_point = default;
            evaluate_distance_derivative(query_point, square, ref distance, ref closest_point);



            //For each of the 20 neighbors
            for (int i = 0; i < 20; i++)
            {
                neighborID = orders_2d[traversalID, i];

                // Threshold computation
                lower_bound = 0f;
                if (neighborID < 8)
                {
                    lower_bound = lower_bounds[neighborID];
                }
                else
                {
                    lower_bound = 0f;
                }

                lower_bound /= (float)(1 << square.z);

                if (lower_bound < distance)
                {
                    Cell_2d neighbor_position = neighbors_2d[neighborID];
                    Vec3i neighbor_square = new Vec3i(square.x + neighbor_position.i, square.y + neighbor_position.j, square.z);

                    Vec3i upper_square = get_upper_level_square(neighbor_square);
                    if (upper_square.z >= square.z)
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
            if (distance > 0f)
            {
                float inverse = 1f / distance;
                float n1 = e1 * inverse;
                float n2 = e2 * inverse;
                gradient = new Vec2f(n1, n2);
                if (hessian != null)
                {
                    float* unit = stackalloc float[2];
                    unit[0] = n1;
                    unit[1] = n2;
                    for (int row = 0; row < 2; row++)
                    {
                        for (int column = 0; column < 2; column++)
                        {
                            hessian[row * 2 + column] = ((row == column ? 1f : 0f) - unit[row] * unit[column]) * inverse;
                        }
                    }
                }
            }
            else
            {
                gradient = default;
                if (hessian != null)
                {
                    for (int entry = 0; entry < 4; entry++)
                    {
                        hessian[entry] = 0f;
                    }
                }
            }
            return distance;
        }


        // Cellular noise with optimal neighbor traversal
        public static float cellular_noise_opti_derivative(in Vec2f query_point, out Vec2f gradient, float* hessian)
        {
            Vec2i square = new Vec2i(query_point);

            // Sample floating position within its square
            float u = (query_point.x - (float)square.x);
            float v = (query_point.y - (float)square.y);

            // Gathering optimal traversal id
            int traversalID = traversal_id_2(u, v);

            float* lower_bounds = stackalloc float[8];
            fill_lower_bounds_2d(u, v, lower_bounds);

            int neighborID;
            float lower_bound = 0f;
            float distance = float.MaxValue;
            Vec2f closest_point = default;
            evaluate_distance_derivative(query_point, square, ref distance, ref closest_point);



            //For each of the 20 neighbors
            for (int i = 0; i < 20; i++)
            {
                neighborID = orders_2d[traversalID, i];

                // Threshold computation
                lower_bound = neighborID < 8 ? lower_bounds[neighborID] : 0f;

                if (distance > lower_bound)
                {
                    Cell_2d neighbor_position = neighbors_2d[neighborID];
                    Vec2i neighbor_square = new Vec2i(square.x + neighbor_position.i, square.y + neighbor_position.j);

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
            if (distance > 0f)
            {
                float inverse = 1f / distance;
                float n1 = e1 * inverse;
                float n2 = e2 * inverse;
                gradient = new Vec2f(n1, n2);
                if (hessian != null)
                {
                    float* unit = stackalloc float[2];
                    unit[0] = n1;
                    unit[1] = n2;
                    for (int row = 0; row < 2; row++)
                    {
                        for (int column = 0; column < 2; column++)
                        {
                            hessian[row * 2 + column] = ((row == column ? 1f : 0f) - unit[row] * unit[column]) * inverse;
                        }
                    }
                }
            }
            else
            {
                gradient = default;
                if (hessian != null)
                {
                    for (int entry = 0; entry < 4; entry++)
                    {
                        hessian[entry] = 0f;
                    }
                }
            }
            return distance;
        }

    }
}
