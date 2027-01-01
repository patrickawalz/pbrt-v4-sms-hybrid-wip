// (not in pbrt-v4) cpu/vcm.cs
//
// Integrator "vcm": progressive vertex connection and merging over surfaces and media, spectral and polarised.
//
// The sources:
//
//   * SmallUPBP / PolarisedUPBP (Renderers/VertexCM.hxx and Renderers/UPBP.hxx; Krivanek, Georgiev, Hachisuka, Vevoda, Sik, Nowrouzezahrai and
//     Jarosz, "Unifying points, beams, and paths in volumetric light transport simulation", 2014; Georgiev, Krivanek, Davidovic and Slusallek,
//     "Light transport simulation with vertex connection and merging", 2012; MIT licence): the strategies and their weights. The merging of the
//     vertices of the surfaces is VertexCM's (the kernel is a disc, eta = pi r^2 n); the merging of the points of the media is UPBP's point-point
//     estimator "PP3D" (the kernel is a ball, eta = 4/3 pi r^3 n, the radius shrinks with the power (alpha - 1) / 3). The photon beams of UPBP
//     (PB2D, BB1D) are not here.
//   * SuperLuxCore's BIDIRVMCPU (src/slg/engines/bidirvmcpu; Apache licence 2.0): one engine in which the vertices of the volumes are merged as
//     those of the surfaces are, the light subpaths of a pass kept for the eye subpaths of the pass, and its hash grid (hashgrid.cpp: cells of
//     two radii, the eight cells around the point of the query). SuperLuxCore divides the estimate of a volume by the disc pi r^2 as it does on a
//     surface; that estimate does not converge as the radius shrinks (the photons in a ball over the area of a disc is a number that goes to
//     zero with the radius), so the points of the media have UPBP's ball here.
//
// How it sits in Magi: it is "integralbdpt" (the connections, weighed with the sums that the walks carry, the production volumes, the Stokes vector
// of the light subpath and the Mueller matrix of the camera subpath) with one more family of strategies. A pass is two stages:
//
//   1. the light subpaths of the pass, one for each pixel ("integer lightpaths": another number). Of each vertex that can be merged at, what the
//      merging reads is kept (VcmPhoton: a record of numbers, not the vertex with its BSDF), in two hash grids, one of the surfaces and one of the
//      media;
//   2. the samples of the pixels: a camera subpath and a light subpath of its own with all the connections of "integralbdpt", and at each vertex of
//      the camera subpath the merging with every kept vertex of the pass within the radius.
//
// The radius of the pass i (from 1) is r i^((alpha - 1) / 2) on the surfaces and r_m i^((alpha - 1) / 3) in the media ("float radius", "float
// mediumradius", "float radiusalpha"), so the render is progressive: the bias of the merging goes to zero with the passes, the connections have
// none.
//
// Spectral: two subpaths can only be joined if they are of the same wavelengths. A pass has "integer wavelengthsets" (8) sets of wavelengths, spread
// evenly over the spectrum and moved along it from pass to pass; each sample of a pixel takes one of them at random and each kept light subpath has
// one, and a camera subpath merges with the kept vertices of its own set. One set (as the iterations of pbrt-v4's SPPM have) gives the merging all the
// light subpaths of the pass, but then a pass has one hero wavelength for the whole image, and what disperses (a prism, its caustic) is one colour
// in each pass; more sets trade vertices to merge with for colours in a pass. A light subpath that lost its other wavelengths at a dispersive
// surface gives the hero wavelength alone to the camera subpaths that merge with it. The time of the samples of a pass is shared for the same reason.
//
// Polarised ("bool polarised"): the merged vertex has the Mueller matrix of the scattering at the camera vertex toward the direction that the
// light arrived from, between the Mueller matrix of the camera subpath and the Stokes vector of the light subpath, as a connection has two.
//
// The weights (the balance heuristic over the connections and the mergings of a path): a strategy that merges at a vertex has the density of the
// connection next to it times the density of the vertex times eta (BDPT.MergeTerm). The density of a point of a medium is, as everywhere in the
// weights of "bdpt", the density of its direction over the squared distance; for the merging it is a density in volume, and has the scattering
// coefficient at the point and what the medium lets through along the segment that arrived at it (a march of a few steps: MergeSegmentTransmittance)
// with it.
//
// "bool footprint" (Yazici, Grittmann and Slusallek, "Less can be more: a footprint-driven heuristic to skip wasted connections and merges in
// bidirectional rendering", EGSR 2025; their FootprintVCM.cs): the connections of two or more light vertices and the mergings are skipped at the
// camera vertices from the first one on whose scattering has a small footprint, and the weights of the other strategies leave them out.
//
// "bool vcmplus" (Lin, Hu, Jia and Li, "Hypothesis testing for progressive kernel estimation and VCM framework", IEEE TVCG 2024; cpu/vcmplus.cs
// is the port of their code): each pixel has its own radius, kept while an F-test on the contributions of the light vertices in the sectors of
// its discs does not reject that they are even, and shrunk when it does. The weights of the paths of a pixel have the radius of the pixel.
//
// What it does not have: "sms", "mnee", "specularnee", "omvnee", "nnee", "snee", "proxytracing" (each adds strategies with weights
// of its own; the merging is this integrator's strategy for their paths), fluorescent and phosphorescent materials (a subpath changes its
// wavelengths at them), the surfaces of Gaussian processes (each sample has its own realisation of them, and merging joins the subpaths of
// different samples).

using System;
using System.Collections.Generic;
using PLight = pbrt.PolarisedLightSystem.Light;
using PAttenuation = pbrt.PolarisedLightSystem.Attenuation;

namespace pbrt
{
    using static pbrt;

    // What a pass of "vcm" keeps of a vertex of a light subpath that can be merged at: the numbers that the merging reads
    public struct VcmPhoton
    {
        public Point3f p;
        // (the direction that the light arrived from)
        public Vector3f wo;
        public SampledSpectrum beta;
        // (the production volumes' densities of the wavelengths along the subpath, relative to the hero's)
        public SampledSpectrum rProd;
        // (the Stokes vector of the light on arrival)
        public PLight plight;
        // (BDPT.MergeTermAtEnd of the vertex without eta, which is that of the pixel that merges with it)
        public Float term;
        // (the geometric normal of a vertex of a surface)
        public Normal3f n;
        // The vertex before it on the subpath: its position and normal (for the density per unit area there), whether it is a light at infinity
        public Point3f beforeP;
        public Normal3f beforeN;
        public bool beforeInfinite, beforeOnSurface;
        // The number of vertices of the subpath up to this one, the set of wavelengths of the subpath, the light layer of its light, and where
        // the vertices of the subpath start in the densities that the pass keeps (VcmPathVertex)
        public int s, set, layer, pathStart;
        // (photonguiding.cs) the light subpath of the pass that the vertex is of
        public int lightPath;
        public bool medium, terminated;
        // (the events of the subpath from this vertex to its light, for the light path AOVs)
        public string events;
    }

    // What a pass of "vcm" keeps of every vertex of a light subpath that has a kept vertex: the densities that the weight of a merging goes over
    public struct VcmPathVertex
    {
        public Float pdfFwd, pdfRev;
        // (BDPT.MergeTerm of the vertex without eta: zero where no strategy merges at it)
        public Float term;
        // (the walk left the vertex by a specular lobe)
        public bool delta;
        // (the first vertex, the light: it is a delta light, which no camera subpath arrives at)
        public bool deltaLight;
        public bool surface;
    }

    // BDPT: the parts of vertex merging
    public static unsafe partial class BDPT
    {
        // Whether a strategy can merge at the vertex as the end of a subpath: a point of a medium, or a point of a surface whose BSDF is not
        // all specular. (The flag `delta` of a vertex says that the walk left it by a specular lobe; the vertex where a subpath ends has not
        // been left.)
        public static bool Mergeable(Vertex v)
        {
            if (v == null || v.gathering || v.subsurfaceExit)
            {
                return false;
            }
            if (v.type == VertexType.Medium)
            {
                return true;
            }
            if (v.type == VertexType.Surface)
            {
                return (bool)v.bsdf && IsNonSpecular(v.bsdf.Flags());
            }
            return false;
        }

        // The density of the vertex as its own subpath sampled it, times eta: what the density of the connection that ends before the vertex
        // is multiplied by for the density of the strategy that merges at the vertex (SmallUPBP: the vertex's forward density times etaVCM).
        // Zero where the integrator does not merge, where the vertex cannot be merged at, and where the path left the vertex by a specular lobe.
        public static Float MergeTerm(Integrator integrator, Vertex v)
        {
            if (Integrator.mergeEtaSurface <= 0 && Integrator.mergeEtaMedium <= 0)
            {
                return 0;
            }
            if (v == null || v.delta)
            {
                return 0;
            }
            return MergeTermAtEnd(integrator, v);
        }

