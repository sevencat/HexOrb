using System;
using System.Collections.Generic;
using System.Numerics;

namespace HexOrb.Gpu.Checkers;

/// <summary>
/// 棋盘底座与 121 个凹槽的网格生成，以及单位球体网格。
/// 顶点格式：pos(3) + normal(3) + color(4) = 10 float；索引 uint。
/// </summary>
public static class BoardGeometry
{
    /// <summary>棋盘顶点：位置 + 法线 + RGBA。</summary>
    public const int BoardStrideFloats = 10;

    private const float BaseThickness = 0.18f;
    private const float HoleRadius = 0.30f;
    private const int HoleSegments = 12;

    private static readonly Vector4 TopColor = new(0.82f, 0.80f, 0.74f, 1f);
    private static readonly Vector4 SideColor = new(0.42f, 0.40f, 0.36f, 1f);
    private static readonly Vector4 HoleColor = new(0.16f, 0.15f, 0.14f, 1f);

    /// <summary>
    /// 星形孔位网格：每个孔位一个平面六边形单元（cells），外轮廓取所有单元的凸包（outline，
    /// 用于底座侧壁与底板）。六角星是凹多边形，凸包会覆盖 6 个凹角，但底座顶面由 cells 铺满，
    /// 视觉上仍是星形；侧壁沿凸包生成。
    /// </summary>
    public static void StarHexagons(out List<Vector2> outline, out List<List<Vector2>> cells)
    {
        var board = new Board();
        outline = new List<Vector2>();
        cells = new List<List<Vector2>>();

        // 外轮廓：取所有孔位六边形的顶点集合（去重）后做凸包。
        var corners = new HashSet<(float X, float Z)>();
        foreach (var (q, r) in board.Coords)
        {
            Vector2 c = To2D(Board.AxialToWorld(q, r));
            for (int i = 0; i < 6; i++)
            {
                float ang = MathF.PI / 2f + i * MathF.PI / 3f;
                corners.Add((c.X + MathF.Cos(ang) * Board.Spacing * 0.5f,
                             c.Y + MathF.Sin(ang) * Board.Spacing * 0.5f));
            }
        }

        outline.AddRange(ConvexHull(corners));

        foreach (var (q, r) in board.Coords)
        {
            Vector2 c = To2D(Board.AxialToWorld(q, r));
            var cell = new List<Vector2>(6);
            for (int i = 0; i < 6; i++)
            {
                float ang = MathF.PI / 2f + i * MathF.PI / 3f;
                cell.Add(new Vector2(c.X + MathF.Cos(ang) * Board.Spacing * 0.5f,
                                     c.Y + MathF.Sin(ang) * Board.Spacing * 0.5f));
            }
            cells.Add(cell);
        }
    }

    private static Vector2 To2D(Vector3 world) => new(world.X, world.Z);

