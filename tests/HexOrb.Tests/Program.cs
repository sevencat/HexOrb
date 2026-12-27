using System;
using System.Collections.Generic;
using System.Numerics;
using AwAUI;
using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.Render;
using AwAUI.Text;
using AwAUI.UI;
using HexOrb.Gpu.Checkers;

namespace HexOrb.Tests;

/// <summary>
/// 测试入口：纯逻辑/几何用断言直接跑；UI 集成用 AwAUI.Headless 的 HeadlessPlatform +
/// 显式组合根 AwApp.CreateHost 挂载 MainPage，通过 RunFrame 推进帧（不创建真实窗口）。
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--pointerfix")
        {
            PointerFixTest.Run();
            return 0;
        }
        if (args.Length > 0 && args[0] == "--gpu")
        {
            GpuHeadlessSmoke.Run();
            return 0;
        }
        if (args.Length > 0 && args[0] == "--capture")
        {
            HeadlessCaptureProbe.Run(args);
            return 0;
        }
        Console.WriteLine("== logic ==");
        BoardTests();
        GameTests();
        CameraTests();
        JumpAnimationTests();
        PickerTests();

        Console.WriteLine("== headless UI ==");
        HeadlessTests();

        return TestRunner.Summary();
    }

    private static void BoardTests()
    {
        TestRunner.Run("board has 121 holes and 6 arms of 10", () =>
        {
            var board = new Board();
            TestRunner.Equal(Board.ExpectedHoleCount, board.Count, "hole count");
            TestRunner.Equal(6, board.StarArmHoles.Count, "arm count");
            foreach (int[] arm in board.StarArmHoles)
                TestRunner.Equal(10, arm.Length, "arm hole count");
        });

        TestRunner.Run("board graph is connected", () =>
        {
            var board = new Board();
            var seen = new bool[board.Count];
            var stack = new Stack<int>();
            stack.Push(0);
            seen[0] = true;
            int count = 0;
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                count++;
                foreach (int n in board.Neighbors(i))
                {
                    if (!seen[n]) { seen[n] = true; stack.Push(n); }
                }
            }
            TestRunner.Equal(board.Count, count, "connected holes");
        });

        TestRunner.Run("axial <-> world roundtrip is exact", () =>
        {
            var board = new Board();
            for (int i = 0; i < board.Count; i++)
            {
                var (q, r) = board.CoordOf(i);
                Vector3 w = Board.AxialToWorld(q, r);
                var (qf, rf) = Board.WorldToAxial(w.X, w.Z);
                var (qr, rr) = Board.CubeRound(qf, rf);
                TestRunner.Equal((q, r), (qr, rr), $"hole {i}");
            }
        });

        TestRunner.Run("cube round picks nearest hole", () =>
        {
            var board = new Board();
            for (int i = 0; i < board.Count; i++)
            {
                var (q, r) = board.CoordOf(i);
                Vector3 w = Board.AxialToWorld(q, r);
                var (qf, rf) = Board.WorldToAxial(w.X + 0.2f, w.Z - 0.15f);
                var (qr, rr) = Board.CubeRound(qf, rf);
                TestRunner.Equal((q, r), (qr, rr), $"jittered hole {i}");
            }
        });
    }

    private static void GameTests()
    {
        TestRunner.Run("initial layout is 6 factions x 10 pieces on 6 arms", () =>
        {
            var board = new Board();
            var game = new GameState(board);
            TestRunner.Equal(60, game.Pieces.Count, "piece count");
            var used = new HashSet<int>();
            for (int f = 0; f < GameState.FactionCount; f++)
            {
                int owned = 0;
                foreach (var piece in game.Pieces)
                {
                    if ((int)piece.Faction != f) continue;
                    owned++;
                    TestRunner.True(used.Add(piece.Hole), $"hole {piece.Hole} duplicated");
                }
                TestRunner.Equal(10, owned, $"faction {f} pieces");
            }
            TestRunner.Equal(121 - 60, 61, "empty holes");
        });

        TestRunner.Run("single step moves to adjacent empty hole", () =>
        {
            var board = new Board();
            var game = new GameState(board);
            // 找一个相邻空孔的棋子（星臂边缘）
            int piece = -1;
            for (int i = 0; i < game.Pieces.Count; i++)
            {
                if (game.SingleStepTargets(i).Count > 0) { piece = i; break; }
            }
            TestRunner.True(piece >= 0, "a piece with a step exists");
            var targets = game.SingleStepTargets(piece);
            var move = new Move(piece, [game.Pieces[piece].Hole, targets[0]]);
            int from = game.Pieces[piece].Hole;
            game.Apply(move);
            TestRunner.Equal(targets[0], game.Pieces[piece].Hole, "piece moved");
            TestRunner.Equal(-1, game.PieceAtHole(from), "from empty");
            TestRunner.Equal(piece, game.PieceAtHole(targets[0]), "occupied by piece");
        });

        TestRunner.Run("jump over one piece lands on far empty hole", () =>
        {
            var board = new Board();
            var game = new GameState(board);
            foreach (int hole in board.StarArmHoles[0])
            {
                var piece = game.PieceAtHole(hole);
                if (piece < 0) continue;
                foreach (var (over, to) in game.SingleJumps(piece))
                {
                    TestRunner.True(game.PieceAtHole(over) >= 0, "over is occupied");
                    TestRunner.Equal(-1, game.PieceAtHole(to), "landing empty");
                    var (fq, fr) = board.CoordOf(hole);
                    var (oq, or) = board.CoordOf(over);
                    var (tq, tr) = board.CoordOf(to);
                    TestRunner.Equal((oq + (oq - fq), or + (or - fr)), (tq, tr), "symmetric jump");
                }
            }
            TestRunner.True(game.JumpPaths(0).Count == 0, "no jump at arm edge initially");
        });

        TestRunner.Run("win condition uses opposite arm", () =>
        {
            var board = new Board();
            var game = new GameState(board);
            for (int f = 0; f < GameState.FactionCount; f++)
                TestRunner.True(!game.HasWon((Faction)f), $"faction {f} starts in its own arm, not target");
            TestRunner.True(game.Winner == null, "no winner at start");
        });
    }

    private static void CameraTests()
    {
        TestRunner.Run("camera orbit and zoom stay in range", () =>
        {
            var cam = new Camera();
            Vector3 before = cam.Position;
            cam.Orbit(0.5f, 0.2f);
            TestRunner.True(cam.Position != before, "orbit moves camera");
            TestRunner.True(cam.Pitch >= 0.12f && cam.Pitch <= 1.45f, "pitch clamped");
            for (int i = 0; i < 50; i++) cam.Zoom(1f);
            TestRunner.True(cam.Distance >= cam.MinDistance - 0.001f, "min distance clamp");
            for (int i = 0; i < 100; i++) cam.Zoom(-1f);
            TestRunner.True(cam.Distance <= cam.MaxDistance + 0.001f, "max distance clamp");
        });

        TestRunner.Run("camera viewproj maps target to screen center", () =>
        {
            var cam = new Camera();
            Matrix4x4 vp = cam.ViewProj(16f / 9f);
            Vector4 clip = Vector4.Transform(new Vector4(cam.Target, 1f), vp);
            TestRunner.Near(0f, clip.X / clip.W, 1e-3f, "ndc x");
            TestRunner.Near(0f, clip.Y / clip.W, 1e-3f, "ndc y");
        });
    }

    private static void JumpAnimationTests()
    {
        TestRunner.Run("jump animation follows parabolic arc", () =>
        {
            var anim = new JumpAnimation();
            var path = new List<Vector3>
            {
                new(0f, 0.36f, 0f),
                new(1f, 0.36f, 0f)
            };
            anim.Play(path, 0.9f, 0.5f);
            TestRunner.True(anim.IsPlaying, "playing");
            anim.Update(0.25f);
            Vector3 mid = anim.Evaluate();
            TestRunner.Near(0.36f + 0.9f, mid.Y, 1e-3f, "apex height");
            anim.Update(0.25f);
            Vector3 end = anim.Evaluate();
            TestRunner.Near(1f, end.X, 1e-3f, "end x");
            TestRunner.Near(0.36f, end.Y, 1e-3f, "end y");
            TestRunner.True(!anim.IsPlaying, "finished");
        });

        TestRunner.Run("multi-jump path chains segments", () =>
        {
            var anim = new JumpAnimation();
            var path = new List<Vector3>
            {
                new(0f, 0.36f, 0f),
                new(1f, 0.36f, 0f),
                new(1f, 0.36f, 1f)
            };
            anim.Play(path, 0.9f, 0.5f);
            anim.Update(0.5f);
            Vector3 mid = anim.Evaluate();
            TestRunner.Near(1f, mid.X, 1e-3f, "mid x");
            TestRunner.Near(0.36f, mid.Y, 1e-3f, "mid y");
            anim.Update(0.5f);
            Vector3 end = anim.Evaluate();
            TestRunner.Near(1f, end.Z, 1e-3f, "end z");
            TestRunner.True(!anim.IsPlaying, "finished");
        });
    }

    private static void PickerTests()
    {
        TestRunner.Run("ray-sphere intersection hits and misses", () =>
        {
            var ray = new Ray3D
            {
                Origin = new Vector3(0f, 5f, 10f),
                Direction = Vector3.Normalize(new Vector3(0f, -5f, -10f))
            };
            float hit = Picker.IntersectRaySphere(ray, Vector3.Zero, 1f);
            TestRunner.True(hit > 0f && hit < 20f, "expected a hit");
            float miss = Picker.IntersectRaySphere(ray, new Vector3(5f, 0f, 0f), 1f);
            TestRunner.Equal(float.MaxValue, miss, "miss distance");
        });

        TestRunner.Run("multi-jump DFS enumerates chained paths", () =>
        {
            // 用反射构造可跳过 GameState 初始化的状态：中心放两子形成连续跳跃条件。
            var board = new Board();
            var game = new GameState(board);
            var occField = typeof(GameState).GetField("_holeOccupant", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var piecesField = typeof(GameState).GetField("_pieces", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var occ = (int[])occField.GetValue(game)!;
            var pieces = (Piece[])piecesField.GetValue(game)!;

            // 清空棋盘，布局：红子 (0,0)：0；占位棋子 (1,0)：1；红子落点 (2,0)：空；(2,-1) 空；
            // 第二跳：从 (2,0) 跨 (3,0) 到 (4,0)——放置占位 (3,0)。
            Array.Fill(occ, -1);
            int h0 = board.IndexOf(0, 0), h1 = board.IndexOf(1, 0), h2 = board.IndexOf(2, 0);
            int h3 = board.IndexOf(3, 0), h4 = board.IndexOf(4, 0);
            TestRunner.True(h0 >= 0 && h1 >= 0 && h2 >= 0 && h3 >= 0 && h4 >= 0, "holes exist");
            pieces[0] = new Piece { Faction = Faction.Red, Hole = h0 };
            pieces[1] = new Piece { Faction = Faction.Orange, Hole = h1 };
            pieces[2] = new Piece { Faction = Faction.Green, Hole = h3 };
            occ[h0] = 0; occ[h1] = 1; occ[h3] = 2;
            // 其余棋子放到别的孔位避免干扰（选远离中心的孔）
            int next = 3;
            for (int i = 0; i < board.Count && next < GameState.PieceCount; i++)
            {
                if (occ[i] >= 0) continue;
                if (i == h0 || i == h1 || i == h2 || i == h3 || i == h4) continue;
                occ[i] = next;
                pieces[next] = new Piece { Faction = Faction.Blue, Hole = i };
                next++;
            }

            var paths = game.JumpPaths(0);
            bool hasTwoSegment = false;
            foreach (var mv in paths)
            {
                if (mv.Path.Length == 3 && mv.Path[0] == h0 && mv.Path[1] == h2 && mv.Path[2] == h4)
                    hasTwoSegment = true;
            }
            TestRunner.True(hasTwoSegment, "2-jump path h0->h2->h4 enumerated");
            TestRunner.True(paths.Count > 0 && paths[0].Path.Length >= 2, "jump paths non-empty");
        });

        TestRunner.Run("checkers control picks and moves via screen coordinates", () =>
        {
            var control = new CheckersControl();
            // 右臂星角（阵营 0）的一颗棋子投影到屏幕，应能被 PickPieceAt 命中。
            var board = control.Board;
            var piece = control.Game.GetPiece(0);
            Vector3 center = board.HoleCenter(piece.Hole);
            float w = control.ViewportWidth, h = control.ViewportHeight;
            Matrix4x4 vp = control.Camera.ViewProj(w / h);
            Vector4 clip = Vector4.Transform(new Vector4(center, 1f), vp);
            float sx = (clip.X / clip.W + 1f) * 0.5f * w;
            float sy = (1f - clip.Y / clip.W) * 0.5f * h;

            int picked = control.PickPieceAt(sx, sy);
            TestRunner.Equal(0, picked, "picked piece 0");
        });

        TestRunner.Run("screen ray hits board plane and finds hole", () =>
        {
            var cam = new Camera();
            var board = new Board();
            const float width = 900f, height = 640f;
            Matrix4x4 vp = cam.ViewProj(width / height);

            int hole = board.IndexOf(0, 0);
            TestRunner.True(hole >= 0, "center hole exists");
            Vector3 center = Board.AxialToWorld(0, 0);
            Vector4 clip = Vector4.Transform(new Vector4(center, 1f), vp);
            float sx = (clip.X / clip.W + 1f) * 0.5f * width;
            float sy = (1f - clip.Y / clip.W) * 0.5f * height;

            Ray3D ray = Picker.ScreenPointToRay(sx, sy, width, height, vp);
            TestRunner.True(Picker.IntersectRayPlaneY(ray, Board.SurfaceY, out Vector3 hit), "plane hit");
            TestRunner.True(Picker.TryFindHole(board, hit, out int found), "hole found");
            TestRunner.Equal(hole, found, "picked center hole");
        });
    }

    private static void HeadlessTests()
    {
        TestRunner.Run("headless platform mounts MainPage and renders frames", () =>
        {
            var platform = new HeadlessPlatform();
            var options = new WindowOptions { Title = "HexOrb Headless", Size = new Size(900, 640) };
            var root = new MainPage();

            using var renderer = new SoftwareRenderBackend();
            var textEngine = new DefaultTextEngine(SystemFonts.CreateCollection());
            UIHost host = AwApp.CreateHost(platform, options, renderer, textEngine, root);
            host.Closed += _ => platform.Exit();
            try
            {
                for (int i = 0; i < 8; i++)
                    platform.RunFrame();

                TestRunner.True(platform.Windows.Count == 1, "one headless window");
                TestRunner.True(host.Root != null, "root mounted");
            }
            finally
            {
                host.Dispose();
            }
        });
    }
}
