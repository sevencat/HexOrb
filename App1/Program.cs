using AwAUI;
using AwAUI.Desktop;
using AwAUI.Platform;
using AwAUI.UI;
// App1.Gpu.D3D11Control 从 GpuInteropFeature.NativeDeviceHandle 获取 AwAUI 渲染器
// 正在使用的同一个 ID3D11Device；App1.Gpu.AngleControl 通过 ANGLE（EGL + OpenGL ES 2，
// D3D11 后端）渲染到 DXGI 共享纹理；App1.Gpu.VulkanControl 用原生 Vulkan 导入 D3D11
// 共享 NT 纹理渲染，三者都交给 GpuSurface 合成；如需由应用自己创建并注入设备，可用：
//   var device = AwAUI.Rhi.D3D11.D3D11Device.TryCreate();
//   using var renderer = new AwAUI.Render.Gpu.GpuRenderBackend(device, ownsDevice: true);
//   AwAppBuilder.Create().UseRenderer(renderer).Run<App>(args);

namespace App1;

/// <summary>
/// 应用入口（组合根）。默认值已经覆盖平台、GPU 渲染（<c>--software</c> 回退软件渲染）、文本引擎与主题，
/// 只有需要偏离默认值时才在这里调用 <c>Use*</c> 方法。
/// </summary>
public static class Program
{
	public static int Main(string[] args) =>
		AwAppBuilder.Create()
			.Run<App>(args);
}

public sealed class App : Application
{
	// 主视图：桌面端放进主窗口，浏览器 / 移动端直接作为整个视图
	protected override Node CreateMainView() => new MainPage();

	// 只在桌面端生效；窗口默认居中
	protected override void ConfigureMainWindow(WindowOptions options)
	{
		options.Title = "AwAUI × D3D11 / ANGLE / Vulkan 3D Control";
		options.Size = new Size(1120, 680);
	}
}
