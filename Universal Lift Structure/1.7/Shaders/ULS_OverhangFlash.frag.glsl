#version 450

#ifdef INSTANCED
#include "InstanceTransforms.glsl"
#endif

layout(location = 0) in vec4 vColor;
layout(location = 1) in vec2 vUv;
layout(location = 3) in vec2 vWorldXZ;

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color;      // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    vec4 _MainTex_ST; // @default = vec4(0.0, 0.0, 1.0, 1.0)
    vec4 _Time;
    vec4 _Band;       // @default = vec4(-1000000.0, -1000000.0, 1000000.0, 1000000.0)
} u;

layout(set = 2, binding = 1) uniform sampler2D _MainTex;

const float PulsePeriod = 2.0;
const float PulseMin = 0.25;
const float PulseMax = 0.7;
const float TAU = 6.2831853;

void main()
{
    if (vWorldXZ.x < u._Band.x || vWorldXZ.y < u._Band.y || vWorldXZ.x > u._Band.z || vWorldXZ.y > u._Band.w)
    {
        discard;
    }

    float body = texture(_MainTex, vUv * u._MainTex_ST.zw + u._MainTex_ST.xy).a;
    if (body < 0.5)
    {
        discard;
    }

    float pulse = mix(PulseMin, PulseMax, 0.5 - 0.5 * cos(u._Time.y * TAU / PulsePeriod));
    outColor = vec4(u._Color.rgb, pulse);
}
