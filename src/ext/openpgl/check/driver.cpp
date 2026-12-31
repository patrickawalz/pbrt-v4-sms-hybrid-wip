// Reference run of the C++ Open PGL for the check of the C# port (Magi, src/ext/openpgl): the same samples, the same queries, values printed.
#include <openpgl/cpp/OpenPGL.h>
#include <cstdint>
#include <cstdio>
#include <cmath>

static uint64_t state = 0x853c49e6748fea9bULL;
static float rnd()
{
    state = state * 6364136223846793005ULL + 1442695040888963407ULL;
    return (float)(state >> 40) * (1.0f / 16777216.0f);
}

static void uniformDirection(float &x, float &y, float &z)
{
    while (true)
    {
        x = 2.0f * rnd() - 1.0f;
        y = 2.0f * rnd() - 1.0f;
        z = 2.0f * rnd() - 1.0f;
        float l2 = x * x + y * y + z * z;
        if (l2 > 1e-4f && l2 <= 1.0f)
        {
            float l = std::sqrt(l2);
            x = x / l;
            y = y / l;
            z = z / l;
            return;
        }
    }
}

static openpgl::cpp::SampleData makeSample(bool volume)
{
    openpgl::cpp::SampleData s;
    float px = 2.0f * rnd() - 1.0f, py = 2.0f * rnd() - 1.0f, pz = 2.0f * rnd() - 1.0f;
    float pick = rnd();
    float u2 = rnd(), u3 = rnd();
    float dx, dy, dz, dist, weight;
    if (pick < 0.1f)
    {
        uniformDirection(dx, dy, dz);
        dist = 50.0f;
        weight = 0.2f;
    }
    else
    {
        bool first = pick < 0.7f;
        float lx = first ? 3.0f : -2.0f, ly = first ? 2.0f : 4.0f, lz = first ? 0.5f : -1.0f;
        float tx = lx + 0.4f * rnd() - 0.2f, ty = ly + 0.4f * rnd() - 0.2f, tz = lz + 0.4f * rnd() - 0.2f;
        dx = tx - px;
        dy = ty - py;
        dz = tz - pz;
        dist = std::sqrt(dx * dx + dy * dy + dz * dz);
        dx = dx / dist;
        dy = dy / dist;
        dz = dz / dist;
        weight = (first ? 2.0f : 5.0f) * (0.5f + u2);
    }
    s.position = {px, py, pz};
    s.direction = {dx, dy, dz};
    s.weight = weight;
    s.pdf = 0.3f + u3;
    s.distance = dist;
    s.flags = volume ? 1u : 0u;
    return s;
}

int main()
{
    openpgl::cpp::Device device(PGL_DEVICE_TYPE_CPU_8);
    openpgl::cpp::FieldConfig config;
    config.Init(PGL_SPATIAL_STRUCTURE_KDTREE, PGL_DIRECTIONAL_DISTRIBUTION_PARALLAX_AWARE_VMM, true);
    openpgl::cpp::Field field(&device, config);
    openpgl::cpp::SampleStorage storage;
    for (int iteration = 0; iteration < 3; iteration++)
    {
        for (int i = 0; i < 200000; i++)
        {
            storage.AddSample(makeSample(false));
        }
        for (int i = 0; i < 80000; i++)
        {
            storage.AddSample(makeSample(true));
        }
        field.Update(storage);
        storage.Clear();
        printf("iteration %d valid %d\n", (int)field.GetIteration(), field.Validate() ? 1 : 0);
    }
    openpgl::cpp::FieldStatistics surfaceStats = field.GetSurfaceStatistics();
    printf("%s\n", surfaceStats.ToString().c_str());

    const float dirs[6][3] = {{0.7715167f, 0.6172134f, 0.1543033f}, {-0.4364358f, 0.8728716f, -0.2182179f}, {0.0f, 0.0f, 1.0f},
                              {0.0f, -1.0f, 0.0f},                 {0.5773503f, 0.5773503f, 0.5773503f},   {-1.0f, 0.0f, 0.0f}};
    openpgl::cpp::SurfaceSamplingDistribution ssd(&field);
    openpgl::cpp::VolumeSamplingDistribution vsd(&field);
    for (int q = 0; q < 12; q++)
    {
        pgl_point3f pos = {1.8f * rnd() - 0.9f, 1.8f * rnd() - 0.9f, 1.8f * rnd() - 0.9f};
        float s1d = q < 8 ? -1.0f : rnd();
        float s1dIn = s1d;
        bool ok = ssd.Init(&field, pos, s1d);
        printf("q %d surface ok %d id %u s1d %.9g -> %.9g\n", q, ok ? 1 : 0, ok ? ssd.GetId() : 0u, s1dIn, s1d);
        if (ok)
        {
            for (int d = 0; d < 6; d++)
            {
                printf("  pdf %.9g\n", ssd.PDF({dirs[d][0], dirs[d][1], dirs[d][2]}));
            }
            ssd.ApplyCosineProduct({0.0f, 1.0f, 0.0f});
            for (int d = 0; d < 6; d++)
            {
                printf("  cospdf %.9g li %.9g\n", ssd.PDF({dirs[d][0], dirs[d][1], dirs[d][2]}), ssd.IncomingRadiancePDF({dirs[d][0], dirs[d][1], dirs[d][2]}));
            }
            for (int u = 0; u < 3; u++)
            {
                pgl_point2f uv = {rnd(), rnd()};
                pgl_vec3f dir = ssd.Sample(uv);
                printf("  sample %.9g %.9g -> %.9g %.9g %.9g\n", uv.x, uv.y, dir.x, dir.y, dir.z);
            }
        }
        float v1d = q < 8 ? -1.0f : rnd();
        bool vok = vsd.Init(&field, pos, v1d);
        printf("q %d volume ok %d\n", q, vok ? 1 : 0);
        if (vok)
        {
            for (int d = 0; d < 6; d++)
            {
                printf("  pdf %.9g\n", vsd.PDF({dirs[d][0], dirs[d][1], dirs[d][2]}));
            }
            vsd.ApplySingleLobeHenyeyGreensteinProduct({0.0f, 0.0f, 1.0f}, 0.6f);
            for (int d = 0; d < 6; d++)
            {
                printf("  hgpdf %.9g\n", vsd.PDF({dirs[d][0], dirs[d][1], dirs[d][2]}));
            }
            pgl_point2f uv = {rnd(), rnd()};
            pgl_vec3f dir = vsd.Sample(uv);
            printf("  sample %.9g %.9g -> %.9g %.9g %.9g\n", uv.x, uv.y, dir.x, dir.y, dir.z);
        }
    }
    return 0;
}
