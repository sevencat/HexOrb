using System;
using System.Collections.Generic;

namespace HexOrb.Gpu.Checkers;

/// <summary>棋子阵营（6 个星角，与 <see cref="Board.StarArmHoles"/> 顺序一致）。</summary>
public enum Faction : byte
{
    Red = 0,
    Orange = 1,
    Yellow = 2,
    Green = 3,
    Cyan = 4,
    Blue = 5
}

/// <summary>一颗棋子：阵营与当前孔位。</summary>
public struct Piece
{
    public Faction Faction;
    public int Hole;
}

/// <summary>一次移动：棋子在路径上的孔位序列（含起点与终点）。</summary>
public sealed class Move
{
    public int PieceIndex { get; }
    public int[] Path { get; }

    public Move(int pieceIndex, int[] path)
    {
        PieceIndex = pieceIndex;
        Path = path;
    }

    public int From => Path[0];
    public int To => Path[^1];
}

/// <summary>
/// 纯逻辑跳棋规则引擎：6 阵营 × 10 子初始布局、单步/相邻跳跃/多段连续跳跃、胜负判定。
/// 不依赖渲染与输入；UI 通过 <see cref="GameState"/> 查询与提交移动。
/// </summary>
public sealed class GameState
{
    public const int PiecesPerFaction = 10;
    public const int FactionCount = 6;
    public const int PieceCount = PiecesPerFaction * FactionCount;

    private readonly Board _board;
    private readonly int[] _holeOccupant;      // holeIndex -> pieceIndex or -1
    private readonly int[] _targetArm;         // 每个阵营的目标星角（对面星角）
    private readonly Piece[] _pieces = new Piece[PieceCount];

    public GameState(Board board)
    {
        _board = board;
        _holeOccupant = new int[board.Count];
        Array.Fill(_holeOccupant, -1);
        _targetArm = new int[FactionCount];
        for (int f = 0; f < FactionCount; f++)
            _targetArm[f] = (f + 3) % FactionCount; // 目标是对面的星角

        SetupInitial();
    }

    public Board Board => _board;
    public IReadOnlyList<Piece> Pieces => _pieces;

    public int PieceAtHole(int hole) => _holeOccupant[hole];

    public Piece GetPiece(int index) => _pieces[index];

    /// <summary>阵营 f 的初始星角（= 它出发的星角）。</summary>
    public IReadOnlyList<int> StartArm(int faction) => _board.StarArmHoles[faction];

    /// <summary>阵营 f 的目标星角（对面的星角）。</summary>
    public IReadOnlyList<int> TargetArm(int faction) => _board.StarArmHoles[_targetArm[faction]];

    private void SetupInitial()
    {
        int pieceIndex = 0;
        for (int f = 0; f < FactionCount; f++)
        {
            foreach (int hole in _board.StarArmHoles[f])
            {
                _pieces[pieceIndex] = new Piece { Faction = (Faction)f, Hole = hole };
                _holeOccupant[hole] = pieceIndex;
                pieceIndex++;
            }
        }
    }

    /// <summary>棋子是否属于该阵营。</summary>
    public bool IsOwnedBy(int pieceIndex, Faction faction) => _pieces[pieceIndex].Faction == faction;

    /// <summary>
    /// 找出某颗棋子的所有合法单步移动（相邻空孔，距离 1）。
    /// </summary>
    public List<int> SingleStepTargets(int pieceIndex)
    {
        var result = new List<int>();
        int from = _pieces[pieceIndex].Hole;
        foreach (int n in _board.Neighbors(from))
        {
            if (_holeOccupant[n] < 0)
                result.Add(n);
        }
        return result;
    }

