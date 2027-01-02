// Port of Intel Open Path Guiding Library (Open PGL), openpgl/directional/vmm/ParallaxAwareVonMisesFisherMixture.h, as the instance
// ParallaxAwareVonMisesFisherMixture<8, 32, true> (VecSize 8, maxComponents 32, with the parallax compensation)
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Globalization;
using System.IO;
using static openpgl.Common;
using static openpgl.embree;

namespace openpgl
{
    public struct ParallaxAwareVonMisesFisherMixture
    {
        public const bool ParallaxCompensation = true;
        public const int MaxComponents = Config.PGL_VMM_MAX_COMPONENTS;
        public const int VectorSize = vfloat.size;
        public const int NumVectors = (MaxComponents + (VectorSize - 1)) / VectorSize;

        public const float OPENPGL_MIN_KAPPA = 1e-3f;
        const float FLT_EPSILON = 1.1920929e-7f;

        public struct SoftAssignment
        {
            public vfloatN assignments;
            public ulong size;
            public float pdf;

            public string toString()
            {
                CultureInfo c = CultureInfo.InvariantCulture;
                string ss = "SoftAssignment:\n";
                ss += "size: " + size + "\n";
                ss += "pdf: " + pdf.ToString(c) + "\n";
                for (int k = 0; k < (int)size; k++)
                {
                    ss += "assign[" + k + "]: " + assignments[k / VectorSize][k % VectorSize].ToString(c);
                    ss += "\n";
                }
                return ss;
            }

            public bool isValid()
            {
                bool valid = true;
                valid = valid && size > 0;
                valid = valid && size <= MaxComponents;
                OPENPGL_ASSERT(valid);

                valid = valid && pdf >= 0;
                valid = valid && isvalid(pdf);
                OPENPGL_ASSERT(valid);

                for (int k = 0; k < (int)size; k++)
                {
                    valid = valid && assignments[k / VectorSize][k % VectorSize] >= 0.0f;
                    valid = valid && isvalid(assignments[k / VectorSize][k % VectorSize]);
                    OPENPGL_ASSERT(valid);
                }
                OPENPGL_ASSERT(valid);
                return valid;
            }
        }

        // VMM attributes
        public vfloatN _weights;
        public vfloatN _kappas;
        public Vec3vN _meanDirections;

        public vfloatN _normalizations;
        public vfloatN _eMinus2Kappa;
        public vfloatN _meanCosines;

        public ulong _numComponents;

        // Parallax-aware attributes
        public vfloatN _distances;
        // (OPENPGL_VSP_GUIDING: the volume scattering probability of each component)
        public vfloatN _volumeScatterProbabilityWeights;

        // (OPENPGL_RADIANCE_CACHES: the radiance caches of Open PGL 0.7, which the port has on) fluence attributes
        public float _numFluenceSamples;
        public Vector3 _fluenceRGB;
        public Vector3 _fluenceRGBWithMIS;
        public Vec3vN _fluenceRGBWeightsWithMIS;
        public Vec3vN _fluenceRGBWeights;
        public Vector3 _pivotPosition;

        // (the default member initializers of the C++ struct: _numComponents{maxComponents}, _pivotPosition{0, 0, 0})
        public static ParallaxAwareVonMisesFisherMixture Create()
        {
            ParallaxAwareVonMisesFisherMixture vmm = new ParallaxAwareVonMisesFisherMixture();
            vmm._numComponents = MaxComponents;
            vmm._pivotPosition = new Vector3(0.0f, 0.0f, 0.0f);
            return vmm;
        }

        public ulong getNumComponents()
        {
            return _numComponents;
        }

        public void setNumComponents(ulong numComponents)
        {
            _numComponents = numComponents;
        }

        public string toString()
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            string ss = "ParallaxAwareVonMisesFisherMixture:\n";
            ss += "maxComponents: " + MaxComponents + "\n";
            ss += "VecSize: " + VectorSize + "\n";
            ss += "numVectors: " + NumVectors + "\n";
            ss += "---------------------- \n";
            ss += "numComponents: " + _numComponents + "\n";
            float sumWeights = 0.0f;
            for (int k = 0; k < (int)_numComponents; k++)
            {
                int quot = k / VectorSize, rem = k % VectorSize;
                ss += "vmm[" + k + "]: " + "weight: " + _weights[quot][rem].ToString("G5", c);
                ss += "\t kappa: " + _kappas[quot][rem].ToString("G5", c);
                ss += "\t meanDirection: [" + _meanDirections[quot].x[rem].ToString("G5", c) + "\t" + _meanDirections[quot].y[rem].ToString("G5", c) + "\t" +
                      _meanDirections[quot].z[rem].ToString("G5", c) + "]";
                ss += "\t length: " + Common.length(new Vector3(_meanDirections[quot].x[rem], _meanDirections[quot].y[rem], _meanDirections[quot].z[rem])).ToString("G5", c);
                ss += "\t normalization: " + _normalizations[quot][rem].ToString("G5", c);
                ss += "\t eMinus2Kappa: " + _eMinus2Kappa[quot][rem].ToString("G5", c);
                ss += "\t meanCosine: " + _meanCosines[quot][rem].ToString("G5", c);
                ss += "\t distance: " + _distances[quot][rem].ToString("G5", c);
                ss += "\t volumeScatterProbabilityWeight: " + _volumeScatterProbabilityWeights[quot][rem].ToString("G5", c);
                ss += "\n";
                sumWeights += _weights[quot][rem];
            }
            ss += "pivot: (" + _pivotPosition.x.ToString("G5", c) + ", " + _pivotPosition.y.ToString("G5", c) + ", " + _pivotPosition.z.ToString("G5", c) + ")\n";
            ss += "sumWeights: " + sumWeights.ToString("G5", c) + "\n";
            return ss;
        }

