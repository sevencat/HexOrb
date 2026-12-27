using System;
using System.Reflection;
using AwAUI;
using AwAUI.Desktop;
using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.UI;
using HexOrb.Gpu.Checkers;

namespace HexOrb.Tests;

/// <summary>
/// GPU 渲染链路冒烟（Headless + UseGpuRenderer）：
/// 验证 GpuViewport 拿到非零尺寸（共享纹理才能创建）、interop 就绪、CheckersControl 完成初始化并出帧。
/// Headless 平台默认是软件渲染（无 interop），GpuViewport 会保持 0×0 不初始化，所以这里显式用 D3D11 后端。
/// </summary>
public static class GpuHeadlessSmoke
{
    public static int Run()
    {
        var platform = new HeadlessPlatform();
        var builder = AwAppBuilder.Create().UsePlatform(platform).UseGpuRenderer();
        var renderer = (AwAUI.Graphics.RenderBackend)typeof(AwAppBuilder)
            .GetProperty("Renderer", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(builder)!;
        var options = new WindowOptions { Title = "HexOrb GPU", Size = new Size(900, 640) };
        var textEngine = new AwAUI.Text.DefaultTextEngine(AwAUI.Text.SystemFonts.CreateCollection());
        var root = new PageWithViewport();
        UIHost host = AwApp.CreateHost(platform, options, renderer, textEngine, root);
        host.Closed += _ => platform.Exit();
        try
        {
            for (int i = 0; i < 20; i++) platform.RunFrame();
            var c = root.Checkers;
            Console.WriteLine($"pixel={c.PixelSize.Width}x{c.PixelSize.Height} initialized={c.IsInitialized} err={c.InitializationError ?? "-"} renderer={c.Context?.Renderer ?? "-"} luid={c.AdapterLuid:X} drawcalls={c.DrawCalls} instances={c.InstanceCount}");
            return c.IsInitialized && c.InitializationError == null && c.PixelSize.Width > 0 && c.DrawCalls == 1 ? 0 : 2;
        }
        finally
        {
            host.Dispose();
        }
    }

    private sealed class PageWithViewport : Component
    {
        public CheckersControl Checkers { get; } = new() { Width = 900, Height = 640 };

        protected override Node Build()
        {
            var list = new NodeList(1);
            list.Add(Checkers.Viewport);
            return new Div { Class = "root", Children = list };
        }
    }
}