        // (the same for the vertex that a subpath ends at)
        public static Float MergeTermAtEnd(Integrator integrator, Vertex v)
        {
            if (!Mergeable(v))
            {
                return 0;
            }
            // (a vertex that its subpath reached through a specular surface has the density 0 of pbrt's convention, which counts as 1 in the ratios
            // of the weights (remap0): the specular surface before it gave it a delta density, and every strategy of the path has that same delta
            // once. Here too, or the mergings at the caustics would be terms of the weights of the connections and never be made.)
            if (v.type == VertexType.Medium)
            {
                return remap0(v.pdfFwd) * v.sigmaS[0] * v.mergeTr * Integrator.mergeEtaMedium;
            }
            return remap0(v.pdfFwd) * Integrator.mergeEtaSurface;
        }

        // What the medium of a vertex lets through along the segment from the vertex before it, of the hero wavelength: the optical depth by the
        // midpoint rule over a few steps. The weights of "bdpt" leave the density of the distance of a point of a medium out of the density of the
        // point (it is in every strategy of a path, about the same); the strategy that merges at the point has it once more than the connection
        // next to it, and without it a point deep in a thick cloud would count as likely as one at its edge. The march is a number for the weights
        // only, the same whenever it is asked again.
        public const int MergeMarchSteps = 4;

        public static Float MergeSegmentTransmittance(Medium medium, Point3f from, Point3f to, Vector3f direction, SampledWavelengths lambda, Float time)
        {
            Float distance = Distance(from, to);
            if (medium == null || !(distance > 0) || Float.IsInfinity(distance))
            {
                return 1;
            }
            Float sum = 0;
            for (int k = 0; k < MergeMarchSteps; ++k)
            {
                Point3f p = from + (to - from) * ((k + 0.5f) / MergeMarchSteps);
                MediumProperties mp = medium.SamplePoint(p, direction, lambda, time);
                sum += mp.sigma_a[0] + mp.sigma_s[0];
            }
            return std.exp(-std.max(sum, 0) * distance / MergeMarchSteps);
        }

        // The events of a light subpath from its vertex `index` to its light, for the light path AOVs: the vertices between them, each with one
        // event (a kept vertex has no BSDF to split its light between the lobes: a scattering that is not specular counts as diffuse)
        static string LightEvents(Vertex[] path, int index)
        {
            System.Text.StringBuilder events = new System.Text.StringBuilder();
            for (int i = index - 1; i >= 1; --i)
            {
                Vertex v = path[i];
                if (v.type == VertexType.Medium)
                {
                    events.Append("SVD");
                    continue;
                }
                Vector3f wo = Normalize(path[i + 1].p() - v.p());
                Vector3f wi = Normalize(path[i - 1].p() - v.p());
                Vector3f ng = (Vector3f)v.si.n;
                bool transmission = Dot(wo, ng) * Dot(wi, ng) < 0;
                events.Append(AovSample.ScatteringText(transmission ? 'T' : 'R', v.delta ? 'S' : 'D', null));
            }
            return string.Intern(events.ToString());
        }

        // The kept vertices of a light subpath of `count` vertices are added to `photons`. The thread's eta is 1 here (VCMIntegrator.PreparePass):
        // the terms are kept without it, for the radius of whichever pixel merges with them.
        public static void KeepLightSubpath(Integrator integrator, Vertex[] path, int count, int set, bool terminated, bool events, List<VcmPhoton> photons,
                                            List<VcmPathVertex> pathVertices)
        {
            int pathStart = -1;
            for (int i = 1; i < count; ++i)
            {
                Vertex v = path[i];
                Float term = MergeTermAtEnd(integrator, v);
                if (!(term > 0))
                {
                    continue;
                }
                if (pathStart < 0)
                {
                    // (the densities of the vertices of the subpath, once for all its kept vertices)
                    pathStart = pathVertices.Count;
                    for (int k = 0; k < count; ++k)
                    {
                        VcmPathVertex kept = new VcmPathVertex();
                        kept.pdfFwd = path[k].pdfFwd;
                        kept.pdfRev = path[k].pdfRev;
                        kept.term = k >= 1 ? MergeTerm(integrator, path[k]) : 0;
                        kept.delta = path[k].delta;
                        kept.deltaLight = k == 0 && path[0].IsDeltaLight();
                        kept.surface = path[k].type == VertexType.Surface;
                        pathVertices.Add(kept);
                    }
                }
                Vertex before = path[i - 1];
                VcmPhoton photon = new VcmPhoton();
                photon.p = v.p();
                photon.medium = v.type == VertexType.Medium;
                photon.wo = photon.medium ? v.mi.wo : v.si.wo;
                photon.n = photon.medium ? new Normal3f(0, 0, 0) : v.si.n;
                photon.beta = v.beta;
                photon.rProd = v.rProd;
                photon.plight = v.plight;
                photon.term = term;
                photon.beforeP = before.p();
                photon.beforeOnSurface = before.IsOnSurface();
                photon.beforeN = before.ng();
                photon.beforeInfinite = before.IsInfiniteLight();
                photon.s = i + 1;
                photon.set = set;
                photon.pathStart = pathStart;
                photon.layer = LayerOf(path[0], integrator);
                photon.terminated = terminated;
                photon.events = events ? LightEvents(path, i) : null;
                photons.Add(photon);
            }
        }