        public void splitComponent(ulong idx0, ulong idx1, float weight0, float weight1, Vector3 meanDirection0, Vector3 meanDirection1, float meanCosine0, float meanCosine1)
        {
            OPENPGL_ASSERT(meanCosine0 > 0.0f && meanCosine0 <= 1.0f);
            OPENPGL_ASSERT(meanCosine1 > 0.0f && meanCosine1 <= 1.0f);
            int quot0 = (int)idx0 / VectorSize, rem0 = (int)idx0 % VectorSize;
            int quot1 = (int)idx1 / VectorSize, rem1 = (int)idx1 % VectorSize;
            // splitting VMM
            _weights[quot0][rem0] = weight0;
            _meanCosines[quot0][rem0] = meanCosine0;
            _kappas[quot0][rem0] = VMM.MeanCosineToKappa(meanCosine0);
            _meanDirections[quot0].x[rem0] = meanDirection0.x;
            _meanDirections[quot0].y[rem0] = meanDirection0.y;
            _meanDirections[quot0].z[rem0] = meanDirection0.z;

            _weights[quot1][rem1] = weight1;
            _meanCosines[quot1][rem1] = meanCosine1;
            _kappas[quot1][rem1] = VMM.MeanCosineToKappa(meanCosine1);
            _meanDirections[quot1].x[rem1] = meanDirection1.x;
            _meanDirections[quot1].y[rem1] = meanDirection1.y;
            _meanDirections[quot1].z[rem1] = meanDirection1.z;

            // splitting PAVMM
            _distances[quot1][rem1] = _distances[quot0][rem0];

            float nWeight0 = weight0 / (weight0 + weight1);
            float nWeight1 = weight1 / (weight0 + weight1);
            _fluenceRGBWeightsWithMIS[quot1].x[rem1] = _fluenceRGBWeightsWithMIS[quot0].x[rem0] * nWeight1;
            _fluenceRGBWeightsWithMIS[quot1].y[rem1] = _fluenceRGBWeightsWithMIS[quot0].y[rem0] * nWeight1;
            _fluenceRGBWeightsWithMIS[quot1].z[rem1] = _fluenceRGBWeightsWithMIS[quot0].z[rem0] * nWeight1;
            _fluenceRGBWeights[quot1].x[rem1] = _fluenceRGBWeights[quot0].x[rem0] * nWeight1;
            _fluenceRGBWeights[quot1].y[rem1] = _fluenceRGBWeights[quot0].y[rem0] * nWeight1;
            _fluenceRGBWeights[quot1].z[rem1] = _fluenceRGBWeights[quot0].z[rem0] * nWeight1;
            _fluenceRGBWeightsWithMIS[quot0].x[rem0] *= nWeight0;
            _fluenceRGBWeightsWithMIS[quot0].y[rem0] *= nWeight0;
            _fluenceRGBWeightsWithMIS[quot0].z[rem0] *= nWeight0;
            _fluenceRGBWeights[quot0].x[rem0] *= nWeight0;
            _fluenceRGBWeights[quot0].y[rem0] *= nWeight0;
            _fluenceRGBWeights[quot0].z[rem0] *= nWeight0;

            _volumeScatterProbabilityWeights[quot1][rem1] = _volumeScatterProbabilityWeights[quot0][rem0];

            if (idx1 == _numComponents)
            {
                _numComponents++;
            }
            _calculateNormalization();
        }

        public void mergeComponents(ulong idx0, ulong idx1)
        {
            int quot0 = (int)idx0 / VectorSize, rem0 = (int)idx0 % VectorSize;
            int quot1 = (int)idx1 / VectorSize, rem1 = (int)idx1 % VectorSize;

            if (idx0 != idx1)
            {
                float weight0 = _weights[quot0][rem0];
                float weight1 = _weights[quot1][rem1];

                float meanCosine0 = _meanCosines[quot0][rem0];
                float meanCosine1 = _meanCosines[quot1][rem1];

                float kappa = 0.0f;
                float norm = ONE_OVER_FOUR_PI;
                float eMin2Kappa = 1.0f;

                float weight = weight0 + weight1;

                float meanDirectionX = weight0 * meanCosine0 * _meanDirections[quot0].x[rem0] + weight1 * meanCosine1 * _meanDirections[quot1].x[rem1];
                float meanDirectionY = weight0 * meanCosine0 * _meanDirections[quot0].y[rem0] + weight1 * meanCosine1 * _meanDirections[quot1].y[rem1];
                float meanDirectionZ = weight0 * meanCosine0 * _meanDirections[quot0].z[rem0] + weight1 * meanCosine1 * _meanDirections[quot1].z[rem1];

                meanDirectionX /= weight;
                meanDirectionY /= weight;
                meanDirectionZ /= weight;

                float meanCosine = meanDirectionX * meanDirectionX + meanDirectionY * meanDirectionY + meanDirectionZ * meanDirectionZ;

                if (meanCosine > 0.0f)
                {
                    meanCosine = std.sqrt(meanCosine);
                    kappa = VMM.MeanCosineToKappa(meanCosine);
                    kappa = kappa < 1e-3f ? 0.0f : kappa;
                    eMin2Kappa = embree.exp(-2.0f * kappa);
                    norm = kappa / (2.0f * M_PI_F * (1.0f - eMin2Kappa));

                    meanDirectionX /= meanCosine;
                    meanDirectionY /= meanCosine;
                    meanDirectionZ /= meanCosine;
                }
                else
                {
                    meanDirectionX = _meanDirections[quot0].x[rem0];
                    meanDirectionY = _meanDirections[quot0].y[rem0];
                    meanDirectionZ = _meanDirections[quot0].z[rem0];
                }

                _weights[quot0][rem0] = weight;
                _kappas[quot0][rem0] = kappa;
                _meanCosines[quot0][rem0] = meanCosine;
                _normalizations[quot0][rem0] = norm;
                _eMinus2Kappa[quot0][rem0] = eMin2Kappa;
                _meanDirections[quot0].x[rem0] = meanDirectionX;
                _meanDirections[quot0].y[rem0] = meanDirectionY;
                _meanDirections[quot0].z[rem0] = meanDirectionZ;

                float distance0 = _distances[quot0][rem0];
                float distance1 = _distances[quot1][rem1];

                float newDistance = weight0 * distance0 + weight1 * distance1;
                newDistance /= (weight0 + weight1);
                _distances[quot0][rem0] = newDistance;

                float volumeScatterFirstMomentProbability0 = _volumeScatterProbabilityWeights[quot0][rem0];
                float volumeScatterFirstMomentProbability1 = _volumeScatterProbabilityWeights[quot1][rem1];

                float newVolumeFirstMomentScatterProbability = weight0 * volumeScatterFirstMomentProbability0 + weight1 * volumeScatterFirstMomentProbability1;
                newVolumeFirstMomentScatterProbability /= (weight0 + weight1);
                _volumeScatterProbabilityWeights[quot0][rem0] = newVolumeFirstMomentScatterProbability;

                _fluenceRGBWeightsWithMIS[quot0].x[rem0] = _fluenceRGBWeightsWithMIS[quot0].x[rem0] + _fluenceRGBWeightsWithMIS[quot1].x[rem1];
                _fluenceRGBWeightsWithMIS[quot0].y[rem0] = _fluenceRGBWeightsWithMIS[quot0].y[rem0] + _fluenceRGBWeightsWithMIS[quot1].y[rem1];
                _fluenceRGBWeightsWithMIS[quot0].z[rem0] = _fluenceRGBWeightsWithMIS[quot0].z[rem0] + _fluenceRGBWeightsWithMIS[quot1].z[rem1];
                _fluenceRGBWeights[quot0].x[rem0] = _fluenceRGBWeights[quot0].x[rem0] + _fluenceRGBWeights[quot1].x[rem1];
                _fluenceRGBWeights[quot0].y[rem0] = _fluenceRGBWeights[quot0].y[rem0] + _fluenceRGBWeights[quot1].y[rem1];
                _fluenceRGBWeights[quot0].z[rem0] = _fluenceRGBWeights[quot0].z[rem0] + _fluenceRGBWeights[quot1].z[rem1];

                swapComponents(idx1, _numComponents - 1);
                clearComponent(_numComponents - 1);

                _numComponents -= 1;
            }
        }