    /// <summary>
    /// 找出某颗棋子的所有合法跳跃（跨过恰好一颗棋子落在正前方空孔）。
    /// 一个方向只跳一次，返回 (跨过的中间孔, 落点孔)。
    /// </summary>
    public List<(int Over, int To)> SingleJumps(int pieceIndex)
    {
        var result = new List<(int Over, int To)>();
        int from = _pieces[pieceIndex].Hole;
        var (fq, fr) = _board.CoordOf(from);
        foreach (int over in _board.Neighbors(from))
        {
            if (_holeOccupant[over] < 0) continue;
            var (oq, or) = _board.CoordOf(over);
            int tq = oq + (oq - fq);
            int tr = or + (or - fr);
            int to = _board.IndexOf(tq, tr);
            if (to < 0 || _holeOccupant[to] >= 0) continue;
            result.Add((over, to));
        }
        return result;
    }

    /// <summary>
    /// 枚举某颗棋子的所有合法多段连续跳跃路径（含长度 1 的单跳），按长度降序。
    /// 路径为孔位序列（含起点）。
    /// </summary>
    public List<Move> JumpPaths(int pieceIndex)
    {
        var result = new List<Move>();
        int from = _pieces[pieceIndex].Hole;
        var path = new List<int> { from };
        var visited = new HashSet<int> { from };
        DfsJump(pieceIndex, path, visited, result);
        result.Sort((a, b) => b.Path.Length.CompareTo(a.Path.Length));
        return result;
    }

    private void DfsJump(int pieceIndex, List<int> path, HashSet<int> visited, List<Move> result)
    {
        int current = path[^1];
        var fromCoord = _board.CoordOf(current);
        foreach (int over in _board.Neighbors(current))
        {
            if (_holeOccupant[over] < 0) continue;
            var (oq, or) = _board.CoordOf(over);
            int tq = oq + (oq - fromCoord.Q);
            int tr = or + (or - fromCoord.R);
            int to = _board.IndexOf(tq, tr);
            if (to < 0 || _holeOccupant[to] >= 0 || visited.Contains(to)) continue;

            path.Add(to);
            visited.Add(to);
            DfsJump(pieceIndex, path, visited, result);
            visited.Remove(to);
            path.RemoveAt(path.Count - 1);
        }

        if (path.Count > 1)
            result.Add(new Move(pieceIndex, path.ToArray()));
    }

    /// <summary>
    /// 枚举某颗棋子的所有合法移动：单步 + 各种跳跃路径。
    /// </summary>
    public List<Move> LegalMoves(int pieceIndex)
    {
        var result = new List<Move>();
        foreach (int target in SingleStepTargets(pieceIndex))
            result.Add(new Move(pieceIndex, [ _pieces[pieceIndex].Hole, target ]));
        result.AddRange(JumpPaths(pieceIndex));
        return result;
    }

    /// <summary>提交一次移动：把棋子放到路径终点（动画由渲染层负责）。</summary>
    public void Apply(Move move)
    {
        if (move == null || move.Path.Length < 2) return;
        int pieceIndex = move.PieceIndex;
        int from = _pieces[pieceIndex].Hole;
        if (from != move.Path[0]) return;
        int to = move.Path[^1];
        if (_holeOccupant[to] >= 0) return;

        _holeOccupant[from] = -1;
        _holeOccupant[to] = pieceIndex;
        _pieces[pieceIndex] = new Piece { Faction = _pieces[pieceIndex].Faction, Hole = to };
    }

    /// <summary>阵营是否已把所有棋子送入目标星角。</summary>
    public bool HasWon(Faction faction)
    {
        int armIndex = _targetArm[(int)faction];
        var home = _board.StarArmHoles[armIndex];
        foreach (int hole in home)
        {
            int p = _holeOccupant[hole];
            if (p < 0 || _pieces[p].Faction != faction) return false;
        }
        return true;
    }

    /// <summary>当前获胜阵营（无则返回 null）。</summary>
    public Faction? Winner
    {
        get
        {
            for (int f = 0; f < FactionCount; f++)
                if (HasWon((Faction)f)) return (Faction)f;
            return null;
        }
    }
}