        // The estimate of the strategy that merges a kept vertex of a light subpath with the last vertex of a camera subpath of t vertices (both
        // of a surface, or both of a medium, within the radius of each other), weighed. `kernel` is one over the measure of the kernel and the
        // number of light subpaths that the camera subpath can merge with.
        //
        // The estimate is that of a connection without its segment: the throughput of the camera subpath, the BSDF or phase function at the
        // camera vertex toward the direction that the light arrived from, the throughput of the light subpath, the kernel. In a medium the two
        // subpaths each have the density of a scattering at their point (the scattering coefficient) and the path has one scattering there, so
        // the estimate is divided by the coefficient.
        public static SampledSpectrum MergeVertices(Integrator integrator, SampledWavelengths lambda, ref VcmPhoton photon, VcmPathVertex[] pathVertices,
                                                    Vertex[] cameraVertices, int t,
                                                    Camera camera, Float kernel, bool normalTest, PolarisedPathIntegrator.Sensor pol, Vector3f cameraDirection,
                                                    AovSample aov)
        {
            Vertex z = cameraVertices[t - 1];
            Vector3f wi = photon.wo;
            if (normalTest && z.type == VertexType.Surface && !(Dot(photon.n, z.si.shading.n) >= (Float)1e-4))
            {
                // ("vcmplus", as fvm_handler.h has it: a light vertex of a surface that faces another way is not of the surface of the camera vertex)
                return new SampledSpectrum(0.0f);
            }
            Vector3f wo = z.type == VertexType.Medium ? z.mi.wo : z.si.wo;
            if (z.type == VertexType.Surface && z.reflectOnly && Dot(z.si.shading.n, wo) * Dot(z.si.shading.n, wi) < 0)
            {
                return new SampledSpectrum(0.0f);
            }
            SampledSpectrum f = z.bsdf.f(wo, wi, TransportMode.Radiance);
            if (!f)
            {
                return new SampledSpectrum(0.0f);
            }
            SampledSpectrum L = z.beta * f * photon.beta * kernel;
            if (z.type == VertexType.Medium)
            {
                L = SafeDiv(L, z.sigmaS);
            }
            if (integrator.volumes != null)
            {
                // (the production volumes: the densities of the wavelengths along the two subpaths, relative to the hero's)
                SampledSpectrum r = photon.rProd * z.rProd;
                Float average = r.Average();
                L = average > 0 ? L / average : new SampledSpectrum(0.0f);
            }
            if (!L)
            {
                return new SampledSpectrum(0.0f);
            }

            // The weight: one over the sum of the densities of all the strategies of the path over this one's, by a pass over the vertices of the
            // two subpaths (the ratios pdfRev / pdfFwd, as BDPT.MISSum has them for a connection). The reverse density of the vertex before
            // the merged one, on either side, is that of the scattering at the merged vertex. With "footprint" the connections of two or more
            // light vertices and the mergings are terms only at the camera vertices where the heuristic leaves them on.
            Float termCamera = MergeTermAtEnd(integrator, z);
            Float etaSurface = Integrator.mergeEtaSurface, etaMedium = Integrator.mergeEtaMedium;
            Float termLight = photon.term * (photon.medium ? etaMedium : etaSurface);
            if (!(termLight > 0) || !(termCamera > 0))
            {
                return new SampledSpectrum(0.0f);
            }
            Film film = camera.GetFilm();
            Float splatScale = (Float)film.FullResolution().x * (Float)film.FullResolution().y / (Float)film.PixelBounds().Area();
            Float pdfToLight = z.bsdf.PDF(wo, wi);
            // (pathguiding.cs: the density of a light subpath, which is not guided; that of the camera subpath is the guided one)
            Float pdfToCamera = z.bsdf.IsGuided() ? z.bsdf.Unguided().PDF(wi, wo) : z.bsdf.PDF(wi, wo);
            bool footprint = integrator.footprint;
            Float sum = 1;

            // The strategies with fewer camera vertices
            Float ri = 1 / termCamera;
            for (int i = t - 2; i >= 0; --i)
            {
                // (ri is the ratio of the strategy of i + 1 camera vertices, which connects the camera vertex i to the vertex after it)
                Vertex zi = cameraVertices[i];
                bool nextDelta = i + 1 < t - 1 && cameraVertices[i + 1].delta;
                if (!zi.delta && !nextDelta && !(footprint && zi.footprintOff))
                {
                    sum += i == 0 ? ri / splatScale : ri;
                }
                if (i == 0)
                {
                    break;
                }
                Float reverse = i == t - 2 ? z.ConvertDensity(pdfToCamera, zi, true) : zi.pdfRev;
                ri *= remap0(reverse) / remap0(zi.pdfFwd);
                // (the strategy that merges at the camera vertex i)
                if (!(footprint && zi.footprintOff))
                {
                    sum += ri * MergeTerm(integrator, zi);
                }
            }

            // The strategies with fewer light vertices: the vertices of the light subpath are camera vertices of those
            // (the density per unit area of the vertex before the kept one, as the scattering at the merged vertex samples it: Vertex.ConvertDensity)
            Float reverseBefore = pdfToLight;
            if (!photon.beforeInfinite)
            {
                Vector3f w = photon.beforeP - photon.p;
                Float lengthSquared = LengthSquared(w);
                if (lengthSquared == 0)
                {
                    reverseBefore = 0;
                }
                else
                {
                    Float invDist2 = 1 / lengthSquared;
                    if (photon.beforeOnSurface)
                    {
                        reverseBefore *= AbsDot(photon.beforeN, w * std.sqrt(invDist2));
                    }
                    reverseBefore *= invDist2;
                }
            }
            Float footprintDistanceSquared = DistanceSquared(cameraVertices[0].p(), cameraVertices[1].p());
            bool footprintOff = false;
            ri = 1 / termLight;
            for (int i = photon.s - 2; i >= 0; --i)
            {
                // (ri is the ratio of the strategy of i + 1 light vertices, which connects the light vertex i to the vertex after it)
                ref VcmPathVertex yi = ref pathVertices[photon.pathStart + i];
                bool nextDelta = i + 1 < photon.s - 1 && pathVertices[photon.pathStart + i + 1].delta;
                if (!yi.delta && !nextDelta && !(footprintOff && i + 1 >= 2))
                {
                    sum += ri;
                }
                Float reverse = i == photon.s - 2 ? reverseBefore : yi.pdfRev;
                ri *= remap0(reverse) / remap0(yi.pdfFwd);
                if (footprint && !footprintOff && i >= 1 && yi.surface && !yi.delta && FootprintTurnsOff(reverse, footprintDistanceSquared, integrator.footprintScale))
                {
                    footprintOff = true;
                }
                // (the strategy that merges at the light vertex i)
                if (i >= 1 && !footprintOff)
                {
                    sum += ri * yi.term * (yi.surface ? etaSurface : etaMedium);
                }
                if (i == 0 && !yi.delta && !yi.deltaLight)
                {
                    // (the strategy without a light vertex: the camera subpath that arrives at the light)
                    sum += ri;
                }
            }
            L *= 1 / sum;

            if (photon.terminated && !lambda.SecondaryTerminated())
            {
                // (the light subpath has the hero wavelength alone: the sample has the hero's share of the wavelengths, all of them)
                Float hero = L[0] * NSpectrumSamples;
                L = new SampledSpectrum(0.0f);
                L[0] = hero;
            }

            LightLayers.Sampled(photon.layer);
            if (aov != null && photon.events != null)
            {
                BDPTAov.AddMergedPath(aov, L, cameraVertices, t, wi, photon.events);
            }
            if (pol != null)
            {
                // What the sensor measures of the polarised light of the path, relative to the scalar throughputs of the two subpaths (as
                // ConnectBDPT has it for a connection)
                PLight lightSide = photon.plight;
                lightSide /= SafeBeta(photon.beta);
                PAttenuation cameraSide = z.pbeta;
                cameraSide /= SafeBeta(z.beta);
                lightSide = ConnectionMueller(z, wi, true) * lightSide;
                PLight Lp = cameraSide * lightSide;
                Lp *= L;
                Ray cameraRay = new Ray(cameraVertices[0].p(), Normalize(cameraVertices[1].p() - cameraVertices[0].p()), cameraVertices[0].time());
                if (aov != null)
                {
                    StokesVector stokes = PolarisedPathIntegrator.SensorStokes(camera, cameraRay, lambda[0], Lp, cameraDirection, pol.cameraUp);
                    aov.AddStokes(stokes.s0, stokes.s1, stokes.s2, stokes.s3);
                }
                return PolarisedPathIntegrator.MeasureCameraRay(camera, cameraRay, lambda[0], Lp, pol.analyser, pol.analyserAngle, pol.measurement,
                                                                cameraDirection, pol.cameraUp);
            }
            if (aov != null)
            {
                aov.AddStokes(L, new SampledSpectrum(0.0f), new SampledSpectrum(0.0f), new SampledSpectrum(0.0f));
            }
            return L;
        }
    }

    // The hash grid of the kept vertices of a pass (after SuperLuxCore's hashgrid.cpp and SmallVCM's HashGrid.hxx): the cells are two radii
    // wide, the vertices are sorted by the hash of their cell, and a query looks in the eight cells around its point.
    public sealed unsafe class VcmHashGrid
    {
        // The grid of the kept vertices of the media, or of those of the surfaces
        public VcmHashGrid(VcmPhoton[] photons, bool medium, Float radius)
        {
            // Count the vertices and find their bounding box
            bounds = new Bounds3f();
            vertexCount = 0;
            for (int i = 0; i < photons.Length; ++i)
            {
                if (photons[i].medium == medium)
                {
                    bounds = Union(bounds, photons[i].p);
                    ++vertexCount;
                }
            }
            if (vertexCount <= 0)
            {
                return;
            }
            bounds = Expand(bounds, radius * 1.001f);
            // The size of a cell of the grid
            Float cellSize = radius * 2;
            invCellSize = 1 / cellSize;
            gridSize = vertexCount;
            cellEnds = new int[gridSize];
            photonIndex = new int[vertexCount];
            position = new Point3f[vertexCount];
            for (int i = 0; i < photons.Length; ++i)
            {
                if (photons[i].medium == medium)
                {
                    cellEnds[Hash(photons[i].p)]++;
                }
            }
            // Run the sum over the cells: the end of each cell's range
            int sum = 0;
            for (int i = 0; i < cellEnds.Length; ++i)
            {
                int temp = cellEnds[i];
                cellEnds[i] = sum;
                sum += temp;
            }
            for (int i = 0; i < photons.Length; ++i)
            {
                if (photons[i].medium == medium)
                {
                    int target = cellEnds[Hash(photons[i].p)]++;
                    photonIndex[target] = i;
                    position[target] = photons[i].p;
                }
            }
        }

        public int Count
        {
            get
            {
                return vertexCount;
            }
        }

