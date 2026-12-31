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

// (not in pbrt-v4) cellular_noise_2d.cs: the 2D cellular noise of cellular_noise.cpp (Jonchier, Derouet-Jourdan, Salvati, JCGT 8(1), 2019), as that code has it:
// cellular_noise_opti (optimal neighbor traversal) and cellular_noise_multi_opti (the multi-level grid with optimal neighbor and depth traversal), with the orders of
// optimal_orders_2d.cs.

using System;

namespace pbrt
{
    public static unsafe partial class CellularNoise
    {
        //////////////////////////////////////////////////
        /////////////// CELLULAR ALGORITHM ///////////////
        //////////////////////////////////////////////////


        // Evaluate the distance between the given grid square (i, j) and the query point (single level fct)
        public static void evaluate_distance(in Vec2f query_point, in Vec2i square, ref float min_distance)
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
                min_distance = MathF.Min(min_distance, MathF.Sqrt(d1 * d1 + d2 * d2));
            }
        }


        // Evaluate the distance between the given grid square (i, j, depth) and the query point (Multi-level grid fct)
        public static void evaluate_distance(in Vec2f query_point, in Vec3i square, ref float min_distance)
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
                min_distance = MathF.Min(min_distance, MathF.Sqrt(d1 * d1 + d2 * d2));
            }
        }


        // return true if the current square should be splited
        public static bool does_square_split(in Vec3i square)
        {
            uint seed = genSeed(square.x, square.y, square.z);
            return (generateFloat(ref seed) <= (float)SPLIT_PROBABILITY);
        }


        // return the non-subdivided quad-tree node to which sample belong
        public static Vec3i get_square_from_sample(in Vec2f query_point)
        {
            Vec3i square = new Vec3i((int)query_point.x, (int)query_point.y, 0);
            float square_scale = 1;

            for (square.z = 0; square.z <= MAX_DEPTH; square.z++)
            {
                square_scale = (float)(1 << square.z);
                square.x = (int)MathF.Floor(query_point.x * square_scale);
                square.y = (int)MathF.Floor(query_point.y * square_scale);

                if (!does_square_split(square))
                {
                    return square;
                }
            }
            square.z--;
            return square;
        }


        // For a given square, this function will traverse the quad-tree height and
        // return the first non-spliting node it encounter. Return 'square' if
        // no intersection is found at an upper level.
        public static Vec3i get_upper_level_square(in Vec3i square)
        {
            Vec3i result_square = default;
            int square_ratio;
            for (result_square.z = 0; result_square.z < square.z; result_square.z++)
            {
                square_ratio = square.z - result_square.z;
                result_square.x = square.x >> square_ratio;
                result_square.y = square.y >> square_ratio;

                if (!does_square_split(result_square))
                {
                    return result_square;
                }
            }
            result_square.z = square.z;
            return result_square;
        }


        // Traverse the childs of 'square' and compute the distances from the query point to their child cells
        public static void depth_traversal(in Vec2f query_point, in Vec3i square, int neighborID, ref float distance)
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
                        depth_traversal(query_point, new Vec3i(offsetX, offsetY, sub_square.z), neighborID, ref distance);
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
                evaluate_distance(query_point, square, ref distance);
            }
        }


        // Cellular noise with optimal neighbor traversal and optimal depth traversal
        public static float cellular_noise_multi_opti(in Vec2f query_point)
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
            evaluate_distance(query_point, square, ref distance);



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
                        depth_traversal(query_point, neighbor_square, neighborID, ref distance);
                    }
                    else
                    {
                        evaluate_distance(query_point, upper_square, ref distance);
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
        public static float cellular_noise_opti(in Vec2f query_point)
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
            evaluate_distance(query_point, square, ref distance);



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

                    evaluate_distance(query_point, neighbor_square, ref distance);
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
