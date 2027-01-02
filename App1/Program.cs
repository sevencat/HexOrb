using AwAUI;
using AwAUI.Desktop;
using AwAUI.Platform;
using AwAUI.UI;

namespace App1;

public static class Program
{
	public static int Main(string[] args) =>
		AwAppBuilder.Create()
			.ConfigureMountedHost((host, state) =>
			{
				const string dir = @"F:\test\App1\.frames";
				System.IO.Directory.CreateDirectory(dir);
				_ = System.Threading.Tasks.Task.Run(async () =>
				{
					await System.Threading.Tasks.Task.Delay(1800);
					var sw = System.Diagnostics.Stopwatch.StartNew();
					for (int i = 0; i < 54; i++)
					{
						long target = (long)(i * 66.7);
						while (sw.ElapsedMilliseconds < target)
							await System.Threading.Tasks.Task.Delay(1);
						byte[]? data = null;
						int w = 0, h = 0;
						var tcs = new System.Threading.Tasks.TaskCompletionSource<bool>();
						host.Dispatcher?.Post(() =>
						{
							try
							{
								using var bmp = host.CaptureSnapshot();
								if (bmp != null)
								{
									data = bmp.ToRgbaUnpremultiplied();
									w = bmp.Width;
									h = bmp.Height;
								}
							}
							catch (System.Exception ex)
							{
								System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "err.txt"), ex.ToString());
							}
							tcs.TrySetResult(true);
						});
						await tcs.Task;
						if (data == null) break;
						System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, $"f{i:D3}.rgba"), data);
						System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "size.txt"), $"{w} {h}");
					}
					System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "done.txt"), "ok");
				});
			})
			.Run<App>(args);
}

public sealed class App : Application
{
	protected override Node CreateMainView() => new MainPage();

	protected override void ConfigureMainWindow(WindowOptions options)
	{
		options.Title = "AwAUI × D3D11 / ANGLE / Vulkan 3D Control";
		options.Size = new Size(1120, 880);
	}
}
