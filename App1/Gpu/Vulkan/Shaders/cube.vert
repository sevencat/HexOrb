#version 450
layout(push_constant) uniform Constants
{
    mat4 worldViewProj;
    mat4 world;
} pc;

layout(location = 0) in vec3 inPosition;
layout(location = 1) in vec3 inNormal;
layout(location = 2) in vec3 inColor;

layout(location = 0) out vec3 vNormal;
layout(location = 1) out vec3 vColor;
layout(location = 2) out vec3 vWorldPos;

void main()
{
    vec4 wp = pc.world * vec4(inPosition, 1.0);
    vec4 clip = pc.worldViewProj * vec4(inPosition, 1.0);
    // Vulkan's framebuffer Y axis points down; flip Y so the image matches the D3D11/GLES controls.
    gl_Position = vec4(clip.x, -clip.y, clip.z, clip.w);
    vNormal = mat3(pc.world) * inNormal;
    vColor = inColor;
    vWorldPos = wp.xyz;
}