        static void swap(ref vfloat a, int ia, ref vfloat b, int ib)
        {
            float tmp = a[ia];
            a[ia] = b[ib];
            b[ib] = tmp;
        }

        public void swapComponents(ulong idx0, ulong idx1)
        {
            int quot0 = (int)idx0 / VectorSize, rem0 = (int)idx0 % VectorSize;
            int quot1 = (int)idx1 / VectorSize, rem1 = (int)idx1 % VectorSize;

            if (idx0 != idx1)
            {
                swap(ref _weights[quot0], rem0, ref _weights[quot1], rem1);
                swap(ref _kappas[quot0], rem0, ref _kappas[quot1], rem1);
                swap(ref _eMinus2Kappa[quot0], rem0, ref _eMinus2Kappa[quot1], rem1);
                swap(ref _meanCosines[quot0], rem0, ref _meanCosines[quot1], rem1);
                swap(ref _normalizations[quot0], rem0, ref _normalizations[quot1], rem1);
                swap(ref _meanDirections[quot0].x, rem0, ref _meanDirections[quot1].x, rem1);
                swap(ref _meanDirections[quot0].y, rem0, ref _meanDirections[quot1].y, rem1);
                swap(ref _meanDirections[quot0].z, rem0, ref _meanDirections[quot1].z, rem1);

                swap(ref _distances[quot0], rem0, ref _distances[quot1], rem1);
                swap(ref _volumeScatterProbabilityWeights[quot0], rem0, ref _volumeScatterProbabilityWeights[quot1], rem1);
                swap(ref _fluenceRGBWeightsWithMIS[quot0].x, rem0, ref _fluenceRGBWeightsWithMIS[quot1].x, rem1);
                swap(ref _fluenceRGBWeightsWithMIS[quot0].y, rem0, ref _fluenceRGBWeightsWithMIS[quot1].y, rem1);
                swap(ref _fluenceRGBWeightsWithMIS[quot0].z, rem0, ref _fluenceRGBWeightsWithMIS[quot1].z, rem1);
                swap(ref _fluenceRGBWeights[quot0].x, rem0, ref _fluenceRGBWeights[quot1].x, rem1);
                swap(ref _fluenceRGBWeights[quot0].y, rem0, ref _fluenceRGBWeights[quot1].y, rem1);
                swap(ref _fluenceRGBWeights[quot0].z, rem0, ref _fluenceRGBWeights[quot1].z, rem1);
            }
        }

        public void clearComponent(ulong idx)
        {
            int quot = (int)idx / VectorSize, rem = (int)idx % VectorSize;

            _weights[quot][rem] = 0.0f;
            _kappas[quot][rem] = 0.0f;
            _eMinus2Kappa[quot][rem] = 1.0f;
            _meanCosines[quot][rem] = 0.0f;
            _normalizations[quot][rem] = ONE_OVER_FOUR_PI;
            _meanDirections[quot].x[rem] = 0.0f;
            _meanDirections[quot].y[rem] = 0.0f;
            _meanDirections[quot].z[rem] = 1.0f;

            _distances[quot][rem] = 0.0f;
            _volumeScatterProbabilityWeights[quot][rem] = 0.0f;
            _fluenceRGBWeightsWithMIS[quot].x[rem] = 0.0f;
            _fluenceRGBWeightsWithMIS[quot].y[rem] = 0.0f;
            _fluenceRGBWeightsWithMIS[quot].z[rem] = 0.0f;
            _fluenceRGBWeights[quot].x[rem] = 0.0f;
            _fluenceRGBWeights[quot].y[rem] = 0.0f;
            _fluenceRGBWeights[quot].z[rem] = 0.0f;
        }

        public void clearComponents()
        {
            vfloat ones = new vfloat(1.0f);
            vfloat zeros = new vfloat(0.0f);
            vfloat zeroKappaNorm = new vfloat(ONE_OVER_FOUR_PI);

            for (int k = 0; k < NumVectors; k++)
            {
                _weights[k] = zeros;
                _kappas[k] = zeros;
                _eMinus2Kappa[k] = ones;
                _meanCosines[k] = zeros;
                _normalizations[k] = zeroKappaNorm;
                _meanDirections[k].x = zeros;
                _meanDirections[k].y = zeros;
                _meanDirections[k].z = ones;

                _distances[k] = zeros;

                _fluenceRGBWeightsWithMIS[k].x = zeros;
                _fluenceRGBWeightsWithMIS[k].y = zeros;
                _fluenceRGBWeightsWithMIS[k].z = zeros;
                _fluenceRGBWeights[k].x = zeros;
                _fluenceRGBWeights[k].y = zeros;
                _fluenceRGBWeights[k].z = zeros;
            }
        }

        public void serialize(BinaryWriter stream)
        {
            VMM.serializeFloatVectors(stream, ref _weights);
            VMM.serializeFloatVectors(stream, ref _kappas);
            VMM.serializeVec3Vectors(stream, ref _meanDirections);

            VMM.serializeFloatVectors(stream, ref _normalizations);
            VMM.serializeFloatVectors(stream, ref _eMinus2Kappa);
            VMM.serializeFloatVectors(stream, ref _meanCosines);
            VMM.serializeFloatVectors(stream, ref _distances);
            VMM.serializeVec3Vectors(stream, ref _fluenceRGBWeightsWithMIS);
            VMM.serializeVec3Vectors(stream, ref _fluenceRGBWeights);
            VMM.serializeFloatVectors(stream, ref _volumeScatterProbabilityWeights);

            stream.Write(_numComponents);
            write(stream, _pivotPosition);

            write(stream, _fluenceRGB);
            write(stream, _fluenceRGBWithMIS);
            stream.Write(_numFluenceSamples);
        }

