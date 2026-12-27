using System;
using System.Collections.Generic;
using System.Numerics;

namespace HexOrb.Gpu.Checkers;

/// <summary>
/// 六角星（大卫之星）棋盘拓扑：轴向坐标 (q, r) 的 121 个合法孔位，以及逻辑坐标与世界坐标
/// 的双向映射。渲染与规则都通过这里查表。
///
/// 孔位集合 = 半径 4 的中心六边形（61 孔） + 6 个星角尖端三角形（每角 10 孔） = 121 孔：
///   中心六边形：|q| ≤ 4 且 |r| ≤ 4 且 |q + r| ≤ 4
///   星角三角形：顶点为六边形角点 4·d（d 为 6 个轴向单位向量），沿六边形两条边向内延伸 3 步，
///               共 10 个孔位（边长 4 的等边三角形）。
/// </summary>
public sealed class Board
{
    /// <summary>孔位间距（世界单位）。</summary>
    public const float Spacing = 1.0f;

    /// <summary>棋盘表面高度 Y0（凹槽所在平面）。</summary>
    public const float SurfaceY = 0.0f;

    /// <summary>棋子半径，棋子底部刚好嵌入凹槽。</summary>
    public const float PieceRadius = 0.36f;

    /// <summary>落点判定半径：射线落点到孔位中心的距离小于该值才算有效。</summary>
    public const float HolePickRadius = 0.45f;

    /// <summary>棋盘孔位总数（与 3d 跳棋.md 一致）。</summary>
    public const int ExpectedHoleCount = 121;

    /// <summary>6 个轴向单位方向。</summary>
    private static readonly (int Q, int R)[] Directions =
    [
        (1, 0), (0, 1), (-1, 1), (-1, 0), (0, -1), (1, -1)
    ];

    private readonly Dictionary<(int Q, int R), int> _indexByCoord = new();
    private readonly List<(int Q, int R)> _coords = new();
    private readonly Dictionary<int, List<int>> _neighbors = new();

    public int Count => _coords.Count;
    public IReadOnlyList<(int Q, int R)> Coords => _coords;

    /// <summary>
    /// 6 个星角（每角 10 孔）的孔位索引组，顺序与 <see cref="Directions"/> 一致：
    /// 第 k 组对应把基准臂旋转 k 次（每次 60°）得到的 10 个孔。
    /// </summary>
    public IReadOnlyList<int[]> StarArmHoles { get; private set; } = Array.Empty<int[]>();

    public Board()
    {
        BuildStar();
        BuildNeighbors();
    }

    private void BuildStar()
    {
        var set = new HashSet<(int Q, int R)>();

        // 中心六边形，半径 4：61 孔。
        for (int q = -4; q <= 4; q++)
        {
            for (int r = -4; r <= 4; r++)
            {
                if (Math.Abs(q + r) > 4) continue;
                set.Add((q, r));
            }
        }

        // 6 个星角三角形：每个 10 孔（4+3+2+1），贴附在中心六边形的 6 条边上（每条边 4 个外侧孔位）。
        // 基准臂（方向 +q 一侧）：apex (5,-4) 沿 (1,0)、(0,1) 展开 i+j ≤ 3，共 10 孔；
        // 其余 5 个臂由轴向坐标 60° 旋转 (q, r) → (-r, q + r) 得到。并集 = 61 + 60 = 121。
        var arm = new List<(int Q, int R)>();
        for (int i = 0; i <= 3; i++)
        {
            for (int j = 0; j <= 3 - i; j++)
                arm.Add((5 + i, -4 + j));
        }
        for (int k = 0; k < 6; k++)
        {
            foreach (var (q, r) in arm)
            {
                var (rq, rr) = (q, r);
                for (int t = 0; t < k; t++)
                    (rq, rr) = (-rr, rq + rr);
                set.Add((rq, rr));
            }
        }

        // 固定顺序：先按 r 再按 q，保证索引稳定。
        var ordered = new List<(int Q, int R)>(set);
        ordered.Sort((a, b) => a.R != b.R ? a.R.CompareTo(b.R) : a.Q.CompareTo(b.Q));
        foreach (var c in ordered)
        {
            _indexByCoord[c] = _coords.Count;
            _coords.Add(c);
        }

        // 记录每个星角（10 孔）的索引，用于初始化棋子阵营与胜负判定。
        var arms = new List<int[]>(6);
        for (int k = 0; k < 6; k++)
        {
            var armHoles = new List<int>(10);
            foreach (var (q, r) in arm)
            {
                var (rq, rr) = (q, r);
                for (int t = 0; t < k; t++)
                    (rq, rr) = (-rr, rq + rr);
                armHoles.Add(_indexByCoord[(rq, rr)]);
            }
            arms.Add(armHoles.ToArray());
        }
        StarArmHoles = arms;
    }

    private void BuildNeighbors()
    {
        for (int i = 0; i < _coords.Count; i++)
        {
            var (q, r) = _coords[i];
            var list = new List<int>(6);
            foreach (var (dq, dr) in Directions)
            {
                if (_indexByCoord.TryGetValue((q + dq, r + dr), out int j))
                    list.Add(j);
            }
            _neighbors[i] = list;
        }
    }

    public int IndexOf(int q, int r) => _indexByCoord.TryGetValue((q, r), out int i) ? i : -1;

    public (int Q, int R) CoordOf(int index) => _coords[index];

    public IReadOnlyList<int> Neighbors(int index) => _neighbors[index];

    /// <summary>孔位 index 的世界坐标（孔位中心的 x/z，y = 凹槽表面）。</summary>
    public static Vector3 AxialToWorld(int q, int r)
        => new(Spacing * (q + r * 0.5f), SurfaceY, Spacing * (MathF.Sqrt(3f) * 0.5f * r));

    /// <summary>孔位 index 的世界坐标（棋子中心高度 Y0 + R）。</summary>
    public Vector3 HoleCenter(int index)
    {
        var (q, r) = _coords[index];
        Vector3 w = AxialToWorld(q, r);
        return new Vector3(w.X, SurfaceY + PieceRadius, w.Z);
    }

    /// <summary>世界坐标 (x, z) 反算浮点轴向坐标 (q, r)。</summary>
    public static (float Q, float R) WorldToAxial(float x, float z)
    {
        float r = z * 2f / (MathF.Sqrt(3f) * Spacing);
        float q = x / Spacing - r * 0.5f;
        return (q, r);
    }

    /// <summary>六边形取整（Cube Rounding）：浮点轴向坐标取整到最近的整数孔位。</summary>
    public static (int Q, int R) CubeRound(float q, float r)
    {
        float x = q;
        float z = r;
        float y = -q - r;

        int rx = (int)MathF.Round(x);
        int ry = (int)MathF.Round(y);
        int rz = (int)MathF.Round(z);

        float dx = MathF.Abs(rx - x);
        float dy = MathF.Abs(ry - y);
        float dz = MathF.Abs(rz - z);

        if (dx > dy && dx > dz)
            rx = -ry - rz;
        else if (dy > dz)
            ry = -rx - rz;
        else
            rz = -rx - ry;

        return (rx, rz);
    }
}
