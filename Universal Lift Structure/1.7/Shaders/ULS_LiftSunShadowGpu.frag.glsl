#version 450

layout(location = 0) in vec2 vPlane;
layout(location = 1) flat in vec2 vClip;

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color; // @color @default = vec4(1.0, 1.0, 1.0, 1.0) - sun shadow colour
} uMaterial;

layout(std430, set = 2, binding = 1) readonly buffer _ULS_LiftSunShadowParams
{
    vec4 liftShadowParams[];
};

layout(std430, set = 2, binding = 2) readonly buffer _ULS_LiftSunShadowMask
{
    float liftShadowMask[];
};

void main()
{
    if (vClip.x > 0.5)
    {
        int ix = int(floor(vPlane.x) - liftShadowMask[0]);
        int iz = int(floor(vPlane.y) - liftShadowMask[1]);
        int width = int(liftShadowMask[2]);
        int height = int(liftShadowMask[3]);
        bool member = ix >= 0 && iz >= 0 && ix < width && iz < height &&
                      liftShadowMask[4 + iz * width + ix] == vClip.y;
        if (member == (vClip.x > 1.5))
        {
            discard;
        }
    }

    outColor = uMaterial._Color;
}
