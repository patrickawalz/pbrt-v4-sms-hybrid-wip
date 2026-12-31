// Port of Intel Open Path Guiding Library (Open PGL), openpgl/imagespace/Denoiser.h (OPENPGL_IMAGE_SPACE_GUIDING_BUFFER), on the C# port of
// Open Image Denoise (src/oidn)
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Runtime.InteropServices;

namespace openpgl
{
    public sealed unsafe class Denoiser : IDisposable
    {
        public Denoiser(Vector2i resolution, bool filterFeatures)
        {
            m_resolution = resolution;
            m_filterFeatures = filterFeatures;
            oidnDevice = new Oidn.CPUDevice();
            oidnDevice.commit();

            int numPixels = m_resolution.x * m_resolution.y;
            bufferColor3f = (float*)NativeMemory.AlignedAlloc((nuint)(numPixels * 3 * sizeof(float)), 64);
            bufferScalar = (float*)NativeMemory.AlignedAlloc((nuint)(numPixels * 1 * sizeof(float)), 64);
            bufferAlbedo = (float*)NativeMemory.AlignedAlloc((nuint)(numPixels * 3 * sizeof(float)), 64);
            bufferNormal = (float*)NativeMemory.AlignedAlloc((nuint)(numPixels * 3 * sizeof(float)), 64);

            ulong width = (ulong)m_resolution.x;
            ulong height = (ulong)m_resolution.y;
            if (filterFeatures)
            {
                oidnAlbedoFilter = oidnDevice.newFilter("RT");
                oidnAlbedoFilter.setImage("albedo", new Oidn.Image(bufferAlbedo, Oidn.Format.Float3, width, height, 0, 0, 0));
                oidnAlbedoFilter.setImage("output", new Oidn.Image(bufferAlbedo, Oidn.Format.Float3, width, height, 0, 0, 0));
                oidnAlbedoFilter.commit();

                oidnNormalFilter = oidnDevice.newFilter("RT");
                oidnNormalFilter.setImage("normal", new Oidn.Image(bufferNormal, Oidn.Format.Float3, width, height, 0, 0, 0));
                oidnNormalFilter.setImage("output", new Oidn.Image(bufferNormal, Oidn.Format.Float3, width, height, 0, 0, 0));
                oidnNormalFilter.commit();

                oidnColor3fFilter = oidnDevice.newFilter("RT");
                oidnColor3fFilter.setImage("color", new Oidn.Image(bufferColor3f, Oidn.Format.Float3, width, height, 0, 0, 0));
                oidnColor3fFilter.setImage("albedo", new Oidn.Image(bufferAlbedo, Oidn.Format.Float3, width, height, 0, 0, 0));
                oidnColor3fFilter.setImage("normal", new Oidn.Image(bufferNormal, Oidn.Format.Float3, width, height, 0, 0, 0));
                oidnColor3fFilter.setImage("output", new Oidn.Image(bufferColor3f, Oidn.Format.Float3, width, height, 0, 0, 0));
                oidnColor3fFilter.setInt("cleanAux", 1);  // auxiliary images will be prefiltered
                oidnColor3fFilter.setInt("hdr", 1);
                oidnColor3fFilter.commit();
            }
            else
            {
                oidnColor3fFilter = oidnDevice.newFilter("RT");
                oidnColor3fFilter.setImage("color", new Oidn.Image(bufferColor3f, Oidn.Format.Float3, width, height, 0, 0, 0));
                oidnColor3fFilter.setImage("albedo", new Oidn.Image(bufferAlbedo, Oidn.Format.Float3, width, height, 0, 0, 0));
                oidnColor3fFilter.setImage("normal", new Oidn.Image(bufferNormal, Oidn.Format.Float3, width, height, 0, 0, 0));
                oidnColor3fFilter.setImage("output", new Oidn.Image(bufferColor3f, Oidn.Format.Float3, width, height, 0, 0, 0));
                oidnColor3fFilter.setInt("hdr", 1);
                oidnColor3fFilter.commit();
            }

            oidnScalarFilter = oidnDevice.newFilter("RT");
            oidnScalarFilter.setImage("color", new Oidn.Image(bufferScalar, Oidn.Format.Float, width, height, 0, 0, 0));
            oidnScalarFilter.setImage("output", new Oidn.Image(bufferScalar, Oidn.Format.Float, width, height, 0, 0, 0));
            oidnScalarFilter.setInt("hdr", 1);
            oidnScalarFilter.commit();
        }