        public void deserialize(BinaryReader stream)
        {
            VMM.deserializeFloatVectors(stream, ref _weights);
            VMM.deserializeFloatVectors(stream, ref _kappas);
            VMM.deserializeVec3Vectors(stream, ref _meanDirections);

            VMM.deserializeFloatVectors(stream, ref _normalizations);
            VMM.deserializeFloatVectors(stream, ref _eMinus2Kappa);
            VMM.deserializeFloatVectors(stream, ref _meanCosines);
            VMM.deserializeFloatVectors(stream, ref _distances);
            VMM.deserializeVec3Vectors(stream, ref _fluenceRGBWeightsWithMIS);
            VMM.deserializeVec3Vectors(stream, ref _fluenceRGBWeights);
            VMM.deserializeFloatVectors(stream, ref _volumeScatterProbabilityWeights);

            _numComponents = stream.ReadUInt64();
            _pivotPosition = readVector3(stream);

            _fluenceRGB = readVector3(stream);
            _fluenceRGBWithMIS = readVector3(stream);
            _numFluenceSamples = stream.ReadSingle();
        }

        public bool isValid()
        {
            bool valid = true;
            float sumWeights = 0.0f;
            for (int k = 0; k < (int)_numComponents; k++)
            {
                int quot = k / VectorSize, rem = k % VectorSize;
                sumWeights += _weights[quot][rem];
                valid = valid && isvalid(_weights[quot][rem]);
                valid = valid && _weights[quot][rem] >= 0.0f;
                valid = valid && _weights[quot][rem] <= 1.0f + 1e-6f;
                OPENPGL_ASSERT(valid);

                valid = valid && isvalid(_kappas[quot][rem]);
                valid = valid && _kappas[quot][rem] >= 0.0f;
                OPENPGL_ASSERT(valid);

                valid = valid && isvalid(_meanCosines[quot][rem]);
                valid = valid && _meanCosines[quot][rem] >= 0.0f;
                valid = valid && _meanCosines[quot][rem] <= 1.0f;
                OPENPGL_ASSERT(valid);

                valid = valid && isvalid(_meanDirections[quot].x[rem]);
                valid = valid && _meanDirections[quot].x[rem] >= -1.0f;
                valid = valid && _meanDirections[quot].x[rem] <= 1.0f;
                OPENPGL_ASSERT(valid);
                valid = valid && isvalid(_meanDirections[quot].y[rem]);
                valid = valid && _meanDirections[quot].y[rem] >= -1.0f;
                valid = valid && _meanDirections[quot].y[rem] <= 1.0f;
                OPENPGL_ASSERT(valid);
                valid = valid && isvalid(_meanDirections[quot].z[rem]);
                valid = valid && _meanDirections[quot].z[rem] >= -1.0f;
                valid = valid && _meanDirections[quot].z[rem] <= 1.0f;
                OPENPGL_ASSERT(valid);

                valid = valid && isvalid(_normalizations[quot][rem]);
                valid = valid && _normalizations[quot][rem] >= 0.0f;
                OPENPGL_ASSERT(valid);

                valid = valid && isvalid(_eMinus2Kappa[quot][rem]);
                OPENPGL_ASSERT(valid);

                valid = valid && isvalid(_distances[quot][rem]);
                valid = valid && _distances[quot][rem] >= 0.0f;
                OPENPGL_ASSERT(valid);
                valid = valid && isvalid(_volumeScatterProbabilityWeights[quot][rem]);
                valid = valid && _volumeScatterProbabilityWeights[quot][rem] >= 0.0f;
                valid = valid && _volumeScatterProbabilityWeights[quot][rem] <= 1.0f;
                OPENPGL_ASSERT(valid);
            }

            // check unused componets
            for (int k = (int)_numComponents; k < MaxComponents; k++)
            {
                int quot = k / VectorSize, rem = k % VectorSize;

                valid = valid && isvalid(_weights[quot][rem]);
                valid = valid && _weights[quot][rem] == 0.0f;
                OPENPGL_ASSERT(valid);

                valid = valid && isvalid(_kappas[quot][rem]);
                valid = valid && _kappas[quot][rem] == 0.0f;
                OPENPGL_ASSERT(valid);

                valid = valid && isvalid(_meanDirections[quot].x[rem]);
                valid = valid && _meanDirections[quot].x[rem] == 0.0f;
                OPENPGL_ASSERT(valid);
                valid = valid && isvalid(_meanDirections[quot].y[rem]);
                valid = valid && _meanDirections[quot].y[rem] == 0.0f;
                OPENPGL_ASSERT(valid);
                valid = valid && isvalid(_meanDirections[quot].z[rem]);
                valid = valid && _meanDirections[quot].z[rem] == 1.0f;
                OPENPGL_ASSERT(valid);

                valid = valid && isvalid(_meanCosines[quot][rem]);
                valid = valid && _meanCosines[quot][rem] == 0.0f;
                OPENPGL_ASSERT(valid);

                valid = valid && isvalid(_normalizations[quot][rem]);
                valid = valid && std.fabs(_normalizations[quot][rem] - ONE_OVER_FOUR_PI) < 1e-6f;
                OPENPGL_ASSERT(valid);

                valid = valid && isvalid(_eMinus2Kappa[quot][rem]);
                valid = valid && _eMinus2Kappa[quot][rem] == 1.0f;
                OPENPGL_ASSERT(valid);

                valid = valid && isvalid(_distances[quot][rem]);
                valid = valid && _distances[quot][rem] == 0.0f;
                OPENPGL_ASSERT(valid);
                valid = valid && isvalid(_volumeScatterProbabilityWeights[quot][rem]);
                valid = valid && _volumeScatterProbabilityWeights[quot][rem] == 0.0f;
                OPENPGL_ASSERT(valid);
            }
            return valid;
        }

        public void setComponentWeight(ulong idx, float weight)
        {
            _weights[(int)idx / VectorSize][(int)idx % VectorSize] = weight;
        }

        public void setComponentKappa(ulong idx, float kappa)
        {
            _kappas[(int)idx / VectorSize][(int)idx % VectorSize] = kappa;
            _calculateNormalization();
            _calculateMeanCosines();
        }

        public void setComponentMeanDirection(ulong idx, Vector3 meanDirection)
        {
            int quot = (int)idx / VectorSize, rem = (int)idx % VectorSize;
            _meanDirections[quot].x[rem] = meanDirection.x;
            _meanDirections[quot].y[rem] = meanDirection.y;
            _meanDirections[quot].z[rem] = meanDirection.z;
        }

        public Vector3 getComponentMeanDirection(ulong idx)
        {
            int quot = (int)idx / VectorSize, rem = (int)idx % VectorSize;
            return new Vector3(_meanDirections[quot].x[rem], _meanDirections[quot].y[rem], _meanDirections[quot].z[rem]);
        }

        public float getComponentWeight(ulong idx)
        {
            return _weights[(int)idx / VectorSize][(int)idx % VectorSize];
        }

        public float getComponentKappa(ulong idx)
        {
            return _kappas[(int)idx / VectorSize][(int)idx % VectorSize];
        }

