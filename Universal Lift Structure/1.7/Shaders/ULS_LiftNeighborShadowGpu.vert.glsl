#version 450

layout(location = 0) in vec3 inPosition; // @vertex Position required
layout(location = 2) in vec4 inColor; // @vertex Color required
layout(location = 3) in vec4 inUv0; // @vertex TexCoord0 required

layout(push_constant) uniform Push { mat4 modelMatrix; } push;

layout(set = 0, binding = 0) uniform VertexUniforms
{
    mat4 ViewProj;
} uVertex;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color;
} uMaterial;

layout(std430, set = 2, binding = 1) readonly buffer _ULS_LiftSunShadowParams
{
    vec4 liftShadowParams[];
};

layout(location = 0) out vec4 vColor;
layout(location = 1) out vec2 vPlane;
layout(location = 2) flat out float vMask;

void main()
{
    vec4 head = liftShadowParams[0];
    vec4 well = liftShadowParams[1 + int(inUv0.x + 0.5)];
    float depth = well.y;
    vec2 xz = inPosition.xz + vec2(head.x * depth, head.y * depth - depth / head.z);
    float red = 1.0 - (1.0 - inColor.r) * well.w;
    vColor = mix(uMaterial._Color, vec4(1.0), red);
    vPlane = xz;
    vMask = well.z;
    gl_Position = uVertex.ViewProj * (push.modelMatrix * vec4(xz.x, inPosition.y, xz.y, 1.0));
}
