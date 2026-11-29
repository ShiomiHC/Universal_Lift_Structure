#version 450

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _SSProj;   // @default = vec4(0.1, 0.1, 0.01, 0.5)   projection m00, m11, m22, m23
    vec4 _SSProjB;  // @default = vec4(0.0, 0.0, 0.0, 0.0)    m03, m13, perspective (1), AO drawn this frame (1)
    vec4 _SSPlane;  // @default = vec4(0.0, 1.0, 0.0, 0.0)    ground plane in camera space: n.xyz, c
    vec4 _SSLight;  // @default = vec4(0.0, 1.0, 0.0, 0.0)    toward the sun in camera space, xyz; w unused
    vec4 _SSParams; // @default = vec4(1.0, 40.0, 1.0, 0.0)   strength, longest march (cells), thickness (cells), debug
    vec4 _SSTune;   // @default = vec4(3.0, 0.5, 24.0, 0.05)  tallest caster (cells), sun height (sine), steps, edge fade
    vec4 _SSColor;  // @default = vec4(0.5, 0.5, 0.6, 1.0)    the game's sun shadow colour (multiply)
    vec4 _SSWorld0; // @default = vec4(0.0, 0.0, 0.0, 0.0)    world origin in camera space, xyz; w = height map on (1)
    vec4 _SSWorldX; // @default = vec4(1.0, 0.0, 0.0, 0.0)    world x axis in camera space, xyz; w = height map width (cells)
    vec4 _SSWorldZ; // @default = vec4(0.0, 0.0, 1.0, 0.0)    world z axis in camera space, xyz; w = height map rows
    vec4 _ULSWorld0;
    vec4 _ULSWorldX;
    vec4 _ULSWorldZ;
    vec4 _ULSHole;
} u;

layout(set = 2, binding = 1) uniform sampler2D _GrabIsoRimSSS;
layout(set = 2, binding = 2) uniform sampler2D _IsoSceneDepth;
layout(set = 2, binding = 3) uniform sampler2D _IsoShadowHeights;
layout(set = 2, binding = 4) uniform sampler2D _ULSHoleTex;
layout(set = 2, binding = 5) readonly buffer _ULSHoleDepths { vec4 d[]; } ulsDepths;

const float GroundEps = 0.03;
const float Lit = 0.98;

ivec2 gSize;
bool gPersp;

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

vec3 ScenePos(ivec2 q, out bool has, out bool ground)
{
    q = clamp(q, ivec2(0), gSize - 1);
    float d = texelFetch(_IsoSceneDepth, q, 0).r;
    vec2 ndc = (vec2(q) + 0.5) / vec2(gSize) * 2.0 - 1.0;
    vec3 o, dir, ps;
    has = d > 0.0;
    if (gPersp)
    {
        o = vec3(0.0);
        dir = vec3(ndc.x / u._SSProj.x, ndc.y / u._SSProj.y, -1.0);
        float zv = has ? -u._SSProj.w / (d + u._SSProj.z) : -1e6;
        ps = dir * -zv;
    }
    else
    {
        o = vec3((ndc.x - u._SSProjB.x) / u._SSProj.x, (ndc.y - u._SSProjB.y) / u._SSProj.y, 0.0);
        dir = vec3(0.0, 0.0, -1.0);
        float zv = has ? (d - u._SSProj.w) / u._SSProj.z : -1e6;
        ps = vec3(o.xy, zv);
    }
    ground = false;
    vec3 pg;
    if (GroundHit(o, dir, pg) && ps.z <= pg.z + GroundEps)
    {
        ground = true;
        has = false;
        return pg;
    }
    return ps;
}

vec3 ScenePos(ivec2 q)
{
    bool h, g;
    return ScenePos(q, h, g);
}

vec2 PixelOf(vec3 p)
{
    vec2 ndc;
    if (gPersp)
    {
        float w = max(-p.z, 1e-4);
        ndc = vec2(u._SSProj.x * p.x, u._SSProj.y * p.y) / w;
    }
    else
    {
        ndc = vec2(u._SSProj.x * p.x + u._SSProjB.x, u._SSProj.y * p.y + u._SSProjB.y);
    }
    return (ndc * 0.5 + 0.5) * vec2(gSize) - 0.5;
}

