using System;
using System.Numerics;
using System.Reflection;
using AwAUI;
using AwAUI.Desktop;
using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.UI;
using HexOrb.Gpu.Checkers;

namespace HexOrb.Tests;

/// <summary>回归：GpuViewport 指针坐标是客户区坐标，需减元素原点后拾取（高 DPI/窗口偏移下也能选中）。</summary>
public static class PointerFixTest
{
    public static void Run()
    {
        var platform = new HeadlessPlatform();
        var builder = AwAppBuilder.Create().UsePlatform(platform).UseGpuRenderer();
        var renderer = (AwAUI.Graphics.RenderBackend)typeof(AwAppBuilder)
            .GetProperty("Renderer", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(builder)!;
        var options = new WindowOptions { Title = "fix", Size = new Size(1100, 720) };
        var textEngine = new AwAUI.Text.DefaultTextEngine(AwAUI.Text.SystemFonts.CreateCollection());
        var root = new MainPage();
        UIHost host = AwApp.CreateHost(platform, options, renderer, textEngine, root);
        host.Closed += _ => platform.Exit();
        try
        {
            for (int i = 0; i < 10; i++) platform.RunFrame();
            var c = (CheckersControl)typeof(MainPage).GetField("_checkers", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(root)!;

            // 找视口元素 BoundingRect 原点
            var bounds = GetViewportBounds(host);
            Console.WriteLine($"viewport bounds={bounds}");
            if (bounds is not { } b) throw new Exception("no viewport bounds");

            float w = c.Viewport.Width ?? 900, h = c.Viewport.Height ?? 640;
            var piece = c.Game.GetPiece(0);
            var clip = Vector4.Transform(new Vector4(c.Board.HoleCenter(piece.Hole), 1f), c.Camera.ViewProj(w / h));
            float lx = (clip.X / clip.W + 1f) * 0.5f * w, ly = (1f - clip.Y / clip.W) * 0.5f * h;
            // 模拟客户区坐标点击：视口原点 + 本地坐标
            float cx = b.X + lx, cy = b.Y + ly;
            Console.WriteLine($"piece0 local=({lx:F1},{ly:F1}) client=({cx:F1},{cy:F1})");

            var win = (HeadlessWindow)platform.Windows[0];
            var send = win.GetType().GetMethod("SendPointer", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!;
            var peType = FindType("RawPointerEvent")!;
            var btnsProp = peType.GetProperty("Buttons")!;
            var left = Enum.Parse(btnsProp.PropertyType, "Left");
            var none = Enum.Parse(btnsProp.PropertyType, "None");
            var typeProp = peType.GetProperty("Type")!;
            Send(send, win, peType, typeProp, "Down", cx, cy, left, left);
            Send(send, win, peType, typeProp, "Up", cx, cy, left, none);
            platform.RunFrame();

            Console.WriteLine($"selected={c.SelectedPiece} targets={c.MoveTargets.Count}");
            if (c.SelectedPiece != 0) throw new Exception($"expected selected=0, got {c.SelectedPiece}");
        }
        finally { host.Dispose(); }
    }

    private static (float X, float Y)? GetViewportBounds(UIHost host)
    {
        var rootEl = host.Root?.RootElement;
        if (rootEl == null) return null;
        return Find(rootEl);
    }

    private static (float X, float Y)? Find(Element el)
    {
        if (el.GetType().Name.Contains("GpuViewport"))
        {
            var br = el.GetType().GetProperty("BoundingRect", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (br?.GetValue(el) is Rect r) return (r.X, r.Y);
        }
        foreach (var c in el.ElementChildren)
        {
            var f = Find(c);
            if (f != null) return f;
        }
        return null;
    }

    private static void Send(MethodInfo send, HeadlessWindow win, Type peType, PropertyInfo typeProp, string type, float x, float y, object changed, object buttons)
    {
        var ev = Activator.CreateInstance(peType)!;
        Set(ev, "Position", MakePoint(x, y));
        Set(ev, "Type", Enum.Parse(typeProp.PropertyType, type));
        Set(ev, "ChangedButton", changed);
        Set(ev, "Buttons", buttons);
        send.Invoke(win, new object[] { ev });
    }

    private static object MakePoint(float x, float y)
    {
        var t = FindType("Point")!;
        foreach (var c in t.GetConstructors())
        {
            var ps = c.GetParameters();
            if (ps.Length == 2 && ps[0].ParameterType == typeof(float) && ps[1].ParameterType == typeof(float))
                return c.Invoke(new object[] { x, y });
        }
        throw new NotSupportedException();
    }
    private static void Set(object o, string name, object v)
    {
        var p = o.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        if (p != null && p.CanWrite) { p.SetValue(o, v); return; }
        var f = o.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (f != null) { f.SetValue(o, v); return; }
        foreach (var bf in o.GetType().GetFields(BindingFlags.NonPublic | BindingFlags.Instance))
            if (bf.Name.Contains(name, StringComparison.OrdinalIgnoreCase)) { bf.SetValue(o, v); return; }
    }
    private static Type? FindType(string name)
    {
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
        {
            var t = a.GetType("AwAUI.Platform." + name) ?? a.GetType("AwAUI." + name);
            if (t != null) return t;
        }
        return null;
    }
}
