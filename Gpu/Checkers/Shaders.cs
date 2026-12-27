namespace HexOrb.Gpu.Checkers;

/// <summary>
/// GLSL ES 3.0 着色器源码（#version 300 es）。
/// 棋子：玻璃珠（菲涅尔边缘光 + 双层镜面高光 + 内透光 + 选中脉动）；
/// 棋盘：象牙材质（半球环境光 + 多向补光 + 轻微噪声明暗变化）。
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
            // 缩放单位球体并平移到实例位置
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

            // 主光方向（斜上方），半程向量用于镜面高光
            float NdotL = max(dot(N, L), 0.0);
            vec3 L2 = normalize(vec3(-0.5, 0.2, -0.7));
            float fill = max(dot(N, L2), 0.0) * 0.22;

            // 视线与法线夹角：菲涅尔的来源
            float NdotV = max(dot(N, V), 0.0);

            // 玻璃珠：中心深色通透（透出深色底），边缘亮（全反射）
            float fresnel = pow(1.0 - NdotV, 3.0);
            float fresnelSoft = pow(1.0 - NdotV, 2.6);

            // 背光透射：球体内部聚光
            float internalGlow = pow(max(dot(N, -L), 0.0), 2.5) * 0.55;

            // 基础体色：饱和度保持，暗部压得更深，避免粉彩感
            vec3 base = vColor.rgb;
            vec3 body = base * (0.18 + 0.62 * NdotL + fill + 0.30 * internalGlow);
            // 底部/背光面再压暗一档
            body *= mix(0.72, 1.0, smoothstep(-0.9, 0.5, N.y));

            // 顶部镜面高光：锐利主高光（玻璃倒影）+ 柔光晕
            float nh = max(dot(N, H), 0.0);
            float specPrimary = pow(nh, 180.0) * 2.2;
            float specSecondary = pow(nh, 48.0) * 0.16;

            // 从背面穿出的内亮（玻璃珠的经典亮点）
            float backLight = pow(max(dot(N, normalize(vec3(-L.x, -L.y, -L.z))), 0.0), 3.0) * 0.35;

            // 边缘全反射：只在轮廓极窄的一圈出现
            vec3 rim = vec3(1.0, 0.98, 0.94) * pow(1.0 - NdotV, 6.0) * 0.30;

            // 选中：整体提亮 + 金色脉动描边
            float pulse = 0.0;
            if (vColor.w > 0.5) {
                float wave = 0.6 + 0.4 * sin(uTime * 6.0);
                pulse = wave;
                body = mix(body, base * 1.15 + vec3(0.12), 0.45 * wave);
            }

            vec3 finalRGB = body
                + vec3(1.0) * specPrimary
                + vec3(1.0, 0.97, 0.92) * specSecondary
                + base * backLight
                + rim
                + vec3(1.0, 0.85, 0.30) * pulse * (fresnelSoft * 0.8 + 0.15);

            // 透明度：整体偏实，只在正对视线处略透
            float alpha = clamp(0.86 + fresnelSoft * 0.12 + specPrimary * 0.4, 0.0, 1.0);

            FragColor = vec4(finalRGB, alpha);
        }
        """;

    public const string HintVertex = """
        #version 300 es
        precision highp float;

        layout(location = 0) in vec3 aPos;
        uniform mat4 uViewProj;
        uniform vec3 uCenter;
        uniform float uRadius;

        void main() {
            vec3 worldPos = vec3(aPos.x * uRadius + uCenter.x, uCenter.y, aPos.z * uRadius + uCenter.z);
            gl_Position = uViewProj * vec4(worldPos, 1.0);
        }
        """;

    public const string HintFragment = """
        #version 300 es
        precision highp float;

        uniform vec3 uColor;
        uniform float uTime;

        out vec4 FragColor;

        void main() {
            float pulse = 0.65 + 0.35 * sin(uTime * 4.0);
            FragColor = vec4(uColor * (0.8 + 0.6 * pulse), 0.55 + 0.35 * pulse);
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
        out vec3 vWorldPos;

        void main() {
            vNormal = normalize(aNormal);
            vColor = aColor;
            vWorldPos = aPos;
            gl_Position = uViewProj * vec4(aPos, 1.0);
        }
        """;

    public const string BoardFragment = """
        #version 300 es
        precision highp float;

        in vec3 vNormal;
        in vec4 vColor;
        in vec3 vWorldPos;

        uniform vec3 uLightDir;

        out vec4 FragColor;

        // 轻量值噪声：顶面加一点材质颗粒
        float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
        float noise(vec2 p) {
            vec2 i = floor(p), f = fract(p);
            f = f * f * (3.0 - 2.0 * f);
            float a = hash(i), b = hash(i + vec2(1, 0)), c = hash(i + vec2(0, 1)), d = hash(i + vec2(1, 1));
            return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
        }

        void main() {
            vec3 N = normalize(vNormal);
            vec3 L = normalize(uLightDir);
            vec3 L2 = normalize(vec3(-0.55, 0.25, -0.6));

            float key = max(dot(N, L), 0.0);
            float fill = max(dot(N, L2), 0.0) * 0.30;
            float hemi = 0.5 + 0.5 * N.y;

            // 顶面细微颗粒
            float grain = 1.0;
            if (N.y > 0.5) {
                float n = noise(vWorldPos.xz * 3.5) * 0.5 + noise(vWorldPos.xz * 9.0) * 0.5;
                grain = 0.94 + 0.12 * n;
            }

            vec3 color = vColor.rgb * (0.26 + 0.30 * hemi + key * 0.85 + fill) * grain;
            color *= vec3(1.03, 1.0, 0.94);

            FragColor = vec4(clamp(color, 0.0, 1.0), vColor.a);
        }
        """;
}
