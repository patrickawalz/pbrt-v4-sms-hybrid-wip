// Reference run of the C++ Open PGL for the check of the C# port (Magi, src/ext/openpgl): PathSegmentStorage::PrepareSamples and CalculatePixelEstimate.
#include <openpgl/cpp/OpenPGL.h>
#include <cstdint>
#include <cstdio>
#include <cmath>

static uint64_t state = 0x1234567887654321ULL;
static float rnd()
{
    state = state * 6364136223846793005ULL + 1442695040888963407ULL;
    return (float)(state >> 40) * (1.0f / 16777216.0f);
}

static pgl_vec3f direction()
{
    while (true)
    {
        float x = 2.0f * rnd() - 1.0f, y = 2.0f * rnd() - 1.0f, z = 2.0f * rnd() - 1.0f;
        float l2 = x * x + y * y + z * z;
        if (l2 > 1e-4f && l2 <= 1.0f)
        {
            float l = std::sqrt(l2);
            return {x / l, y / l, z / l};
        }
    }
}

int main()
{
    openpgl::cpp::PathSegmentStorage storage;
    storage.Reserve(16);
    for (int path = 0; path < 40; path++)
    {
        storage.Clear();
        int n = 2 + (int)(rnd() * 7.0f);
        for (int i = 0; i < n; i++)
        {
            openpgl::cpp::PathSegment *seg = storage.NextSegment();
            seg->position = {4.0f * rnd() - 2.0f, 4.0f * rnd() - 2.0f, 4.0f * rnd() - 2.0f};
            seg->directionIn = direction();
            seg->directionOut = direction();
            seg->normal = direction();
            seg->volumeScatter = rnd() < 0.3f;
            seg->pdfDirectionIn = 0.005f + 2.0f * rnd();
            seg->isDelta = rnd() < 0.2f;
            seg->scatteringWeight = {1.5f * rnd(), 1.5f * rnd(), 1.5f * rnd()};
            seg->transmittanceWeight = {rnd(), rnd(), rnd()};
            bool emits = rnd() < 0.4f;
            seg->directContribution = {emits ? 3.0f * rnd() : 0.0f, emits ? 3.0f * rnd() : 0.0f, emits ? 3.0f * rnd() : 0.0f};
            seg->miWeight = rnd();
            bool scattered = rnd() < 0.5f;
            seg->scatteredContribution = {scattered ? rnd() : 0.0f, scattered ? rnd() : 0.0f, scattered ? rnd() : 0.0f};
            seg->russianRouletteSurvivalProbability = rnd() < 0.5f ? 1.0f : 0.2f + 0.8f * rnd();
            seg->eta = rnd() < 0.3f ? 1.5f : 1.0f;
            seg->roughness = rnd();
        }
        bool guideDirectLight = (path % 2) == 1;
        bool useNEEMiWeights = (path % 4) < 2;
        bool rrAffects = (path % 3) != 0;
        pgl_vec3f pixel = storage.CalculatePixelEstimate(rrAffects);
        size_t numSamples = storage.PrepareSamples(useNEEMiWeights, guideDirectLight, rrAffects);
        printf("path %d segments %d samples %d pixel %.9g %.9g %.9g\n", path, n, (int)numSamples, pixel.x, pixel.y, pixel.z);
        size_t count = 0;
        const openpgl::cpp::SampleData *samples = storage.GetSamples(count);
        for (size_t i = 0; i < count; i++)
        {
            pgl_vec3f d = samples[i].direction;
            printf("  %.9g %.9g %.9g %.9g %.9g %.9g %.9g %.9g %.9g %u\n", samples[i].position.x, samples[i].position.y, samples[i].position.z, d.x, d.y, d.z, samples[i].weight,
                   samples[i].pdf, samples[i].distance, samples[i].flags);
        }
    }
    return 0;
}
