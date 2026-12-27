using System;
using System.Collections.Generic;
using System.Numerics;

namespace HexOrb.Gpu.Checkers;

/// <summary>
/// 棋盘底座与 121 个凹槽的网格生成，以及单位球体网格。
/// 顶点格式：pos(3) + normal(3) + color(4) = 10 float；索引 uint。
///
/// 底座造型：真正的六角星轮廓（按孔位六边形集合求外边界）+ 上沿倒角（bevel）+ 侧壁 + 底板；
/// 每个孔位是向内凹陷的碗形凹槽（亮边环 + 深色内壁 + 暗底）。
/// </summary>
public static class BoardGeometry
{
    /// <summary>棋盘顶点：位置 + 法线 + RGBA。</summary>
    public const int BoardStrideFloats = 10;

    private const float BaseThickness = 0.22f;
    private const float BevelSize = 0.06f;
    private const float HoleRadius = 0.30f;
    private const int HoleSegments = 20;

    // 顶面：温润象牙木色；倒角暖亮边；侧壁深胡桃木；凹槽近黑。
    private static readonly Vector4 TopColor = new(0.62f, 0.53f, 0.40f, 1f);
    private static readonly Vector4 TopEdgeColor = new(0.86f, 0.74f, 0.52f, 1f);
    private static readonly Vector4 SideColor = new(0.20f, 0.13f, 0.08f, 1f);
    private static readonly Vector4 BottomColor = new(0.10f, 0.07f, 0.05f, 1f);
    private static readonly Vector4 HoleColor = new(0.05f, 0.045f, 0.04f, 1f);
    private static readonly Vector4 HoleRimColor = new(0.22f, 0.18f, 0.13f, 1f);

    private static Vector2 To2D(Vector3 world) => new(world.X, world.Z);

    // ── 星形轮廓 ────────────────────────────────────────────────

    /// <summary>
    /// 六角星外轮廓：遍历孔位六边形并集，收集只出现一次的有向边（外边界），
    /// 再连成闭合折线，去掉共线点并保证逆时针（俯视）。
    /// </summary>
    private static List<Vector2> BuildStarOutline(Board board)
    {
        // 边去重：共享边会被两条相反方向的边抵消（内部边）。
        var edgeSet = new Dictionary<(long, long), (Vector2 A, Vector2 B)>();
        long Key(Vector2 p) => (long)MathF.Round(p.X * 10000f) * 100000L + (long)MathF.Round(p.Y * 10000f);

        void AddEdge(Vector2 a, Vector2 b)
        {
            var ka = Key(a); var kb = Key(b);
            if (ka == kb) return;
            if (edgeSet.Remove((kb, ka))) return; // 内部共享边抵消
            edgeSet[(ka, kb)] = (a, b);
        }

        foreach (var (q, r) in board.Coords)
        {
            Vector2 c = To2D(Board.AxialToWorld(q, r));
            var v = new Vector2[6];
            for (int i = 0; i < 6; i++)
            {
                float ang = MathF.PI / 2f + i * MathF.PI / 3f;
                v[i] = new Vector2(
                    c.X + MathF.Cos(ang) * Board.Spacing * 0.5f,
                    c.Y + MathF.Sin(ang) * Board.Spacing * 0.5f);
            }
            for (int i = 0; i < 6; i++) AddEdge(v[i], v[(i + 1) % 6]);
        }

        // 由边起点索引到边
        var starts = new Dictionary<long, (Vector2 A, Vector2 B)>();
        foreach (var kv in edgeSet)
            starts[Key(kv.Value.A)] = kv.Value;

        var outline = new List<Vector2>();
        if (starts.Count == 0) return outline;

        var start = starts.Values.GetEnumerator();
        start.MoveNext();
        var cur = start.Current;
        var first = cur.A;
        var guard = 0;
        do
        {
            outline.Add(cur.A);
            if (!starts.TryGetValue(Key(cur.B), out var nxt)) break;
            cur = nxt;
            if (++guard > 4000) break;
        } while (cur.A != first);

        // 去掉共线点
        var cleaned = new List<Vector2>(outline.Count);
        int n = outline.Count;
        for (int i = 0; i < n; i++)
        {
            Vector2 p0 = outline[(i - 1 + n) % n], p1 = outline[i], p2 = outline[(i + 1) % n];
            Vector2 d1 = Vector2.Normalize(p1 - p0), d2 = Vector2.Normalize(p2 - p1);
            if (Vector2.Dot(d1, d2) > 0.999f) continue;
            cleaned.Add(p1);
        }
        if (cleaned.Count < 3) return cleaned;

        // 保证逆时针（俯视，y=Z 平面）
        float area = 0;
        for (int i = 0; i < cleaned.Count; i++)
        {
            Vector2 a = cleaned[i], b = cleaned[(i + 1) % cleaned.Count];
            area += a.X * b.Y - b.X * a.Y;
        }
        if (area < 0) cleaned.Reverse();
        return cleaned;
    }

