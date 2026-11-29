#version 450

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _SSProj;   // @default = vec4(0.1, 0.1, 0.01, 0.5)
    vec4 _SSProjB;  // @default = vec4(0.0, 0.0, 0.0, 0.0)
    vec4 _SSPlane;  // @default = vec4(0.0, 1.0, 0.0, 0.0)
    vec4 _SSLight;  // @default = vec4(0.0, 1.0, 0.0, 0.0)
    vec4 _SSParams; // @default = vec4(1.0, 40.0, 1.0, 0.0)
    vec4 _SSTune;   // @default = vec4(3.0, 0.5, 24.0, 0.05)
    vec4 _SSColor;  // @default = vec4(0.5, 0.5, 0.6, 1.0)
    vec4 _ULSWorld0;
    vec4 _ULSWorldX;
    vec4 _ULSWorldZ;
    vec4 _ULSHole;
} u;

layout(set = 2, binding = 1) uniform sampler2D _GrabIsoRimSSSBlur;
layout(set = 2, binding = 2) uniform sampler2D _IsoSceneDepth;
layout(set = 2, binding = 3) uniform sampler2D _ULSHoleTex;
layout(set = 2, binding = 4) readonly buffer _ULSHoleDepths { vec4 d[]; } ulsDepths;

const float Lit = 0.98;

float GroundYAt(vec3 p)
{
    if (u._ULSHole.z < 0.5)
    {
        return 0.0;
    }
    vec3 d = p - u._ULSWorld0.xyz;
    ivec2 c = ivec2(floor(vec2(dot(d, u._ULSWorldX.xyz), dot(d, u._ULSWorldZ.xyz))));
    if (c.x < 0 || c.y < 0 || c.x >= int(u._ULSHole.x) || c.y >= int(u._ULSHole.y))
    {
        return 0.0;
    }
    vec4 t = texelFetch(_ULSHoleTex, ivec2(c.x, int(u._ULSHole.y) - 1 - c.y), 0);
    if (t.r < 0.5)
    {
        return 0.0;
    }
    int slot = (int(round(t.g * 255.0)) << 16) | (int(round(t.b * 255.0)) << 8) | int(round(t.a * 255.0));
    return -ulsDepths.d[slot >> 2][slot & 3];
}

bool GroundHit(vec3 o, vec3 dir, out vec3 pg)
{
    pg = vec3(0.0);
    float dn = dot(u._SSPlane.xyz, dir);
    if (dn >= -1e-5)
    {
        return false;
    }
    float t = -(dot(u._SSPlane.xyz, o) + u._SSPlane.w) / dn;
    if (t <= 0.0)
    {
        return false;
    }
    pg = o + dir * t;
    float y0 = GroundYAt(pg);
    if (y0 == 0.0)
    {
        return true;
    }
    pg = o + dir * (-(dot(u._SSPlane.xyz, o) + u._SSPlane.w - y0) / dn);
    return GroundYAt(pg) == y0;
}

float ViewZ(float d, ivec2 q, ivec2 size)
{
    bool persp = u._SSProjB.z > 0.5;
    float zs = 1e6;
    if (d > 0.0)
    {
        zs = persp ? u._SSProj.w / (d + u._SSProj.z) : -(d - u._SSProj.w) / u._SSProj.z;
    }
    vec2 ndc = (vec2(q) + 0.5) / vec2(size) * 2.0 - 1.0;
    vec3 o, dir;
    if (persp)
    {
        o = vec3(0.0);
        dir = vec3(ndc.x / u._SSProj.x, ndc.y / u._SSProj.y, -1.0);
    }
    else
    {
        o = vec3((ndc.x - u._SSProjB.x) / u._SSProj.x, (ndc.y - u._SSProjB.y) / u._SSProj.y, 0.0);
        dir = vec3(0.0, 0.0, -1.0);
    }
    vec3 pg;
    if (GroundHit(o, dir, pg))
    {
        float zg = -pg.z;
        if (zg <= zs + 0.03)
        {
            return zg;
        }
    }
    return zs;
}

void main()
{
    ivec2 size = min(textureSize(_GrabIsoRimSSSBlur, 0), textureSize(_IsoSceneDepth, 0));
    ivec2 ip = ivec2(gl_FragCoord.xy);
    vec4 col = texelFetch(_GrabIsoRimSSSBlur, ip, 0);
    int debug = int(u._SSParams.w + 0.5);
    if (debug == 4)
    {
        bool sample0 = ((ip.x | ip.y) & 1) == 0;
        outColor = vec4(sample0 ? vec3(col.a > 0.99 ? 0.5 : col.a / Lit) : vec3(0.0, col.a, 0.0), 1.0);
        return;
    }
    if (debug >= 2)
    {
        outColor = vec4(col.rgb, 1.0);
        return;
    }

    float zc = ViewZ(texelFetch(_IsoSceneDepth, clamp(ip, ivec2(0), size - 1), 0).r, ip, size);
    float sh = 0.0;
    if (zc < 1e5)
    {
        float tol = max(0.15, zc * 0.01);
        ivec2 base = (ip >> 1) << 1;
        vec2 c = vec2(ip) + 0.5;
        float sum = 0.0, wsum = 0.0;
        for (int y = -1; y <= 2; y++)
        {
            for (int x = -1; x <= 2; x++)
            {
                ivec2 q = clamp(base + ivec2(x, y) * 2, ivec2(0), size - 1);
                float a = texelFetch(_GrabIsoRimSSSBlur, q, 0).a;
                if (a > 0.99)
                {
                    continue;
                }
                float z = ViewZ(texelFetch(_IsoSceneDepth, q, 0).r, q, size);
                float dz = abs(z - zc);
                if (dz >= tol)
                {
                    continue;
                }
                vec2 dd = (vec2(q) + 0.5 - c) / 3.0;
                float w = exp(-dot(dd, dd)) * (1.0 - dz / tol);
                sum += (1.0 - a / Lit) * w;
                wsum += w;
            }
        }
        sh = wsum > 1e-4 ? clamp(sum / wsum, 0.0, 1.0) : 0.0;
    }

    float k = clamp(sh * u._SSParams.x, 0.0, 2.0);
    vec3 mul = max(mix(vec3(1.0), u._SSColor.rgb, k * u._SSColor.a), vec3(0.0));
    if (debug == 1)
    {
        outColor = vec4(mul, 1.0);
        return;
    }
    if (u._SSProjB.w > 0.5 && sh > 0.0)
    {
        bool sample0 = ((ip.x | ip.y) & 1) == 0;
        float ao = sample0 ? texelFetch(_GrabIsoRimSSSBlur, clamp(ip + ivec2(1, 0), ivec2(0), size - 1), 0).a : col.a;
        ao = clamp(ao, 0.05, 1.0);
        mul = min(vec3(ao), mul) / ao;
    }
    outColor = vec4(col.rgb * mul, 1.0);
}
