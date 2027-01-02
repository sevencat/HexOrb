using System;
using System.Runtime.InteropServices;
using App1.Gpu.D3D11;
using AwAUI;

namespace App1.Gpu;

/// <summary>
/// Animated "liquid glass" / refraction effect rendered as a single fullscreen D3D11 pixel shader
/// on AwAUI's own device. The shader draws a flowing procedural background, then composites
/// rounded-box glass shapes (a main pill plus floating droplets) whose rim acts as a bevel:
/// SDF gradient drives outward refraction, chromatic dispersion, frosted blur, rim highlights,
/// a moving sheen sweep and soft drop shadows. No extra devices, textures or CPU readback.
/// </summary>
public sealed class LiquidGlassControl : D3D11Control
{
    private const string ShaderHlsl = """
        cbuffer Constants
        {
            float2 Resolution;
            float Time;
            float Pad;
        };

        float Blob(float2 q, float2 c, float r)
        {
            float2 d = q - c;
            return exp(-dot(d, d) / (r * r));
        }

        // Flowing animated background in height-normalized coordinates (y in [-0.5, 0.5]).
        float3 Background(float2 q, float t)
        {
            float3 col = lerp(float3(0.030, 0.040, 0.110), float3(0.150, 0.050, 0.300),
                              saturate(q.y + 0.5 + 0.18 * sin(q.x * 1.1 + t * 0.55)));

            col += float3(0.08, 0.62, 0.98) * 0.85 *
                   Blob(q, float2(-2.30 + 0.55 * sin(t * 0.50), 0.17 * sin(t * 0.83 + 1.0)), 0.62);
            col += float3(0.98, 0.26, 0.72) * 0.85 *
                   Blob(q, float2(2.10 + 0.60 * sin(t * 0.43 + 2.0), 0.20 * sin(t * 0.71)), 0.68);
            col += float3(1.00, 0.62, 0.20) * 0.75 *
                   Blob(q, float2(0.25 + 0.95 * sin(t * 0.36 + 4.0), 0.12 * sin(t * 0.90 + 0.5)), 0.52);
            col += float3(0.42, 0.34, 1.00) * 0.80 *
                   Blob(q, float2(-0.80 + 0.80 * sin(t * 0.58 + 1.7), 0.22 * sin(t * 0.67 + 2.2)), 0.56);

            // Moving stripes make the refraction/edge distortion easy to see.
            float s1 = sin((q.x * 0.80 + q.y * 0.60) * 17.0 - t * 2.2);
            col += float3(0.80, 0.88, 1.00) * smoothstep(0.70, 0.97, s1) * 0.10;

            float s2 = sin((q.x * 0.55 - q.y * 0.85) * 9.0 + t * 1.3);
            col += float3(0.55, 0.75, 1.00) * smoothstep(0.86, 0.99, s2) * 0.12;

            return col;
        }

        float SdRoundBox(float2 p, float2 b, float r)
        {
            float2 d = abs(p) - b + r;
            return length(max(d, 0.0)) + min(max(d.x, d.y), 0.0) - r;
        }

        float2 SdGradient(float2 rel, float2 b, float r, float eps)
        {
            float gx = SdRoundBox(rel + float2(eps, 0.0), b, r) -
                       SdRoundBox(rel - float2(eps, 0.0), b, r);
            float gy = SdRoundBox(rel + float2(0.0, eps), b, r) -
                       SdRoundBox(rel - float2(0.0, eps), b, r);
            return normalize(float2(gx, gy) + 1e-9);
        }

        float3 CompositeGlass(float3 dst, float2 p, float2 center, float2 halfSize, float radius,
                              float refr, float t, float px, float shadowStrength)
        {
            float2 rel = p - center;
            float sd = SdRoundBox(rel, halfSize, radius);

            // Soft double drop shadow, pushed downward.
            float sdSh = SdRoundBox(rel - float2(0.0, 0.050), halfSize * 0.97, radius);
            float sdSh2 = SdRoundBox(rel - float2(0.0, 0.085), halfSize * 0.93, radius);
            float shadow = saturate((1.0 - smoothstep(-0.015, 0.11, sdSh)) * 0.55
                                  + (1.0 - smoothstep(-0.020, 0.22, sdSh2)) * 0.25) * shadowStrength;

            float aa = px * 1.25;
            float alpha = 1.0 - smoothstep(-aa, aa, sd);
            if (alpha <= 0.001)
                return dst * (1.0 - shadow);

            float d = max(-sd, 0.0);
            float bevel = min(halfSize.x, halfSize.y) * 0.62;
            float e = saturate(d / bevel);   // 0 at rim -> 1 at inner edge of bevel
            float rim = 1.0 - e;
            float bend = rim * rim;

            float2 g = SdGradient(rel, halfSize, radius, px * 2.0);

            // Flat interior slightly magnifies; the bevelled rim bends the lookup outward.
            float2 sampleP = center + rel * 0.93 + g * bend * refr;

            // Gentle liquid wobble inside the glass.
            sampleP += float2(sin(p.y * 23.0 + t * 2.6), cos(p.x * 9.5 + t * 1.8)) *
                       (0.0022 + bend * 0.006);

            // Frosted blur + chromatic dispersion (R/B sampled at slightly different offsets).
            float blurR = 0.002 + 0.008 * rim;
            float ca = refr * (0.095 * bend + 0.012);
            float2 bx = float2(0.7071, -0.7071) * blurR;

            float3 bgR = Background(sampleP + g * ca + bx, t) + Background(sampleP + g * ca - bx, t);
            float3 bgG = Background(sampleP - bx, t) + Background(sampleP + bx, t)
                       + 2.0 * Background(sampleP, t);
            float3 bgB = Background(sampleP - g * ca + bx, t) + Background(sampleP - g * ca - bx, t);
            float3 glass = float3(bgR.r * 0.5, bgG.g * 0.25, bgB.b * 0.5);

            // Frosted tint and vertical light gradient.
            float vert = saturate((rel.y + halfSize.y) / (2.0 * halfSize.y));
            float luma = dot(glass, float3(0.299, 0.587, 0.114));
            glass = lerp(glass, float3(luma, luma, luma), 0.07);
            glass *= lerp(1.14, 0.86, vert);
            glass += float3(0.030, 0.040, 0.065);

            // Rim highlights driven by the bevelled surface direction.
            float facing = saturate(dot(g, float2(-0.55, -0.83)));    // upper-left rim
            float facingBack = saturate(dot(g, float2(0.55, 0.83)));  // lower-right rim
            glass += float3(1.00, 1.00, 1.00) * pow(facing, 2.5) * rim * rim * 1.05;
            glass += float3(0.60, 0.74, 1.00) * pow(facingBack, 2.5) * rim * rim * 0.34;

            // Inner fresnel glow + crisp edge line.
            glass += float3(0.72, 0.84, 1.00) * rim * rim * 0.10;
            float edgeLine = exp(-d / (px * 1.6)) * (0.35 + 0.65 * facing);
            glass += float3(1.00, 1.00, 1.00) * edgeLine * 0.55;

            // Moving specular sheen sweeping across the glass.
            float sweep = sin(t * 0.85) * halfSize.x * 0.95;
            float diag = rel.x * 0.86 + rel.y * 0.50;
            float z = (diag - sweep) / (0.065 + halfSize.x * 0.015);
            float sheen = exp(-z * z);
            glass += float3(1.00, 1.00, 1.00) * sheen * (0.06 + 0.11 * e);

            float3 under = dst * (1.0 - shadow);
            return glass * alpha + under * (1.0 - alpha);
        }

        struct VSOut
        {
            float4 Position : SV_POSITION;
        };

        VSOut VSMain(uint id : SV_VertexID)
        {
            float2 uv = float2((id << 1) & 2, id & 2);
            VSOut o;
            o.Position = float4(uv * float2(2.0, -2.0) + float2(-1.0, 1.0), 0.0, 1.0);
            return o;
        }

        float4 PSMain(float4 position : SV_POSITION) : SV_TARGET
        {
            float2 p = (position.xy - 0.5 * Resolution) / Resolution.y;
            float invH = 1.0 / Resolution.y;
            float t = Time;

            float3 col = Background(p, t);

            // Floating glass droplets around the main pill.
            float2 c1 = float2(-2.28 + 0.10 * sin(t * 0.62 + 1.3), 0.06 * sin(t * 1.05));
            col = CompositeGlass(col, p, c1, float2(0.115, 0.115), 0.115, 0.115, t, invH, 0.7);

            float2 c2 = float2(2.22 + 0.12 * sin(t * 0.55 + 0.4), -0.04 + 0.07 * sin(t * 0.95 + 2.1));
            col = CompositeGlass(col, p, c2, float2(0.080, 0.080), 0.080, 0.075, t, invH, 0.6);

            float2 c3 = float2(1.86 + 0.08 * sin(t * 0.75 + 3.1), 0.11 * sin(t * 0.88 + 1.2));
            col = CompositeGlass(col, p, c3, float2(0.048, 0.048), 0.048, 0.045, t, invH, 0.5);

            // Main liquid glass pill, slowly bobbing and breathing.
            float2 center = float2(0.02 * sin(t * 0.72), 0.012 * sin(t * 1.15));
            float wobble = 1.0 + 0.03 * sin(t * 1.7);
            col = CompositeGlass(col, p, center, float2(1.58, 0.285 * wobble), 0.275 * wobble,
                                 0.17, t, invH, 1.0);

            return float4(saturate(col), 1.0);
        }
        """;