        public void setComponentDistance(ulong idx, float distance)
        {
            _distances[(int)idx / VectorSize][(int)idx % VectorSize] = distance;
        }

        public float getComponentDistance(ulong idx)
        {
            return _distances[(int)idx / VectorSize][(int)idx % VectorSize];
        }

        public void convole(float _meanCosine)
        {
            int cnt = ((int)_numComponents + VectorSize - 1) / VectorSize;
            vfloat meanCosine = new vfloat(_meanCosine);
            for (int k = 0; k < cnt; k++)
            {
                _meanCosines[k] *= meanCosine;
                _kappas[k] = VMM.MeanCosineToKappa(meanCosine);
            }
            _calculateNormalization();
        }

        public float product(float _weight, Vector3 _meanDirection, float _kappa)
        {
            float _normalization = ONE_OVER_FOUR_PI;
            //  TODO: use faster exp
            float _eMinus2Kappa = std.exp(-2.0f * _kappa);
            if (_kappa > 0.0f)
            {
                _normalization = _kappa / (2.0f * M_PI_F * (1.0f - _eMinus2Kappa));
            }
            return this.product(_weight, _meanDirection, _kappa, _normalization);
        }

        public float product(float _weight, Vector3 _meanDirection, float _kappa, float _normalization)
        {
            vfloat twoPi = new vfloat(2.0f * M_PI_F);
            vfloat ones = new vfloat(1.0f);
            vfloat minusTwos = new vfloat(-2.0f);
            vfloat zeros = new vfloat(0.0f);
            vfloat zeroKappaNorm = new vfloat(ONE_OVER_FOUR_PI);

            int cnt = ((int)_numComponents + VectorSize - 1) / VectorSize;
            int rem = (int)_numComponents % VectorSize;

            vfloat weight = new vfloat(_weight);
            vfloat kappa = new vfloat(_kappa);
            vfloat normalization = new vfloat(_normalization);
            Vec3v meanDirection = new Vec3v(_meanDirection);

            vfloat productIntegralVec = new vfloat(0.0f);

            for (int k = 0; k < cnt; k++)
            {
                Vec3v newMeanDirection = _kappas[k] * _meanDirections[k] + kappa * meanDirection;
                vfloat newKappa = sqrt(dot(newMeanDirection, newMeanDirection));
                vbool checkNewKappa = (newKappa > new vfloat(1e-3f));
                newKappa = select(checkNewKappa, newKappa, zeros);
                // TODO: update meanCosine

                newMeanDirection.x = select(checkNewKappa, newMeanDirection.x / newKappa, _meanDirections[k].x);
                newMeanDirection.y = select(checkNewKappa, newMeanDirection.y / newKappa, _meanDirections[k].y);
                newMeanDirection.z = select(checkNewKappa, newMeanDirection.z / newKappa, _meanDirections[k].z);

                vfloat newEMinus2Kappa = fastapprox_exp(minusTwos * newKappa);
                vfloat newNormalization = newKappa / (twoPi * (ones - newEMinus2Kappa));
                newNormalization = select(checkNewKappa, newNormalization, zeroKappaNorm);

                vfloat scale = (_normalizations[k] * normalization) / newNormalization;
                vfloat cosTheta0 = dot(_meanDirections[k], newMeanDirection);
                vfloat cosTheta1 = dot(meanDirection, newMeanDirection);

                vfloat eval = fastapprox_exp(_kappas[k] * (cosTheta0 - ones) + kappa * (cosTheta1 - ones));
                scale *= eval;
                scale *= _weights[k] * weight;

                _weights[k] = scale;
                _kappas[k] = newKappa;
                _meanDirections[k] = newMeanDirection;
                _normalizations[k] = newNormalization;
                _eMinus2Kappa[k] = newEMinus2Kappa;

                productIntegralVec += _weights[k];
            }

            float productIntegral = reduce_add(productIntegralVec);
            for (int k = 0; k < cnt; k++)
            {
                _weights[k] /= new vfloat(productIntegral);
            }

            if (rem > 0)
            {
                for (int i = rem; i < VectorSize; i++)
                {
                    _meanDirections[cnt - 1].x[i] = 0.0f;
                    _meanDirections[cnt - 1].y[i] = 0.0f;
                    _meanDirections[cnt - 1].z[i] = 1.0f;

                    _meanCosines[cnt - 1][i] = 0.0f;
                    _kappas[cnt - 1][i] = 0.0f;
                    _normalizations[cnt - 1][i] = ONE_OVER_FOUR_PI;
                    _eMinus2Kappa[cnt - 1][i] = 1.0f;
                    _distances[cnt - 1][i] = 0.0f;
                }
            }
            return productIntegral;
        }

        public float pdf(Vector3 direction)
        {
            int cnt = ((int)_numComponents + VectorSize - 1) / VectorSize;

            vfloat pdf = new vfloat(0.0f);
            Vec3v vec3Direction = new Vec3v(new vfloat(direction[0]), new vfloat(direction[1]), new vfloat(direction[2]));

            vfloat ones = new vfloat(1.0f);
            vfloat zeros = new vfloat(0.0f);

            for (int k = 0; k < cnt; k++)
            {
                vfloat cosTheta = dot(vec3Direction, _meanDirections[k]);
                vfloat cosThetaMinusOne = min(cosTheta - ones, zeros);
                vfloat eval = _normalizations[k] * fastapprox_exp(_kappas[k] * cosThetaMinusOne);
                pdf += _weights[k] * eval;
            }

            return reduce_add(pdf);
        }

        public Vector3 incomingRadiance(Vector3 direction, bool directLightMIS)
        {
            int cnt = ((int)_numComponents + VectorSize - 1) / VectorSize;

            Vec3v incomingRadiance = new Vec3v(new vfloat(0.0f), new vfloat(0.0f), new vfloat(0.0f));
            Vec3v vec3Direction = new Vec3v(new vfloat(direction[0]), new vfloat(direction[1]), new vfloat(direction[2]));

            vfloat ones = new vfloat(1.0f);
            vfloat zeros = new vfloat(0.0f);

            for (int k = 0; k < cnt; k++)
            {
                vfloat cosTheta = dot(vec3Direction, _meanDirections[k]);
                vfloat cosThetaMinusOne = min(cosTheta - ones, zeros);
                vfloat eval = _normalizations[k] * fastapprox_exp(_kappas[k] * cosThetaMinusOne);
                incomingRadiance += directLightMIS ? _fluenceRGBWeightsWithMIS[k] * eval : _fluenceRGBWeights[k] * eval;
            }

            return new Vector3(reduce_add(incomingRadiance.x), reduce_add(incomingRadiance.y), reduce_add(incomingRadiance.z));
        }

