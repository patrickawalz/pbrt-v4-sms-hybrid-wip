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

// (not in pbrt-v4) cellular_noise_3d.cs: the 3D cellular noise of cellular_noise.cpp (Jonchier, Derouet-Jourdan, Salvati, JCGT 8(1), 2019), as that code has it:
// cellular_noise_opti (optimal neighbor traversal) and cellular_noise_multi_opti (the multi-level grid with optimal neighbor and depth traversal), with the orders of
// optimal_orders_3d.cs. The paper's code is of 2D only: this is the generalization to 3D that the paper describes (a 3-tree of 8 children in place of the quadtree; the tables
// of the script for 3D; the seeds of the levels have 4 numbers).

using System;

namespace pbrt
{
    public static unsafe partial class CellularNoise
    {
        //////////////////////////////////////////////////
        /////////////// CELLULAR ALGORITHM ///////////////
        //////////////////////////////////////////////////


        // Evaluate the distance between the given grid square (i, j, k) and the query point (single level fct)
        public static void evaluate_distance(in Vec3f query_point, in Vec3i square, ref float min_distance)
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
                min_distance = MathF.Min(min_distance, MathF.Sqrt(d1 * d1 + d2 * d2 + d3 * d3));
            }
        }


        // Evaluate the distance between the given grid square (i, j, k, depth) and the query point (Multi-level grid fct)
        public static void evaluate_distance(in Vec3f query_point, in Vec4i square, ref float min_distance)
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
                min_distance = MathF.Min(min_distance, MathF.Sqrt(d1 * d1 + d2 * d2 + d3 * d3));
            }
        }


        // return true if the current square should be splited
        public static bool does_square_split(in Vec4i square)
        {
            uint seed = genSeed(square.x, square.y, square.z, square.w);
            return (generateFloat(ref seed) <= (float)SPLIT_PROBABILITY);
        }


        // return the non-subdivided quad-tree node to which sample belong
        public static Vec4i get_square_from_sample(in Vec3f query_point)
        {
            Vec4i square = new Vec4i((int)query_point.x, (int)query_point.y, (int)query_point.z, 0);
            float square_scale = 1;

            for (square.w = 0; square.w <= MAX_DEPTH; square.w++)
            {
                square_scale = (float)(1 << square.w);
                square.x = (int)MathF.Floor(query_point.x * square_scale);
                square.y = (int)MathF.Floor(query_point.y * square_scale);
                square.z = (int)MathF.Floor(query_point.z * square_scale);

                if (!does_square_split(square))
                {
                    return square;
                }
            }
            square.w--;
            return square;
        }


        // For a given square, this function will traverse the quad-tree height and
        // return the first non-spliting node it encounter. Return 'square' if
        // no intersection is found at an upper level.
        public static Vec4i get_upper_level_square(in Vec4i square)
        {
            Vec4i result_square = default;
            int square_ratio;
            for (result_square.w = 0; result_square.w < square.w; result_square.w++)
            {
                square_ratio = square.w - result_square.w;
                result_square.x = square.x >> square_ratio;
                result_square.y = square.y >> square_ratio;
                result_square.z = square.z >> square_ratio;

                if (!does_square_split(result_square))
                {
                    return result_square;
                }
            }
            result_square.w = square.w;
            return result_square;
        }


        // Traverse the childs of 'square' and compute the distances from the query point to their child cells
        public static void depth_traversal(in Vec3f query_point, in Vec4i square, int neighborID, ref float distance)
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
                        depth_traversal(query_point, new Vec4i(offsetX, offsetY, offsetZ, sub_square.w), neighborID, ref distance);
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
                evaluate_distance(query_point, square, ref distance);
            }
        }


        // Cellular noise with optimal neighbor traversal and optimal depth traversal
        public static float cellular_noise_multi_opti(in Vec3f query_point)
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
            evaluate_distance(query_point, square, ref distance);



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
        public static float cellular_noise_opti(in Vec3f query_point)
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
            evaluate_distance(query_point, square, ref distance);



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
