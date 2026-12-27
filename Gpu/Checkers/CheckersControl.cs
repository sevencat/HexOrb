using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using HexOrb.Gpu.Angle;
using AwAUI;
using AwAUI.Platform;

namespace HexOrb.Gpu.Checkers;

/// <summary>
/// 3D 跳棋控件：继承 <see cref="AngleControl"/>，用 GLES 3.0 渲染六角星棋盘与 60 颗玻璃珠棋子。
/// 渲染 Pass 顺序：棋盘底座（不透明，写深度）→ 棋子（混合、按相机距离远→近排序、实例化一次提交）。
/// 交互：右键拖拽 Orbit、滚轮缩放、左键拾取棋子/空孔（配合 <see cref="GameState"/> 行动）。
/// </summary>
public sealed class CheckersControl : AngleControl
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PieceInstanceData
    {
        public Vector3 WorldPos; // location = 2
        public Vector4 Color;    // location = 3（xyz 颜色，w 高亮/脉冲强度）
    }

    private const int InstanceStride = 28; // 7 floats
    private const int MaxPieces = GameState.PieceCount;

    private readonly Board _board = new();
    private readonly Camera _camera = new();
    private readonly GameState _game;
    private int _viewportWidth = 900;
    private int _viewportHeight = 640;

    private uint _pieceProgram;
    private uint _boardProgram;
    private uint _hintProgram;
    private uint _hintVao, _hintVbo, _hintEbo;
    private int _hintIndexCount;
    private int _hintViewProjLocation;
    private int _hintCenterLocation;
    private int _hintRadiusLocation;
    private int _hintColorLocation;
    private int _hintTimeLocation;
    private uint _sphereVao, _sphereVbo, _sphereEbo;
    private uint _boardVao, _boardVbo, _boardEbo;
    private uint _instanceVbo;
    private int _sphereIndexCount;
    private int _boardIndexCount;
    private int _pieceRadiusLocation;
    private int _pieceViewProjLocation;
    private int _pieceCameraLocation;
    private int _pieceLightLocation;
    private int _pieceTimeLocation;
    private int _boardViewProjLocation;
    private int _boardLightLocation;

    private PieceInstanceData[] _instances = Array.Empty<PieceInstanceData>();
    private int _instanceCount;
    private int _drawCalls;

    // 可重用的排序比较器（避免每帧分配）
    private float _sortCamX, _sortCamY, _sortCamZ;
    private readonly Comparison<PieceInstanceData> _farToNear;

    // 拖拽相机
    private bool _orbiting;
    private float _lastPointerX;
    private float _lastPointerY;


    // 选子与落子状态
    private int _selectedPiece = -1;
    private readonly List<int> _moveTargets = new();
    private Faction _currentTurn = Faction.Red;

    // 6 阵营主色：高饱和、彼此区分明显（红/橙/黄/绿/青/紫）
    private static readonly Vector4[] FactionColors =
    [
        new(0.86f, 0.14f, 0.20f, 0f), new(0.95f, 0.45f, 0.08f, 0f), new(0.92f, 0.78f, 0.10f, 0f),
        new(0.16f, 0.68f, 0.28f, 0f), new(0.10f, 0.55f, 0.86f, 0f), new(0.52f, 0.28f, 0.82f, 0f)
    ];

    public CheckersControl()
    {
        _game = new GameState(_board);
        _farToNear = CompareFarToNear;
        _instances = new PieceInstanceData[MaxPieces];
        _instanceCount = MaxPieces;

        // GpuViewport 自身即可接收指针/滚轮事件，坐标相对 viewport 本地像素。
        Viewport.OnPointerDown = e =>
        {
            var p = ToLocal(e.Position.X, e.Position.Y);
            PointerButtons b = e.Buttons;
            if ((b & PointerButtons.Right) != 0)
                BeginOrbit(p.X, p.Y);
            else if ((b & PointerButtons.Left) != 0)
                OnPrimaryClick(p.X, p.Y);
        };
        Viewport.OnPointerMove = e =>
        {
            if (_orbiting)
            {
                var p = ToLocal(e.Position.X, e.Position.Y);
                OrbitTo(p.X, p.Y);
            }
        };
        Viewport.OnPointerUp = e =>
        {
            if ((e.Buttons & PointerButtons.Right) == 0) EndOrbit();
        };
        Viewport.OnWheel = e => OnWheel((float)e.DeltaY);
    }

    public Camera Camera => _camera;
    public Board Board => _board;
    public GameState Game => _game;

    /// <summary>本帧实例化 draw call 次数（正常应为 1）。</summary>
    public int DrawCalls => _drawCalls;

    public int InstanceCount => _instanceCount;

    public bool IsOrbiting => _orbiting;

    /// <summary>当前渲染视口像素尺寸（拾取用）。默认 900×640，渲染帧开始时更新为 GpuViewport 的实际尺寸。</summary>
    public int ViewportWidth => _viewportWidth;
    public int ViewportHeight => _viewportHeight;

    public int SelectedPiece => _selectedPiece;

    public Faction CurrentTurn => _currentTurn;

    public IReadOnlyList<int> MoveTargets => _moveTargets;

    /// <summary>选子/落子/回合/胜负变化后触发，供页面刷新状态栏。</summary>
    public event EventHandler? StateChanged;

    public bool HasWinner => _game.Winner != null;

    public string WinnerText => _game.Winner is { } w ? w.ToString() : "";

    private void RaiseStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);

    // ── 相机交互 ────────────────────────────────────────────────

    public void BeginOrbit(float x, float y)
    {
        _orbiting = true;
        _lastPointerX = x;
        _lastPointerY = y;
    }

    public void OrbitTo(float x, float y)
    {
        float dx = x - _lastPointerX;
        float dy = y - _lastPointerY;
        _lastPointerX = x;
        _lastPointerY = y;
        _camera.Orbit(-dx * 0.008f, dy * 0.008f);
    }

    public void EndOrbit() => _orbiting = false;

    public void OnWheel(float deltaY) => _camera.Zoom(deltaY > 0 ? 1f : -1f);

    /// <summary>测试/调试用：直接选中指定棋子（等价于点击到该棋子）。</summary>
    public void SelectForTest(int pieceIndex) => SelectOrMove(pieceIndex, -1);

    // ── 左键拾取 ────────────────────────────────────────────────

    /// <summary>左键点击（viewport 本地像素坐标）：先打棋子，再打棋盘孔位。</summary>
    public void OnPrimaryClick(float x, float y)
    {
        int hitPiece = PickPieceAt(x, y);
        if (hitPiece >= 0)
        {
            SelectOrMove(hitPiece, -1);
            return;
        }

        if (PickHoleAt(x, y, out int hole))
            SelectOrMove(-1, hole);
    }

    /// <summary>屏幕点（viewport 本地像素）命中的最近棋子索引；未命中返回 -1。</summary>
    public int PickPieceAt(float x, float y)
    {
        Ray3D ray = MakeRay(x, y);
        return PickPiece(ray);
    }

    /// <summary>屏幕点（viewport 本地像素）命中的棋盘孔位；带 0.45·d 容差。</summary>
    public bool PickHoleAt(float x, float y, out int hole)
    {
        hole = -1;
        Ray3D ray = MakeRay(x, y);
        if (!Picker.IntersectRayPlaneY(ray, Board.SurfaceY, out Vector3 hit)) return false;
        return Picker.TryFindHole(_board, hit, out hole);
    }

    /// <summary>
    /// 把 GpuViewport 的指针坐标（窗口客户区逻辑坐标）换算为视口本地逻辑坐标。
    /// 实测：150% DPI 下窗口客户区 1100x720、视口元素 BoundingRect=[31,110,900x640]，
    /// OnPointerDown 收到的坐标是客户区坐标（未减视口原点）。
    /// </summary>
    private (float X, float Y) ToLocal(float x, float y)
    {
        if (TryGetViewportBounds(out float ox, out float oy, out _, out _))
        {
            float lx = x - ox, ly = y - oy;
            return (lx, ly);
        }
        return (x, y);
    }

    private Ray3D MakeRay(float x, float y)
    {
        // x,y 已经是视口本地逻辑坐标（0..900 / 0..640 空间），归一化用逻辑尺寸 Viewport.Width/Height。
        float lw = Viewport.Width ?? 0f, lh = Viewport.Height ?? 0f;
        float w = lw > 0 ? lw : _viewportWidth;
        float h = lh > 0 ? lh : _viewportHeight;
        if (w <= 0 || h <= 0) w = h = 1f;
        return Picker.ScreenPointToRay(x, y, w, h, _camera.ViewProj(w / h));
    }

    protected override void OnRender(PixelSize size, TimeSpan timestamp)
    {
        _viewportWidth = Math.Max(1, size.Width);
        _viewportHeight = Math.Max(1, size.Height);
        base.OnRender(size, timestamp);
    }

    private int PickPiece(Ray3D ray)
    {
        int best = -1;
        float bestT = float.MaxValue;
        for (int i = 0; i < _game.Pieces.Count; i++)
        {
            Vector3 center = _board.HoleCenter(_game.Pieces[i].Hole);
            float t = Picker.IntersectRaySphere(ray, center, Board.PieceRadius);
            if (t < bestT) { bestT = t; best = i; }
        }
        return best;
    }

    private void SelectOrMove(int piece, int hole)
    {
        // 已选中己方棋子且点击了合法目标孔位 → 执行移动
        if (_selectedPiece >= 0 && hole >= 0 && _moveTargets.Contains(hole))
        {
            var move = FindMove(_selectedPiece, hole);
            if (move != null)
            {
                _game.Apply(move);
                ClearSelection();
                AdvanceTurn();
                RaiseStateChanged();
                return;
            }
        }

        // 点击己方棋子 → 选中并显示其合法目标
        if (piece >= 0 && _game.IsOwnedBy(piece, _currentTurn))
        {
            _selectedPiece = piece;
            _moveTargets.Clear();
            foreach (var mv in _game.LegalMoves(piece))
                if (!_moveTargets.Contains(mv.To)) _moveTargets.Add(mv.To);
            RaiseStateChanged();
            return;
        }

        // 点到别处 / 对方棋子 → 取消选择
        ClearSelection();
    }

    private Move? FindMove(int piece, int target)
    {
        // 优先选择跳得最远的合法移动（JumpPaths 已按路径长度降序）。
        Move? best = null;
        foreach (var mv in _game.LegalMoves(piece))
        {
            if (mv.To != target) continue;
            if (best == null || mv.Path.Length > best.Path.Length) best = mv;
        }
        return best;
    }

    private void ClearSelection()
    {
        bool had = _selectedPiece >= 0 || _moveTargets.Count > 0;
        _selectedPiece = -1;
        _moveTargets.Clear();
        if (had) RaiseStateChanged();
    }

    private void AdvanceTurn()
    {
        if (_game.Winner != null) return;
        _currentTurn = (Faction)(((int)_currentTurn + 1) % GameState.FactionCount);
    }

    // ── GL 资源 ─────────────────────────────────────────────────

    protected override void OnCreateResources(AngleContext context)
    {
        _pieceProgram = BuildPiecesProgram();
        _boardProgram = BuildBoardProgram();

        var (boardVerts, boardIndices) = BoardGeometry.BuildBoard();
        var (sphereVerts, sphereIndices) = BoardGeometry.BuildSphere();

        _sphereIndexCount = sphereIndices.Length;
        _boardIndexCount = boardIndices.Length;

        unsafe
        {
            // 球体 VAO
            uint vao = 0;
            Gles.GenVertexArrays(1, &vao);
            _sphereVao = vao;
            Gles.BindVertexArray(_sphereVao);

            uint vbo = 0;
            Gles.GenBuffers(1, &vbo);
            _sphereVbo = vbo;
            Gles.BindBuffer(Gles.ARRAY_BUFFER, _sphereVbo);
            fixed (float* p = sphereVerts)
                Gles.BufferData(Gles.ARRAY_BUFFER, (IntPtr)(sphereVerts.Length * sizeof(float)), p, Gles.STATIC_DRAW);

            uint ebo = 0;
            Gles.GenBuffers(1, &ebo);
            _sphereEbo = ebo;
            Gles.BindBuffer(Gles.ELEMENT_ARRAY_BUFFER, _sphereEbo);
            fixed (uint* p = sphereIndices)
                Gles.BufferData(Gles.ELEMENT_ARRAY_BUFFER, (IntPtr)(sphereIndices.Length * sizeof(uint)), p, Gles.STATIC_DRAW);

            // location 0: Pos, location 1: Normal
            Gles.EnableVertexAttribArray(0);
            Gles.VertexAttribPointer(0, 3, Gles.FLOAT, 0, 6 * sizeof(float), IntPtr.Zero);
            Gles.EnableVertexAttribArray(1);
            Gles.VertexAttribPointer(1, 3, Gles.FLOAT, 0, 6 * sizeof(float), (IntPtr)(3 * sizeof(float)));

            // 实例 VBO（divisor = 1）
            uint instanceVbo = 0;
            Gles.GenBuffers(1, &instanceVbo);
            _instanceVbo = instanceVbo;
            Gles.BindBuffer(Gles.ARRAY_BUFFER, _instanceVbo);
            Gles.BufferData(Gles.ARRAY_BUFFER, (IntPtr)(MaxPieces * InstanceStride), null, Gles.DYNAMIC_DRAW);

            Gles.EnableVertexAttribArray(2);
            Gles.VertexAttribPointer(2, 3, Gles.FLOAT, 0, 7 * sizeof(float), IntPtr.Zero);
            Gles.VertexAttribDivisor(2, 1);
            Gles.EnableVertexAttribArray(3);
            Gles.VertexAttribPointer(3, 4, Gles.FLOAT, 0, 7 * sizeof(float), (IntPtr)(3 * sizeof(float)));
            Gles.VertexAttribDivisor(3, 1);

            Gles.BindBuffer(Gles.ELEMENT_ARRAY_BUFFER, _sphereEbo);
            Gles.BindVertexArray(0);

            // 棋盘 VAO
            uint boardVao = 0;
            Gles.GenVertexArrays(1, &boardVao);
            _boardVao = boardVao;
            Gles.BindVertexArray(_boardVao);

            uint boardVbo = 0;
            Gles.GenBuffers(1, &boardVbo);
            _boardVbo = boardVbo;
            Gles.BindBuffer(Gles.ARRAY_BUFFER, _boardVbo);
            fixed (float* p = boardVerts)
                Gles.BufferData(Gles.ARRAY_BUFFER, (IntPtr)(boardVerts.Length * sizeof(float)), p, Gles.STATIC_DRAW);

            uint boardEbo = 0;
            Gles.GenBuffers(1, &boardEbo);
            _boardEbo = boardEbo;
            Gles.BindBuffer(Gles.ELEMENT_ARRAY_BUFFER, _boardEbo);
            fixed (uint* p = boardIndices)
                Gles.BufferData(Gles.ELEMENT_ARRAY_BUFFER, (IntPtr)(boardIndices.Length * sizeof(uint)), p, Gles.STATIC_DRAW);

            const int stride = BoardGeometry.BoardStrideFloats * sizeof(float);
            Gles.EnableVertexAttribArray(0);
            Gles.VertexAttribPointer(0, 3, Gles.FLOAT, 0, stride, IntPtr.Zero);
            Gles.EnableVertexAttribArray(1);
            Gles.VertexAttribPointer(1, 3, Gles.FLOAT, 0, stride, (IntPtr)(3 * sizeof(float)));
            Gles.EnableVertexAttribArray(2);
            Gles.VertexAttribPointer(2, 4, Gles.FLOAT, 0, stride, (IntPtr)(6 * sizeof(float)));

            Gles.BindBuffer(Gles.ELEMENT_ARRAY_BUFFER, _boardEbo);
            Gles.BindVertexArray(0);
        }

        _pieceViewProjLocation = Gles.GetUniformLocation(_pieceProgram, "uViewProj");
        _pieceRadiusLocation = Gles.GetUniformLocation(_pieceProgram, "uRadius");
        _pieceCameraLocation = Gles.GetUniformLocation(_pieceProgram, "uCameraPos");
        _pieceLightLocation = Gles.GetUniformLocation(_pieceProgram, "uLightDir");
        _pieceTimeLocation = Gles.GetUniformLocation(_pieceProgram, "uTime");
        _boardViewProjLocation = Gles.GetUniformLocation(_boardProgram, "uViewProj");
        _boardLightLocation = Gles.GetUniformLocation(_boardProgram, "uLightDir");

        _hintProgram = BuildHintProgram();
        _hintViewProjLocation = Gles.GetUniformLocation(_hintProgram, "uViewProj");
        _hintCenterLocation = Gles.GetUniformLocation(_hintProgram, "uCenter");
        _hintRadiusLocation = Gles.GetUniformLocation(_hintProgram, "uRadius");
        _hintColorLocation = Gles.GetUniformLocation(_hintProgram, "uColor");
        _hintTimeLocation = Gles.GetUniformLocation(_hintProgram, "uTime");

        var (ringVerts, ringIndices) = BoardGeometry.BuildRing(0.78f, 1.0f, 32);
        _hintIndexCount = ringIndices.Length;
        unsafe
        {
            uint vao = 0;
            Gles.GenVertexArrays(1, &vao);
            _hintVao = vao;
            Gles.BindVertexArray(_hintVao);
            uint vbo = 0;
            Gles.GenBuffers(1, &vbo);
            _hintVbo = vbo;
            Gles.BindBuffer(Gles.ARRAY_BUFFER, _hintVbo);
            fixed (float* p = ringVerts)
                Gles.BufferData(Gles.ARRAY_BUFFER, (IntPtr)(ringVerts.Length * sizeof(float)), p, Gles.STATIC_DRAW);
            uint ebo = 0;
            Gles.GenBuffers(1, &ebo);
            Gles.BindBuffer(Gles.ELEMENT_ARRAY_BUFFER, ebo);
            fixed (uint* p = ringIndices)
                Gles.BufferData(Gles.ELEMENT_ARRAY_BUFFER, (IntPtr)(ringIndices.Length * sizeof(uint)), p, Gles.STATIC_DRAW);
            Gles.EnableVertexAttribArray(0);
            Gles.VertexAttribPointer(0, 3, Gles.FLOAT, 0, 3 * sizeof(float), IntPtr.Zero);
            Gles.BindVertexArray(0);
            _hintEbo = ebo;
        }

        // 实例数据来自规则引擎的初始布局。
        SyncInstances(cameraPos: _camera.Position);
    }

    protected override void OnDestroyResources()
    {
        unsafe
        {
            uint[] buffers = [_sphereVbo, _sphereEbo, _instanceVbo, _boardVbo, _boardEbo];
            foreach (uint b in buffers)
            {
                if (b != 0)
                {
                    uint tmp = b;
                    Gles.DeleteBuffers(1, &tmp);
                }
            }
            uint[] arrays = [_sphereVao, _boardVao];
            foreach (uint a in arrays)
            {
                if (a != 0)
                {
                    uint tmp = a;
                    Gles.DeleteVertexArrays(1, &tmp);
                }
            }
        }
        if (_pieceProgram != 0) Gles.DeleteProgram(_pieceProgram);
        if (_boardProgram != 0) Gles.DeleteProgram(_boardProgram);
        if (_hintProgram != 0) Gles.DeleteProgram(_hintProgram);
        _pieceProgram = _boardProgram = _hintProgram = 0;
        unsafe
        {
            uint[] hb = [_hintVbo, _hintEbo];
            foreach (uint b in hb) { if (b != 0) { uint t = b; Gles.DeleteBuffers(1, &t); } }
            if (_hintVao != 0) { uint t = _hintVao; Gles.DeleteVertexArrays(1, &t); }
        }
        _hintVao = _hintVbo = _hintEbo = 0;
        _sphereVao = _sphereVbo = _sphereEbo = _boardVao = _boardVbo = _boardEbo = _instanceVbo = 0;
    }

    // ── 实例数据 ────────────────────────────────────────────────

    /// <summary>按规则引擎的棋子位置与选中状态重建实例数组，并按到相机距离降序（远→近）排序。</summary>
    private void SyncInstances(Vector3 cameraPos)
    {
        for (int i = 0; i < MaxPieces; i++)
        {
            var piece = _game.GetPiece(i);
            Vector4 color = FactionColors[(int)piece.Faction];
            if (i == _selectedPiece) color.W = 1f; // 选中脉动
            _instances[i] = new PieceInstanceData
            {
                WorldPos = _board.HoleCenter(piece.Hole),
                Color = color
            };
        }
        _sortCamX = cameraPos.X;
        _sortCamY = cameraPos.Y;
        _sortCamZ = cameraPos.Z;
        Array.Sort(_instances, _farToNear);
    }

    private int CompareFarToNear(PieceInstanceData a, PieceInstanceData b)
    {
        float da = (a.WorldPos.X - _sortCamX) * (a.WorldPos.X - _sortCamX)
                 + (a.WorldPos.Y - _sortCamY) * (a.WorldPos.Y - _sortCamY)
                 + (a.WorldPos.Z - _sortCamZ) * (a.WorldPos.Z - _sortCamZ);
        float db = (b.WorldPos.X - _sortCamX) * (b.WorldPos.X - _sortCamX)
                 + (b.WorldPos.Y - _sortCamY) * (b.WorldPos.Y - _sortCamY)
                 + (b.WorldPos.Z - _sortCamZ) * (b.WorldPos.Z - _sortCamZ);
        return db.CompareTo(da);
    }

    // ── 绘制 ────────────────────────────────────────────────────

    protected override void OnDraw(AngleContext context, PixelSize size, double elapsedSeconds)
    {
        float aspect = size.Height > 0 ? (float)size.Width / size.Height : 1f;
        Matrix4x4 viewProj = _camera.ViewProj(aspect);
        Vector3 cameraPos = _camera.Position;
        Vector3 lightDir = Vector3.Normalize(new Vector3(0.55f, 0.62f, 0.42f));

        // Pass 1：棋盘底座（不透明，写深度，关闭混合）
        Gles.Enable(Gles.DEPTH_TEST);
        Gles.DepthMask(1);
        Gles.Disable(Gles.BLEND);
        Gles.UseProgram(_boardProgram);
        unsafe
        {
            Gles.UniformMatrix4fv(_boardViewProjLocation, 1, 0, (float*)&viewProj);
        }
        Gles.Uniform3f(_boardLightLocation, lightDir.X, lightDir.Y, lightDir.Z);
        Gles.BindVertexArray(_boardVao);
        Gles.DrawElements(Gles.TRIANGLES, _boardIndexCount, Gles.UNSIGNED_INT, IntPtr.Zero);

        // Pass 1.5：落子提示环（选中棋子时显示在合法目标孔位上）
        if (_selectedPiece >= 0 && _moveTargets.Count > 0)
            DrawMoveHints(viewProj, elapsedSeconds);

        // 实例数据每帧按当前相机重排（远 → 近），保证半透明棋子混合顺序正确。
        SyncInstances(cameraPos);

        // Pass 2：玻璃棋子（混合、深度测试保留、关闭深度写入）
        Gles.Enable(Gles.BLEND);
        Gles.BlendFunc(Gles.SRC_ALPHA, Gles.ONE_MINUS_SRC_ALPHA);
        Gles.DepthMask(0);
        Gles.UseProgram(_pieceProgram);
        unsafe
        {
            Gles.UniformMatrix4fv(_pieceViewProjLocation, 1, 0, (float*)&viewProj);
        }
        Gles.Uniform1f(_pieceRadiusLocation, Board.PieceRadius);
        Gles.Uniform3f(_pieceCameraLocation, cameraPos.X, cameraPos.Y, cameraPos.Z);
        Gles.Uniform3f(_pieceLightLocation, lightDir.X, lightDir.Y, lightDir.Z);
        Gles.Uniform1f(_pieceTimeLocation, (float)elapsedSeconds);

        Gles.BindBuffer(Gles.ARRAY_BUFFER, _instanceVbo);
        int byteCount = _instanceCount * InstanceStride;
        unsafe
        {
            // 缓冲区孤立 + 上传
            Gles.BufferData(Gles.ARRAY_BUFFER, (IntPtr)byteCount, null, Gles.DYNAMIC_DRAW);
            fixed (PieceInstanceData* p = _instances)
                Gles.BufferSubData(Gles.ARRAY_BUFFER, IntPtr.Zero, (IntPtr)byteCount, p);
        }

        Gles.BindVertexArray(_sphereVao);
        Gles.DrawElementsInstanced(Gles.TRIANGLES, _sphereIndexCount, Gles.UNSIGNED_INT, IntPtr.Zero, _instanceCount);
        Gles.BindVertexArray(0);

        Gles.DepthMask(1);
        Gles.Disable(Gles.BLEND);
        _drawCalls = 1;
    }

    private void DrawMoveHints(Matrix4x4 viewProj, double elapsedSeconds)
    {
        Gles.Enable(Gles.DEPTH_TEST);
        Gles.DepthMask(0);
        Gles.Enable(Gles.BLEND);
        Gles.BlendFunc(Gles.SRC_ALPHA, Gles.ONE_MINUS_SRC_ALPHA);
        Gles.UseProgram(_hintProgram);
        unsafe
        {
            Gles.UniformMatrix4fv(_hintViewProjLocation, 1, 0, (float*)&viewProj);
        }
        Gles.Uniform1f(_hintRadiusLocation, 0.42f);
        Gles.Uniform3f(_hintColorLocation, 1.0f, 0.86f, 0.45f);
        Gles.Uniform1f(_hintTimeLocation, (float)elapsedSeconds);
        Gles.BindVertexArray(_hintVao);
        foreach (int hole in _moveTargets)
        {
            Vector3 center = Board.AxialToWorld(hole == 0 ? 0 : 0, 0);
            var (q, r) = _board.CoordOf(hole);
            center = Board.AxialToWorld(q, r);
            Gles.Uniform3f(_hintCenterLocation, center.X, Board.SurfaceY + 0.02f, center.Z);
            Gles.DrawElements(Gles.TRIANGLES, _hintIndexCount, Gles.UNSIGNED_INT, IntPtr.Zero);
        }
        Gles.BindVertexArray(0);
        Gles.DepthMask(1);
        Gles.Disable(Gles.BLEND);
    }

    private static uint BuildHintProgram()
    {
        uint vs = Gles.BuildShader(Gles.VERTEX_SHADER, Shaders.HintVertex);
        try
        {
            uint fs = Gles.BuildShader(Gles.FRAGMENT_SHADER, Shaders.HintFragment);
            try
            {
                return Gles.BuildProgram(vs, fs, (0u, "aPos"));
            }
            finally { Gles.DeleteShader(fs); }
        }
        finally { Gles.DeleteShader(vs); }
    }

    private static uint BuildPiecesProgram()
    {
        uint vs = Gles.BuildShader(Gles.VERTEX_SHADER, Shaders.PieceVertex);
        try
        {
            uint fs = Gles.BuildShader(Gles.FRAGMENT_SHADER, Shaders.PieceFragment);
            try
            {
                return Gles.BuildProgram(vs, fs, (0u, "aPos"), (1u, "aNormal"), (2u, "iWorldPos"), (3u, "iColor"));
            }
            finally { Gles.DeleteShader(fs); }
        }
        finally { Gles.DeleteShader(vs); }
    }

    private static uint BuildBoardProgram()
    {
        uint vs = Gles.BuildShader(Gles.VERTEX_SHADER, Shaders.BoardVertex);
        try
        {
            uint fs = Gles.BuildShader(Gles.FRAGMENT_SHADER, Shaders.BoardFragment);
            try
            {
                return Gles.BuildProgram(vs, fs, (0u, "aPos"), (1u, "aNormal"), (2u, "aColor"));
            }
            finally { Gles.DeleteShader(fs); }
        }
        finally { Gles.DeleteShader(vs); }
    }
}
