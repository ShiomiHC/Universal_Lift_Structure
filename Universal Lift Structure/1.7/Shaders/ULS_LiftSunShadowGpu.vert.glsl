#version 450

layout(location = 0) in vec3 inPosition; // @vertex Position required
layout(location = 3) in vec4 inUv0; // @vertex TexCoord0 required
layout(location = 4) in vec4 inUv1; // @vertex TexCoord1 required

layout(push_constant) uniform Push { mat4 modelMatrix; } push;

layout(set = 0, binding = 0) uniform VertexUniforms
{
    mat4 ViewProj;
} uVertex;

layout(std430, set = 2, binding = 1) readonly buffer _ULS_LiftSunShadowParams
{
    vec4 liftShadowParams[];
};

layout(location = 0) out vec2 vPlane;
layout(location = 1) flat out vec2 vClip;

void main()
{
    vec4 head = liftShadowParams[0];
    vec2 cast = head.xy;
    float depthPerSink = head.z;
    int slot = int(inUv0.x + 0.5);
    int kind = int(inUv0.y + 0.5);
    float far = inUv1.x;
    float aux = inUv1.y;
    vec4 p = liftShadowParams[1 + slot];
    float drop = p.x;
    float outsideHeight = p.y;

    vec2 xz = inPosition.xz;
    bool collapse = false;
    float mode = 1.0;
    if (kind == 0)
    {
        xz.y -= drop;
        xz += far * cast * aux;
    }
    else if (kind == 1)
    {
        xz += far * cast * outsideHeight;
        float neighborHeight = aux > -0.5 ? liftShadowParams[1 + int(aux + 0.5)].y
                             : (aux > -1.5 ? inUv1.z : -1.0);
        collapse = !(outsideHeight > 0.0) || !(neighborHeight < outsideHeight);
        mode = 2.0;
    }
    else if (kind == 2)
    {
        xz += far * cast * aux;
        collapse = aux <= outsideHeight;
        mode = 0.0;
    }
    else if (kind == 3)
    {
        xz.y -= drop;
        xz += far * cast * (drop * depthPerSink);
        collapse = !(drop > 0.0);
    }
    else
    {
        xz += inUv1.yz * (drop * depthPerSink) + vec2(0.0, -drop);
        collapse = !(drop > 0.0);
    }

    if (collapse)
    {
        xz = vec2(-100000.0, -100000.0);
    }

    vPlane = xz;
    vClip = vec2(mode, p.z);
    gl_Position = uVertex.ViewProj * (push.modelMatrix * vec4(xz.x, inPosition.y, xz.y, 1.0));
}
