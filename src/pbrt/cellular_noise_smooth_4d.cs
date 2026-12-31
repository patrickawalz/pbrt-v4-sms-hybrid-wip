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

// (not in pbrt-v4) cellular_noise_smooth_4d.cs: the 4D smooth F1 of the Blender Voronoi texture (voronoi_smooth_f1, the parameter h = smoothness) on the cellular noise of Jonchier et al.
// The closest distance d1 is the one of the optimal traversal (cellular_noise_opti_metric / cellular_noise_multi_opti_metric). The smooth distance is the blend of the distances of the points, nearest
// point first, with d the blend so far and the distance of the next point:
//     t = 0.5 + 0.5 (d_smooth - d) / h,   w = smoothstep(t),   d_smooth = d_smooth + w (d - d_smooth) - h w (1 - w)
// the first (nearest) point taken as it is. The blend never grows and a point with d >= d_smooth + h (so any with d >= d1 + h) has w = 0, so the points to blend are exactly those closer than d1 + h:
// they are collected from the grid (the cells of the unit grid, or the leaves of the quad-tree of the multi-level grid, with the same hashes and positions as the paper's code) whose box is closer than
// d1 + h, which makes the smooth distance continuous (the neighbor tables of the paper only reach the closest point). `smoothness` is the h of the code of Blender (the node's value / 2, 0 to 0.5);
// with 0 it is the plain noise. At most 1024 points are kept (the nearest ones). The blend in the order of the distances is the same for every query (so it is continuous), where Blender's own depends on its loop order, which makes steps at the borders of the cells.
using System;

namespace pbrt
{
    public static unsafe partial class CellularNoise
    {
        // The points of the grid (or the leaves of the quad-tree of the multi-level grid) in the square (x, y, z, w, depth) closer than bound, kept sorted by distance in distances
        public static void smooth_collect_4d(in Vec4f query_point, int x, int y, int z, int w, int depth, bool multi_level, in CellularMetric metric, float bound, float* distances, ref int count)
        {
            float size = multi_level ? square_size_at_depth(depth) : 1f;
            float gap_max = 0f;
            gap_max = MathF.Max(gap_max, MathF.Max(MathF.Max((float)x * size - query_point.x, query_point.x - (float)(x + 1) * size), 0f));
            gap_max = MathF.Max(gap_max, MathF.Max(MathF.Max((float)y * size - query_point.y, query_point.y - (float)(y + 1) * size), 0f));
            gap_max = MathF.Max(gap_max, MathF.Max(MathF.Max((float)z * size - query_point.z, query_point.z - (float)(z + 1) * size), 0f));
            gap_max = MathF.Max(gap_max, MathF.Max(MathF.Max((float)w * size - query_point.w, query_point.w - (float)(w + 1) * size), 0f));
            if (!(metric_lower_bound(metric, gap_max) < bound))
            {
                return;
            }
            Vec5i square = new Vec5i(x, y, z, w, depth);
            if (multi_level && depth < MAX_DEPTH && does_square_split(square))
            {
                for (int child = 0; child < 16; child++)
                {
                    smooth_collect_4d(query_point, x * 2 + ((child >> 0) & 1), y * 2 + ((child >> 1) & 1), z * 2 + ((child >> 2) & 1), w * 2 + ((child >> 3) & 1), depth + 1, multi_level, metric, bound, distances, ref count);
                }
                return;
            }
            uint seed = multi_level ? genSeed(x, y, z, w, depth) : genSeed(x, y, z, w);
            Vec4f square_offset = generateVec4f(seed);
            float ex = query_point.x - ((float)x + square_offset.x) * size;
            float ey = query_point.y - ((float)y + square_offset.y) * size;
            float ez = query_point.z - ((float)z + square_offset.z) * size;
            float ew = query_point.w - ((float)w + square_offset.w) * size;
            float distance = metric_distance(metric, ex, ey, ez, ew);
            if (!(distance < bound))
            {
                return;
            }
            int slot = count;
            if (count == 1024)
            {
                if (!(distance < distances[count - 1]))
                {
                    return;
                }
                slot = count - 1;
            }
            else
            {
                count++;
            }
            while (slot > 0 && distances[slot - 1] > distance)
            {
                distances[slot] = distances[slot - 1];
                slot--;
            }
            distances[slot] = distance;
        }