        // The kept vertices within `queryRadius` of p (at most the radius of the grid): `found` gets the index of each in the array that the grid
        // was made of
        public void Query(Point3f p, Float queryRadius, List<int> found)
        {
            Float radius2 = queryRadius * queryRadius;
            if (vertexCount <= 0 || !Inside(p, bounds))
            {
                return;
            }
            Vector3f cellPoint = invCellSize * (p - bounds.pMin);
            Float floorX = std.floor(cellPoint.x), floorY = std.floor(cellPoint.y), floorZ = std.floor(cellPoint.z);
            int px = (int)floorX, py = (int)floorY, pz = (int)floorZ;
            int pxo = px + (cellPoint.x - floorX < 0.5f ? -1 : 1);
            int pyo = py + (cellPoint.y - floorY < 0.5f ? -1 : 1);
            int pzo = pz + (cellPoint.z - floorZ < 0.5f ? -1 : 1);
            // (two of the eight cells can have the same hash: each range of the sorted vertices is gone through once)
            int* ranges = stackalloc int[8];
            int rangeCount = 0;
            for (int corner = 0; corner < 8; ++corner)
            {
                int hash = Hash((corner & 1) != 0 ? pxo : px, (corner & 2) != 0 ? pyo : py, (corner & 4) != 0 ? pzo : pz);
                bool seen = false;
                for (int k = 0; k < rangeCount; ++k)
                {
                    seen |= ranges[k] == hash;
                }
                if (seen)
                {
                    continue;
                }
                ranges[rangeCount++] = hash;
                int begin = hash == 0 ? 0 : cellEnds[hash - 1];
                int end = cellEnds[hash];
                for (int i = begin; i < end; ++i)
                {
                    if (DistanceSquared(position[i], p) <= radius2)
                    {
                        found.Add(photonIndex[i]);
                    }
                }
            }
        }

        int Hash(int ix, int iy, int iz)
        {
            uint hash = ((uint)ix * 73856093u) ^ ((uint)iy * 19349663u) ^ ((uint)iz * 83492791u);
            return (int)(hash % (uint)gridSize);
        }

        int Hash(Point3f p)
        {
            Vector3f cellPoint = invCellSize * (p - bounds.pMin);
            return Hash((int)std.floor(cellPoint.x), (int)std.floor(cellPoint.y), (int)std.floor(cellPoint.z));
        }

        // VcmHashGrid Private Members
        Float invCellSize;
        Bounds3f bounds;
        int vertexCount, gridSize;
        int[] cellEnds, photonIndex;
        Point3f[] position;
    }

    public sealed unsafe class VCMIntegrator : VolumePathSupport
    {
        public VCMIntegrator(int maxDepth, Camera camera, Sampler sampler, Primitive aggregate, List<Light> lights, PolarisedPathIntegrator.Sensor sensor)
            : base(maxDepth, camera, sampler, aggregate, lights, "power")
        {
            // (the walks of the subpaths integrate the volumes with the services of this integrator)
            volumes = this;
            onlineMis = true;
            this.sensor = sensor;
            if (sensor != null)
            {
                sensor.cameraUp = camera.GetCameraTransform().RenderFromCamera(new Vector3f(0, 1, 0), 0);
            }
        }

        protected override bool RecordsAovs()
        {
            return true;
        }

        // The set of wavelengths of the sample that the thread renders: one of the sets of the pass, by the pixel and the number of the sample
        int SampleSet()
        {
            Point2i pixel = CurrentPixel;
            return (int)(Hash(pixel.x, pixel.y, CurrentSampleIndex) % (ulong)wavelengthSets);
        }

        // The number that the wavelengths of a set of the pass are made from: the sets are evenly spaced, from the number of the pass
        Float SetWavelengthSample(int set)
        {
            Float u = passWavelength + (Float)set / wavelengthSets;
            return u - std.floor(u);
        }

        // The radii of the merging at a pixel: the pass's, or with "vcmplus" the pixel's own
        void PixelRadii(Point2i pixel, Float* surface, Float* medium)
        {
            *surface = surfaceRadius;
            *medium = mediumRadius;
            VcmPixelRadius[] radii = pixelRadii;
            if (radii != null)
            {
                Bounds2i pixelBounds = camera.GetFilm().PixelBounds();
                if (pixel.x >= pixelBounds.pMin.x && pixel.x < pixelBounds.pMax.x && pixel.y >= pixelBounds.pMin.y && pixel.y < pixelBounds.pMax.y)
                {
                    int index = (pixel.y - pixelBounds.pMin.y) * (pixelBounds.pMax.x - pixelBounds.pMin.x) + (pixel.x - pixelBounds.pMin.x);
                    *surface = radii[index].surfaceRadius;
                    *medium = radii[index].mediumRadius;
                }
            }
        }

        // The thread's eta for the paths of a pixel: the measure of the kernel at the radius of the pixel times the light subpaths of a set
        void SetPixelEta(Point2i pixel)
        {
            if (!mergeActive)
            {
                Integrator.mergeEtaSurface = 0;
                Integrator.mergeEtaMedium = 0;
                return;
            }
            Float medium;
            Float surface;
            PixelRadii(pixel, &surface, &medium);
            Integrator.mergeEtaSurface = Pi * surface * surface * lightSubpathsPerSet;
            Integrator.mergeEtaMedium = (4.0f / 3.0f) * Pi * medium * medium * medium * lightSubpathsPerSet;
        }

        public override bool CameraConnectionRadius(Point2f pFilm)
        {
            if (pixelRadii == null || !mergeActive)
            {
                return false;
            }
            SetPixelEta(new Point2i((int)std.floor(pFilm.x), (int)std.floor(pFilm.y)));
            return true;
        }

        // A sample has the wavelengths of its set and the time of the pass
        protected override Float PassWavelengthSample(Float lu)
        {
            return SetWavelengthSample(SampleSet());
        }

        protected override Float PassTimeSample(Float time)
        {
            return passTime;
        }

        // The radius of the box around the first hits of the camera's rays (vcm_implement.h: the box of the first vertices of the sensor
        // subpaths, here of a grid of rays over the film). Zero if no ray of the camera hits anything.
        Float VisibleRadius()
        {
            Film film = camera.GetFilm();
            Bounds2i pixelBounds = film.PixelBounds();
            Bounds3f seen = new Bounds3f();
            int hits = 0;
            SampledWavelengths lambda = film.SampleWavelengths(0.5f);
            for (int j = 0; j < 64; ++j)
            {
                for (int i = 0; i < 64; ++i)
                {
                    CameraSample sample = new CameraSample();
                    sample.pFilm = new Point2f(pixelBounds.pMin.x + (i + 0.5f) / 64 * (pixelBounds.pMax.x - pixelBounds.pMin.x),
                                               pixelBounds.pMin.y + (j + 0.5f) / 64 * (pixelBounds.pMax.y - pixelBounds.pMin.y));
                    sample.pLens = new Point2f(0.5f, 0.5f);
                    sample.time = 0.5f;
                    sample.filterWeight = 1;
                    pstd.optional<CameraRay> ray = camera.GenerateRay(sample, ref lambda);
                    if (!ray)
                    {
                        continue;
                    }
                    pstd.optional<ShapeIntersection> hit = Intersect(ray.value().ray);
                    if (!hit)
                    {
                        continue;
                    }
                    seen = Union(seen, ray.value().ray.o + ray.value().ray.d * hit.value().tHit);
                    ++hits;
                }
            }
            return hits > 0 ? Length(seen.Diagonal()) * 0.5f : 0;
        }

        // The width of a pixel at the surfaces that the camera sees: the median over the film of the distance of the first hit times the angle
        // between the rays of two neighbouring pixels. Zero if no ray of the camera hits anything.
        Float PixelFootprint()
        {
            Film film = camera.GetFilm();
            Bounds2i pixelBounds = film.PixelBounds();
            List<Float> widths = new List<Float>();
            SampledWavelengths lambda = film.SampleWavelengths(0.5f);
            for (int j = 0; j < 24; ++j)
            {
                for (int i = 0; i < 24; ++i)
                {
                    Float x = pixelBounds.pMin.x + (i + 0.5f) / 24 * (pixelBounds.pMax.x - pixelBounds.pMin.x);
                    Float y = pixelBounds.pMin.y + (j + 0.5f) / 24 * (pixelBounds.pMax.y - pixelBounds.pMin.y);
                    CameraSample sample = new CameraSample();
                    sample.pFilm = new Point2f(x, y);
                    sample.pLens = new Point2f(0.5f, 0.5f);
                    sample.time = 0.5f;
                    sample.filterWeight = 1;
                    CameraSample neighbour = sample;
                    neighbour.pFilm = new Point2f(x + 1, y);
                    pstd.optional<CameraRay> ray = camera.GenerateRay(sample, ref lambda);
                    pstd.optional<CameraRay> next = camera.GenerateRay(neighbour, ref lambda);
                    if (!ray || !next)
                    {
                        continue;
                    }
                    pstd.optional<ShapeIntersection> hit = Intersect(ray.value().ray);
                    if (!hit)
                    {
                        continue;
                    }
                    Float cosine = std.min((Float)1, Dot(Normalize(ray.value().ray.d), Normalize(next.value().ray.d)));
                    Float angle = std.acos(cosine);
                    Float distance = hit.value().tHit * Length(ray.value().ray.d);
                    if (angle > 0 && distance > 0 && !Float.IsInfinity(distance))
                    {
                        widths.Add(distance * angle);
                    }
                }
            }
            if (widths.Count == 0)
            {
                return 0;
            }
            widths.Sort();
            return widths[widths.Count / 2];
        }

