#version 450
layout(location = 0) in vec3 vNormal;
layout(location = 1) in vec3 vColor;
layout(location = 2) in vec3 vWorldPos;

layout(location = 0) out vec4 outColor;

void main()
{
    vec3 n = normalize(vNormal);
    vec3 keyDir = normalize(vec3(0.5, 0.8, 0.6));
    vec3 fillDir = normalize(vec3(-0.7, 0.2, -0.4));
    vec3 bounceDir = normalize(vec3(0.0, -1.0, 0.2));
    vec3 viewDir = normalize(vec3(0.0, 1.25, 4.2) - vWorldPos);
    vec3 halfVec = normalize(keyDir + viewDir);
    float key = max(dot(n, keyDir), 0.0);
    float fill = max(dot(n, fillDir), 0.0) * 0.35;
    float bounce = max(dot(n, bounceDir), 0.0) * 0.25;
    float spec = pow(max(dot(n, halfVec), 0.0), 32.0) * 0.35;
    vec3 lit = vColor * (0.30 + key * 0.85 + fill + bounce) + vec3(1.0) * spec;
    outColor = vec4(clamp(lit, 0.0, 1.0), 1.0);
}
