using System;
using System.Numerics;

namespace HexOrb.Gpu.Checkers;

/// <summary>
/// 轨道相机：右键拖拽绕棋盘中心旋转（Orbit），滚轮缩放距离（Zoom）。
/// ViewProj 采用 System.Numerics 的行向量约定（View * Proj，直接上传不转置）。
/// </summary>
public sealed class Camera
{
    public float Yaw { get; set; } = 0.65f;
    public float Pitch { get; set; } = 0.72f;
    public float Distance { get; set; } = 15.5f;
    public float MinDistance { get; private set; } = 5f;
    public float MaxDistance { get; private set; } = 40f;
    public Vector3 Target { get; set; } = new(0f, 0.2f, 0f);

    public Vector3 Position => Target + new Vector3(
        MathF.Cos(Pitch) * MathF.Sin(Yaw),
        MathF.Sin(Pitch),
        MathF.Cos(Pitch) * MathF.Cos(Yaw)) * Distance;

    public Matrix4x4 View => Matrix4x4.CreateLookAt(Position, Target, Vector3.UnitY);

    public Matrix4x4 Projection(float aspect) =>
        Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 4f, aspect, 0.1f, 200f);

    public Matrix4x4 ViewProj(float aspect) => View * Projection(aspect);

    public void Orbit(float deltaYaw, float deltaPitch)
    {
        Yaw += deltaYaw;
        Pitch = Math.Clamp(Pitch + deltaPitch, 0.12f, 1.45f);
    }

    public void Zoom(float delta)
    {
        Distance = Math.Clamp(Distance * MathF.Pow(0.9f, delta), MinDistance, MaxDistance);
    }
}