        // (photonguiding.cs) What the light subpaths of the pass were emitted with, and how often each was merged
        private LightEmissionRecord[] passEmission;
        private int[] passUses;

        protected override void FinishRender()
        {
            if (lightGuiding != null)
            {
                lightGuiding.Report();
            }
            if (walkGuiding != null)
            {
                walkGuiding.Report();
            }
        }

        // The first stage of a pass: the radii, the light subpaths, the grids
        protected override void PreparePass(int pass)
        {
            if (Fluorescence.Active || Phosphorescence.Active)
            {
                ErrorExit("\"vcm\" does not render fluorescent or phosphorescent materials (a subpath changes its wavelengths at them, and the subpaths that are merged " +
                          "have to be of the same wavelengths).");
            }
            if (lightGuiding != null)
            {
                // (photonguiding.cs) the light subpaths of the pass before, with how often each was merged, for the fit of their lights
                if (passEmission != null)
                {
                    for (int i = 0; i < passEmission.Length; ++i)
                    {
                        lightGuiding.Record(passEmission[i], passUses[i]);
                    }
                }
                lightGuiding.PreparePass(pass);
            }
            if (walkGuiding != null)
            {
                // (pathguiding.cs) the field takes the samples of the passes before: the light subpaths of this pass and its camera subpaths
                // see the same field
                walkGuiding.PreparePass(pass);
            }
            Film film = camera.GetFilm();
            Bounds2i pixelBounds = film.PixelBounds();
            int count = lightPathCount > 0 ? lightPathCount : pixelBounds.Area();
            if (pass == 0 && initialBandwidthRatio > 0)
            {
                // ("vcmplus" without a radius given: vcm_implement.h's, the ratio times the radius of the box around what the camera sees)
                Float seen = VisibleRadius();
                baseSurfaceRadius = seen > 0 ? initialBandwidthRatio * seen : fallbackRadius;
                baseMediumRadius = baseSurfaceRadius;
            }
            else if (pass == 0 && (radiusPixels > 0 || mediumRadiusPixels > 0))
            {
                // The radii of the first pass from the width of a pixel
                Float footprint = PixelFootprint();
                if (radiusPixels > 0)
                {
                    baseSurfaceRadius = footprint > 0 ? radiusPixels * footprint : fallbackRadius;
                }
                if (mediumRadiusPixels > 0)
                {
                    baseMediumRadius = footprint > 0 ? mediumRadiusPixels * footprint : fallbackRadius;
                }
            }
            // The radii of the pass (SmallUPBP: r i^((alpha - 1) / 2) for the surfaces, r i^((alpha - 1) / 3) for PP3D)
            Float iteration = pass + 1;
            surfaceRadius = std.max(baseSurfaceRadius * std.pow(iteration, (radiusAlpha - 1) / 2), (Float)1e-7);
            mediumRadius = std.max(baseMediumRadius * std.pow(iteration, (radiusAlpha - 1) / 3), (Float)1e-7);
            // (a scene with a shadow catcher has the strategies of one light vertex or none: no merging)
            bool merge = merging && !Material.anyCatcherInScene;
            // (a camera subpath merges with the light subpaths of its set: the count of them)
            lightSubpathsPerSet = (Float)count / wavelengthSets;
            mergeActive = merge;
            if (pass == 0 && vcmPlus && merge)
            {
                // ("vcmplus") Every pixel starts with the first radius
                VcmPixelRadius[] radii = new VcmPixelRadius[pixelBounds.Area()];
                for (int i = 0; i < radii.Length; ++i)
                {
                    radii[i].Initialize(baseSurfaceRadius, baseMediumRadius);
                }
                pixelRadii = radii;
            }
            else if (pixelRadii != null)
            {
                for (int i = 0; i < pixelRadii.Length; ++i)
                {
                    pixelRadii[i].StartPass();
                }
                if (Environment.GetEnvironmentVariable("MAGI_VCM_RADII") != null && (pass & (pass - 1)) == 0)
                {
                    // (a check: the radii of the pixels as shares of the first radius, at the passes that are powers of two)
                    Float[] shares = new Float[pixelRadii.Length];
                    int shrunk = 0;
                    for (int i = 0; i < pixelRadii.Length; ++i)
                    {
                        shares[i] = pixelRadii[i].surfaceRadius / baseSurfaceRadius;
                        if (shares[i] < 1)
                        {
                            ++shrunk;
                        }
                    }
                    Array.Sort(shares);
                    Console.Error.WriteLine($"[vcmplus] pass {pass}: radius {baseSurfaceRadius}, shrunk {100.0 * shrunk / shares.Length:F1}% of the pixels, share of the first radius min {shares[0]:F4} 10% {shares[shares.Length / 10]:F4} median {shares[shares.Length / 2]:F4}");
                }
            }
            passIteration = pass + 1;
            // The wavelengths and the time of the pass: the golden ratio sequence, so that the passes spread over the spectrum
            double goldenWavelength = 0.5 + pass * 0.6180339887498949 / wavelengthSets;
            passWavelength = Options.disableWavelengthJitter ? 0.5f : (Float)(goldenWavelength - std.floor(goldenWavelength));
            double goldenTime = 0.5 + pass * 0.7548776662466927;
            passTime = Options.disablePixelJitter ? 0.5f : (Float)(goldenTime - std.floor(goldenTime));
            if (!merge)
            {
                passPhotons = null;
                surfaceGrid = null;
                mediumGrid = null;
                return;
            }

            Float time = camera.SampleTime(passTime);
            bool events = film.GetAovBuffer() != null;
            int chunkSize = 256;
            int chunks = (count + chunkSize - 1) / chunkSize;
            List<VcmPhoton>[] perChunk = new List<VcmPhoton>[chunks];
            List<VcmPathVertex>[] perChunkVertices = new List<VcmPathVertex>[chunks];
            LightEmissionRecord[] emission = lightGuiding != null ? new LightEmissionRecord[count] : null;
            ParallelFor(0, chunks, (int chunk) =>
            {
                IndependentSampler sampler = new IndependentSampler(1, 0x5A17);
                Vertex[] scratch = new Vertex[maxDepth + 1];
                // (the terms of the kept vertices are without eta: BDPT.KeepLightSubpath)
                Integrator.mergeEtaSurface = 1;
                Integrator.mergeEtaMedium = 1;
                List<VcmPhoton> photons = new List<VcmPhoton>();
                List<VcmPathVertex> vertices = new List<VcmPathVertex>();
                for (int i = chunk * chunkSize; i < std.min(count, (chunk + 1) * chunkSize); ++i)
                {
                    sampler.StartPixelSample(new Point2i(i % 65536, i / 65536), pass);
                    int set = i % wavelengthSets;
                    SampledWavelengths lambda = film.SampleWavelengths(SetWavelengthSample(set));
                    Array.Clear(scratch, 0, scratch.Length);
                    GpisRealizations.Begin(sampler, false);
                    if (walkGuiding != null)
                    {
                        // (the vertices of the light subpath carry the guiding distributions for the densities of the camera subpaths, which
                        // are kept as numbers: BDPT.KeepLightSubpath)
                        walkGuiding.Begin();
                    }
                    int nLight;
                    try
                    {
                        nLight = BDPT.GenerateLightSubpath(this, ref lambda, sampler, camera, maxDepth + 1, time, lightSampler, scratch, regularize, sensor != null);
                    }
                    finally
                    {
                        GpisRealizations.End();
                    }
                    int photonsBefore = photons.Count;
                    BDPT.KeepLightSubpath(this, scratch, nLight, set, lambda.SecondaryTerminated(), events, photons, vertices);
                    if (lightGuiding != null)
                    {
                        emission[i] = LightEmissionGuide.last;
                        Span<VcmPhoton> kept = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(photons);
                        for (int k = photonsBefore; k < kept.Length; ++k)
                        {
                            kept[k].lightPath = i;
                        }
                    }
                }
                perChunk[chunk] = photons;
                perChunkVertices[chunk] = vertices;
            });
            int total = 0, totalVertices = 0;
            for (int chunk = 0; chunk < chunks; ++chunk)
            {
                total += perChunk[chunk].Count;
                totalVertices += perChunkVertices[chunk].Count;
            }
            VcmPhoton[] all = new VcmPhoton[total];
            VcmPathVertex[] allVertices = new VcmPathVertex[totalVertices];
            int at = 0, atVertices = 0;
            for (int chunk = 0; chunk < chunks; ++chunk)
            {
                perChunk[chunk].CopyTo(all, at);
                perChunkVertices[chunk].CopyTo(allVertices, atVertices);
                // (the kept vertices of the chunk point into the densities of the chunk)
                for (int i = at; i < at + perChunk[chunk].Count; ++i)
                {
                    all[i].pathStart += atVertices;
                }
                at += perChunk[chunk].Count;
                atVertices += perChunkVertices[chunk].Count;
            }
            passPathVertices = allVertices;
            passEmission = emission;
            passUses = lightGuiding != null ? new int[count] : null;
            // (the exact number of light subpaths of each set, for the estimate)
            setCounts = new int[wavelengthSets];
            for (int set = 0; set < wavelengthSets; ++set)
            {
                setCounts[set] = count / wavelengthSets + (set < count % wavelengthSets ? 1 : 0);
            }
            passPhotons = all;
            // (with "vcmplus" the radius of a pixel is at most the first radius)
            surfaceGrid = new VcmHashGrid(all, false, vcmPlus ? baseSurfaceRadius : surfaceRadius);
            mediumGrid = new VcmHashGrid(all, true, vcmPlus ? baseMediumRadius : mediumRadius);
            if (pass == 0)
            {
                LOG_VERBOSE("vcm: %d light subpaths a pass in %d sets of wavelengths, radius %f (surfaces) and %f (media), %d and %d vertices in the grids of the first pass",
                            count, wavelengthSets, surfaceRadius, mediumRadius, surfaceGrid.Count, mediumGrid.Count);
            }
        }