bool OnScreen(vec2 px)
{
    return px.x >= 0.0 && px.y >= 0.0 && px.x <= float(gSize.x - 1) && px.y <= float(gSize.y - 1);
}

float Gap(vec3 Q)
{
    vec2 px = PixelOf(Q);
    if (!OnScreen(px))
    {
        return 1e6;
    }
    bool sh, sg;
    vec3 S = ScenePos(ivec2(px + 0.5), sh, sg);
    if (!sh)
    {
        return -1e6;
    }
    if (gPersp)
    {
        return length(Q) - length(S);
    }
    return S.z - Q.z;
}

bool InHeightMap(vec3 Q)
{
    vec3 d = Q - u._SSWorld0.xyz;
    float x = dot(d, u._SSWorldX.xyz), z = dot(d, u._SSWorldZ.xyz), y = dot(d, u._SSPlane.xyz);
    if (x < 0.0 || z < 0.0 || x >= u._SSWorldX.w || z >= u._SSWorldZ.w || y < 0.0)
    {
        return false;
    }
    vec4 s = texelFetch(_IsoShadowHeights, ivec2(int(x), int(u._SSWorldZ.w) - 1 - int(z)), 0) * (255.0 / 8.0);
    return (y >= s.x && y <= s.y) || (y >= s.z && y <= s.w);
}

bool BelowGround(vec3 start, vec3 L)
{
    if (u._ULSHole.z < 0.5)
    {
        return false;
    }
    float y = dot(u._SSPlane.xyz, start) + u._SSPlane.w;
    float rise = dot(u._SSPlane.xyz, L);
    if (y >= 0.0 || rise <= 1e-4)
    {
        return false;
    }
    float tExit = -y / rise;
    for (int i = 1; i <= 16; i++)
    {
        vec3 Q = start + L * (tExit * (float(i) - 0.5) / 16.0);
        if (GroundYAt(Q) == 0.0)
        {
            return true;
        }
    }
    return false;
}

