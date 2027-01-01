// The dense initialisation of the radiance field reconstruction of Section 8 (the "improved initialization method of EDGS", Kotovenko, Grebenkova, Ommer 2025):
// pixels of each training view are matched to the views next to it, triangulated, and each match is a Gaussian that has the colour of its pixel, a scale proportional
// to its distance from the camera, and is uniformly transparent. EDGS matches with the network RoMa; here the match is the best patch correlation along the epipolar line
// (a search over depth), with the same filters: a confidence threshold on the match (tau_corr) and a reprojection error threshold in normalised device
// coordinates (tau_proj = 0.01). The spherical harmonics of EDGS are not used, as Section 8 omits the view dependence.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace pbrt
{
    public sealed class UgpDenseInitSettings
    {
        // the correspondences sampled for every view (EDGS: 20000)
        public int correspondencesPerView = 4000;
        public int neighbours = 2;
        public int patchRadius = 3;
        // the radius of the box filter that the matched image has (0: none)
        public int matchingBlur = 1;
        public int depthSteps = 256;
        // the range of the depth along the ray (0: from the cameras)
        public double nearDepth = 0, farDepth = 0;
        // the normalised cross correlation of the patches that is a confident match, and how much better than the second best it must be
        public double minimumCorrelation = 0.9, minimumMargin = 0.01;
        // the greatest reprojection error in normalised device coordinates (the image is [-1, 1] wide)
        public double reprojectionError = 0.01;
        // the matches of the neighbours of a view must give the same point: their distance, as a fraction of the distance of the point from the camera
        public double agreement = 0.02;
        // the standard deviation of a Gaussian as a multiple of the footprint of a pixel at its distance
        public double scaleOfFootprint = 0.5;
        // the opacity (the stop probability of a ray through the centre) of a Gaussian at the start: all primitives start transparent
        public double initialOpacity = 0.1;
        public ulong seed = 1;
    }

    public static class UgpDenseInitialization
    {
        private static float[] Gray(UgpView view, int blur)
        {
            int n = view.camera.width * view.camera.height;
            float[] gray = new float[n];
            for (int i = 0; i < n; ++i)
            {
                gray[i] = (view.image[3 * i] + view.image[3 * i + 1] + view.image[3 * i + 2]) / 3.0f;
            }
            if (blur <= 0)
            {
                return gray;
            }
            // a box filter against the noise of rendered views (the patches are matched on the filtered image)
            int w = view.camera.width, h = view.camera.height;
            float[] filtered = new float[n];
            for (int y = 0; y < h; ++y)
            {
                for (int x = 0; x < w; ++x)
                {
                    double sum = 0.0;
                    int count = 0;
                    for (int dy = -blur; dy <= blur; ++dy)
                    {
                        for (int dx = -blur; dx <= blur; ++dx)
                        {
                            int xx = x + dx, yy = y + dy;
                            if (xx >= 0 && xx < w && yy >= 0 && yy < h)
                            {
                                sum += gray[yy * w + xx];
                                ++count;
                            }
                        }
                    }
                    filtered[y * w + x] = (float)(sum / count);
                }
            }
            return filtered;
        }

        private static double Sample(float[] image, int width, int height, double x, double y)
        {
            double fx = x - 0.5, fy = y - 0.5;
            int ix = (int)std.floor(fx), iy = (int)std.floor(fy);
            double ax = fx - ix, ay = fy - iy;
            double v00 = image[std.min(std.max(iy, 0), height - 1) * width + std.min(std.max(ix, 0), width - 1)];
            double v10 = image[std.min(std.max(iy, 0), height - 1) * width + std.min(std.max(ix + 1, 0), width - 1)];
            double v01 = image[std.min(std.max(iy + 1, 0), height - 1) * width + std.min(std.max(ix, 0), width - 1)];
            double v11 = image[std.min(std.max(iy + 1, 0), height - 1) * width + std.min(std.max(ix + 1, 0), width - 1)];
            return (v00 * (1 - ax) + v10 * ax) * (1 - ay) + (v01 * (1 - ax) + v11 * ax) * ay;
        }

        // The point nearest to both rays (the midpoint of their common perpendicular), the usual triangulation of two views
        private static bool Triangulate(UgpRay a, UgpRay b, out Vector3<double> point)
        {
            point = new Vector3<double>(0, 0, 0);
            Vector3<double> w = a.origin - b.origin;
            double dd = Dot(a.direction, b.direction);
            double d = Dot(a.direction, w), e = Dot(b.direction, w);
            double denominator = 1.0 - dd * dd;
            if (denominator < 1e-9)
            {
                return false;
            }
            double s = (dd * e - d) / denominator, t = (e - dd * d) / denominator;
            if (s <= 0.0 || t <= 0.0)
            {
                return false;
            }
            point = (a.origin + a.direction * s + b.origin + b.direction * t) * 0.5;
            return true;
        }

        // The Gaussians of the initialisation: an asset with the radiance (the colour of the pixel) as the emission of each
        public static UgpAsset Create(IList<UgpView> views, UgpDenseInitSettings settings)
        {
            int count = views.Count;
            float[][] grays = new float[count][];
            for (int i = 0; i < count; ++i)
            {
                grays[i] = Gray(views[i], settings.matchingBlur);
            }
            // the depth range: around the distance of the cameras from where their axes meet
            double near = settings.nearDepth, far = settings.farDepth;
            if (near <= 0.0 || far <= 0.0)
            {
                Vector3<double> centre = new Vector3<double>(0, 0, 0);
                double meanDistance = 0.0;
                // the point nearest to all the optical axes (least squares)
                double[,] a = new double[3, 3];
                double[] rhs = new double[3];
                foreach (UgpView view in views)
                {
                    Vector3<double> axis = Normalize(view.camera.rotation * new Vector3<double>(0, 0, -1));
                    for (int r = 0; r < 3; ++r)
                    {
                        for (int c = 0; c < 3; ++c)
                        {
                            double projector = (r == c ? 1.0 : 0.0) - axis[r] * axis[c];
                            a[r, c] += projector;
                            rhs[r] += projector * view.camera.position[c];
                        }
                    }
                }
                UgpMatrix matrix = UgpMatrix.FromRows(new Vector3<double>(a[0, 0], a[0, 1], a[0, 2]), new Vector3<double>(a[1, 0], a[1, 1], a[1, 2]), new Vector3<double>(a[2, 0], a[2, 1], a[2, 2]));
                Vector3<double> solution = Solve(matrix, new Vector3<double>(rhs[0], rhs[1], rhs[2]));
                centre = solution;
                foreach (UgpView view in views)
                {
                    meanDistance += Length(view.camera.position - centre);
                }
                meanDistance /= count;
                near = 0.3 * meanDistance;
                far = 1.7 * meanDistance;
            }
            UgpAsset asset = new UgpAsset();
            // (what a view finds is kept in the place of the view and gathered in the order of the views, so that the asset is the
            // same whichever thread ends first)
            List<UgpGaussian>[] gaussiansOfView = new List<UgpGaussian>[count];
            List<Vector3<double>>[] coloursOfView = new List<Vector3<double>>[count];
            Parallel.For(0, count, reference =>
            {
                UgpView view = views[reference];
                UgpCamera camera = view.camera;
                // the views next to it, by the distance of the cameras
                List<KeyValuePair<double, int>> distances = new List<KeyValuePair<double, int>>();
                for (int other = 0; other < count; ++other)
                {
                    if (other != reference)
                    {
                        double d = Length(views[other].camera.position - camera.position) + Length(views[other].camera.rotation * new Vector3<double>(0, 0, -1) - camera.rotation * new Vector3<double>(0, 0, -1));
                        distances.Add(new KeyValuePair<double, int>(d, other));
                    }
                }
                distances.Sort((p, q) => p.Key.CompareTo(q.Key));
                int neighbourCount = std.min(settings.neighbours, distances.Count);
                UgpRandom rng = new UgpRandom(settings.seed, (ulong)(2 * reference + 1));
                int radius = settings.patchRadius;
                int patch = (2 * radius + 1) * (2 * radius + 1);
                double[] referencePatch = new double[patch], candidatePatch = new double[patch];
                List<UgpGaussian> gaussians = new List<UgpGaussian>();
                List<Vector3<double>> colours = new List<Vector3<double>>();
                int accepted = 0;
                for (int sample = 0; sample < settings.correspondencesPerView; ++sample)
                {
                    int px = radius + (int)(rng.Next() * (camera.width - 2 * radius)), py = radius + (int)(rng.Next() * (camera.height - 2 * radius));
                    double mean = 0.0;
                    int e = 0;
                    for (int dy = -radius; dy <= radius; ++dy)
                    {
                        for (int dx = -radius; dx <= radius; ++dx)
                        {
                            referencePatch[e] = grays[reference][(py + dy) * camera.width + px + dx];
                            mean += referencePatch[e++];
                        }
                    }
                    mean /= patch;
                    double variance = 0.0;
                    for (int i = 0; i < patch; ++i)
                    {
                        referencePatch[i] -= mean;
                        variance += referencePatch[i] * referencePatch[i];
                    }
                    if (variance < 1e-4)
                    {
                        // no texture to match
                        continue;
                    }
                    UgpRay ray = camera.Ray(px + 0.5, py + 0.5);
                    Vector3<double> bestPoint = new Vector3<double>(0, 0, 0);
                    double bestScore = -2.0;
                    Vector3<double> sum = new Vector3<double>(0, 0, 0);
                    int agreeing = 0;
                    for (int n = 0; n < neighbourCount; ++n)
                    {
                        UgpView other = views[distances[n].Value];
                        UgpCamera oc = other.camera;
                        double best = -2.0, second = -2.0;
                        int bestStep = -1;
                        double[] scores = new double[settings.depthSteps];
                        for (int step = 0; step < settings.depthSteps; ++step)
                        {
                            double inverse = 1.0 / far + (1.0 / near - 1.0 / far) * (step + 0.5) / settings.depthSteps;
                            double depth = 1.0 / inverse;
                            double ox, oy, od;
                            scores[step] = -2.0;
                            if (!oc.Project(ray.origin + ray.direction * depth, out ox, out oy, out od) || ox < radius + 1 || oy < radius + 1 || ox > oc.width - radius - 1 || oy > oc.height - radius - 1)
                            {
                                continue;
                            }
                            double cmean = 0.0;
                            int c = 0;
                            for (int dy = -radius; dy <= radius; ++dy)
                            {
                                for (int dx = -radius; dx <= radius; ++dx)
                                {
                                    candidatePatch[c] = Sample(grays[distances[n].Value], oc.width, oc.height, ox + dx, oy + dy);
                                    cmean += candidatePatch[c++];
                                }
                            }
                            cmean /= patch;
                            double cvariance = 0.0, covariance = 0.0;
                            for (int i = 0; i < patch; ++i)
                            {
                                candidatePatch[i] -= cmean;
                                cvariance += candidatePatch[i] * candidatePatch[i];
                                covariance += candidatePatch[i] * referencePatch[i];
                            }
                            if (cvariance < 1e-6)
                            {
                                continue;
                            }
                            scores[step] = covariance / std.sqrt(cvariance * variance);
                        }
                        for (int step = 0; step < settings.depthSteps; ++step)
                        {
                            if (scores[step] > best)
                            {
                                best = scores[step];
                                bestStep = step;
                            }
                        }
                        for (int step = 0; step < settings.depthSteps; ++step)
                        {
                            if (std.abs(step - bestStep) > 3 && scores[step] > second)
                            {
                                second = scores[step];
                            }
                        }
                        if (bestStep < 0 || best < settings.minimumCorrelation || best - second < settings.minimumMargin)
                        {
                            continue;
                        }
                        // the correspondence in the other view: the projection of the best depth, refined by the parabola through its neighbours
                        double offset = 0.0;
                        if (bestStep > 0 && bestStep < settings.depthSteps - 1 && scores[bestStep - 1] > -2.0 && scores[bestStep + 1] > -2.0)
                        {
                            double left = scores[bestStep - 1], right = scores[bestStep + 1];
                            double curvature = left - 2.0 * best + right;
                            if (curvature < 0.0)
                            {
                                offset = 0.5 * (left - right) / curvature;
                            }
                        }
                        double refinedInverse = 1.0 / far + (1.0 / near - 1.0 / far) * (bestStep + 0.5 + offset) / settings.depthSteps;
                        double mx, my, md;
                        if (!oc.Project(ray.origin + ray.direction / refinedInverse, out mx, out my, out md))
                        {
                            continue;
                        }
                        // triangulated from the two rays, and the reprojection error in normalised device coordinates in both views
                        Vector3<double> point;
                        if (!Triangulate(ray, oc.Ray(mx, my), out point))
                        {
                            continue;
                        }
                        double rx, ry, rd, qx, qy, qd;
                        if (!camera.Project(point, out rx, out ry, out rd) || !oc.Project(point, out qx, out qy, out qd))
                        {
                            continue;
                        }
                        double errorReference = std.max(std.abs(rx - (px + 0.5)) / (0.5 * camera.width), std.abs(ry - (py + 0.5)) / (0.5 * camera.height));
                        double errorOther = std.max(std.abs(qx - mx) / (0.5 * oc.width), std.abs(qy - my) / (0.5 * oc.height));
                        if (errorReference > settings.reprojectionError || errorOther > settings.reprojectionError)
                        {
                            continue;
                        }
                        // a match of the pixel in this neighbour: it has to agree with those of the others
                        if (agreeing > 0 && Length(point - sum / agreeing) > settings.agreement * Length(point - camera.position))
                        {
                            agreeing = -1;
                            break;
                        }
                        sum += point;
                        ++agreeing;
                    }
                    if (agreeing < neighbourCount)
                    {
                        continue;
                    }
                    bestPoint = sum / agreeing;
                    double distance = Length(bestPoint - camera.position);
                    double sigma = settings.scaleOfFootprint * distance / camera.focalPixels;
                    Vector3<double> scale = new Vector3<double>(sigma, sigma, sigma);
                    double viewScale = 2.0 * Math.PI * sigma * sigma;
                    double magnitude = 2.0 * settings.initialOpacity * viewScale;
                    gaussians.Add(new UgpGaussian(bestPoint, UgpQuaternion.Identity, scale, magnitude, UgpAlpha.Raw));
                    int pixel = (py * camera.width + px) * 3;
                    colours.Add(new Vector3<double>(view.image[pixel], view.image[pixel + 1], view.image[pixel + 2]));
                    ++accepted;
                }
                gaussiansOfView[reference] = gaussians;
                coloursOfView[reference] = colours;
            });
            for (int reference = 0; reference < count; ++reference)
            {
                if (gaussiansOfView[reference] == null)
                {
                    continue;
                }
                for (int i = 0; i < gaussiansOfView[reference].Count; ++i)
                {
                    asset.gaussians.Add(gaussiansOfView[reference][i]);
                    UgpClosure closure = new UgpClosure();
                    closure.emissive = coloursOfView[reference][i];
                    asset.materials.Add(new UgpMaterial(UgpSggx.Default(), closure));
                }
            }
            return asset;
        }

        private static Vector3<double> Solve(UgpMatrix m, Vector3<double> b)
        {
            double determinant = m.Determinant();
            Vector3<double> c0 = m.Column(0), c1 = m.Column(1), c2 = m.Column(2);
            // Cramer's rule
            double x = UgpMatrix.FromColumns(b, c1, c2).Determinant() / determinant;
            double y = UgpMatrix.FromColumns(c0, b, c2).Determinant() / determinant;
            double z = UgpMatrix.FromColumns(c0, c1, b).Determinant() / determinant;
            return new Vector3<double>(x, y, z);
        }
    }
}