        public Vector3 irradiance(Vector3 normal, bool directLightMIS)
        {
            vfloat cosine_meanCosine = new vfloat(VMM.KappaToMeanCosine(2.18853f));  // TODO

            int cnt = ((int)_numComponents + VectorSize - 1) / VectorSize;

            Vec3v irradiance = new Vec3v(new vfloat(0.0f), new vfloat(0.0f), new vfloat(0.0f));
            Vec3v vec3Normal = new Vec3v(new vfloat(normal[0]), new vfloat(normal[1]), new vfloat(normal[2]));

            for (int k = 0; k < cnt; k++)
            {
                vfloat eval = _convolvePDF(k, vec3Normal, cosine_meanCosine);
                irradiance += directLightMIS ? _fluenceRGBWeightsWithMIS[k] * eval : _fluenceRGBWeights[k] * eval;
            }
            return new Vector3(reduce_add(irradiance.x), reduce_add(irradiance.y), reduce_add(irradiance.z));
        }

        public Vector3 inscatteredRadiance(Vector3 dir, float meanCosine, bool directLightMIS)
        {
            vfloat meanCosineVec = new vfloat(meanCosine);

            int cnt = ((int)_numComponents + VectorSize - 1) / VectorSize;

            Vec3v inscatteredRadiance = new Vec3v(new vfloat(0.0f), new vfloat(0.0f), new vfloat(0.0f));
            Vec3v vec3Dir = new Vec3v(new vfloat(-dir[0]), new vfloat(-dir[1]), new vfloat(-dir[2]));

            for (int k = 0; k < cnt; k++)
            {
                vfloat eval = _convolvePDF(k, vec3Dir, meanCosineVec);
                inscatteredRadiance += directLightMIS ? _fluenceRGBWeightsWithMIS[k] * eval : _fluenceRGBWeights[k] * eval;
            }
            return new Vector3(reduce_add(inscatteredRadiance.x), reduce_add(inscatteredRadiance.y), reduce_add(inscatteredRadiance.z));
        }

        public Vector3 fluence(bool directLightMIS)
        {
            return directLightMIS ? _fluenceRGBWithMIS : _fluenceRGB;
        }

        public float volumeScatterProbability(Vector3 direction)
        {
            int cnt = ((int)_numComponents + VectorSize - 1) / VectorSize;

            vfloat volumeScatterProbability = new vfloat(0.0f);
            vfloat pdf = new vfloat(0.0f);
            Vec3v vec3Direction = new Vec3v(new vfloat(direction[0]), new vfloat(direction[1]), new vfloat(direction[2]));

            vfloat ones = new vfloat(1.0f);
            vfloat zeros = new vfloat(0.0f);

            for (int k = 0; k < cnt; k++)
            {
                vfloat cosTheta = dot(vec3Direction, _meanDirections[k]);
                vfloat cosThetaMinusOne = min(cosTheta - ones, zeros);
                vfloat eval = _weights[k] * _normalizations[k] * fastapprox_exp(_kappas[k] * cosThetaMinusOne);
                pdf += eval;
                volumeScatterProbability += _volumeScatterProbabilityWeights[k] * eval;
            }

            return reduce_add(volumeScatterProbability) / reduce_add(pdf);
        }

        public float pdfComponent(Vector3 direction, ulong idx)
        {
            vfloat pdf = new vfloat(0.0f);
            Vec3v vec3Direction = new Vec3v(new vfloat(direction[0]), new vfloat(direction[1]), new vfloat(direction[2]));

            vfloat ones = new vfloat(1.0f);
            vfloat zeros = new vfloat(0.0f);

            int k = (int)idx / VectorSize;
            vfloat cosTheta = dot(vec3Direction, _meanDirections[k]);
            vfloat cosThetaMinusOne = min(cosTheta - ones, zeros);
            vfloat eval = _normalizations[k] * fastapprox_exp(_kappas[k] * cosThetaMinusOne);
            pdf += _weights[k] * eval;

            return pdf[(int)idx % VectorSize];
        }

        public bool softAssignment(Vector3 direction, ref SoftAssignment softAssign)
        {
            int cnt = ((int)_numComponents + VectorSize - 1) / VectorSize;

            vfloat pdf = new vfloat(0.0f);
            Vec3v vec3Direction = new Vec3v(new vfloat(direction[0]), new vfloat(direction[1]), new vfloat(direction[2]));

            vfloat ones = new vfloat(1.0f);
            vfloat zeros = new vfloat(0.0f);

            for (int k = 0; k < cnt; k++)
            {
                vfloat cosTheta = dot(vec3Direction, _meanDirections[k]);
                vfloat cosThetaMinusOne = min(cosTheta - ones, zeros);
                vfloat eval = _normalizations[k] * fastapprox_exp(_kappas[k] * cosThetaMinusOne);
                softAssign.assignments[k] = _weights[k] * eval;
                pdf += softAssign.assignments[k];
            }

            softAssign.pdf = reduce_add(pdf);
            softAssign.size = _numComponents;

            if (softAssign.pdf <= 1e-16f)
            {
                return false;
            }

            vfloat inv_pdf = new vfloat(rcp(softAssign.pdf));
            for (int k = 0; k < cnt; k++)
            {
                softAssign.assignments[k] *= inv_pdf;
            }
            return true;
        }

        public void selectComponent(ref uint32_t selectedVector, ref uint32_t selectedComponent, ref Vector2 _sample)
        {
            float searched = _sample[1];
            float sumWeights = 0.0f;
            float cdf = 0.0f;
            //  find comp
            uint quot = (uint)((_numComponents - 1) / VectorSize);
            uint rem = (uint)((_numComponents - 1) % VectorSize);

            while (true)
            {
                cdf = reduce_add(_weights[(int)selectedVector]);
                if (sumWeights + cdf >= searched || selectedVector + 1 >= (quot + 1))
                {
                    break;
                }
                else
                {
                    sumWeights += cdf;
                    selectedVector++;
                }
            }

            uint32_t maxSelectedComponent = selectedVector == quot ? rem + 1 : VectorSize;

            while (true)
            {
                cdf = _weights[(int)selectedVector][(int)selectedComponent];
                if (sumWeights + cdf >= searched || selectedComponent + 1 >= maxSelectedComponent)
                {
                    break;
                }
                else
                {
                    sumWeights += cdf;
                    selectedComponent++;
                }
            }

            _sample[1] = std.min(1 - FLT_EPSILON, (searched - sumWeights) / cdf);
        }