void main()
{
    gSize = textureSize(_IsoSceneDepth, 0);
    gPersp = u._SSProjB.z > 0.5;
    ivec2 ip = ivec2(gl_FragCoord.xy);
    vec4 col = texelFetch(_GrabIsoRimSSS, ip, 0);
    int debug = int(u._SSParams.w + 0.5);
    if (((ip.x | ip.y) & 1) != 0)
    {
        outColor = col;
        return;
    }

    bool has, ground;
    vec3 P = ScenePos(ip, has, ground);
    if (!has && !ground)
    {
        outColor = vec4(col.rgb, 1.0);
        return;
    }
    if (debug == 2)
    {
        outColor = ground ? vec4(0.15, 0.6, 0.15, 1.0) : vec4(0.6, 0.6, 0.6, 1.0);
        return;
    }
    if (debug == 8 || debug == 9)
    {
        vec3 d = P - u._SSWorld0.xyz;
        float x = dot(d, u._SSWorldX.xyz), z = dot(d, u._SSWorldZ.xyz);
        bool inMap = x >= 0.0 && z >= 0.0 && x < u._SSWorldX.w && z < u._SSWorldZ.w;
        vec4 s = inMap ? texelFetch(_IsoShadowHeights, ivec2(int(x), int(u._SSWorldZ.w) - 1 - int(z)), 0) * (255.0 / 8.0) : vec4(0.0);
        vec2 ts = vec2(textureSize(_IsoShadowHeights, 0));
        outColor = debug == 8 ? vec4(s.y > 0.01 ? 1.0 : 0.0, s.w > 0.01 ? 1.0 : 0.0, inMap ? 0.0 : 1.0, 1.0) : vec4(s.y / 4.0, ts.x / 255.0, ts.y / 255.0, 1.0);
        return;
    }

    vec3 N = u._SSPlane.xyz;
    if (!ground)
    {
        vec3 l = ScenePos(ip + ivec2(-1, 0)), r = ScenePos(ip + ivec2(1, 0));
        vec3 b = ScenePos(ip + ivec2(0, -1)), t = ScenePos(ip + ivec2(0, 1));
        vec3 dx = abs(r.z - P.z) < abs(P.z - l.z) ? r - P : P - l;
        vec3 dy = abs(t.z - P.z) < abs(P.z - b.z) ? t - P : P - b;
        N = normalize(cross(dx, dy));
        vec3 toCam = gPersp ? -P : vec3(0.0, 0.0, 1.0);
        if (dot(N, toCam) < 0.0)
        {
            N = -N;
        }
    }
    vec3 L = u._SSLight.xyz;
    float ndl = dot(N, L);
    if (debug == 5)
    {
        outColor = vec4(N * 0.5 + 0.5, 1.0);
        return;
    }
    if (debug == 3)
    {
        outColor = vec4(vec3(clamp(ndl, 0.0, 1.0)), 1.0);
        return;
    }

    float facing = smoothstep(0.0, 0.12, ndl);
    float shadow = 0.0;
    if (facing > 0.0)
    {
        float h = dot(u._SSPlane.xyz, P) + u._SSPlane.w;
        float sinSun = max(u._SSTune.y, 0.03);
        float tMax = clamp((u._SSTune.x - h) / sinSun, 0.0, u._SSParams.y);
        int steps = int(u._SSTune.z + 0.5);
        int k = ((ip.x >> 1) & 3) + (((ip.y >> 1) & 3) << 2);
        const int bayer[16] = int[16](0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5);
        float jit = (float(bayer[k]) + 0.5) / 16.0;
        float thick = u._SSParams.z;
        float dzPerT = gPersp ? 1.0 : abs(L.z);
        vec3 start = P + N * 0.02;
        if (BelowGround(start, L))
        {
            shadow = 1.0;
        }
        float t0 = 0.04;
        float tPrev = t0;
        for (int i = 0; i < 64; i++)
        {
            if (i >= steps || shadow >= 1.0 || debug == 7)
            {
                break;
            }
            float f = (float(i) + jit) / float(steps);
            float tt = t0 + (tMax - t0) * f * f;
            vec3 Q = start + L * tt;
            float g = Gap(Q);
            if (g >= 1e5)
            {
                break;
            }
            float eps = 0.03 + 0.01 * tt;
            float span = (tt - tPrev) * dzPerT;
            if (g > eps && g < thick + span)
            {
                float lo = tPrev, hi = tt;
                for (int s = 0; s < 4; s++)
                {
                    float mid = 0.5 * (lo + hi);
                    float gm = Gap(start + L * mid);
                    if (gm > eps && gm < 1e5)
                    {
                        hi = mid;
                    }
                    else
                    {
                        lo = mid;
                    }
                }
                float gh = Gap(start + L * hi);
                if (gh > eps && gh < thick)
                {
                    shadow = 1.0;
                    break;
                }
            }
            tPrev = tt;
        }
        vec2 uv = (vec2(ip) + 0.5) / vec2(gSize);
        float e = min(min(uv.x, 1.0 - uv.x), min(uv.y, 1.0 - uv.y));
        shadow *= smoothstep(0.0, max(u._SSTune.w, 1e-4), e);
        if (shadow < 1.0 && u._SSWorld0.w > 0.5)
        {
            float tHM = min(tMax, 64.0 * 0.5);
            float stepHM = max(0.5, tHM / 64.0);
            for (int i = 1; i <= 64; i++)
            {
                float tt = float(i) * stepHM - 0.2 * jit * stepHM;
                if (tt > tHM)
                {
                    break;
                }
                if (InHeightMap(start + L * tt))
                {
                    shadow = 1.0;
                    break;
                }
            }
        }
        shadow *= facing;
    }
    if (debug == 6 || debug == 7)
    {
        outColor = vec4(vec3(1.0 - shadow), 1.0);
        return;
    }
    outColor = vec4(col.rgb, Lit * (1.0 - shadow));
}
