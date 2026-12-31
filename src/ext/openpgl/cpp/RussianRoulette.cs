// Port of Intel Open Path Guiding Library (Open PGL), openpgl/include/openpgl/cpp/RussianRoulette.h
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System;
using static openpgl.Common;

namespace openpgl
{
    public static class RussianRoulette
    {
        // Calculating the Russian Roulette survival probability using the common throughput-based RR heuristic (Arvo and Kirk).
        public static float StandardThroughputBasedRussianRoulette(Vector3 throughput, float minSurvivalProbability = 0.0f, float maxSurvivalProbability = 1.0f)
        {
            return MathF.Max(minSurvivalProbability, MathF.Min(maxSurvivalProbability, MathF.Max(throughput.x, MathF.Max(throughput.y, throughput.z))));
        }

        // Calculating the Russian Roulette survival probability using the Guided/Adjoint-driven RR strategy (Vorba and Krivanek 2016, Herholz
        // et al. 2019).
        //
        // throughput: the Monte-Carlo throughput weight of the prefix-path (i.e., LTE evaluation divided by PDF and previous survival
        // probabilities). adjoint: an estimate of the incoming, outgoing, or in-scattered radiance collected when continuing the suffix path.
        // contributionEstimate: an estimate of the final pixel value (i.e., the expected value of the random work).
        public static float GuidedRussianRoulette(Vector3 throughput, Vector3 adjoint, Vector3 contributionEstimate, float minSurvivalProbability = 0.0f,
                                                  float maxSurvivalProbability = 1.0f)
        {
            float survivalProb = 1.0f;
            // Guided/Adjoint-driven Russian Roulette using the weight window as described by
            // Vorba and Krivanek in "Adjoint-Driven Russian Roulette and Splitting in Light Transport Simulation"
            bool adjointValid = isvalid(adjoint.x) && isvalid(adjoint.y) && isvalid(adjoint.z);
            bool adjointZero = adjoint.x == 0.0f && adjoint.y == 0.0f && adjoint.z == 0.0f;
            if (adjointValid && !adjointZero)
            {
                const float s = 5.0f;
                // weight window center
                Vector3 Cww = new Vector3(adjoint.x > 0.0f ? contributionEstimate.x / adjoint.x : 0.0f, adjoint.y > 0.0f ? contributionEstimate.y / adjoint.y : 0.0f,
                                          adjoint.z > 0.0f ? contributionEstimate.z / adjoint.z : 0.0f);
                // weight window lower bound
                Vector3 min = 2.0f * Cww / (1.0f + s);
                // weight window upper bound
                float fbeta = (throughput.x + throughput.y + throughput.z) / 3.0f;
                float fmin = (min.x + min.y + min.z) / 3.0f;
                fmin = fmin > 0 ? fmin : fbeta;
                survivalProb = fbeta / fmin;
            }
            survivalProb = MathF.Max(minSurvivalProbability, survivalProb);
            return MathF.Min(survivalProb, maxSurvivalProbability);
        }
    }
}
