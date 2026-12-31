// Port of Intel Open Path Guiding Library (Open PGL), openpgl/directional/vmm/AdaptiveSplitandMergeFactory.h, for
// ParallaxAwareVonMisesFisherMixture<8, 32, true>
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using static openpgl.Common;

namespace openpgl
{
    /**
     * @brief Class that implements the variance-aware, Chi^2-based, split and merge fitting algorithm for parametric mixture models.
     *
     * This AdaptiveSplitAndMergeFactory implements the variance-aware Split-and-Merge (SaM) algorithm, for parametric mixture models
     * based on the work of Ruppert et al. "Robust Fitting of Parallax-Aware Mixtures for Path Guiding". This class implements the
     * basic split and merge fitting and updating structure and offloads the calculation of the splitting statistics and the actual
     * splitting and merging to the VMMChiSquareComponentSplitter and VMMChiSquareComponentMerger helper classes. At the moment the
     * implementation supports parallax-aware von Mises-Fisher mixtures but can in principle be extended to any parametric mixture
     * model.
     */
    public class AdaptiveSplitAndMergeFactory
    {
        public const PGL_DIRECTIONAL_DISTRIBUTION_TYPE DIRECTIONAL_DISTRIBUTION_TYPE = PGL_DIRECTIONAL_DISTRIBUTION_TYPE.PGL_DIRECTIONAL_DISTRIBUTION_PARALLAX_AWARE_VMM;

        const int MaxComponents = ParallaxAwareVonMisesFisherMixture.MaxComponents;

        // The configuration struct containing all fitting relevant parameters.
        public class Configuration
        {
            // The fitting parameter set for the weighted MAP EM fitting.
            public ParallaxAwareVonMisesFisherWeightedEMFactory.Configuration weightedEMCfg = new ParallaxAwareVonMisesFisherWeightedEMFactory.Configuration();

            // The min. Chi^2 threshold for splitting a mixture component
            public float splittingThreshold = 0.5f;
            // The max. Chi^2 threshold for merging a two mixture components
            public float mergingThreshold = 0.025f;

            // If SaM should be active or not. Mainly for debugging purpose.
            public bool useSplitAndMerge = true;

            public bool partialReFit = false;

            // How many split iteration should be performed per update.
            public uint maxSplitItr = 1;

            // The min. number of samples processed after the last merge step required to trigger a splitting step
            public uint minSamplesForSplitting = 0;
            // The min. number of samples processed after the last merge step required to trigger partial refitting after splitting
            public uint minSamplesForPartialRefitting = 0;
            // The min. number of samples processed after the last merge step required to trigger a merge step
            public uint minSamplesForMerging = 0;

            public void serialize(BinaryWriter stream)
            {
                weightedEMCfg.serialize(stream);

                stream.Write(splittingThreshold);
                stream.Write(mergingThreshold);

                stream.Write(partialReFit);
                stream.Write(maxSplitItr);

                stream.Write(minSamplesForSplitting);
                stream.Write(minSamplesForMerging);
                stream.Write(minSamplesForPartialRefitting);
            }

            public void deserialize(BinaryReader stream)
            {
                weightedEMCfg.deserialize(stream);

                splittingThreshold = stream.ReadSingle();
                mergingThreshold = stream.ReadSingle();

                partialReFit = stream.ReadBoolean();
                maxSplitItr = stream.ReadUInt32();

                minSamplesForSplitting = stream.ReadUInt32();
                minSamplesForMerging = stream.ReadUInt32();
                minSamplesForPartialRefitting = stream.ReadUInt32();
            }

            public string toString()
            {
                CultureInfo c = CultureInfo.InvariantCulture;
                string ss = "Configuration:\n";
                ss += "\tweightedEMCfg = " + weightedEMCfg.toString() + "\n";

                ss += "\tsplittingThreshold = " + splittingThreshold.ToString(c) + "\n";
                ss += "\tmergingThreshold = " + mergingThreshold.ToString(c) + "\n";

                ss += "\tuseSplitAndMerge = " + (useSplitAndMerge ? "1" : "0") + "\n";

                ss += "\tpartialReFit = " + (partialReFit ? "1" : "0") + "\n";
                ss += "\tmaxSplitItr = " + maxSplitItr + "\n";

                ss += "\tminSamplesForSplitting = " + minSamplesForSplitting + "\n";
                ss += "\tminSamplesForPartialRefitting = " + minSamplesForPartialRefitting + "\n";
                ss += "\tminSamplesForMerging = " + minSamplesForMerging + "\n";
                return ss;
            }