        public override SampledSpectrum Li(RayDifferential ray, ref SampledWavelengths lambda, Sampler sampler, VisibleSurface visibleSurface)
        {
            // (not in pbrt-v4, shadowcatcher.cs) With a shadow catcher in the scene, the strategies of one light vertex or none
            unidirectionalStrategies |= Material.anyCatcherInScene;
            // (the eta of the mergings of the paths of this pixel, for the weights that the subpaths carry)
            SetPixelEta(CurrentPixel);
            // Trace the camera and light subpaths (index 0 of the arrays is the first vertex)
            Vertex[] cameraVertices = new Vertex[maxDepth + 2];
            for (int i = 0; i < cameraVertices.Length; ++i)
            {
                cameraVertices[i] = new Vertex();
            }
            // (pathguiding.cs) The guiding distributions of the vertices of this sample, and its segments for the field
            GuidedPath guidedPath = walkGuiding != null ? walkGuiding.Begin() : null;
            Float[] guideGathered = walkGuiding != null ? new Float[maxDepth + 3] : null;
            BDPTVolumeSink volumeSink = new BDPTVolumeSink(maxDepth);
            int nCamera = BDPT.GenerateCameraSubpath(this, ray, ref lambda, sampler, maxDepth + 2, camera, cameraVertices, regularize, sensor != null, volumeSink, 0);
            AovSample aov = visibleSurface?.aov;
            if (aov != null && nCamera > 1 && cameraVertices[1].type == VertexType.Surface && cameraVertices[1].bsdf != null)
            {
                AovCapture.Surface(visibleSurface, cameraVertices[1].si, cameraVertices[1].bsdf, lambda, Distance(cameraVertices[0].p(), cameraVertices[1].p()));
            }
            // (not in pbrt-v4, shadowcatcher.cs) A shadow catcher at the first vertex of the camera path
            if (nCamera > 1 && cameraVertices[1].type == VertexType.Surface && cameraVertices[1].bsdf != null && cameraVertices[1].si.material != null &&
                (cameraVertices[1].si.material.surfaceHoldout || (cameraVertices[1].si.material.shadowCatcher && ShadowCatcher.LightSeen(this, cameraVertices[1], lightSampler, lambda, sampler))))
            {
                if (aov != null)
                {
                    aov.AddHoldout(1);
                    aov.SetStokes(new SampledSpectrum(0f), new SampledSpectrum(0f), new SampledSpectrum(0f), new SampledSpectrum(0f));
                }
                return new SampledSpectrum(0f);
            }
            Vertex[] lightVertices = new Vertex[maxDepth + 1];
            for (int i = 0; i < lightVertices.Length; ++i)
            {
                lightVertices[i] = new Vertex();
            }
            int nLight = BDPT.GenerateLightSubpath(this, ref lambda, sampler, camera, unidirectionalStrategies ? 1 : maxDepth + 1, cameraVertices[0].time(), lightSampler,
                                                   lightVertices, regularize, sensor != null);
            LightEmissionRecord lightRecord = lightGuiding != null ? LightEmissionGuide.last : default;
            int lightUses = 0;

            SampledSpectrum L = new SampledSpectrum(0.0f);
            // Execute all the connection strategies
            for (int t = 1; t <= nCamera; ++t)
            {
                for (int s = 0; s <= nLight; ++s)
                {
                    int depth = t + s - 2;
                    if ((s == 1 && t == 1) || depth < 0 || depth > maxDepth || depth < minPathDepth)
                    {
                        continue;
                    }
                    if (!StrategyAllowed(s, t))
                    {
                        continue;
                    }
                    if (s == 1 && t == 2 && Material.anyCatcherInScene && ShadowCatcher.DirectOff(cameraVertices, t))
                    {
                        continue;
                    }
                    // (the footprint heuristic: no connection of two or more light vertices where the footprint is small; the weights of the other
                    // strategies of the path leave it out, see BDPT.MISSum)
                    if (footprint && s >= 2 && t >= 2 && cameraVertices[t - 1].footprintOff)
                    {
                        continue;
                    }
                    pstd.optional<Point2f> pFilmNew = default;
                    Float misWeight = 0.0f;
                    AovSample strategyAov = t == 1 && camera.GetFilm().GetAovBuffer() != null ? camera.GetFilm().GetAovBuffer().CreateSample() : aov;
                    SampledSpectrum Lpath = BDPT.ConnectBDPT(this, ref lambda, lightVertices, cameraVertices, s, t, lightSampler, camera, sampler,
                                                            &pFilmNew, &misWeight, sensor, -ray.d, strategyAov);
                    if (MergedShareOnly)
                    {
                        continue;
                    }
                    if (s >= 2 && (bool)Lpath)
                    {
                        // (photonguiding.cs: the light subpath was of use)
                        ++lightUses;
                    }
                    if (t != 1)
                    {
                        L += Lpath;
                        LightLayers.AddSampled(Lpath);
                        if (guideGathered != null)
                        {
                            guideGathered[t - 1] += Lpath.Average();
                        }
                    }
                    else if ((bool)Lpath)
                    {
                        CHECK(pFilmNew.has_value());
                        AddCameraSplat(camera, pFilmNew.value(), Lpath, lambda, sampler, LightLayers.SampledLayer());
                        if (strategyAov != null)
                        {
                            camera.GetFilm().GetAovBuffer().AddSplat(pFilmNew.value(), strategyAov, camera.GetFilm(), lambda);
                        }
                    }
                }
            }

            // Vertex merging: each vertex of the camera subpath with the kept vertices of the pass within the radius
            if (mergeActive)
            {
                L += Merge(cameraVertices, nCamera, lambda, -ray.d, aov, guideGathered);
            }
            if (guidedPath != null)
            {
                walkGuiding.RecordCameraSubpath(guidedPath, cameraVertices, nCamera, guideGathered);
            }
            if (lightGuiding != null)
            {
                lightGuiding.Record(lightRecord, lightUses);
            }
            if (walkGuiding != null && walkGuiding.UsesPixelSamples())
            {
                // ("guidingrr", "guidingvspcamera") the sample of the pixel for the image-space guiding buffer, with the first point of the path
                bool firstInMedium = nCamera > 1 && cameraVertices[1].type == VertexType.Medium;
                Float firstAlbedo = firstInMedium ? 1 : 0;
                Vector3f firstNormal = Normalize(ray.d);
                if (nCamera > 1 && cameraVertices[1].type == VertexType.Surface)
                {
                    firstAlbedo = PathGuiding.PixelAlbedo(cameraVertices[1].bsdf, -ray.d);
                    Normal3f firstNs = cameraVertices[1].ns();
                    firstNormal = new Vector3f(firstNs.x, firstNs.y, firstNs.z);
                }
                walkGuiding.PixelSample(L.Average(), firstInMedium, firstAlbedo, firstNormal);
            }

            // (what the volumes gathered by themselves is a path of its own: the camera, the medium, the light)
            if (aov != null && (bool)volumeSink.L)
            {
                aov.AddPath(volumeSink.L, "C__SVDL__");
                if (sensor != null)
                {
                    StokesVector equiangularStokes = PolarisedPathIntegrator.SensorStokes(camera, new Ray(ray), lambda[0], volumeSink.Lp, -ray.d, sensor.cameraUp);
                    aov.AddStokes(equiangularStokes.s0, equiangularStokes.s1, equiangularStokes.s2, equiangularStokes.s3);
                }
                else
                {
                    aov.AddStokes(volumeSink.L, new SampledSpectrum(0.0f), new SampledSpectrum(0.0f), new SampledSpectrum(0.0f));
                }
            }
            // (the polarised light that the volumes gathered, as the sensor measures it)
            L += sensor != null
                ? PolarisedPathIntegrator.MeasureCameraRay(camera, new Ray(ray), lambda[0], volumeSink.Lp, sensor.analyser, sensor.analyserAngle,
                                                           sensor.measurement, -ray.d, sensor.cameraUp)
                : volumeSink.L;
            volumeSink.GiveToSample(new SampledSpectrum(1f));
            return L;
        }

