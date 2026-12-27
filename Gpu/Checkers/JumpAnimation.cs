using System;
using System.Collections.Generic;
using System.Numerics;

namespace HexOrb.Gpu.Checkers;

/// <summary>
/// 棋子跳跃动画时间线：每一跳沿抛物线
///   Y(t) = Y0 + R + 4H · t(1-t)
/// 水平方向线性插值；多段连续跳跃按段依次衔接，段间用 smoothstep 缓动。
/// </summary>
public sealed class JumpAnimation
{
    /// <summary>单跳腾空高度 H（世界单位）。</summary>
    public float JumpHeight { get; set; } = 0.9f;

    /// <summary>单跳时长（秒）。</summary>
    public float JumpDuration { get; set; } = 0.55f;

    private readonly List<Vector3> _points = new(); // 各段端点（不含高度）
    private float _elapsed;
    private float _total;

    public bool IsPlaying => _total > 0f && _elapsed < _total;

    /// <summary>起点孔位世界坐标（含棋子中心高度）。</summary>
    public Vector3 From { get; private set; }

    /// <summary>终点孔位世界坐标（含棋子中心高度）。</summary>
    public Vector3 To { get; private set; }

    /// <summary>按路径（孔位中心列表，至少 2 个）开始一次多段连跳动画。</summary>
    public void Play(IReadOnlyList<Vector3> path, float jumpHeight, float jumpDuration)
    {
        _points.Clear();
        _elapsed = 0f;
        _total = 0f;
        if (path == null || path.Count < 2) return;

        JumpHeight = jumpHeight;
        JumpDuration = Math.Max(0.01f, jumpDuration);
        for (int i = 0; i < path.Count; i++)
            _points.Add(path[i]);
        From = path[0];
        To = path[^1];
        _total = (_points.Count - 1) * JumpDuration;
        _elapsed = 0f;
    }

    /// <summary>推进动画时间。</summary>
    public void Update(float deltaSeconds)
    {
        if (!IsPlaying) return;
        _elapsed = Math.Min(_total, _elapsed + Math.Max(0f, deltaSeconds));
    }

    /// <summary>当前棋子世界坐标（含 Y 方向抛物线腾空）。</summary>
    public Vector3 Evaluate()
    {
        if (_points.Count < 2) return From;

        int segments = _points.Count - 1;
        if (_elapsed >= _total)
            return _points[^1];

        float t = _elapsed / JumpDuration;
        int segment = Math.Min((int)t, segments - 1);
        float local = t - segment;

        Vector3 a = _points[segment];
        Vector3 b = _points[segment + 1];
        // 水平线性插值 + 段间 smoothstep 缓动（起跳/落地更自然）
        float eased = local * local * (3f - 2f * local);
        float x = a.X + (b.X - a.X) * eased;
        float z = a.Z + (b.Z - a.Z) * eased;
        float baseY = a.Y + (b.Y - a.Y) * eased;

        // 抛物线：4H·t(1-t)，t=0/1 时回到基准高度
        float y = baseY + 4f * JumpHeight * local * (1f - local);
        return new Vector3(x, y, z);
    }
}
