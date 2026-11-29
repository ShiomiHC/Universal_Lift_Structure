#version 450

layout(location = 0) in vec4 vColor;
layout(location = 1) in vec2 vUv;
layout(location = 2) in vec3 vMask;

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color; // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    vec4 _FrameBury; // @default = vec4(0.0, 0.0, 0.0, 0.0)
    vec4 _HeatFade; // @default = vec4(0.0, 0.0, 0.0, 0.0)
} uMaterial;

layout(set = 2, binding = 1) uniform sampler2D _MainTex;
layout(set = 2, binding = 2) uniform sampler2D _PollutedTex;
layout(set = 2, binding = 3) uniform sampler2D _MacroTex;
layout(set = 2, binding = 4) uniform sampler2D _AlphaAddTex;
layout(set = 2, binding = 5) uniform sampler2D _FrameMaskManual;
layout(set = 2, binding = 6) uniform sampler2D _FrameMaskAuto;

const float CoverStart = 0.2;
const float CoverFull = 0.95;
const float CoverMax = 1.25;

const float HiWeight = 0.3;
const float HiScale = 4.0;
const float HoleContrast = 1.6;

const float EdgeSoft = 0.14;
const float ThinFalloff = 0.3;

const float Opacity = 0.97;

const float HeatJitter = 0.5;

void main()
{
    vec2 uv = vUv / 16.0;
    uv.y = -uv.y;

    vec4 mainTexCol = texture(_MainTex, uv);
    vec4 pollutionTexCol = texture(_PollutedTex, uv / 2.0);
    vec4 macroTexCol = texture(_MacroTex, uv / 4.0);

    float noise = texture(_AlphaAddTex, uv / 2.0).r * 0.333
                + texture(_AlphaAddTex, uv).g * 0.333
                + texture(_AlphaAddTex, uv * 8.0).b * 0.333;

    float holeNoise = noise * (1.0 - HiWeight) + texture(_AlphaAddTex, uv * HiScale + vec2(0.37, 0.61)).g * HiWeight;
    holeNoise = (holeNoise - 0.5) * HoleContrast + 0.5;

    float depth = vColor.a;
    float threshold = clamp((depth - CoverStart) / (CoverFull - CoverStart), 0.0, 1.0) * CoverMax;
    float coverage = (1.0 - smoothstep(threshold - EdgeSoft, threshold, holeNoise))
                   * clamp((threshold - holeNoise) / ThinFalloff, 0.0, 1.0);
    if (coverage <= 0.0)
    {
        discard;
    }

    if (vMask.z > 0.5)
    {
        vec2 maskUv = vec2(vMask.x, 1.0 - vMask.y);
        coverage *= vMask.z < 1.5 ? texture(_FrameMaskManual, maskUv).a : texture(_FrameMaskAuto, maskUv).a;
        if (coverage <= 0.0)
        {
            discard;
        }
    }

    float heatNoise = (texture(_AlphaAddTex, uv * 3.0 + vec2(0.53, 0.17)).g - 0.5) * 2.0 * HeatJitter;
    float frameHeat = clamp(vColor.g * (1.0 + heatNoise), 0.0, 1.0);
    float lampHeat = clamp(vColor.b * (1.0 + heatNoise), 0.0, 1.0);
    float fade = (1.0 - uMaterial._HeatFade.x * frameHeat * (1.0 - smoothstep(uMaterial._FrameBury.x, uMaterial._FrameBury.y, depth)))
               * (1.0 - uMaterial._HeatFade.y * lampHeat);

    vec4 val = mainTexCol * macroTexCol;
    val.a *= depth;

    float interceptVal = noise * 0.4 + val.a * 0.6;
    float aMul = 0.6;
    if (interceptVal > 0.65)      aMul = 1.0;
    else if (interceptVal > 0.4)  aMul = 0.9;
    else if (interceptVal > 0.18) aMul = 0.75;
    val.a = clamp(val.a * aMul * coverage * Opacity * fade, 0.0, 1.0);

    float pollution = min(vColor.r * (1.0 + (1.0 - val.a * 0.5)), 1.0);
    val.rgb = mix(val.rgb, pollutionTexCol.rgb, pollution);

    outColor = val * uMaterial._Color;
}