            public bool Equals(Configuration b)
            {
                bool equal = true;
                if (splittingThreshold != b.splittingThreshold || mergingThreshold != b.mergingThreshold || useSplitAndMerge != b.useSplitAndMerge || partialReFit != b.partialReFit ||
                    maxSplitItr != b.maxSplitItr || minSamplesForSplitting != b.minSamplesForSplitting || minSamplesForPartialRefitting != b.minSamplesForPartialRefitting ||
                    minSamplesForMerging != b.minSamplesForMerging || !weightedEMCfg.Equals(b.weightedEMCfg))
                {
                    equal = false;
                }
                return equal;
            }
        }

        // The sufficient statistics needed to fit a parametric mixture using the split and merge approach.
        public struct Statistics
        {
            public ParallaxAwareVonMisesFisherWeightedEMFactory.SufficientStatistics sufficientStatistics;
            public VonMisesFisherChiSquareComponentSplitter.ComponentSplitStatistics splittingStatistics;

            public ulong numSamplesAfterLastSplit;
            public ulong numSamplesAfterLastMerge;

            // (the default member initializers of the C++ structs)
            public static Statistics Create()
            {
                Statistics stats = new Statistics();
                stats.sufficientStatistics = ParallaxAwareVonMisesFisherWeightedEMFactory.SufficientStatistics.Create();
                return stats;
            }

            // Clears the statistics for the _numComponents of mixture components.
            public void clear(ulong _numComponents)
            {
                sufficientStatistics.clear(_numComponents);
                splittingStatistics.clear(_numComponents);

                numSamplesAfterLastSplit = 0;
                numSamplesAfterLastMerge = 0;
            }

            // Clears the statistics for all mixture components.
            public void clearAll()
            {
                clear(MaxComponents);
            }

            // Decays the strength of the sufficient statistics by a constant factor.
            // Through this decay the sufficient statistics have less influence on upcoming updates.
            public void decay(float alpha)
            {
                sufficientStatistics.decay(alpha);
                splittingStatistics.decay(alpha);
            }

            public void serialize(BinaryWriter stream)
            {
                sufficientStatistics.serialize(stream);
                splittingStatistics.serialize(stream);
                stream.Write(numSamplesAfterLastSplit);
                stream.Write(numSamplesAfterLastMerge);
            }

            public void deserialize(BinaryReader stream)
            {
                sufficientStatistics.deserialize(stream);
                splittingStatistics.deserialize(stream);
                numSamplesAfterLastSplit = stream.ReadUInt64();
                numSamplesAfterLastMerge = stream.ReadUInt64();
            }

            // Checks if all values in the sufficient statistic are valid (e.g., finite or in the correct ranges).
            public bool isValid()
            {
                bool valid = true;
                valid = valid && sufficientStatistics.isValid();
                OPENPGL_ASSERT(valid);
                valid = valid && splittingStatistics.isValid();
                OPENPGL_ASSERT(valid);
                return valid;
            }

            // Returns the number of mixture components the sufficient statistics cover.
            public ulong getNumComponents()
            {
                OPENPGL_ASSERT(sufficientStatistics.getNumComponents() == splittingStatistics.getNumComponents());
                return sufficientStatistics.getNumComponents();
            }

            // Returns the number of overall samples represented by the sufficient statistics.
            // NOTE: Due to decay this number does not need to represent the actual/overall number of samples.
            public float getNumSamples()
            {
                return sufficientStatistics.getNumSamples();
            }

            public string toString()
            {
                string ss = "Statistics:\n";
                ss += "\tsufficientStatistics:" + sufficientStatistics.toString() + "\n";
                ss += "\tsplittingStatistics:" + splittingStatistics.toString() + "\n";
                ss += "\tnumSamplesAfterLastSplit = " + numSamplesAfterLastSplit + "\n";
                ss += "\tnumSamplesAfterLastMerge = " + numSamplesAfterLastMerge + "\n";
                return ss;
            }

            public bool Equals(in Statistics b)
            {
                bool equal = true;
                if (numSamplesAfterLastSplit != b.numSamplesAfterLastSplit || numSamplesAfterLastMerge != b.numSamplesAfterLastMerge)
                {
                    equal = false;
                }
                if (!sufficientStatistics.Equals(b.sufficientStatistics) || !splittingStatistics.Equals(b.splittingStatistics))
                {
                    equal = false;
                }
                return equal;
            }
        }