        static void write(float* buffer, Vector3[] values, int numPixels)
        {
            for (int i = 0; i < numPixels; i++)
            {
                buffer[3 * i + 0] = values[i].x;
                buffer[3 * i + 1] = values[i].y;
                buffer[3 * i + 2] = values[i].z;
            }
        }

        static void read(float* buffer, Vector3[] values, int numPixels)
        {
            for (int i = 0; i < numPixels; i++)
            {
                values[i] = new Vector3(buffer[3 * i + 0], buffer[3 * i + 1], buffer[3 * i + 2]);
            }
        }

        public void denoise(Vector3[] rgb, Vector3[] n, Vector3[] albedo, Vector3[] result)
        {
            int numPixels = m_resolution.x * m_resolution.y;
            write(bufferColor3f, rgb, numPixels);
            write(bufferNormal, n, numPixels);
            write(bufferAlbedo, albedo, numPixels);
            if (m_filterFeatures)
            {
                oidnAlbedoFilter.execute();
                oidnNormalFilter.execute();
            }
            oidnColor3fFilter.execute();
            read(bufferColor3f, result, numPixels);
        }

        public void denoise(Vector3[] rgb, Vector3[] rgb2nd, Vector3[] n, Vector3[] albedo, Vector3[] result, Vector3[] result2nd)
        {
            int numPixels = m_resolution.x * m_resolution.y;
            write(bufferColor3f, rgb, numPixels);
            write(bufferNormal, n, numPixels);
            write(bufferAlbedo, albedo, numPixels);
            if (m_filterFeatures)
            {
                oidnAlbedoFilter.execute();
                oidnNormalFilter.execute();
            }
            oidnColor3fFilter.execute();
            read(bufferColor3f, result, numPixels);

            write(bufferColor3f, rgb2nd, numPixels);
            oidnColor3fFilter.execute();
            read(bufferColor3f, result2nd, numPixels);
        }

        public void denoise(float[] l, float[] result)
        {
            int numPixels = m_resolution.x * m_resolution.y;
            for (int i = 0; i < numPixels; i++)
            {
                bufferScalar[i] = l[i];
            }
            oidnScalarFilter.execute();
            for (int i = 0; i < numPixels; i++)
            {
                result[i] = bufferScalar[i];
            }
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        void Dispose(bool disposing)
        {
            if (disposed)
            {
                return;
            }
            if (disposing && oidnDevice != null)
            {
                oidnDevice.Dispose();
            }
            NativeMemory.AlignedFree(bufferColor3f);
            NativeMemory.AlignedFree(bufferScalar);
            NativeMemory.AlignedFree(bufferAlbedo);
            NativeMemory.AlignedFree(bufferNormal);
            bufferColor3f = null;
            bufferScalar = null;
            bufferAlbedo = null;
            bufferNormal = null;
            disposed = true;
        }

        ~Denoiser()
        {
            Dispose(false);
        }

        bool disposed;
        Vector2i m_resolution;
        bool m_filterFeatures = false;
        Oidn.CPUDevice oidnDevice;
        Oidn.Filter oidnColor3fFilter;
        Oidn.Filter oidnScalarFilter;
        Oidn.Filter oidnAlbedoFilter;
        Oidn.Filter oidnNormalFilter;

        float* bufferColor3f;
        float* bufferScalar;
        float* bufferAlbedo;
        float* bufferNormal;
    }
}
