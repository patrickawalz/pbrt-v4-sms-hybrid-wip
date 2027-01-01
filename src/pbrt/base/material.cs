// pbrt is Copyright(c) 1998-2020 Matt Pharr, Wenzel Jakob, and Greg Humphreys.
// The pbrt source code is licensed under the Apache License, Version 2.0.
// SPDX: Apache-2.0
// base/material.h
//
// (not as in pbrt-v4) The member templates on TextureEvaluator are plain methods: a material evaluates its textures itself (see textures.cs).

using System;

namespace pbrt
{

    // Material Definition
    // (TaggedPointer over CoatedDiffuseMaterial, CoatedConductorMaterial, ConductorMaterial,
    // DielectricMaterial, DiffuseMaterial, DiffuseTransmissionMaterial, HairMaterial,
    // MeasuredMaterial, SubsurfaceMaterial, ThinDielectricMaterial, MixMaterial)
    public abstract unsafe partial class Material
    {
        // Material Interface
        public abstract override string ToString();
        public abstract BSDF GetBSDF(MaterialEvalContext ctx,
                                                       ref SampledWavelengths lambda);
        public abstract BSSRDF GetBSSRDF(MaterialEvalContext ctx,
                                                           ref SampledWavelengths lambda);
        public abstract Image GetNormalMap();
        public abstract FloatTexture GetDisplacement();

        // (not in pbrt-v4) The presence of the surface, from 0 (not there) to 1: a ray meets the surface with this probability and
        // otherwise goes on as if nothing were there, and so does the light it emits. null: always there.
        public virtual FloatTexture GetOpacity()
        {
            return null;
        }

        public abstract bool HasSubsurfaceScattering();
    }

}  // namespace pbrt