        // A set of statistics of a split and merge fitting/update pass.
        public struct FittingStatistics
        {
            public ulong numSamples;
            public ulong numSplits;
            public ulong numMerges;
            public ulong numComponents;

            public ulong numUpdateWEMIterations;
            public ulong numPartialUpdateWEMIterations;

            public string toString()
            {
                string ss = "FittingStatistics:\n";
                ss += "\tnumSamples:" + numSamples + "\n";
                ss += "\tnumSplits:" + numSplits + "\n";
                ss += "\tnumMerges:" + numMerges + "\n";
                ss += "\tnumComponents:" + numComponents + "\n";
                ss += "\tnumUpdateWEMIterations:" + numUpdateWEMIterations + "\n";
                ss += "\tnumPartialUpdateWEMIterations:" + numPartialUpdateWEMIterations + "\n";
                return ss;
            }
        }

        // (the C++ makes a WeightedEMFactory, a Splitter and a Merger in each call; they hold no state that a call changes)
        static readonly ParallaxAwareVonMisesFisherWeightedEMFactory factory = new ParallaxAwareVonMisesFisherWeightedEMFactory();
        static readonly VonMisesFisherChiSquareComponentSplitter splitter = new VonMisesFisherChiSquareComponentSplitter();
        static readonly VonMisesFisherChiSquareComponentMerger merger = new VonMisesFisherChiSquareComponentMerger();

        /**
         * @brief Pre-processing function that will be called to prepare the samples for the fit or update step.
         *
         * This pre-processing function need to be called before the fit or update function to preapare the training samples.
         * Based on the used model (e.g., parallax-aware von Mises-Fisher mixtures) the function can make adjustments to the
         * sample data (e.g., pivot point re-projection).
         */
        public void prepareSamples(Span<SampleData> samples, in SampleStatistics sampleStatistics, Configuration cfg)
        {
            factory.prepareSamples(samples, sampleStatistics, cfg.weightedEMCfg);
        }

        /**
         * @brief The function for the initial fitting of the parametric mixture from a set of weighted samples using the split and merge approach.
         *
         * The function fits a mixture model from a set of training samples (i.e., weighted directional samples). It starts by fitting the mixture
         * using classical weighted MAP EM followed by a variance-aware split and merge step. During splitting the splitted mixture components are
         * partially re-fitted to the observed data. During this initial fit the components are split and refitted until no component meets the split
         * criteria or if the number of maximum components is reached. After the splitting one merge pass is performed.
         */
        public void fit(ref ParallaxAwareVonMisesFisherMixture vmm, ref Statistics stats, ReadOnlySpan<SampleData> samples, Configuration cfg, ref FittingStatistics fitStats)
        {
            ulong numComponents = cfg.weightedEMCfg.initK;
            stats.clear(numComponents);

            // Initial fitting of the mixture using standard weighted EM
            ParallaxAwareVonMisesFisherWeightedEMFactory.FittingStatistics wemFitStats = new ParallaxAwareVonMisesFisherWeightedEMFactory.FittingStatistics();
            factory.fitMixture(ref vmm, ref stats.sufficientStatistics, samples, cfg.weightedEMCfg, ref wemFitStats);
            factory.initComponentDistances(ref vmm, ref stats.sufficientStatistics, samples);

            OPENPGL_ASSERT(vmm.isValid());
            OPENPGL_ASSERT(vmm.getNumComponents() == stats.sufficientStatistics.getNumComponents());
            OPENPGL_ASSERT(stats.isValid());

            // We use split and merge to optimze the fitting result of the standard weighted EM algorithm which can get stuck in local
            // maximas (e.g., one component trying to represent a multi-modal distribution or a distribtion containing a firely signal).
            if (cfg.useSplitAndMerge)
            {
                // Calculate the estimate of the integral of the function (e.g. radiance or importance) represented by the VMM
                float mcEstimate = stats.sufficientStatistics.getSumWeights() / stats.sufficientStatistics.getNumSamples();

                // Perfroming recursive splitting so that the mixture components best represent the observed data
                splitter.PerformRecursiveSplitting(ref vmm, ref stats.sufficientStatistics, cfg.splittingThreshold, mcEstimate, samples, cfg.weightedEMCfg);

                // After the recursive splitting process is finished we recaclulate the split statistics for current mixture from scratch
                splitter.CalculateSplitStatistics(vmm, ref stats.splittingStatistics, mcEstimate, samples);

                OPENPGL_ASSERT(vmm.getNumComponents() == stats.getNumComponents());
                OPENPGL_ASSERT(vmm.isValid());

                //////////////////////////////////////////////////////
                // Merging
                //////////////////////////////////////////////////////
                merger.PerformMerging(ref vmm, cfg.mergingThreshold, cfg.splittingThreshold, false, ref stats.sufficientStatistics, ref stats.splittingStatistics);

                OPENPGL_ASSERT(vmm.isValid());
            }
            stats.numSamplesAfterLastSplit = 0;
            stats.numSamplesAfterLastMerge = 0;

            factory.initComponentDistances(ref vmm, ref stats.sufficientStatistics, samples);

            OPENPGL_ASSERT(stats.sufficientStatistics.isValid());
            OPENPGL_ASSERT(vmm.isValid());
        }

