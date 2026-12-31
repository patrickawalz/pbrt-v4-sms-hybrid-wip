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

// (not in pbrt-v4) cellular_noise_smooth_common.cs: the smoothstep and the blend of the smooth F1 of the Blender Voronoi texture (voronoi_smooth_f1), with the derivative of the blend. h is the weight of the last
// blend, -1 before the first point (which is taken as it is).

using System;

namespace pbrt
{
    public static unsafe partial class CellularNoise
    {
        public static float smooth_step(float x)
        {
            if (x < 0f)
            {
                return 0f;
            }
            if (x >= 1f)
            {
                return 1f;
            }
            return (3f - 2f * x) * (x * x);
        }

        public static float smooth_blend(ref float h, float smooth_distance, float distance, float smoothness)
        {
            if (h == -1f)
            {
                h = 1f;
                return distance;
            }
            h = smooth_step(0.5f + 0.5f * (smooth_distance - distance) / smoothness);
            float correction = smoothness * h * (1f - h);
            return smooth_distance + h * (distance - smooth_distance) - correction;
        }

        // The same with the gradient and the Hessian: state[0] the blend, state[1..4] its gradient, state[5..20] its Hessian (row stride 4); the gradient (D numbers) and the Hessian (D x D, row-major)
        // of the distance of the next point
        public static void smooth_blend_derivative(ref float h, float* state, float distance, float* distance_gradient, float* distance_hessian, float smoothness, int dimensions)
        {
            if (h == -1f)
            {
                h = 1f;
                state[0] = distance;
                for (int i = 0; i < dimensions; i++)
                {
                    state[1 + i] = distance_gradient[i];
                    for (int j = 0; j < dimensions; j++)
                    {
                        state[5 + i * 4 + j] = distance_hessian[i * dimensions + j];
                    }
                }
                return;
            }
            float smooth_distance = state[0];
            float difference = distance - smooth_distance;
            float t = 0.5f - 0.5f * difference / smoothness;
            h = smooth_step(t);
            float h_slope = 0f;
            float h_curvature = 0f;
            if (t > 0f && t < 1f)
            {
                h_slope = 6f * t * (1f - t);
                h_curvature = 6f - 12f * t;
            }
            float* t_gradient = stackalloc float[4];
            float* h_gradient = stackalloc float[4];
            for (int i = 0; i < dimensions; i++)
            {
                t_gradient[i] = 0.5f / smoothness * (state[1 + i] - distance_gradient[i]);
                h_gradient[i] = h_slope * t_gradient[i];
            }
            float* new_hessian = stackalloc float[16];
            float inner = difference - smoothness + 2f * smoothness * h;
            for (int i = 0; i < dimensions; i++)
            {
                for (int j = 0; j < dimensions; j++)
                {
                    float t_hessian = 0.5f / smoothness * (state[5 + i * 4 + j] - distance_hessian[i * dimensions + j]);
                    float h_hessian = h_curvature * t_gradient[i] * t_gradient[j] + h_slope * t_hessian;
                    new_hessian[i * 4 + j] = inner * h_hessian + 2f * smoothness * h_gradient[i] * h_gradient[j] + (1f - h) * state[5 + i * 4 + j] + h * distance_hessian[i * dimensions + j]
                                             - h_gradient[i] * state[1 + j] - state[1 + i] * h_gradient[j] + h_gradient[i] * distance_gradient[j] + distance_gradient[i] * h_gradient[j];
                }
            }
            float* new_gradient = stackalloc float[4];
            for (int i = 0; i < dimensions; i++)
            {
                new_gradient[i] = inner * h_gradient[i] + (1f - h) * state[1 + i] + h * distance_gradient[i];
            }
            state[0] = smooth_distance + h * difference - smoothness * h * (1f - h);
            for (int i = 0; i < dimensions; i++)
            {
                state[1 + i] = new_gradient[i];
                for (int j = 0; j < dimensions; j++)
                {
                    state[5 + i * 4 + j] = new_hessian[i * 4 + j];
                }
            }
        }
    }
}