    /// <summary>各孔位的平面六边形单元（顶面铺装）。</summary>
    public static List<List<Vector2>> HoleCells(Board board)
    {
        var cells = new List<List<Vector2>>(board.Count);
        foreach (var (q, r) in board.Coords)
        {
            Vector2 c = To2D(Board.AxialToWorld(q, r));
            var cell = new List<Vector2>(6);
            for (int i = 0; i < 6; i++)
            {
                float ang = MathF.PI / 2f + i * MathF.PI / 3f;
                cell.Add(new Vector2(
                    c.X + MathF.Cos(ang) * Board.Spacing * 0.5f,
                    c.Y + MathF.Sin(ang) * Board.Spacing * 0.5f));
            }
            cells.Add(cell);
        }
        return cells;
    }

    // ── 棋盘网格 ────────────────────────────────────────────────

    /// <summary>生成棋盘网格（顶点 10 float：pos/normal/color；索引 uint）。</summary>
    public static (float[] Vertices, uint[] Indices) BuildBoard()
    {
        var board = new Board();
        var verts = new List<float>(16384);
        var indices = new List<uint>(8192);

        var outline = BuildStarOutline(board);
        var cells = HoleCells(board);

        // 1. 顶面：每个孔位六边形（暖白象牙色）
        foreach (var cell in cells)
            AddPolygonTop(verts, indices, cell, Board.SurfaceY, TopColor);

        // 2. 上沿倒角：沿轮廓向内收一条窄边，做出斜光边
        AddBevel(verts, indices, outline, Board.SurfaceY, TopEdgeColor);

        // 3. 侧壁 + 底板（真正星形轮廓）
        AddSideWall(verts, indices, outline, Board.SurfaceY, Board.SurfaceY - BaseThickness, SideColor);
        AddBottomCap(verts, indices, outline, Board.SurfaceY - BaseThickness, BottomColor);

        // 4. 孔位凹槽（碗形：亮边环 -> 深色内壁 -> 暗底）
        foreach (var cell in cells)
        {
            Vector2 c = CellCenter(cell);
            AddHoleBowl(verts, indices, c, Board.SurfaceY + 0.004f, HoleRadius);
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
            AddTriangle(indices, a, centerIndex, b);
        }
    }

    /// <summary>上沿倒角：轮廓向内收缩 BevelSize 形成的环形斜面。</summary>
    private static void AddBevel(List<float> verts, List<uint> indices, List<Vector2> outline, float y, Vector4 color)
    {
        int n = outline.Count;
        if (n < 3) return;
        Vector2 center = Vector2.Zero;
        foreach (var p in outline) center += p;
        center /= n;

        uint baseIndex = (uint)(verts.Count / BoardStrideFloats);
        for (int i = 0; i < n; i++)
        {
            Vector2 p = outline[i];
            Vector2 inward = center - p;
            float len = inward.Length();
            inward = len > 1e-5f ? inward / len : Vector2.Zero;
            Vector2 q = p + inward * BevelSize;
            Vector3 normal = Vector3.Normalize(new Vector3(inward.X, 0.9f, inward.Y));
            PushVertex(verts, new Vector3(p.X, y, p.Y), normal, color);
            PushVertex(verts, new Vector3(q.X, y, q.Y), Vector3.UnitY, color);
        }
        for (int i = 0; i < n; i++)
        {
            uint a = baseIndex + (uint)(i * 2);
            uint b = baseIndex + (uint)(((i + 1) % n) * 2);
            uint c = a + 1, d = b + 1;
            AddTriangle(indices, a, b, d);
            AddTriangle(indices, a, d, c);
        }
    }

    private static void AddSideWall(List<float> verts, List<uint> indices, List<Vector2> outline, float yTop, float yBottom, Vector4 color)
    {
        for (int i = 0; i < outline.Count; i++)
        {
            Vector2 p = outline[i];
            Vector2 q = outline[(i + 1) % outline.Count];
            uint baseIndex = (uint)(verts.Count / BoardStrideFloats);

            Vector3 n = Vector3.Normalize(new Vector3(q.Y - p.Y, 0, -(q.X - p.X)));
            PushVertex(verts, new Vector3(p.X, yTop, p.Y), n, color);
            PushVertex(verts, new Vector3(q.X, yTop, q.Y), n, color);
            PushVertex(verts, new Vector3(q.X, yBottom, q.Y), n, color);
            PushVertex(verts, new Vector3(p.X, yBottom, p.Y), n, color);

            AddTriangle(indices, baseIndex, baseIndex + 1, baseIndex + 2);
            AddTriangle(indices, baseIndex, baseIndex + 2, baseIndex + 3);
        }
    }

    private static void AddBottomCap(List<float> verts, List<uint> indices, List<Vector2> outline, float y, Vector4 color)
    {
        Vector2 center = Vector2.Zero;
        foreach (var p in outline) center += p;
        center /= outline.Count;

        uint baseIndex = (uint)(verts.Count / BoardStrideFloats);
        foreach (var p in outline)
            PushVertex(verts, new Vector3(p.X, y, p.Y), -Vector3.UnitY, color);
        PushVertex(verts, new Vector3(center.X, y, center.Y), -Vector3.UnitY, color);
        uint centerIndex = (uint)(verts.Count / BoardStrideFloats - 1);

        for (int i = 0; i < outline.Count; i++)
        {
            uint a = baseIndex + (uint)i;
            uint b = baseIndex + (uint)((i + 1) % outline.Count);
            AddTriangle(indices, a, b, centerIndex);
        }
    }

