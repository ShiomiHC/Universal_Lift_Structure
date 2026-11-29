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
    vec4 _Stripe;     // @default = vec4(6.0, 0.4, 0.0, 0.0)
} u;

layout(set = 2, binding = 1) uniform sampler2D _MainTex;

void main()
{
    float stripe = step(fract((vWorldXZ.x + vWorldXZ.y) * u._Stripe.x), u._Stripe.y);
    if (stripe <= 0.0)
    {
        discard;
    }

    vec4 tex = texture(_MainTex, vUv * u._MainTex_ST.zw + u._MainTex_ST.xy);
    outColor = vec4(u._Color.rgb * tex.rgb, u._Color.a * tex.a);
}