    private IntPtr _vertexShader;
    private IntPtr _pixelShader;
    private IntPtr _constantBuffer;
    private double _lastElapsed;
    private float _time;

    public bool Paused { get; set; }

    public void ResetAnimation()
    {
        _time = 0f;
        _lastElapsed = 0;
    }

    protected override void OnCreateResources(D3D11Context ctx)
    {
        _lastElapsed = 0;
        byte[] vs = D3D11Context.CompileShader(ShaderHlsl, "VSMain", "vs_4_0");
        byte[] ps = D3D11Context.CompileShader(ShaderHlsl, "PSMain", "ps_4_0");
        _vertexShader = ctx.CreateVertexShader(vs);
        _pixelShader = ctx.CreatePixelShader(ps);
        _constantBuffer = ctx.CreateBuffer<byte>(new byte[16], Com.D3D11_BIND_CONSTANT_BUFFER);
    }

    protected override void OnDestroyResources()
    {
        _vertexShader = _pixelShader = _constantBuffer = IntPtr.Zero;
    }

    protected override void OnDraw(D3D11Context ctx, PixelSize size, double elapsedSeconds)
    {
        double delta = Math.Max(0, elapsedSeconds - _lastElapsed);
        _lastElapsed = elapsedSeconds;
        if (!Paused)
            _time += (float)Math.Min(0.1, delta);

        Span<float> data = stackalloc float[4];
        data[0] = size.Width;
        data[1] = size.Height;
        data[2] = _time;
        data[3] = 0f;
        ctx.UpdateBuffer(_constantBuffer, MemoryMarshal.AsBytes(data));

        ctx.SetShaders(_vertexShader, _pixelShader);
        ctx.SetInputLayout(IntPtr.Zero);
        ctx.SetPrimitiveTopology(Com.D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        ctx.SetPixelConstantBuffer(_constantBuffer);
        ctx.Draw(3);
    }
}