    /// <summary>
    /// 孔位凹槽：外圈浅色边环（rim），内壁斜向下收，底部近黑，模拟凹坑的阴影底。
    /// 顶点略高于顶面避免 z-fighting。
    /// </summary>
    private static void AddHoleBowl(List<float> verts, List<uint> indices, Vector2 center, float y, float radius)
    {
        // 边环（亮边 -> 暗内圈）
        uint rimStart = (uint)(verts.Count / BoardStrideFloats);
        for (int i = 0; i < HoleSegments; i++)
        {
            float ang = i * MathF.Tau / HoleSegments;
            float cx = MathF.Cos(ang), cz = MathF.Sin(ang);
            PushVertex(verts, new Vector3(center.X + cx * radius, y, center.Y + cz * radius), Vector3.UnitY, HoleRimColor);
            PushVertex(verts, new Vector3(center.X + cx * radius * 0.82f, y, center.Y + cz * radius * 0.82f), Vector3.UnitY, HoleColor);
        }
        for (int i = 0; i < HoleSegments; i++)
        {
            uint a = rimStart + (uint)(i * 2);
            uint b = rimStart + (uint)(((i + 1) % HoleSegments) * 2);
            uint c = a + 1, d = b + 1;
            AddTriangle(indices, a, b, d);
            AddTriangle(indices, a, d, c);
        }

        // 内壁（斜向下收的壁面）
        uint wallStart = (uint)(verts.Count / BoardStrideFloats);
        Vector4 wallBottom = new(0.02f, 0.02f, 0.02f, 1f);
        for (int i = 0; i < HoleSegments; i++)
        {
            float ang = i * MathF.Tau / HoleSegments;
            float cx = MathF.Cos(ang), cz = MathF.Sin(ang);
            Vector3 n = Vector3.Normalize(new Vector3(-cx * 0.7f, 0.7f, -cz * 0.7f));
            PushVertex(verts, new Vector3(center.X + cx * radius * 0.82f, y, center.Y + cz * radius * 0.82f), n, HoleColor);
            PushVertex(verts, new Vector3(center.X + cx * radius * 0.60f, y - 0.04f, center.Y + cz * radius * 0.60f), n, wallBottom);
        }
        for (int i = 0; i < HoleSegments; i++)
        {
            uint a = wallStart + (uint)(i * 2);
            uint b = wallStart + (uint)(((i + 1) % HoleSegments) * 2);
            uint c = a + 1, d = b + 1;
            AddTriangle(indices, a, b, d);
            AddTriangle(indices, a, d, c);
        }

        // 坑底（深色圆盘 + 中心一点微弱反光）
        uint capStart = (uint)(verts.Count / BoardStrideFloats);
        for (int i = 0; i < HoleSegments; i++)
        {
            float ang = i * MathF.Tau / HoleSegments;
            float cx = MathF.Cos(ang), cz = MathF.Sin(ang);
            PushVertex(verts, new Vector3(center.X + cx * radius * 0.60f, y - 0.04f, center.Y + cz * radius * 0.60f),
                Vector3.UnitY, wallBottom);
        }
        PushVertex(verts, new Vector3(center.X, y - 0.045f, center.Y), Vector3.UnitY, new Vector4(0.16f, 0.14f, 0.12f, 1f));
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
    /// 环形（落子提示用）：XZ 平面上的圆环，顶点为 pos(3)（单位半径 1，内径 innerScale）。
    /// </summary>
    public static (float[] Vertices, uint[] Indices) BuildRing(float innerScale, float outerScale, int segments)
    {
        var verts = new List<float>((segments + 1) * 2 * 3);
        for (int i = 0; i <= segments; i++)
        {
            float ang = i * MathF.Tau / segments;
            float cx = MathF.Cos(ang), cz = MathF.Sin(ang);
            verts.Add(cx * innerScale); verts.Add(0f); verts.Add(cz * innerScale);
            verts.Add(cx * outerScale); verts.Add(0f); verts.Add(cz * outerScale);
        }
        var indices = new List<uint>(segments * 6);
        for (int i = 0; i < segments; i++)
        {
            uint a = (uint)(i * 2);
            uint b = a + 1, c = a + 2, d = a + 3;
            indices.Add(a); indices.Add(c); indices.Add(b);
            indices.Add(b); indices.Add(c); indices.Add(d);
        }
        return (verts.ToArray(), indices.ToArray());
    }

    /// <summary>
    /// 生成单位球体（经纬度划分），顶点为 pos(3) + normal(3) = 6 float，索引 uint。
    /// </summary>
    public static (float[] Vertices, uint[] Indices) BuildSphere(int longitudeSegments = 32, int latitudeSegments = 20)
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