        public void selectComponentSIMD(ref uint32_t selectedVector, ref uint32_t selectedComponent, ref Vector2 _sample)
        {
            vfloatN cdfs = new vfloatN();
            float searched = _sample[1];
            float sumWeights = 0.0f;
            float cdf = 0.0f;

            uint quot = (uint)((_numComponents - 1) / VectorSize);
            uint rem = (uint)((_numComponents - 1) % VectorSize);

            selectedVector = 0;
            selectedComponent = 0;

            for (selectedVector = 0; selectedVector < NumVectors; selectedVector++)
            {
                cdfs[(int)selectedVector] = vinclusive_prefix_sum(_weights[(int)selectedVector]);
                cdf = cdfs[(int)selectedVector][VectorSize - 1];
                if (sumWeights + cdf >= searched || selectedVector >= quot)
                {
                    break;
                }
                else
                {
                    sumWeights += cdf;
                }
            }

            uint32_t maxSelectedComponent = selectedVector == quot ? rem + 1 : VectorSize;
            cdfs[(int)selectedVector] += new vfloat(sumWeights);
            selectedComponent = (uint)select_min(cdfs[(int)selectedVector] >= new vfloat(searched), cdfs[(int)selectedVector]);
            selectedComponent = std.min(selectedComponent, maxSelectedComponent - 1);

            sumWeights = selectedComponent > 0 ? cdfs[(int)selectedVector][(int)selectedComponent - 1] : sumWeights;
            cdf = _weights[(int)selectedVector][(int)selectedComponent];
            cdf = std.max(FLT_EPSILON, cdf);
            _sample[1] = std.min(1 - FLT_EPSILON, (searched - sumWeights) / cdf);
        }

        public Vector3 sample(Vector2 sample)
        {
            uint selectedVector = 0;
            uint selectedComponent = 0;
            // First, identify component we want to sample
            Vector2 _sample = sample;
            selectComponentSIMD(ref selectedVector, ref selectedComponent, ref _sample);

            Vector3 sampledDirection = new Vector3(0.0f, 0.0f, 1.0f);
            // Second, sample selected component
            float sKappa = _kappas[(int)selectedVector][(int)selectedComponent];
            float sEMinus2Kappa = _eMinus2Kappa[(int)selectedVector][(int)selectedComponent];
            Vector3 meanDirection = new Vector3(_meanDirections[(int)selectedVector].x[(int)selectedComponent], _meanDirections[(int)selectedVector].y[(int)selectedComponent],
                                                _meanDirections[(int)selectedVector].z[(int)selectedComponent]);

            if (sKappa == 0.0f)
            {
                sampledDirection = squareToUniformSphere(_sample);
            }
            else
            {
                float cosTheta = 1.0f + (fastapprox_log(1.0f + ((sEMinus2Kappa - 1.0f) * _sample[0]))) / sKappa;

                // safeguard for numerical imprecisions (if sample[0] is 0.999999999)
                cosTheta = std.min(1.0f, std.max(cosTheta, -1.0f));

                float sinTheta = std.sqrt(1.0f - cosTheta * cosTheta);

                float phi = 2.0f * M_PI_F * _sample[1];

                sincosf(phi, out float sinPhi, out float cosPhi);
                sampledDirection = sphericalDirection(cosTheta, sinTheta, cosPhi, sinPhi);
            }

            return mul(frame(meanDirection), sampledDirection);
        }

        public void performRelativeParallaxShift(Vector3 shiftDirection)
        {
            vfloat zeros = new vfloat(0.0f);
            vfloat epsilon = new vfloat(FLT_EPSILON);

            if (Common.length(shiftDirection) < FLT_EPSILON)
            {
                return;
            }
            int cnt = ((int)_numComponents + VectorSize - 1) / VectorSize;

            Vec3v shiftDirectionVec = new Vec3v(shiftDirection);

            Vec3v parallaxCorrectedMeanDirections;
            vfloat lengths;
            for (int k = 0; k < cnt; k++)
            {
                parallaxCorrectedMeanDirections = _meanDirections[k] * _distances[k] + shiftDirectionVec;
                lengths = embree.length(parallaxCorrectedMeanDirections);
                parallaxCorrectedMeanDirections /= lengths;

                vbool use = (_distances[k] > zeros) & (lengths > epsilon) & isfinite(_distances[k]);
                _meanDirections[k].x = select(use, parallaxCorrectedMeanDirections.x, _meanDirections[k].x);
                _meanDirections[k].y = select(use, parallaxCorrectedMeanDirections.y, _meanDirections[k].y);
                _meanDirections[k].z = select(use, parallaxCorrectedMeanDirections.z, _meanDirections[k].z);
                _distances[k] = select(_distances[k] > zeros, lengths, zeros);
            }

            _pivotPosition = _pivotPosition - shiftDirection;
        }

        public void _normalizeWeights()
        {
            int cnt = ((int)_numComponents + VectorSize - 1) / VectorSize;
            vfloat sumWeights = new vfloat(0.0f);
            for (int k = 0; k < cnt; k++)
            {
                sumWeights += _weights[k];
            }
            vfloat inv_sumWeights = new vfloat(1.0f / reduce_add(sumWeights));
            for (int k = 0; k < cnt; k++)
            {
                _weights[k] *= inv_sumWeights;
            }
        }

        public void decay(float alpha)
        {
            _numFluenceSamples *= alpha;
        }

        public void _calculateNormalization()
        {
            vfloat zeroKappaNorm = new vfloat(ONE_OVER_FOUR_PI);
            int cnt = ((int)_numComponents + VectorSize - 1) / VectorSize;
            vfloat minusTwo = new vfloat(-2.0f);
            for (int k = 0; k < cnt; k++)
            {
                _eMinus2Kappa[k] = fastapprox_exp(minusTwo * _kappas[k]);
                vfloat norm = _kappas[k] / (new vfloat(2.0f * M_PI_F) * (new vfloat(1.0f) - _eMinus2Kappa[k]));
                _normalizations[k] = select(_kappas[k] > new vfloat(0.0f), norm, zeroKappaNorm);
            }
        }

        public void _calculateMeanCosines()
        {
            int cnt = ((int)_numComponents + VectorSize - 1) / VectorSize;

            vfloat zeros = new vfloat(0.0f);
            vfloat ones = new vfloat(1.0f);

            for (int k = 0; k < cnt; k++)
            {
                vfloat tanh = ones - new vfloat(2.0f) / (fastapprox_exp(new vfloat(2.0f) * _kappas[k]) - ones);
                vfloat meanCosine = ones / tanh - ones / _kappas[k];
                _meanCosines[k] = select(_kappas[k] > new vfloat(0.0f), meanCosine, zeros);
            }
        }

