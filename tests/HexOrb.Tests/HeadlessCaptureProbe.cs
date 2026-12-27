using System;
using System.IO;
using System.Text;
using AwAUI;
using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.Render;
using AwAUI.Text;
using AwAUI.UI;

namespace HexOrb.Tests;

/// <summary>诊断用：用 Headless + 软件渲染挂载 MainPage，把窗口位图写成 PPM 并统计像素。</summary>
public static class HeadlessCaptureProbe
{
    public static void Run(string[] args)
    {
        var platform = new HeadlessPlatform();
        var options = new WindowOptions { Title = "HexOrb Probe", Size = new Size(900, 640) };
        var root = new MainPage();
        using var renderer = new SoftwareRenderBackend();
        var textEngine = new DefaultTextEngine(SystemFonts.CreateCollection());
        UIHost host = AwApp.CreateHost(platform, options, renderer, textEngine, root);
        host.Closed += _ => platform.Exit();

        try
        {
            for (int i = 0; i < 20; i++) platform.RunFrame();

            if (platform.Windows.Count == 0) { Console.WriteLine("no windows"); return; }
            var window = (HeadlessWindow)platform.Windows[0];
            var fb = window.Framebuffer ?? throw new InvalidOperationException("no framebuffer");
            Console.WriteLine($"fb type={fb!.GetType().FullName} w={fb.Width} h={fb.Height} rowBytes={fb.RowBytes}");

            int w = fb.Width, h = fb.Height, stride = fb.RowBytes;
            long r = 0, g = 0, b = 0; int dark = 0, total = 0;
            var bytes = new byte[w * h * 3];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    var px = fb.GetPixel(x, y);
                    int i = (y * w + x) * 3;
                    byte rr = (byte)Math.Clamp((int)(px.R * 255f + 0.5f), 0, 255);
                    byte gg = (byte)Math.Clamp((int)(px.G * 255f + 0.5f), 0, 255);
                    byte bb = (byte)Math.Clamp((int)(px.B * 255f + 0.5f), 0, 255);
                    bytes[i] = rr; bytes[i + 1] = gg; bytes[i + 2] = bb;
                    r += rr; g += gg; b += bb;
                    if (rr < 20 && gg < 20 && bb < 20) dark++;
                    total++;
                }
            }
            Console.WriteLine($"avg rgb=({r / total},{g / total},{b / total}) dark={dark}/{total}");

            var path = Path.Combine(Path.GetTempPath(), "hexorb_probe.ppm");
            using var fs = File.Create(path);
            fs.Write(Encoding.ASCII.GetBytes($"P6\n{w} {h}\n255\n"));
            fs.Write(bytes);
            Console.WriteLine("saved " + path);
        }
        finally
        {
            host.Dispose();
        }
    }
}
