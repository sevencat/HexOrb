namespace HexOrb.Gpu.Checkers;

/// <summary>
/// GLSL ES 3.0 着色器源码（#version 300 es）。棋子玻璃材质按 3d 跳棋.md 技术点二：菲涅尔、
/// 双层镜面高光、内部透射/次表面模拟、选中脉动；棋盘为半球环境光 + Lambert 的不透明底座。
/// </summary>
public static class Shaders
{
    public const string PieceVertex = """
        #version 300 es
        precision highp float;

        layout(location = 0) in vec3 aPos;
        layout(location = 1) in vec3 aNormal;
        layout(location = 2) in vec3 iWorldPos;
        layout(location = 3) in vec4 iColor;

        uniform mat4 uViewProj;
        uniform float uRadius;

        out vec3 vWorldPos;
        out vec3 vNormal;
        out vec4 vColor;

        void main() {
            vec3 worldPos = aPos * uRadius + iWorldPos;
            vWorldPos = worldPos;
            vNormal = normalize(aNormal);
            vColor = iColor;

            gl_Position = uViewProj * vec4(worldPos, 1.0);
        }
        """;

    public const string PieceFragment = """
        #version 300 es
        precision highp float;

        in vec3 vWorldPos;
        in vec3 vNormal;
        in vec4 vColor;

        uniform vec3 uCameraPos;
        uniform vec3 uLightDir;
        uniform float uTime;

        out vec4 FragColor;

        void main() {
            vec3 N = normalize(vNormal);
            vec3 V = normalize(uCameraPos - vWorldPos);
            vec3 L = normalize(uLightDir);
            vec3 H = normalize(L + V);

            // 菲涅尔：视线越接近切线，边缘反射越强、越不透明
            float NdotV = max(dot(N, V), 0.0);
            float fresnel = pow(1.0 - NdotV, 3.0);

            // 内部透射与次表面散射模拟
            float internalGlow = pow(max(dot(N, -L), 0.0), 2.0) * 0.45;

            // 基础玻璃体颜色：中心通透，边缘浓郁
            vec3 baseGlass = vColor.rgb * (0.4 + 0.6 * max(dot(N, L), 0.0) + internalGlow);

            // 锐利的双层镜面高光
            float specPrimary = pow(max(dot(N, H), 0.0), 128.0) * 1.5;
            float specSecondary = pow(max(dot(N, H), 0.0), 16.0) * 0.25;

            // 选中状态边缘脉动
            float selectPulse = 0.0;
            if (vColor.w > 0.5) {
                selectPulse = fresnel * (0.6 + 0.4 * sin(uTime * 6.0));
            }

            vec3 finalRGB = baseGlass
                + vec3(1.0) * (specPrimary + specSecondary + fresnel * 0.5)
                + vec3(1.0, 0.9, 0.4) * selectPulse;

            float alpha = clamp(0.55 + fresnel * 0.4 + specPrimary, 0.0, 1.0);

            FragColor = vec4(finalRGB, alpha);
        }
        """;

    public const string BoardVertex = """
        #version 300 es
        precision highp float;

        layout(location = 0) in vec3 aPos;
        layout(location = 1) in vec3 aNormal;
        layout(location = 2) in vec4 aColor;

        uniform mat4 uViewProj;

        out vec3 vNormal;
        out vec4 vColor;

        void main() {
            vNormal = normalize(aNormal);
            vColor = aColor;
            gl_Position = uViewProj * vec4(aPos, 1.0);
        }
        """;

    public const string BoardFragment = """
        #version 300 es
        precision highp float;

        in vec3 vNormal;
        in vec4 vColor;

        uniform vec3 uLightDir;

        out vec4 FragColor;

        void main() {
            vec3 N = normalize(vNormal);
            vec3 L = normalize(uLightDir);
            // 半球环境光 + Lambert 主光，避免底面/侧面死黑
            float diffuse = max(dot(N, L), 0.0);
            float hemi = 0.5 + 0.5 * N.y;
            vec3 color = vColor.rgb * (0.28 + 0.22 * hemi + diffuse * 0.72);
            FragColor = vec4(color, vColor.a);
        }
        """;
}