        /**
         * @brief The function to update an already fit mixture using an new set of training samples.
         *
         * This function updates the a previously fitted mixture using newly observed samples (i.e., weighted directional sample). The update
         * procedure starts by doing and incremental weighted MAP EM fit that uses the sufficient statistics form previous iterations as additional
         * prior. After the incremental fitting step the split statistics are updated and a split and merge step is preformed.
         */
        // Updates the estimates of the radiance quantities (e.g., fluence or incoming radiance) represented by the mixture.
        public void updateFluenceEstimate(ref ParallaxAwareVonMisesFisherMixture vmm, ReadOnlySpan<SampleData> samples, ulong numZeroValueSamples, SampleStatistics sampleStatistics)
        {
            factory.updateFluenceEstimate(ref vmm, samples, numZeroValueSamples, sampleStatistics);
        }

        public void updateVolumeScatterProbability(ref ParallaxAwareVonMisesFisherMixture vmm, ref Statistics stats, ReadOnlySpan<SampleData> samples,
                                                   ReadOnlySpan<ZeroValueSampleData> zeroValueSamples, bool varianceBased)
        {
            factory.updateVolumeScatterProbability(ref vmm, ref stats.sufficientStatistics, samples, zeroValueSamples, varianceBased);
        }

        public void update(ref ParallaxAwareVonMisesFisherMixture vmm, ref Statistics stats, ReadOnlySpan<SampleData> samples, Configuration cfg, ref FittingStatistics fitStats)
        {
            OPENPGL_ASSERT(vmm.isValid());
            OPENPGL_ASSERT(vmm.getNumComponents() == stats.getNumComponents());
            OPENPGL_ASSERT(stats.isValid());

            ulong numSamples = (ulong)samples.Length;

            // Update the mixture using standard weighted EM
            ParallaxAwareVonMisesFisherWeightedEMFactory.FittingStatistics wemFitStats = new ParallaxAwareVonMisesFisherWeightedEMFactory.FittingStatistics();
            ulong prevNumberOfComponents = vmm._numComponents;
            factory.updateMixture(ref vmm, ref stats.sufficientStatistics, samples, cfg.weightedEMCfg, ref wemFitStats);
            OPENPGL_ASSERT(vmm.isValid());
            // Check if the update step added a new component.
            // This happens if samples are not covered by any existing component and we need to extend the splittingStats.
            if (prevNumberOfComponents < vmm._numComponents)
            {
                stats.splittingStatistics.setNumComponents(vmm._numComponents);
            }

            OPENPGL_ASSERT(stats.sufficientStatistics.isValid());

            // We use split and merge to optimize the fitting/update of the mixture to better reflect the observed data.
            if (cfg.useSplitAndMerge)
            {
                // Calculate the estimate of the integral of the function (e.g. radiance or importance) represented by the VMM
                float mcEstimate = stats.sufficientStatistics.getSumWeights() / stats.sufficientStatistics.getNumSamples();

                fitStats.numSamples = numSamples;
                fitStats.numUpdateWEMIterations = wemFitStats.numIterations;

                stats.numSamplesAfterLastSplit += numSamples;
                stats.numSamplesAfterLastMerge += numSamples;

                //////////////////////////////////////////////////////
                // Splitting
                //////////////////////////////////////////////////////

                // Updating split statistics
                splitter.UpdateSplitStatistics(vmm, ref stats.splittingStatistics, mcEstimate, samples);
                OPENPGL_ASSERT(stats.splittingStatistics.isValid());

                // We only perform splitting if we have observed enough samples after the last splitting round.
                if (stats.numSamplesAfterLastSplit >= cfg.minSamplesForSplitting)
                {
                    // The binary mask tagging the split components which need to be refitted
                    ParallaxAwareVonMisesFisherWeightedEMFactory.PartialFittingMask mask = new ParallaxAwareVonMisesFisherWeightedEMFactory.PartialFittingMask();
                    mask.resetToFalse();

                    // The binary mask identifying if the previous components stats of the split components should be used as prior or not.
                    // In this version it is alsways set to false.
                    ParallaxAwareVonMisesFisherWeightedEMFactory.PartialFittingMask previousAsPriorMask = new ParallaxAwareVonMisesFisherWeightedEMFactory.PartialFittingMask();
                    previousAsPriorMask.resetToFalse();

                    // Getting the list of split candidates sorted by their chi^2 values
                    List<VonMisesFisherChiSquareComponentSplitter.SplitCandidate> splitComps = stats.splittingStatistics.getSplitCandidates();
                    int totalSplitCount = 0;

                    // For each split cadidate we check if its chi^2 value is above our split threshold and if we still have free components in our mixture.
                    for (int k = 0; k < splitComps.Count; k++)
                    {
                        if (splitComps[k].chiSquareEst > cfg.splittingThreshold && vmm._numComponents < MaxComponents)
                        {
                            // We split the component.
                            bool success = splitter.SplitComponent(ref vmm, ref stats.splittingStatistics, ref stats.sufficientStatistics, splitComps[k].componentIndex);
                            // If the split was successfull mark the new components for partial refitting.
                            if (success)
                            {
                                mask.setToTrue(splitComps[k].componentIndex);
                                mask.setToTrue(vmm._numComponents - 1);
                                totalSplitCount++;
                            }
                        }
                    }
                    OPENPGL_ASSERT(vmm.isValid());
                    OPENPGL_ASSERT(vmm.getNumComponents() == stats.getNumComponents());
                    OPENPGL_ASSERT(stats.isValid());

                    // We perform a partial refit, if we performed any split and the number of samples is above our minimal sample threshold
                    if (totalSplitCount > 0 && cfg.partialReFit && numSamples >= cfg.minSamplesForPartialRefitting)
                    {
                        // For this partial refitting we are NOT using the previous component stats as prior
                        factory.partialUpdateMixture(ref vmm, ref mask, false, ref previousAsPriorMask, ref stats.sufficientStatistics, samples, cfg.weightedEMCfg, ref wemFitStats);
                        // Updating the number of component in the splitting stats to account for the new split components
                        stats.splittingStatistics.setNumComponents(vmm._numComponents);
                        fitStats.numPartialUpdateWEMIterations = wemFitStats.numIterations;

                        OPENPGL_ASSERT(vmm.isValid());
                        OPENPGL_ASSERT(vmm.getNumComponents() == stats.getNumComponents());
                        OPENPGL_ASSERT(stats.isValid());
                    }
                    fitStats.numSplits = (ulong)totalSplitCount;
                    stats.numSamplesAfterLastSplit = 0;
                }
                OPENPGL_ASSERT(vmm.isValid());
                OPENPGL_ASSERT(vmm.getNumComponents() == stats.getNumComponents());
                OPENPGL_ASSERT(stats.isValid());

                //////////////////////////////////////////////////////
                // Merging
                //////////////////////////////////////////////////////
                if (stats.numSamplesAfterLastMerge >= cfg.minSamplesForMerging)
                {
                    ulong numMerges =
                        merger.PerformMerging(ref vmm, cfg.mergingThreshold, cfg.splittingThreshold, false, ref stats.sufficientStatistics, ref stats.splittingStatistics);
                    fitStats.numMerges = numMerges;
                    stats.numSamplesAfterLastMerge = 0;

                    OPENPGL_ASSERT(vmm.isValid());
                    OPENPGL_ASSERT(vmm.getNumComponents() == stats.getNumComponents());
                    OPENPGL_ASSERT(stats.isValid());
                }
                fitStats.numComponents = vmm._numComponents;
            }
            OPENPGL_ASSERT(vmm.isValid());
            factory.updateComponentDistances(ref vmm, ref stats.sufficientStatistics, samples);

            OPENPGL_ASSERT(vmm.getNumComponents() == stats.sufficientStatistics.getNumComponents());
            OPENPGL_ASSERT(vmm.isValid());
            OPENPGL_ASSERT(stats.sufficientStatistics.isValid());
        }

        public string toString()
        {
            string oss = "AdaptiveSplitAndMergeFactory[\n";
            oss += "  VMMFactory: " + factory.toString() + '\n';
            oss += ']';
            return oss;
        }
    }
}
