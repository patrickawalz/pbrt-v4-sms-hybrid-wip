// Port of Intel Open Path Guiding Library (Open PGL), openpgl/imagespace/ImageSpaceGuidingBuffer.h (OPENPGL_IMAGE_SPACE_GUIDING_BUFFER, with
// OPENPGL_VSP_GUIDING and VSP_USE_PVOL_EST as the C++ defines it), and PGLImageSpaceSample, PGLContributionTypes, PGLVSPTypes and
// PGLImageSpaceGuidingBufferConfig of openpgl/include/openpgl/data.h. The C++ stores and loads the buffer with tinyexr; here that is
// pbrt's Image (the same layers and channel names: "Contrib.R", "Spp.Y", ...).
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace openpgl
{
    public struct Vector2i
    {
        public int x, y;

        public Vector2i(int x, int y)
        {
            this.x = x;
            this.y = y;
        }
    }

    // The class representing the contribution and some auxiliary information (e.g., albedo, normal) about the MC (random walk) sample
    public struct PGLImageSpaceSample
    {
        // if the first event of the random walk is inside a volume
        public const uint EVolumeEvent = 1 << 0;

        // The contribution of the MC sample.
        public Vector3 contribution;
        // The albedo of the surface or volume at the first hit position (on a surface or in a volume).
        public Vector3 albedo;
        // The surface normal if the first hit position is on a surface or the primary ray direction if the first hit is inside a volume.
        public Vector3 normal;
        // Stores a set of binary sample attributes.
        public uint flags;

        public static PGLImageSpaceSample Create()
        {
            PGLImageSpaceSample sample = new PGLImageSpaceSample();
            sample.contribution = new Vector3(0.0f, 0.0f, 0.0f);
            sample.albedo = new Vector3(0.0f, 0.0f, 0.0f);
            sample.normal = new Vector3(0.0f, 0.0f, -1.0f);
            sample.flags = 0;
            return sample;
        }

        // Sets the bit-flag if the sample originates from a surface envent or not.
        public void SetSurfaceEvent(bool isSurfaceEvent)
        {
            if (isSurfaceEvent)
            {
                flags &= ~EVolumeEvent;
            }
            else
            {
                flags |= EVolumeEvent;
            }
        }

        // If the samples originates from a surface event.
        public bool IsSurfaceEvent()
        {
            return (flags & EVolumeEvent) == 0;
        }
    }

    public enum PGLContributionTypes
    {
        EContribContribution = 0,
        EContribVariance,
    }

    public enum PGLVSPTypes
    {
        EVSPContribution = 0,
        EVSPVariance,
    }

    public class PGLImageSpaceGuidingBufferConfig
    {
        public Vector2i resolution = new Vector2i(0, 0);
        public bool contributionEstimate = true;
        public PGLContributionTypes contributionType = PGLContributionTypes.EContribContribution;
        public bool vspEstimate = false;
        public PGLVSPTypes vspType = PGLVSPTypes.EVSPContribution;
    }

    public sealed class ImageSpaceGuidingBuffer : IDisposable
    {
        public sealed class Buffers
        {
            public Buffers(Vector2i resolution)
            {
                numPixels = resolution.x * resolution.y;
                contribution = new Vector3[numPixels];
                albedo = new Vector3[numPixels];
                normal = new Vector3[numPixels];
                spp = new float[numPixels];
                filteredContribution = new Vector3[numPixels];
            }

            public void reset()
            {
                Parallel.For(0, numPixels, (int pIdx) =>
                {
                    contribution[pIdx] = new Vector3(0.0f, 0.0f, 0.0f);
                    albedo[pIdx] = new Vector3(0.0f, 0.0f, 0.0f);
                    normal[pIdx] = new Vector3(0.0f, 0.0f, 0.0f);
                    spp[pIdx] = 0.0f;
                    filteredContribution[pIdx] = new Vector3(0.0f, 0.0f, 0.0f);
                });
            }

            public int numPixels = 0;
            public Vector3[] contribution;
            public Vector3[] albedo;
            public Vector3[] normal;
            public float[] spp;
            public Vector3[] filteredContribution;
        }

        public ImageSpaceGuidingBuffer(PGLImageSpaceGuidingBufferConfig cfg)
        {
            m_cfg = cfg;
            m_resolution = cfg.resolution;
            m_denoiser = new Denoiser(cfg.resolution, false);
            if (m_cfg.contributionEstimate)
            {
                m_contributionEstimateBuffers = new Buffers(cfg.resolution);
            }
            if (m_cfg.vspEstimate)
            {
                m_surfaceContributionEstimateBuffers = new Buffers(cfg.resolution);
                m_volumeContributionEstimateBuffers = new Buffers(cfg.resolution);
                m_pVolBuffer = new float[m_resolution.x * m_resolution.y];
                m_filteredPVolBuffer = new float[m_resolution.x * m_resolution.y];
                m_vspContributionBuffer = new float[m_resolution.x * m_resolution.y];
            }
            this.reset();
            m_ready = false;
        }

        // (the buffer from a file that store() wrote)
        public ImageSpaceGuidingBuffer(string fileName)
        {
            m_cfg = new PGLImageSpaceGuidingBufferConfig();
            if (!System.IO.File.Exists(fileName))
            {
                m_ready = false;
                return;
            }
            pbrt.ImageAndMetadata read = pbrt.Image.Read(fileName);
            pbrt.Image image = read.image;
            m_resolution = new Vector2i(image.Resolution().x, image.Resolution().y);
            m_denoiser = new Denoiser(m_resolution, false);
            List<string> names = image.ChannelNames();
            HashSet<string> layers = new HashSet<string>();
            foreach (string name in names)
            {
                int dot = name.LastIndexOf('.');
                if (dot > 0)
                {
                    layers.Add(name.Substring(0, dot));
                }
            }
            m_cfg.contributionEstimate = false;
            m_cfg.contributionType = PGLContributionTypes.EContribContribution;
            m_cfg.vspEstimate = false;
            m_cfg.vspType = PGLVSPTypes.EVSPContribution;
            foreach (string layerName in layers)
            {
                if (layerName == "Contrib" || layerName == "Contrib2nd")
                {
                    m_cfg.contributionEstimate = true;
                    if (layerName == "Contrib2nd")
                    {
                        m_cfg.contributionType = PGLContributionTypes.EContribVariance;
                    }
                }
                if (layerName == "surfContrib" || layerName == "surfContrib2nd")
                {
                    m_cfg.vspEstimate = true;
                    if (layerName == "surfContrib2nd")
                    {
                        m_cfg.vspType = PGLVSPTypes.EVSPVariance;
                    }
                }
            }
            if (m_cfg.contributionEstimate)
            {
                m_contributionEstimateBuffers = new Buffers(m_resolution);
            }
            m_cfg.resolution = m_resolution;
            if (m_cfg.vspEstimate)
            {
                m_surfaceContributionEstimateBuffers = new Buffers(m_resolution);
                m_volumeContributionEstimateBuffers = new Buffers(m_resolution);
                m_pVolBuffer = new float[m_resolution.x * m_resolution.y];
                m_filteredPVolBuffer = new float[m_resolution.x * m_resolution.y];
                m_vspContributionBuffer = new float[m_resolution.x * m_resolution.y];
            }
            foreach (string layerName in layers)
            {
                Vector3[] colours = null;
                float[] scalars = null;
                if (layerName == "Contrib" || layerName == "Contrib2nd")
                {
                    colours = m_contributionEstimateBuffers.filteredContribution;
                }
                else if (layerName == "Spp")
                {
                    scalars = m_contributionEstimateBuffers.spp;
                }
                else if (layerName == "ContribRaw" || layerName == "Contrib2ndRaw")
                {
                    colours = m_contributionEstimateBuffers.contribution;
                }
                else if (layerName == "Albedo")
                {
                    colours = m_contributionEstimateBuffers.albedo;
                }
                else if (layerName == "N")
                {
                    colours = m_contributionEstimateBuffers.normal;
                }
                if (layerName == "surfContrib" || layerName == "surfContrib2nd")
                {
                    colours = m_surfaceContributionEstimateBuffers.filteredContribution;
                }
                else if (layerName == "surfSpp")
                {
                    scalars = m_surfaceContributionEstimateBuffers.spp;
                }
                else if (layerName == "surfContribRaw" || layerName == "surfContrib2ndRaw")
                {
                    colours = m_surfaceContributionEstimateBuffers.contribution;
                }
                else if (layerName == "surfAlbedo")
                {
                    colours = m_surfaceContributionEstimateBuffers.albedo;
                }
                else if (layerName == "surfN")
                {
                    colours = m_surfaceContributionEstimateBuffers.normal;
                }
                else if (layerName == "volContrib" || layerName == "volContrib2nd")
                {
                    colours = m_volumeContributionEstimateBuffers.filteredContribution;
                }
                else if (layerName == "volSpp")
                {
                    scalars = m_volumeContributionEstimateBuffers.spp;
                }
                else if (layerName == "volContribRaw" || layerName == "volContrib2ndRaw")
                {
                    colours = m_volumeContributionEstimateBuffers.contribution;
                }
                else if (layerName == "volAlbedo")
                {
                    colours = m_volumeContributionEstimateBuffers.albedo;
                }
                else if (layerName == "volN")
                {
                    colours = m_volumeContributionEstimateBuffers.normal;
                }
                else if (layerName == "VSP")
                {
                    scalars = m_vspContributionBuffer;
                }
                else if (layerName == "PVolRAW")
                {
                    scalars = m_pVolBuffer;
                }
                else if (layerName == "PVol")
                {
                    scalars = m_filteredPVolBuffer;
                }
                if (colours != null)
                {
                    int r = names.IndexOf(layerName + ".R"), g = names.IndexOf(layerName + ".G"), b = names.IndexOf(layerName + ".B");
                    if (r >= 0 && g >= 0 && b >= 0)
                    {
                        for (int y = 0; y < m_resolution.y; y++)
                        {
                            for (int x = 0; x < m_resolution.x; x++)
                            {
                                pbrt.Point2i p = new pbrt.Point2i(x, y);
                                colours[y * m_resolution.x + x] = new Vector3(image.GetChannel(p, r), image.GetChannel(p, g), image.GetChannel(p, b));
                            }
                        }
                    }
                }
                else if (scalars != null)
                {
                    int c = names.IndexOf(layerName + ".Y");
                    if (c >= 0)
                    {
                        for (int y = 0; y < m_resolution.y; y++)
                        {
                            for (int x = 0; x < m_resolution.x; x++)
                            {
                                scalars[y * m_resolution.x + x] = image.GetChannel(new pbrt.Point2i(x, y), c);
                            }
                        }
                    }
                }
            }
            m_ready = true;
        }

        public void store(string fileName)
        {
            List<string> layerNames = new List<string>();
            List<Vector3[]> colourLayers = new List<Vector3[]>();
            List<float[]> scalarLayers = new List<float[]>();
            void colour(string name, Vector3[] values)
            {
                layerNames.Add(name);
                colourLayers.Add(values);
                scalarLayers.Add(null);
            }
            void scalar(string name, float[] values)
            {
                layerNames.Add(name);
                colourLayers.Add(null);
                scalarLayers.Add(values);
            }
            if (m_cfg.contributionEstimate)
            {
                colour(m_cfg.contributionType == PGLContributionTypes.EContribContribution ? "Contrib" : "Contrib2nd", m_contributionEstimateBuffers.filteredContribution);
                scalar("Spp", m_contributionEstimateBuffers.spp);
                colour(m_cfg.contributionType == PGLContributionTypes.EContribContribution ? "ContribRaw" : "Contrib2ndRaw", m_contributionEstimateBuffers.contribution);
                colour("Albedo", m_contributionEstimateBuffers.albedo);
                colour("N", m_contributionEstimateBuffers.normal);
            }
            if (m_cfg.vspEstimate)
            {
                bool first = m_cfg.vspType == PGLVSPTypes.EVSPContribution;
                colour(first ? "surfContrib" : "surfContrib2nd", m_surfaceContributionEstimateBuffers.filteredContribution);
                scalar("surfSpp", m_surfaceContributionEstimateBuffers.spp);
                colour(first ? "surfContribRaw" : "surfContrib2ndRaw", m_surfaceContributionEstimateBuffers.contribution);
                colour("surfAlbedo", m_surfaceContributionEstimateBuffers.albedo);
                colour("surfN", m_surfaceContributionEstimateBuffers.normal);
                colour(first ? "volContrib" : "volContrib2nd", m_volumeContributionEstimateBuffers.filteredContribution);
                scalar("volSpp", m_volumeContributionEstimateBuffers.spp);
                colour(first ? "volContribRaw" : "volContrib2ndRaw", m_volumeContributionEstimateBuffers.contribution);
                colour("volAlbedo", m_volumeContributionEstimateBuffers.albedo);
                colour("volN", m_volumeContributionEstimateBuffers.normal);
                scalar("VSP", m_vspContributionBuffer);
                scalar("PVolRAW", m_pVolBuffer);
                scalar("PVol", m_filteredPVolBuffer);
            }
            List<string> channels = new List<string>();
            for (int i = 0; i < layerNames.Count; i++)
            {
                if (colourLayers[i] != null)
                {
                    channels.Add(layerNames[i] + ".R");
                    channels.Add(layerNames[i] + ".G");
                    channels.Add(layerNames[i] + ".B");
                }
                else
                {
                    channels.Add(layerNames[i] + ".Y");
                }
            }
            pbrt.Image image = new pbrt.Image(pbrt.PixelFormat.Float, new pbrt.Point2i(m_resolution.x, m_resolution.y), channels);
            int channel = 0;
            for (int i = 0; i < layerNames.Count; i++)
            {
                for (int y = 0; y < m_resolution.y; y++)
                {
                    for (int x = 0; x < m_resolution.x; x++)
                    {
                        pbrt.Point2i p = new pbrt.Point2i(x, y);
                        int pIdx = y * m_resolution.x + x;
                        if (colourLayers[i] != null)
                        {
                            image.SetChannel(p, channel, colourLayers[i][pIdx].x);
                            image.SetChannel(p, channel + 1, colourLayers[i][pIdx].y);
                            image.SetChannel(p, channel + 2, colourLayers[i][pIdx].z);
                        }
                        else
                        {
                            image.SetChannel(p, channel, scalarLayers[i][pIdx]);
                        }
                    }
                }
                channel += colourLayers[i] != null ? 3 : 1;
            }
            image.Write(fileName);
        }

        public void update()
        {
            if (m_cfg.contributionEstimate)
            {
                m_denoiser.denoise(m_contributionEstimateBuffers.contribution, m_contributionEstimateBuffers.normal, m_contributionEstimateBuffers.albedo,
                                   m_contributionEstimateBuffers.filteredContribution);
            }
            if (m_cfg.vspEstimate)
            {
                int numPixels = m_resolution.x * m_resolution.y;
                Parallel.For(0, numPixels, (int pIdx) =>
                {
                    float surfaceSampleCount = m_surfaceContributionEstimateBuffers.spp[pIdx];
                    float volumeSampleCount = m_volumeContributionEstimateBuffers.spp[pIdx];
                    // (the C++ divides 0 by 0 for a pixel that has no sample yet, and the denoiser spreads the NaN: such a pixel is 0 here)
                    float pVolEst = surfaceSampleCount + volumeSampleCount > 0.0f ? volumeSampleCount / (surfaceSampleCount + volumeSampleCount) : 0.0f;
                    m_pVolBuffer[pIdx] = pVolEst;
                });
                m_denoiser.denoise(m_pVolBuffer, m_filteredPVolBuffer);

                m_denoiser.denoise(m_surfaceContributionEstimateBuffers.contribution, m_surfaceContributionEstimateBuffers.normal, m_surfaceContributionEstimateBuffers.albedo,
                                   m_surfaceContributionEstimateBuffers.filteredContribution);
                m_denoiser.denoise(m_volumeContributionEstimateBuffers.contribution, m_volumeContributionEstimateBuffers.normal, m_volumeContributionEstimateBuffers.albedo,
                                   m_volumeContributionEstimateBuffers.filteredContribution);

                Parallel.For(0, numPixels, (int pIdx) =>
                {
                    float pVolEst = m_filteredPVolBuffer[pIdx];
                    pVolEst = MathF.Max(0.0f, MathF.Min(1.0f, pVolEst));
                    Vector3 surfaceFiltered = m_surfaceContributionEstimateBuffers.filteredContribution[pIdx];
                    Vector3 volumeFiltered = m_volumeContributionEstimateBuffers.filteredContribution[pIdx];
                    Vector3 surfaceContribution, volumeContribution;
                    if (m_cfg.vspType == PGLVSPTypes.EVSPContribution)
                    {
                        surfaceContribution = (1.0f - pVolEst) * surfaceFiltered;
                        volumeContribution = pVolEst * volumeFiltered;
                    }
                    else
                    {
                        surfaceContribution = new Vector3(surfaceFiltered.x > 0.0f ? (1.0f - pVolEst) * MathF.Sqrt(surfaceFiltered.x) : 0.0f,
                                                          surfaceFiltered.y > 0.0f ? (1.0f - pVolEst) * MathF.Sqrt(surfaceFiltered.y) : 0.0f,
                                                          surfaceFiltered.z > 0.0f ? (1.0f - pVolEst) * MathF.Sqrt(surfaceFiltered.z) : 0.0f);
                        volumeContribution = new Vector3(volumeFiltered.x > 0.0f ? pVolEst * MathF.Sqrt(volumeFiltered.x) : 0.0f,
                                                         volumeFiltered.y > 0.0f ? pVolEst * MathF.Sqrt(volumeFiltered.y) : 0.0f,
                                                         volumeFiltered.z > 0.0f ? pVolEst * MathF.Sqrt(volumeFiltered.z) : 0.0f);
                    }
                    Vector3 contribution = surfaceContribution + volumeContribution;
                    float contributionScalar = MathF.Max(contribution.x, MathF.Max(contribution.y, contribution.z));
                    float volumeContributionScalar = MathF.Max(volumeContribution.x, MathF.Max(volumeContribution.y, volumeContribution.z));
                    m_vspContributionBuffer[pIdx] = contributionScalar > 0.0f ? volumeContributionScalar / (contributionScalar) : -1.0f;
                });
            }
            m_ready = true;
        }

        public void addSample(Vector2i pixel, in PGLImageSpaceSample sample)
        {
            int pixelIdx = pixel.y * m_resolution.x + pixel.x;
            if (m_cfg.contributionEstimate)
            {
                m_contributionEstimateBuffers.spp[pixelIdx] += 1;
                float alpha = 1.0f / m_contributionEstimateBuffers.spp[pixelIdx];
                m_contributionEstimateBuffers.contribution[pixelIdx] = (1.0f - alpha) * m_contributionEstimateBuffers.contribution[pixelIdx] + alpha * sample.contribution;
                m_contributionEstimateBuffers.albedo[pixelIdx] = (1.0f - alpha) * m_contributionEstimateBuffers.albedo[pixelIdx] + alpha * sample.albedo;
                m_contributionEstimateBuffers.normal[pixelIdx] = (1.0f - alpha) * m_contributionEstimateBuffers.normal[pixelIdx] + alpha * sample.normal;
            }
            if (m_cfg.vspEstimate)
            {
                Vector3 quantity = m_cfg.vspType == PGLVSPTypes.EVSPVariance
                    ? new Vector3(sample.contribution.x * sample.contribution.x, sample.contribution.y * sample.contribution.y, sample.contribution.z * sample.contribution.z)
                    : sample.contribution;
                Buffers buffers = sample.IsSurfaceEvent() ? m_surfaceContributionEstimateBuffers : m_volumeContributionEstimateBuffers;
                buffers.spp[pixelIdx] += 1;
                float alpha = 1.0f / buffers.spp[pixelIdx];
                buffers.contribution[pixelIdx] = (1.0f - alpha) * buffers.contribution[pixelIdx] + alpha * quantity;
                buffers.albedo[pixelIdx] = (1.0f - alpha) * buffers.albedo[pixelIdx] + alpha * sample.albedo;
                buffers.normal[pixelIdx] = (1.0f - alpha) * buffers.normal[pixelIdx] + alpha * sample.normal;
            }
        }

        public Vector3 getContributionEstimate(Vector2i pixel)
        {
            if (!m_ready || !m_cfg.contributionEstimate)
            {
                return new Vector3(0.0f, 0.0f, 0.0f);
            }
            int pixelIdx = pixel.y * m_resolution.x + pixel.x;
            return m_contributionEstimateBuffers.filteredContribution[pixelIdx];
        }

        public float getVolumeScatterProbabilityEstimate(Vector2i pixel)
        {
            if (!m_ready || !m_cfg.vspEstimate)
            {
                return 0.5f;
            }
            int pixelIdx = pixel.y * m_resolution.x + pixel.x;
            return m_vspContributionBuffer[pixelIdx];
        }

        public bool isReady()
        {
            return m_ready;
        }

        public void reset()
        {
            if (m_cfg.contributionEstimate && m_contributionEstimateBuffers != null)
            {
                m_contributionEstimateBuffers.reset();
            }
            if (m_cfg.vspEstimate)
            {
                if (m_surfaceContributionEstimateBuffers != null)
                {
                    m_surfaceContributionEstimateBuffers.reset();
                }
                if (m_volumeContributionEstimateBuffers != null)
                {
                    m_volumeContributionEstimateBuffers.reset();
                }
                int numPixels = m_resolution.x * m_resolution.y;
                Parallel.For(0, numPixels, (int pIdx) =>
                {
                    m_pVolBuffer[pIdx] = 0.0f;
                    m_filteredPVolBuffer[pIdx] = 0.0f;
                    m_vspContributionBuffer[pIdx] = 0.0f;
                });
            }
            m_ready = false;
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        void Dispose(bool disposing)
        {
            if (disposing && m_denoiser != null)
            {
                m_denoiser.Dispose();
                m_denoiser = null;
            }
        }

        ~ImageSpaceGuidingBuffer()
        {
            Dispose(false);
        }

        bool m_ready = false;
        PGLImageSpaceGuidingBufferConfig m_cfg;
        Vector2i m_resolution = new Vector2i(0, 0);
        Denoiser m_denoiser = null;

        Buffers m_contributionEstimateBuffers = null;

        Buffers m_surfaceContributionEstimateBuffers = null;
        Buffers m_volumeContributionEstimateBuffers = null;

        float[] m_pVolBuffer = null;
        float[] m_filteredPVolBuffer = null;
        float[] m_vspContributionBuffer = null;
    }
}