        public bool Equals(in ParallaxAwareVonMisesFisherMixture b)
        {
            bool equal = true;
            if (_numComponents != b._numComponents || _pivotPosition.x != b._pivotPosition.x || _pivotPosition.y != b._pivotPosition.y || _pivotPosition.z != b._pivotPosition.z)
            {
                equal = false;
            }
            for (int k = 0; k < NumVectors; k++)
            {
                if (any(vfloat.ne(_weights[k], b._weights[k])) || any(vfloat.ne(_kappas[k], b._kappas[k])) || any(vfloat.ne(_meanDirections[k].x, b._meanDirections[k].x)) ||
                    any(vfloat.ne(_meanDirections[k].y, b._meanDirections[k].y)) || any(vfloat.ne(_meanDirections[k].z, b._meanDirections[k].z)) ||
                    any(vfloat.ne(_normalizations[k], b._normalizations[k])) || any(vfloat.ne(_eMinus2Kappa[k], b._eMinus2Kappa[k])) ||
                    any(vfloat.ne(_meanCosines[k], b._meanCosines[k])) || any(vfloat.ne(_distances[k], b._distances[k])))
                {
                    equal = false;
                }
            }
            return equal;
        }

        public vfloat _convolvePDF(int k, Vec3v normal, vfloat meanCosine1)
        {
            vfloat ones = new vfloat(1.0f);
            vfloat zeros = new vfloat(0.0f);

            vfloat invFourPi = new vfloat(1.0f / (4.0f * M_PI_F));
            vfloat cosTheta = dot(normal, _meanDirections[k]);
            vfloat meanCosine0 = _meanCosines[k];
            vfloat meanCosine = meanCosine0 * meanCosine1;
            OPENPGL_ASSERT(is_finite(meanCosine));
            vfloat kappa = VMM.MeanCosineToKappa(meanCosine);
            OPENPGL_ASSERT(is_finite(kappa));
            kappa = select(kappa < new vfloat(OPENPGL_MIN_KAPPA), zeros, kappa);
            vfloat eMinus2Kappa = fastapprox_exp(new vfloat(-2.0f) * kappa);
            vfloat normalization = kappa / (new vfloat(2.0f * M_PI_F) * (new vfloat(1.0f) - eMinus2Kappa));
            normalization = select(kappa > new vfloat(0.0f), normalization, invFourPi);
            OPENPGL_ASSERT(is_finite(normalization));
            vfloat cosThetaMinusOne = min(cosTheta - ones, zeros);
            vfloat eval = fastapprox_exp(kappa * cosThetaMinusOne);
            return normalization * eval;
        }
    }

    // The free functions of ParallaxAwareVonMisesFisherMixture.h, and serializeFloatVectors and the like of openpgl_common.h
    public static class VMM
    {
        public static float KappaToMeanCosine(float kappa)
        {
            float meanCosine = 1.0f / std.tanh(kappa) - 1.0f / kappa;
            return kappa > 0.0f ? meanCosine : 0.0f;
        }

        public static float MeanCosineToKappa(float meanCosine)
        {
            const float ones = 1.0f;
            const float dim = 3.0f;
            float meanCosine2 = meanCosine * meanCosine;
            return (meanCosine * dim - meanCosine * meanCosine2) / (ones - meanCosine2);
        }

        public static vfloat MeanCosineToKappa(vfloat meanCosine)
        {
            vfloat ones = new vfloat(1.0f);
            vfloat dim = new vfloat(3.0f);
            vfloat meanCosine2 = meanCosine * meanCosine;
            return (meanCosine * dim - meanCosine * meanCosine2) / (ones - meanCosine2);
        }

        public static void serializeFloatVectors(BinaryWriter stream, ref vfloatN vectors)
        {
            for (int i = 0; i < ParallaxAwareVonMisesFisherMixture.NumVectors; i++)
            {
                for (int j = 0; j < vfloat.size; j++)
                {
                    stream.Write(vectors[i][j]);
                }
            }
        }

        public static void deserializeFloatVectors(BinaryReader stream, ref vfloatN vectors)
        {
            for (int i = 0; i < ParallaxAwareVonMisesFisherMixture.NumVectors; i++)
            {
                for (int j = 0; j < vfloat.size; j++)
                {
                    vectors[i][j] = stream.ReadSingle();
                }
            }
        }

        public static void serializeVec2Vectors(BinaryWriter stream, ref Vec2vN vectors)
        {
            for (int i = 0; i < ParallaxAwareVonMisesFisherMixture.NumVectors; i++)
            {
                for (int j = 0; j < vfloat.size; j++)
                {
                    stream.Write(vectors[i].x[j]);
                }
            }
            for (int i = 0; i < ParallaxAwareVonMisesFisherMixture.NumVectors; i++)
            {
                for (int j = 0; j < vfloat.size; j++)
                {
                    stream.Write(vectors[i].y[j]);
                }
            }
        }

        public static void deserializeVec2Vectors(BinaryReader stream, ref Vec2vN vectors)
        {
            for (int i = 0; i < ParallaxAwareVonMisesFisherMixture.NumVectors; i++)
            {
                for (int j = 0; j < vfloat.size; j++)
                {
                    vectors[i].x[j] = stream.ReadSingle();
                }
            }
            for (int i = 0; i < ParallaxAwareVonMisesFisherMixture.NumVectors; i++)
            {
                for (int j = 0; j < vfloat.size; j++)
                {
                    vectors[i].y[j] = stream.ReadSingle();
                }
            }
        }

        public static void serializeVec3Vectors(BinaryWriter stream, ref Vec3vN vectors)
        {
            for (int i = 0; i < ParallaxAwareVonMisesFisherMixture.NumVectors; i++)
            {
                for (int j = 0; j < vfloat.size; j++)
                {
                    stream.Write(vectors[i].x[j]);
                }
            }
            for (int i = 0; i < ParallaxAwareVonMisesFisherMixture.NumVectors; i++)
            {
                for (int j = 0; j < vfloat.size; j++)
                {
                    stream.Write(vectors[i].y[j]);
                }
            }
            for (int i = 0; i < ParallaxAwareVonMisesFisherMixture.NumVectors; i++)
            {
                for (int j = 0; j < vfloat.size; j++)
                {
                    stream.Write(vectors[i].z[j]);
                }
            }
        }

        public static void deserializeVec3Vectors(BinaryReader stream, ref Vec3vN vectors)
        {
            for (int i = 0; i < ParallaxAwareVonMisesFisherMixture.NumVectors; i++)
            {
                for (int j = 0; j < vfloat.size; j++)
                {
                    vectors[i].x[j] = stream.ReadSingle();
                }
            }
            for (int i = 0; i < ParallaxAwareVonMisesFisherMixture.NumVectors; i++)
            {
                for (int j = 0; j < vfloat.size; j++)
                {
                    vectors[i].y[j] = stream.ReadSingle();
                }
            }
            for (int i = 0; i < ParallaxAwareVonMisesFisherMixture.NumVectors; i++)
            {
                for (int j = 0; j < vfloat.size; j++)
                {
                    vectors[i].z[j] = stream.ReadSingle();
                }
            }
        }
    }
}
