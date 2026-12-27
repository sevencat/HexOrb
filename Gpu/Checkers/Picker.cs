using System;
using System.Numerics;

namespace HexOrb.Gpu.Checkers;

/// <summary>3D 射线。</summary>
public struct Ray3D
{
    public Vector3 Origin;
    public Vector3 Direction;
}

/// <summary>
/// 屏幕坐标到棋盘的射线拾取（3d 跳棋.md 技术点三）：
/// 屏幕 → NDC → 世界射线 → 球体求交（选最近的棋子）/ 棋盘平面求交 + Cube Rounding（选最近孔位）。
/// </summary>
public static class Picker
{
    /// <summary>把控件本地屏幕像素坐标反投影为世界空间射线。</summary>
    public static Ray3D ScreenPointToRay(
        float mouseX, float mouseY, float viewportWidth, float viewportHeight, Matrix4x4 viewProj)
    {
        if (viewportWidth <= 0 || viewportHeight <= 0)
            return new Ray3D { Origin = Vector3.Zero, Direction = -Vector3.UnitZ };

        // OpenGL 的 NDC：y 向上，屏幕坐标 y 向下，需要翻转。
        float ndcX = 2f * mouseX / viewportWidth - 1f;
        float ndcY = 1f - 2f * mouseY / viewportHeight;

        if (!Matrix4x4.Invert(viewProj, out Matrix4x4 invViewProj))
            return new Ray3D { Origin = Vector3.Zero, Direction = -Vector3.UnitZ };

        Vector4 nearH = Vector4.Transform(new Vector4(ndcX, ndcY, -1f, 1f), invViewProj);
        Vector4 farH = Vector4.Transform(new Vector4(ndcX, ndcY, 1f, 1f), invViewProj);

        Vector3 pNear = new(nearH.X / nearH.W, nearH.Y / nearH.W, nearH.Z / nearH.W);
        Vector3 pFar = new(farH.X / farH.W, farH.Y / farH.W, farH.Z / farH.W);

        return new Ray3D
        {
            Origin = pNear,
            Direction = Vector3.Normalize(pFar - pNear)
        };
    }

    /// <summary>射线与球体求交，返回最近交点距离 t；未击中返回 float.MaxValue。</summary>
    public static float IntersectRaySphere(Ray3D ray, Vector3 center, float radius)
    {
        Vector3 l = center - ray.Origin;
        float tca = Vector3.Dot(l, ray.Direction);
        if (tca < 0) return float.MaxValue;

        float d2 = Vector3.Dot(l, l) - tca * tca;
        float r2 = radius * radius;
        if (d2 > r2) return float.MaxValue;

        float thc = MathF.Sqrt(r2 - d2);
        float t = tca - thc;
        return t < 0 ? float.MaxValue : t;
    }

    /// <summary>射线与水平面 Y = planeY 求交，返回命中点；射线平行于平面或背向时返回 false。</summary>
    public static bool IntersectRayPlaneY(Ray3D ray, float planeY, out Vector3 hit)
    {
        hit = default;
        if (MathF.Abs(ray.Direction.Y) < 1e-5f) return false;
        float t = (planeY - ray.Origin.Y) / ray.Direction.Y;
        if (t < 0) return false;
        hit = ray.Origin + t * ray.Direction;
        return true;
    }

    /// <summary>
    /// 命中点反算最近合法孔位索引；命中点到孔位中心距离需小于 <see cref="Board.HolePickRadius"/>。
    /// </summary>
    public static bool TryFindHole(Board board, Vector3 hit, out int holeIndex)
    {
        holeIndex = -1;
        var (qf, rf) = Board.WorldToAxial(hit.X, hit.Z);
        var (q, r) = Board.CubeRound(qf, rf);
        int index = board.IndexOf(q, r);
        if (index < 0) return false;

        Vector3 center = Board.AxialToWorld(q, r);
        float dx = hit.X - center.X;
        float dz = hit.Z - center.Z;
        if (dx * dx + dz * dz > Board.HolePickRadius * Board.HolePickRadius) return false;

        holeIndex = index;
        return true;
    }
}