        // The mergings of a camera subpath
        // (guideGathered: the light of the mergings at each camera vertex, for the samples of the guiding field)
        SampledSpectrum Merge(Vertex[] cameraVertices, int nCamera, SampledWavelengths lambda, Vector3f cameraDirection, AovSample aov, Float[] guideGathered)
        {
            SampledSpectrum L = new SampledSpectrum(0.0f);
            VcmPhoton[] photons = passPhotons;
            if (photons == null)
            {
                return L;
            }
            int set = SampleSet();
            if (setCounts[set] <= 0)
            {
                return L;
            }
            List<int> found = mergeFound;
            if (found == null)
            {
                found = new List<int>();
                mergeFound = found;
            }
            Point2i pixel = CurrentPixel;
            Float mediumRadiusHere;
            Float surfaceRadiusHere;
            PixelRadii(pixel, &surfaceRadiusHere, &mediumRadiusHere);
            // ("vcmplus") The statistics of the pixel: a pixel is rendered by one thread at a time
            VcmPixelRadius[] radii = pixelRadii;
            int pixelIndex = -1;
            if (radii != null)
            {
                Bounds2i pixelBounds = camera.GetFilm().PixelBounds();
                if (pixel.x >= pixelBounds.pMin.x && pixel.x < pixelBounds.pMax.x && pixel.y >= pixelBounds.pMin.y && pixel.y < pixelBounds.pMax.y)
                {
                    pixelIndex = (pixel.y - pixelBounds.pMin.y) * (pixelBounds.pMax.x - pixelBounds.pMin.x) + (pixel.x - pixelBounds.pMin.x);
                }
            }
            SampledSpectrum lambdaPdf = lambda.PDF();
            for (int t = 2; t <= nCamera; ++t)
            {
                Vertex z = cameraVertices[t - 1];
                if (z.gathering || (footprint && z.footprintOff))
                {
                    // (a path with a point of a volume that gathers light by itself is the path tracer's from there on; and the footprint heuristic,
                    // once it is off at a vertex, is off at the later ones)
                    break;
                }
                if (!BDPT.Mergeable(z))
                {
                    continue;
                }
                bool medium = z.type == VertexType.Medium;
                VcmHashGrid grid = medium ? mediumGrid : surfaceGrid;
                Float radius = medium ? mediumRadiusHere : surfaceRadiusHere;
                Float measure = medium ? (4.0f / 3.0f) * Pi * radius * radius * radius : Pi * radius * radius;
                if (grid == null)
                {
                    continue;
                }
                Float kernel = 1 / (measure * setCounts[set]);
                found.Clear();
                grid.Query(z.p(), radius, found);
                Frame sectorFrame = default;
                if (pixelIndex >= 0 && found.Count > 0)
                {
                    sectorFrame = medium ? Frame.FromZ(z.mi.wo) : Frame.FromZ(z.si.shading.n);
                }
                for (int i = 0; i < found.Count; ++i)
                {
                    ref VcmPhoton photon = ref photons[found[i]];
                    if (photon.set != set)
                    {
                        continue;
                    }
                    // (the path has s + t - 1 vertices: the two that are merged are one)
                    int depth = photon.s + t - 3;
                    if (depth > maxDepth || depth < minPathDepth)
                    {
                        continue;
                    }
                    SampledSpectrum Lmerge = BDPT.MergeVertices(this, lambda, ref photon, passPathVertices, cameraVertices, t, camera, kernel, pixelIndex >= 0, sensor,
                                                                cameraDirection, aov);
                    if ((bool)Lmerge)
                    {
                        L += Lmerge;
                        LightLayers.AddSampled(Lmerge);
                        if (passUses != null)
                        {
                            // (photonguiding.cs: the light subpath of the vertex was of use)
                            System.Threading.Interlocked.Increment(ref passUses[photon.lightPath]);
                        }
                        if (guideGathered != null)
                        {
                            guideGathered[t - 1] += Lmerge.Average();
                        }
                        if (pixelIndex >= 0)
                        {
                            // ("vcmplus") The weighed contribution of the light vertex, as a luminance, in its sector of the disc
                            double luminance = SafeDiv(Lmerge, lambdaPdf).Average() / kernel;
                            if (luminance > 0 && luminance < 1e15)
                            {
                                int sector = VcmPlus.Sector(sectorFrame, z.p(), photon.p);
                                if (medium)
                                {
                                    radii[pixelIndex].medium.Put(sector, luminance);
                                }
                                else
                                {
                                    radii[pixelIndex].surface.Put(sector, luminance);
                                }
                            }
                        }
                    }
                }
            }
            if (pixelIndex >= 0)
            {
                // ("vcmplus") The test of the pixel, and its radius for its next sample
                radii[pixelIndex].Update(setCounts[set], vcmPlusK, baseSurfaceRadius, baseMediumRadius, radiusAlpha, passIteration);
            }
            return L;
        }

        // A sample without a camera ray still has its light subpath and its connections to the camera
        protected override void NoCameraRay(CameraSample cameraSample, ref SampledWavelengths lambda, Sampler sampler)
        {
            Vertex[] cameraVertices = new Vertex[maxDepth + 2];
            for (int i = 0; i < cameraVertices.Length; ++i)
            {
                cameraVertices[i] = new Vertex();
            }
            Vertex[] lightVertices = new Vertex[maxDepth + 1];
            for (int i = 0; i < lightVertices.Length; ++i)
            {
                lightVertices[i] = new Vertex();
            }
            SetPixelEta(CurrentPixel);
            if (walkGuiding != null)
            {
                walkGuiding.Begin();
            }
            int nLight = BDPT.GenerateLightSubpath(this, ref lambda, sampler, camera, maxDepth + 1, camera.SampleTime(cameraSample.time), lightSampler, lightVertices,
                                                   regularize, sensor != null);
            for (int s = 0; s <= nLight; ++s)
            {
                int depth = s - 1;
                if (s == 1 || depth < 0 || depth > maxDepth || depth < minPathDepth)
                {
                    continue;
                }
                pstd.optional<Point2f> pFilmNew = default;
                Float misWeight = 0.0f;
                AovSample splatAov = camera.GetFilm().GetAovBuffer() != null ? camera.GetFilm().GetAovBuffer().CreateSample() : null;
                SampledSpectrum Lpath = BDPT.ConnectBDPT(this, ref lambda, lightVertices, cameraVertices, s, 1, lightSampler, camera, sampler, &pFilmNew,
                                                        &misWeight, sensor, default, splatAov);
                if ((bool)Lpath)
                {
                    CHECK(pFilmNew.has_value());
                    AddCameraSplat(camera, pFilmNew.value(), Lpath, lambda, sampler);
                    if (splatAov != null)
                    {
                        camera.GetFilm().GetAovBuffer().AddSplat(pFilmNew.value(), splatAov, camera.GetFilm(), lambda);
                    }
                }
            }
        }

        public override string ToString()
        {
            return StringPrintf("[ VCMIntegrator maxDepth: %d minPathLength: %d radius: %f mediumRadius: %f radiusAlpha: %f wavelengthSets: %d merging: %s ]", maxDepth,
                                minPathDepth, baseSurfaceRadius, baseMediumRadius, radiusAlpha, wavelengthSets, merging);
        }

