using AwAUI;
using AwAUI.Desktop;
using AwAUI.Platform;
using AwAUI.UI;

namespace HexOrb;

/// <summary>
/// 应用入口。AwAppBuilder 默认已配置平台、GPU 渲染（不支持时回退软件渲染）、文本引擎与主题。
/// </summary>
public static class Program
{
    public static int Main(string[] args) =>
        AwAppBuilder.Create()
            .Run<App>(args);
}

public sealed class App : Application
{
    protected override Node CreateMainView() => new MainPage();

    protected override void ConfigureMainWindow(WindowOptions options)
    {
        options.Title = "HexOrb · 3D 跳棋";
        options.Size = new Size(1120, 720);
    }
}
