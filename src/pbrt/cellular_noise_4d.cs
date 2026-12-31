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

// (not in pbrt-v4) cellular_noise_4d.cs: the 4D cellular noise of cellular_noise.cpp (Jonchier, Derouet-Jourdan, Salvati, JCGT 8(1), 2019), as that code has it:
// cellular_noise_opti (optimal neighbor traversal) and cellular_noise_multi_opti (the multi-level grid with optimal neighbor and depth traversal), with the orders of
// optimal_orders_4d.cs. The paper's code is of 2D only: this is the generalization to 4D that the paper describes (a 4-tree of 16 children in place of the quadtree; the tables
// of the script for 4D; the seeds of the levels have 5 numbers).

using System;

namespace pbrt
{
    public static unsafe partial class CellularNoise
    {
        //////////////////////////////////////////////////
        /////////////// CELLULAR ALGORITHM ///////////////
        //////////////////////////////////////////////////


        // Evaluate the distance between the given grid square (i, j, k, l) and the query point (single level fct)
        public static void evaluate_distance(in Vec4f query_point, in Vec4i square, ref float min_distance)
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
            if (MathF.Max(MathF.Max(MathF.Max(d1, d2), d3), d4) < min_distance)
            {
                min_distance = MathF.Min(min_distance, MathF.Sqrt(d1 * d1 + d2 * d2 + d3 * d3 + d4 * d4));
            }
        }


        // Evaluate the distance between the given grid square (i, j, k, l, depth) and the query point (Multi-level grid fct)
        public static void evaluate_distance(in Vec4f query_point, in Vec5i square, ref float min_distance)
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
            if (MathF.Max(MathF.Max(MathF.Max(d1, d2), d3), d4) < min_distance)
            {
                min_distance = MathF.Min(min_distance, MathF.Sqrt(d1 * d1 + d2 * d2 + d3 * d3 + d4 * d4));
            }
        }


        // return true if the current square should be splited
        public static bool does_square_split(in Vec5i square)
        {
            uint seed = genSeed(square.x, square.y, square.z, square.w, square.t);
            return (generateFloat(ref seed) <= (float)SPLIT_PROBABILITY);
        }


        // return the non-subdivided quad-tree node to which sample belong
        public static Vec5i get_square_from_sample(in Vec4f query_point)
        {
            Vec5i square = new Vec5i((int)query_point.x, (int)query_point.y, (int)query_point.z, (int)query_point.w, 0);
            float square_scale = 1;

            for (square.t = 0; square.t <= MAX_DEPTH; square.t++)
            {
                square_scale = (float)(1 << square.t);
                square.x = (int)MathF.Floor(query_point.x * square_scale);
                square.y = (int)MathF.Floor(query_point.y * square_scale);
                square.z = (int)MathF.Floor(query_point.z * square_scale);
                square.w = (int)MathF.Floor(query_point.w * square_scale);

                if (!does_square_split(square))
                {
                    return square;
                }
            }
            square.t--;
            return square;
        }


        // For a given square, this function will traverse the quad-tree height and
        // return the first non-spliting node it encounter. Return 'square' if
        // no intersection is found at an upper level.
        public static Vec5i get_upper_level_square(in Vec5i square)
        {
            Vec5i result_square = default;
            int square_ratio;
            for (result_square.t = 0; result_square.t < square.t; result_square.t++)
            {
                square_ratio = square.t - result_square.t;
                result_square.x = square.x >> square_ratio;
                result_square.y = square.y >> square_ratio;
                result_square.z = square.z >> square_ratio;
                result_square.w = square.w >> square_ratio;

                if (!does_square_split(result_square))
                {
                    return result_square;
                }
            }
            result_square.t = square.t;
            return result_square;
        }


        // Traverse the childs of 'square' and compute the distances from the query point to their child cells
        public static void depth_traversal(in Vec4f query_point, in Vec5i square, int neighborID, ref float distance)
        {
            if (does_square_split(square) && square.t < MAX_DEPTH)
            {
                Vec5i sub_square = new Vec5i(square.x * 2, square.y * 2, square.z * 2, square.w * 2, square.t + 1);
                float sub_square_size = square_size_at_depth(sub_square.t);

                for (int i = 0; i < 16; i++)
                {
                    Cell_4d sub_cell = depth_orders_4d[neighborID, i];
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
                    if (distance > temp_threshold)
                    {
                        depth_traversal(query_point, new Vec5i(offsetX, offsetY, offsetZ, offsetW, sub_square.t), neighborID, ref distance);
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
                evaluate_distance(query_point, square, ref distance);
            }
        }


        // Cellular noise with optimal neighbor traversal and optimal depth traversal
        public static float cellular_noise_multi_opti(in Vec4f query_point)
        {
            Vec5i square = get_square_from_sample(query_point);

            // Sample floating position within its square
            float u = (query_point.x * (1 << square.t) - (float)square.x);
            float v = (query_point.y * (1 << square.t) - (float)square.y);
            float w = (query_point.z * (1 << square.t) - (float)square.z);
            float t = (query_point.w * (1 << square.t) - (float)square.w);

            // Gathering optimal traversal id
            int traversalID = traversal_id_4(u, v, w, t);

            float* lower_bounds = stackalloc float[16];
            fill_lower_bounds_4d(u, v, w, t, lower_bounds);

            int neighborID;
            float lower_bound = 0f;
            float distance = float.MaxValue;
            evaluate_distance(query_point, square, ref distance);



            //For each of the 608 neighbors
            for (int i = 0; i < 608; i++)
            {
                neighborID = orders_4d[traversalID, i];

                // Threshold computation
                lower_bound = 0f;
                if (neighborID < 16)
                {
                    lower_bound = lower_bounds[neighborID];
                }
                else
                {
                    lower_bound = 0f;
                }

                lower_bound /= (float)(1 << square.t);

                if (lower_bound < distance)
                {
                    Cell_4d neighbor_position = neighbors_4d[neighborID];
                    Vec5i neighbor_square = new Vec5i(square.x + neighbor_position.i, square.y + neighbor_position.j, square.z + neighbor_position.k, square.w + neighbor_position.l, square.t);

                    Vec5i upper_square = get_upper_level_square(neighbor_square);
                    if (upper_square.t >= square.t)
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
        public static float cellular_noise_opti(in Vec4f query_point)
        {
            Vec4i square = new Vec4i(query_point);

            // Sample floating position within its square
            float u = (query_point.x - (float)square.x);
            float v = (query_point.y - (float)square.y);
            float w = (query_point.z - (float)square.z);
            float t = (query_point.w - (float)square.w);

            // Gathering optimal traversal id
            int traversalID = traversal_id_4(u, v, w, t);

            float* lower_bounds = stackalloc float[16];
            fill_lower_bounds_4d(u, v, w, t, lower_bounds);

            int neighborID;
            float lower_bound = 0f;
            float distance = float.MaxValue;
            evaluate_distance(query_point, square, ref distance);



            //For each of the 608 neighbors
            for (int i = 0; i < 608; i++)
            {
                neighborID = orders_4d[traversalID, i];

                // Threshold computation
                lower_bound = neighborID < 16 ? lower_bounds[neighborID] : 0f;

                if (distance > lower_bound)
                {
                    Cell_4d neighbor_position = neighbors_4d[neighborID];
                    Vec4i neighbor_square = new Vec4i(square.x + neighbor_position.i, square.y + neighbor_position.j, square.z + neighbor_position.k, square.w + neighbor_position.l);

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