    private static List<Vector2> ConvexHull(HashSet<(float X, float Z)> points)
    {
        var list = new List<Vector2>(points.Count);
        foreach (var (x, z) in points) list.Add(new Vector2(x, z));
        list.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));

        var hull = new List<Vector2>(list.Count * 2);
        // Andrew monotone chain
        foreach (var p in list)
        {
            while (hull.Count >= 2 && Cross(hull[^2], hull[^1], p) <= 0) hull.RemoveAt(hull.Count - 1);
            hull.Add(p);
        }
        int lower = hull.Count + 1;
        for (int i = list.Count - 2; i >= 0; i--)
        {
            var p = list[i];
            while (hull.Count >= lower && Cross(hull[^2], hull[^1], p) <= 0) hull.RemoveAt(hull.Count - 1);
            hull.Add(p);
        }
        hull.RemoveAt(hull.Count - 1);
        return hull;
    }

    private static float Cross(Vector2 o, Vector2 a, Vector2 b)
        => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);

    /// <summary>
    /// 生成棋盘底座（不透明）。返回顶点数组（每顶点 10 float）与 uint 索引。
    /// </summary>
    public static (float[] Vertices, uint[] Indices) BuildBoard()
    {
        var verts = new List<float>(4096);
        var indices = new List<uint>(1024);

        // 1. 顶层：每个孔位一个六边形（顶面）。凹槽由独立的深色圆盘绘制在顶层之上，
        //    这样不需要在六边形上开洞，避免多边形带洞的三角剖分。
        StarHexagons(out var outline, out var cells);

        foreach (var cell in cells)
        {
            AddPolygonTop(verts, indices, cell, Board.SurfaceY, TopColor);
        }

        // 2. 外轮廓侧壁 + 底板
        AddSideWall(verts, indices, outline, Board.SurfaceY, Board.SurfaceY - BaseThickness);
        AddBottomCap(verts, indices, outline, Board.SurfaceY - BaseThickness);

        // 3. 每个孔位的凹槽标记：略高于顶面的深色圆盘 + 半径略大的边环
        foreach (var cell in cells)
        {
            Vector2 c = CellCenter(cell);
            AddHoleDisc(verts, indices, c, Board.SurfaceY + 0.012f, HoleRadius, HoleColor);
        }

        return (verts.ToArray(), indices.ToArray());
    }

    private static Vector2 CellCenter(List<Vector2> cell)
    {
        Vector2 sum = Vector2.Zero;
        foreach (var p in cell) sum += p;
        return sum / cell.Count;
    }

    private static void AddPolygonTop(List<float> verts, List<uint> indices, List<Vector2> polygon, float y, Vector4 color)
    {
        uint baseIndex = (uint)(verts.Count / BoardStrideFloats);
        Vector2 center = CellCenter(polygon);
        for (int i = 0; i < polygon.Count; i++)
        {
            Vector2 p = polygon[i];
            PushVertex(verts, new Vector3(p.X, y, p.Y), Vector3.UnitY, color);
        }
        PushVertex(verts, new Vector3(center.X, y, center.Y), Vector3.UnitY, color);
        uint centerIndex = (uint)(verts.Count / BoardStrideFloats - 1);

        for (int i = 0; i < polygon.Count; i++)
        {
            uint a = baseIndex + (uint)i;
            uint b = baseIndex + (uint)((i + 1) % polygon.Count);
            // 逆时针（从上往下看）→ 与 UnitY 法线一致
            AddTriangle(indices, a, centerIndex, b);
        }
    }

    private static void AddSideWall(List<float> verts, List<uint> indices, List<Vector2> outline, float yTop, float yBottom)
    {
        for (int i = 0; i < outline.Count; i++)
        {
            Vector2 p = outline[i];
            Vector2 q = outline[(i + 1) % outline.Count];
            uint baseIndex = (uint)(verts.Count / BoardStrideFloats);

            Vector3 n = Vector3.Normalize(new Vector3(q.Y - p.Y, 0, -(q.X - p.X)));
            PushVertex(verts, new Vector3(p.X, yTop, p.Y), n, SideColor);
            PushVertex(verts, new Vector3(q.X, yTop, q.Y), n, SideColor);
            PushVertex(verts, new Vector3(q.X, yBottom, q.Y), n, SideColor);
            PushVertex(verts, new Vector3(p.X, yBottom, p.Y), n, SideColor);

            AddTriangle(indices, baseIndex, baseIndex + 1, baseIndex + 2);
            AddTriangle(indices, baseIndex, baseIndex + 2, baseIndex + 3);
        }
    }

    private static void AddBottomCap(List<float> verts, List<uint> indices, List<Vector2> outline, float y)
    {
        Vector2 center = Vector2.Zero;
        foreach (var p in outline) center += p;
        center /= outline.Count;

        uint baseIndex = (uint)(verts.Count / BoardStrideFloats);
        foreach (var p in outline)
            PushVertex(verts, new Vector3(p.X, y, p.Y), -Vector3.UnitY, SideColor);
        PushVertex(verts, new Vector3(center.X, y, center.Y), -Vector3.UnitY, SideColor);
        uint centerIndex = (uint)(verts.Count / BoardStrideFloats - 1);

        for (int i = 0; i < outline.Count; i++)
        {
            uint a = baseIndex + (uint)i;
            uint b = baseIndex + (uint)((i + 1) % outline.Count);
            AddTriangle(indices, a, b, centerIndex);
        }
    }

    /// <summary>
    /// 凹槽标记：一个略高于棋盘顶面的深色圆盘（外圈更暗的边环），视觉上是凹坑。
    /// </summary>
    private static void AddHoleDisc(List<float> verts, List<uint> indices, Vector2 center, float y, float radius, Vector4 color)
    {
        // 边环
        uint ringStart = (uint)(verts.Count / BoardStrideFloats);
        Vector4 ringColor = new Vector4(color.X * 0.55f, color.Y * 0.55f, color.Z * 0.55f, 1f);
        for (int i = 0; i < HoleSegments; i++)
        {
            float ang = i * MathF.Tau / HoleSegments;
            float cx = MathF.Cos(ang), cz = MathF.Sin(ang);
            PushVertex(verts, new Vector3(center.X + cx * radius, y, center.Y + cz * radius), Vector3.UnitY, ringColor);
            PushVertex(verts, new Vector3(center.X + cx * radius * 0.78f, y, center.Y + cz * radius * 0.78f), Vector3.UnitY, color);
        }
        for (int i = 0; i < HoleSegments; i++)
        {
            uint a = ringStart + (uint)(i * 2);
            uint b = ringStart + (uint)(((i + 1) % HoleSegments) * 2);
            uint c = a + 1;
            uint d = b + 1;
            AddTriangle(indices, a, b, d);
            AddTriangle(indices, a, d, c);
        }

        // 内盘
        uint capStart = (uint)(verts.Count / BoardStrideFloats);
        for (int i = 0; i < HoleSegments; i++)
        {
            float ang = i * MathF.Tau / HoleSegments;
            float cx = MathF.Cos(ang), cz = MathF.Sin(ang);
            PushVertex(verts, new Vector3(center.X + cx * radius * 0.78f, y, center.Y + cz * radius * 0.78f), Vector3.UnitY, color);
        }
        PushVertex(verts, new Vector3(center.X, y, center.Y), Vector3.UnitY, color);
        uint centerIndex = (uint)(verts.Count / BoardStrideFloats - 1);
        for (int i = 0; i < HoleSegments; i++)
        {
            uint a = capStart + (uint)i;
            uint b = capStart + (uint)((i + 1) % HoleSegments);
            AddTriangle(indices, a, b, centerIndex);
        }
    }

    private static void PushVertex(List<float> verts, Vector3 pos, Vector3 normal, Vector4 color)
    {
        verts.Add(pos.X); verts.Add(pos.Y); verts.Add(pos.Z);
        verts.Add(normal.X); verts.Add(normal.Y); verts.Add(normal.Z);
        verts.Add(color.X); verts.Add(color.Y); verts.Add(color.Z); verts.Add(color.W);
    }

    private static void AddTriangle(List<uint> indices, uint a, uint b, uint c)
    {
        indices.Add(a); indices.Add(b); indices.Add(c);
    }

    /// <summary>
    /// 生成单位球体（经纬度划分），顶点为 pos(3) + normal(3) = 6 float，索引 uint。
    /// </summary>
    public static (float[] Vertices, uint[] Indices) BuildSphere(int longitudeSegments = 24, int latitudeSegments = 16)
    {
        var verts = new List<float>((longitudeSegments + 1) * (latitudeSegments + 1) * 6);
        var indices = new List<uint>(longitudeSegments * latitudeSegments * 6);

        for (int lat = 0; lat <= latitudeSegments; lat++)
        {
            float theta = MathF.PI * lat / latitudeSegments;
            float sinTheta = MathF.Sin(theta);
            float cosTheta = MathF.Cos(theta);
            for (int lon = 0; lon <= longitudeSegments; lon++)
            {
                float phi = MathF.Tau * lon / longitudeSegments;
                var p = new Vector3(sinTheta * MathF.Cos(phi), cosTheta, sinTheta * MathF.Sin(phi));
                verts.Add(p.X); verts.Add(p.Y); verts.Add(p.Z);
                verts.Add(p.X); verts.Add(p.Y); verts.Add(p.Z);
            }
        }

        int ring = longitudeSegments + 1;
        for (int lat = 0; lat < latitudeSegments; lat++)
        {
            for (int lon = 0; lon < longitudeSegments; lon++)
            {
                uint a = (uint)(lat * ring + lon);
                uint b = a + 1;
                uint c = a + (uint)ring;
                uint d = c + 1;
                indices.Add(a); indices.Add(c); indices.Add(b);
                indices.Add(b); indices.Add(c); indices.Add(d);
            }
        }

        return (verts.ToArray(), indices.ToArray());
    }
}
