// (not in pbrt-v4) shadowcatcher.cs
//
// The shadow catcher and the holdout of a material, from SuperLuxCore ("shadowcatcher.enable", "shadowcatcher.onlyinfinitelights", "holdout.enable" of a
// LuxCore material; "bool shadowcatcher", "bool shadowcatcheronlyinfinitelights", "bool holdout" of any material here).
//
// A shadow catcher is a surface that shows the photograph behind it where it is lit and the shadow of the objects where it is not. At a vertex of the
// camera path on it, one light is sampled for the direct light as at any surface, but its light is not added: if the shadow ray is blocked, the surface
// scatters as it would (the shadow is its colour there, with the alpha of the surface); if it is not blocked, the path goes straight through the
// surface (a transmission with the weight 1), and, where it is the first vertex of the path, the alpha of the sample is 0 (a transparent pixel).
// "shadowcatcheronlyinfinitelights" has the light chosen among the infinite lights only, so the surface only catches the shadows of the sky; the lights
// that are not infinite then reach the surface only by the scattering, weighed with a chance 0 of having been chosen (the weight 1).
//
// A holdout (the surface cuts the picture out: alpha 0 where it is seen first) leaves the colour of the surface as it is.

namespace pbrt
{
    public abstract unsafe partial class Material
    {
        public bool shadowCatcher;
        public bool shadowCatcherOnlyInfiniteLights;
        public bool surfaceHoldout;

        public static bool anyCatcherInScene;

        public void SetCatcherFlags(TextureParameterDictionary parameters)
        {
            shadowCatcher = parameters.GetOneBool("shadowcatcher", false);
            shadowCatcherOnlyInfiniteLights = shadowCatcher && parameters.GetOneBool("shadowcatcheronlyinfinitelights", false);
            surfaceHoldout = parameters.GetOneBool("holdout", false);
            anyCatcherInScene |= shadowCatcher || surfaceHoldout;
        }
    }

    // The test of the shadow catcher of the camera path of "bdpt" and "integralbdpt" (the path tracers do it in their walks): at the first vertex of the
    // camera path, if it is a shadow catcher, one light is chosen as at any surface (among the infinite lights only for "shadowcatcheronlyinfinitelights")
    // and one shadow ray is traced to it. If the light is seen, the sample is transparent (alpha 0 and no colour) and no strategy is run; if the shadow
    // ray is blocked, the strategies run as at any surface. A light that is not sampled, or that gives no light to the surface, counts as seen.
    // Light tracing and the connections of two or more light vertices would put light on the pixels of a catcher that the camera path decides for, so
    // with a catcher in the scene these integrators use the strategies of one light vertex or none ("unidirectional"; the weights of the strategies
    // that are left are the weights of them alone).
    public static unsafe class ShadowCatcher
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Integrator, LightSampler> infiniteOnly =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Integrator, LightSampler>();

        public static bool LightSeen(Integrator integrator, Vertex first, LightSampler lightSampler, SampledWavelengths lambda, Sampler sampler)
        {
            SurfaceInteraction si = first.si;
            BxDFFlags flags = first.bsdf.Flags();
            if (!IsNonSpecular(flags))
            {
                return true;
            }
            LightSampler chooser = lightSampler;
            if (si.material.shadowCatcherOnlyInfiniteLights)
            {
                chooser = infiniteOnly.GetValue(integrator, delegate (Integrator owner)
                {
                    return new UniformLightSampler(owner.infiniteLights.ToArray());
                });
            }
            LightSampleContext context = Integrator.LightContextAt(si, true, flags);
            pstd.optional<SampledLight> sampled = chooser.Sample(context, sampler.Get1D());
            Point2f u = sampler.Get2D();
            if (!sampled)
            {
                return true;
            }
            pstd.optional<LightLiSample> ls = sampled.value().light.SampleLi(context, u, lambda);
            if (!ls || ls.value().pdf == 0 || !(bool)ls.value().L)
            {
                return true;
            }
            if (!(bool)first.bsdf.f(si.wo, ls.value().wi))
            {
                return true;
            }
            return integrator.Unoccluded(si, ls.value().pLight);
        }

        // Whether the first vertex of the camera subpath is a shadow catcher: it takes no direct light (the connection of one light vertex to it is off, and
        // the strategies that remain weigh the hit of a light by the path alone, as the path tracers do)
        public static bool DirectOff(Vertex[] cameraVertices, int t)
        {
            return t >= 2 && cameraVertices[1].type == VertexType.Surface && cameraVertices[1].si.material != null && cameraVertices[1].si.material.shadowCatcher;
        }

        private static bool IsNonSpecular(BxDFFlags flags)
        {
            return (flags & (BxDFFlags.Diffuse | BxDFFlags.Glossy)) != 0;
        }
    }
}  // namespace pbrt