        public static float cellular_noise_opti_smooth(in Vec4f query_point, in CellularMetric metric, float smoothness)
        {
            if (smoothness <= 0f)
            {
                return cellular_noise_opti_metric(query_point, metric);
            }

            float closest = cellular_noise_opti_metric(query_point, metric);
            float bound = closest + smoothness;
            float reach = metric.Kind == CellularMetricKind.SquaredEuclidean ? MathF.Sqrt(bound) : bound;
            float* distances = stackalloc float[1024];
            int count = 0;
            int x_first = (int)MathF.Floor(query_point.x - reach);
            int x_last = (int)MathF.Floor(query_point.x + reach);
            int y_first = (int)MathF.Floor(query_point.y - reach);
            int y_last = (int)MathF.Floor(query_point.y + reach);
            int z_first = (int)MathF.Floor(query_point.z - reach);
            int z_last = (int)MathF.Floor(query_point.z + reach);
            int w_first = (int)MathF.Floor(query_point.w - reach);
            int w_last = (int)MathF.Floor(query_point.w + reach);
            for (int x = x_first; x <= x_last; x++)
            {
                for (int y = y_first; y <= y_last; y++)
                {
                    for (int z = z_first; z <= z_last; z++)
                    {
                        for (int w = w_first; w <= w_last; w++)
                        {
                            smooth_collect_4d(query_point, x, y, z, w, 0, false, metric, bound, distances, ref count);
                        }
                    }
                }
            }
            float smooth_distance = 0f;
            float h = -1f;
            for (int i = 0; i < count; i++)
            {
                smooth_distance = smooth_blend(ref h, smooth_distance, distances[i], smoothness);
            }
            return smooth_distance;
        }

        public static float cellular_noise_multi_opti_smooth(in Vec4f query_point, in CellularMetric metric, float smoothness)
        {
            if (smoothness <= 0f)
            {
                return cellular_noise_multi_opti_metric(query_point, metric);
            }

            float closest = cellular_noise_multi_opti_metric(query_point, metric);
            float bound = closest + smoothness;
            float reach = metric.Kind == CellularMetricKind.SquaredEuclidean ? MathF.Sqrt(bound) : bound;
            float* distances = stackalloc float[1024];
            int count = 0;
            int x_first = (int)MathF.Floor(query_point.x - reach);
            int x_last = (int)MathF.Floor(query_point.x + reach);
            int y_first = (int)MathF.Floor(query_point.y - reach);
            int y_last = (int)MathF.Floor(query_point.y + reach);
            int z_first = (int)MathF.Floor(query_point.z - reach);
            int z_last = (int)MathF.Floor(query_point.z + reach);
            int w_first = (int)MathF.Floor(query_point.w - reach);
            int w_last = (int)MathF.Floor(query_point.w + reach);
            for (int x = x_first; x <= x_last; x++)
            {
                for (int y = y_first; y <= y_last; y++)
                {
                    for (int z = z_first; z <= z_last; z++)
                    {
                        for (int w = w_first; w <= w_last; w++)
                        {
                            smooth_collect_4d(query_point, x, y, z, w, 0, true, metric, bound, distances, ref count);
                        }
                    }
                }
            }
            float smooth_distance = 0f;
            float h = -1f;
            for (int i = 0; i < count; i++)
            {
                smooth_distance = smooth_blend(ref h, smooth_distance, distances[i], smoothness);
            }
            return smooth_distance;
        }

    }
}