        public static VCMIntegrator Create(ParameterDictionary parameters, Camera camera, Sampler sampler, Primitive aggregate, List<Light> lights, FileLoc loc)
        {
            if (!(camera is PerspectiveCamera) && !(camera is RealisticCamera))
            {
                ErrorExit("Only the \"perspective\" and \"realistic\" cameras are currently supported with the \"vcm\" integrator.");
            }
            foreach (string unsupported in new string[] { "sms", "mnee", "specularnee", "omvnee", "nnee", "snee", "proxytracing", "bernstein" })
            {
                if (parameters.GetOneBool(unsupported, false))
                {
                    ErrorExit(loc, StringPrintf("\"vcm\" has no \"%s\" (it is an option of \"integralbdpt\"; the merging of \"vcm\" is its strategy for those paths).", unsupported));
                }
            }
            PolarisedPathIntegrator.Sensor sensor = null;
            PolarisedPathIntegrator.ParseSensor(parameters, loc, out bool analyser, out Float analyserAngle, out PolarisedPathIntegrator.Measurement measurement);
            if (parameters.GetOneBool("polarised", false))
            {
                sensor = new PolarisedPathIntegrator.Sensor();
                sensor.analyser = analyser;
                sensor.analyserAngle = analyserAngle;
                sensor.measurement = measurement;
            }
            VCMIntegrator integrator = new VCMIntegrator(parameters.GetOneInt("maxdepth", 5), camera, sampler, aggregate, lights, sensor);
            integrator.ParseOptions(parameters, camera, aggregate, loc);
            integrator.UseBidirectionalPdfs();
            integrator.russianRoulette = parameters.GetOneBool("russianroulette", false);
            integrator.minPathDepth = std.max(0, parameters.GetOneInt("minpathlength", 0));
            // "bool footprint": the heuristic of Yazici, Grittmann and Slusallek (EGSR 2025) that skips the connections of two or more light vertices and
            // the mergings at the camera vertices from the first one whose scattering has a small footprint on, with its scale S_r ("float
            // footprintscale", 2 in the paper). The weights of the other strategies leave the skipped ones out, so the connections stay unbiased.
            if (parameters.GetOneBool("footprint", false))
            {
                integrator.footprint = true;
                integrator.footprintScale = std.max((Float)1e-3, parameters.GetOneFloat("footprintscale", 2));
            }
            // "bool merging": false leaves the connections alone (the image of "integralbdpt")
            integrator.merging = parameters.GetOneBool("merging", true);
            // The radius of the first pass on the surfaces: "float radius" in the units of the scene, or "float radiusfactor" times the radius of the
            // sphere around the scene (SmallVCM's and SuperLuxCore's 0.003), or "float radiuspixels" (4) times the width of a pixel at the surfaces
            // that the camera sees. The same for the media with "mediumradius", "mediumradiusfactor" and "mediumradiuspixels"; without any of the
            // three the media have the radius of the surfaces.
            Bounds3f sceneBounds = aggregate.Bounds();
            Point3f sceneCenter;
            Float sceneRadius;
            sceneBounds.BoundingSphere(&sceneCenter, &sceneRadius);
            integrator.fallbackRadius = 0.003f * sceneRadius;
            Float radius = parameters.GetOneFloat("radius", 0);
            Float radiusFactor = parameters.GetOneFloat("radiusfactor", 0);
            // "bool vcmplus": the radius of each pixel by a hypothesis test (cpu/vcmplus.cs: VCM+ of Lin, Hu, Jia and Li 2024), with "float
            // vcmplusk" (0.7), what the radius of a pixel is multiplied by when the test rejects. Without a radius given, the first radius is "float
            // initialbandwidthratio" (0.003) times the radius of the box around what the camera sees, as in the authors' code.
            integrator.vcmPlus = parameters.GetOneBool("vcmplus", false);
            integrator.vcmPlusK = parameters.GetOneFloat("vcmplusk", 0.7f);
            if (!(integrator.vcmPlusK > 0) || !(integrator.vcmPlusK < 1))
            {
                ErrorExit(loc, "\"vcm\": \"vcmplusk\" is between 0 and 1.");
            }
            Float radiusPixels = parameters.GetOneFloat("radiuspixels", -1);
            bool radiusGiven = radiusPixels > 0 || parameters.GetOneFloat("radius", 0) > 0 || parameters.GetOneFloat("radiusfactor", 0) > 0;
            if (integrator.vcmPlus && !radiusGiven)
            {
                integrator.initialBandwidthRatio = parameters.GetOneFloat("initialbandwidthratio", 0.003f);
            }
            if (radiusPixels < 0)
            {
                radiusPixels = 4;
            }
            if (radius > 0)
            {
                integrator.baseSurfaceRadius = radius;
            }
            else if (radiusFactor > 0)
            {
                integrator.baseSurfaceRadius = radiusFactor * sceneRadius;
            }
            else if (radiusPixels > 0)
            {
                integrator.radiusPixels = radiusPixels;
            }
            else
            {
                ErrorExit(loc, "\"vcm\": \"radius\", \"radiusfactor\" or \"radiuspixels\" has to be positive.");
            }
            Float mediumRadius = parameters.GetOneFloat("mediumradius", 0);
            Float mediumRadiusFactor = parameters.GetOneFloat("mediumradiusfactor", 0);
            Float mediumRadiusPixels = parameters.GetOneFloat("mediumradiuspixels", 0);
            if (mediumRadius > 0)
            {
                integrator.baseMediumRadius = mediumRadius;
            }
            else if (mediumRadiusFactor > 0)
            {
                integrator.baseMediumRadius = mediumRadiusFactor * sceneRadius;
            }
            else if (mediumRadiusPixels > 0)
            {
                integrator.mediumRadiusPixels = mediumRadiusPixels;
            }
            else if (integrator.radiusPixels > 0)
            {
                integrator.mediumRadiusPixels = integrator.radiusPixels;
            }
            else
            {
                integrator.baseMediumRadius = integrator.baseSurfaceRadius;
            }
            // "float radiusalpha": how the radius shrinks with the passes (0.75 in SmallVCM and SmallUPBP; 1: it does not, and the bias stays)
            integrator.radiusAlpha = parameters.GetOneFloat("radiusalpha", 0.75f);
            if (!(integrator.radiusAlpha > 0) || integrator.radiusAlpha > 1)
            {
                ErrorExit(loc, "\"vcm\": \"radiusalpha\" is above 0 and at most 1.");
            }
            // "integer lightpaths": the number of light subpaths that a pass keeps the vertices of (0: one for each pixel)
            integrator.lightPathCount = std.max(0, parameters.GetOneInt("lightpaths", 0));
            // "integer wavelengthsets": the number of sets of wavelengths of a pass
            integrator.wavelengthSets = std.max(1, parameters.GetOneInt("wavelengthsets", 8));
            // (not in pbrt-v4, pathguiding.cs) "guiding": the directions of the camera subpaths are drawn with the guiding field of Open PGL
            integrator.lightGuiding = LightEmissionGuide.Create(parameters, aggregate, loc);
            integrator.walkGuiding = PathGuiding.Create(parameters, aggregate, loc, false);
            if (integrator.walkGuiding != null)
            {
                integrator.walkGuiding.Attach(camera);
            }
            if (integrator.walkGuiding != null && (integrator.regularize || Opsr.Active))
            {
                ErrorExit(loc, "vcm: \"guiding\" does not go with \"regularize\" or \"opsr\" (they change the scattering function of a vertex with the path that reached it).");
            }
            return integrator;
        }

        // The environment variable MAGI_VCM_MERGED_SHARE leaves the weighed mergings alone in the image (no connection, no splat): the share of the
        // light that the merging carries, for the checks of the integrator
        static readonly bool MergedShareOnly = System.Environment.GetEnvironmentVariable("MAGI_VCM_MERGED_SHARE") != null;

        // VCMIntegrator Private Members
        PolarisedPathIntegrator.Sensor sensor;
        bool merging = true;
        Float baseSurfaceRadius, baseMediumRadius, radiusPixels, mediumRadiusPixels, fallbackRadius, radiusAlpha = 0.75f;
        int lightPathCount, wavelengthSets = 8;
        // (of the pass)
        Float surfaceRadius, mediumRadius, passWavelength = 0.5f, passTime = 0.5f;
        // ("vcmplus")
        bool vcmPlus;
        Float vcmPlusK = 0.7f, initialBandwidthRatio;
        VcmPixelRadius[] pixelRadii;
        // (of the pass)
        bool mergeActive;
        Float lightSubpathsPerSet;
        int passIteration = 1;
        VcmPhoton[] passPhotons;
        VcmPathVertex[] passPathVertices;
        int[] setCounts;
        VcmHashGrid surfaceGrid, mediumGrid;
        [ThreadStatic] static List<int> mergeFound;
    }
}
