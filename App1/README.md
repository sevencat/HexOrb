# App1

AwAUI 桌面应用（Windows / macOS / Linux），默认开启 GPU 渲染并在不支持的环境中自动回退到软件渲染。

## 运行与热重载

```bash
dotnet run
# 强制软件渲染
dotnet run -- --software
# 热重载开发（需要安装 awaui CLI）
awaui dev
```

## AI 辅助开发

```bash
awaui agent init
```

这会为项目安装 `awaui-debug` 实时调试技能，并将 AwAUI 编码与性能护栏写入 `AGENTS.md` / `CLAUDE.md`。

## ANGLE 控件渲染原理

示例界面同时放置两个 GPU 控件：

- 左侧 `Gpu/SpinningCubeControl.cs`（继承 `Gpu/D3D11Control.cs`）：直接用 D3D11 在 AwAUI 渲染器自己的 `ID3D11Device` 上绘制；
- 右侧 `Gpu/AngleSpinningCubeControl.cs`（继承 `Gpu/AngleControl.cs`）：用 OpenGL ES 2 编写绘制代码，经 ANGLE（EGL + OpenGL ES 2，底层仍走 D3D11）渲染，最后同样交给 AwAUI 的 `GpuSurface` 合成到界面中。

两者最终都走“**共享 D3D11 纹理 → GpuSurface 合成**”这一条路径，区别只在于谁往纹理里写像素。

### 整体链路

```text
UI 线程：AwAUI GpuViewport 触发 OnRenderTick
  │
  ▼
AngleControl.OnRender(PixelSize, TimeSpan)
  │
  ├─ 1. EnsureRenderTargets()
  │      在 AwAUI 的 ID3D11Device 上创建 DXGI 共享纹理
  │      (R8G8B8A8_UNORM + RENDER_TARGET + SHADER_RESOURCE + MISC_SHARED)
  │      由 IDXGIResource::GetSharedHandle 拿到 legacy DXGI 全局共享句柄
  │
  ├─ 2. AngleContext.SetSurface(sharedHandle, width, height)
  │      用 eglCreatePbufferFromClientBuffer(EGL_D3D_TEXTURE_2D_SHARE_HANDLE_ANGLE, ...)
  │      把共享纹理包装成 ANGLE 的 pbuffer 表面
  │      ANGLE 用自己内部的 ID3D11Device 打开该共享句柄，把它当作离屏 render target
  │
  ├─ 3. MakeCurrent → glViewport / glClear → AngleSpinningCubeControl.OnDraw(GLES)
  │      GLES 直接往这块共享纹理里画 → glFinish() 等待 ANGLE 的 GPU 工作完成
  │
  └─ 4. InteropFeature.ImportTexture(DxgiGlobalHandle → Rgba8Unorm)
         → GpuSurface.Present(importedTexture, ImplicitSameQueue)
         AwAUI 在自己的渲染 pass 里采样这张纹理，画到界面 Viewport 对应区域
```

### 关键步骤说明

1. **共享纹理由 AwAUI 设备创建**
   `Gpu/D3D11/D3D11Context.cs` 的 `CreateSharedRenderTarget` 在 AwAUI 的 `ID3D11Device` 上创建 `R8G8B8A8_UNORM` 纹理，带 `D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE` 和 `D3D11_RESOURCE_MISC_SHARED`，再调用 `IDXGIResource::GetSharedHandle` 获取 DXGI 传统全局共享句柄。之所以放在 AwAUI 设备上，是因为最终要由 AwAUI 的 `GpuInteropFeature.ImportTexture` 打开同一个句柄做零拷贝合成。

2. **ANGLE 把共享纹理包装成 pbuffer 表面**
   `Gpu/Angle/AngleContext.cs` 先在构造函数里创建 ANGLE 的 EGL display（`EGL_PLATFORM_ANGLE_ANGLE` + `EGL_PLATFORM_ANGLE_TYPE_D3D11_ANGLE` + 硬件设备类型并 `eglInitialize`），并筛选出满足“RGBA8、深度 ≥ 24、无 MSAA”的候选 EGLConfig。
   `SetSurface` 调用 `eglCreatePbufferFromClientBuffer`，bufferType 使用 `EGL_D3D_TEXTURE_2D_SHARE_HANDLE_ANGLE`，clientBuffer 传入共享句柄，属性里带上 `EGL_WIDTH/EGL_HEIGHT`。ANGLE 内部会：
   - 用它的 D3D11 设备 `OpenSharedResource` 打开共享纹理；
   - 校验纹理宽高、mip/array 与所配 EGLConfig 的目标 DXGI 格式一致；
   - 把这张纹理当作 `SwapChain11` 的离屏 render target（`mOffscreenTexture`），没有原生窗口，因此不创建 DXGI swapchain，`eglSwapBuffers`/Present 阶段也不会发生额外拷贝——GLES 的输出直接写在这张共享纹理上。
   - 深度/模板缓冲由 ANGLE 按 EGLConfig 的 `EGL_DEPTH_SIZE` 自行创建，不参与共享。

   EGL 配置本身不暴露 DXGI 格式（ANGLE 的 `EGL_NATIVE_VISUAL_ID` 恒为 0），所以代码按候选顺序逐个尝试创建 pbuffer，直到某个配置接受这张 `R8G8B8A8_UNORM` 纹理；第一个成功的配置同时确定 `EGLConfig` 和后续 `EGLContext`（OpenGL ES 2）。

3. **每帧用 OpenGL ES 2 画进共享纹理**
   `Gpu/AngleControl.cs` 的 `OnRender` 先 `MakeCurrent`，然后设置 `glViewport`、深度测试、清屏色与深度，再调用派生类的 `OnDraw`。`Gpu/AngleSpinningCubeControl.cs` 用 GLSL ES 100 顶点/片元着色器、`VBO + IBO`、`glDrawElements` 绘制带光照的立方体。
   绘制结束后调用 `glFinish()`，它会刷新并等待 ANGLE 的 D3D11 上下文完成，确保跨设备共享纹理的内容已经稳定，随后 AwAUI 设备才能采样到正确像素。这里不需要也不能依赖 `eglSwapBuffers`（pbuffer 表面无窗口交换链）。

4. **AwAUI 导入共享句柄并合成**
   `AngleControl.EnsureRenderTargets` 用同一个共享句柄构造 `ExternalGpuTextureDesc`（`HandleKind = DxgiGlobalHandle`、`Format = Rgba8Unorm`、`TopLeftOrigin = false`、`IsPremultiplied = true`、`OwnsHandle = false`）并调用 `InteropFeature.ImportTexture`，得到 `ImportedGpuTexture`。之后每帧在 `OnRender` 末尾调用：

   ```csharp
   var sync = new ExternalGpuFrameSync { Kind = ExternalGpuSyncKind.ImplicitSameQueue };
   ActiveSurface!.Present(_importedTexture!, in sync, null);
   ```

   `GpuSurface.Present` 告诉 AwAUI 当前视口这一帧使用该纹理作为内容；AwAUI 渲染器随后在绘制 UI 时采样这张纹理，贴到 `GpuViewport` 节点占据的矩形区域，再继续画其余 UI。整个过程没有 CPU 读回（无 `glReadPixels`/`Map`），也没有额外的全屏拷贝 pass。

### 容易踩坑的细节

- **为什么 ANGLE 用独立的 D3D11 设备，而不复用 AwAUI 的设备？**
  D3D11 控件每帧都会完整设置自己的管线状态，因此可以直接复用 AwAUI 的 `ID3D11Device` 立即上下文；而 ANGLE 的 D3D11 后端会在内部缓存管线状态，如果和 AwAUI 渲染器共用同一个立即上下文，外部改状态会导致 ANGLE 缓存失效而出错。现在 ANGLE 使用自己的 D3D11 设备（同一显卡适配器），两边通过 DXGI 共享句柄交换纹理，互不干扰。
- **通道顺序与颜色**：共享纹理是 `R8G8B8A8_UNORM`，通过逐个尝试 EGLConfig 保证 ANGLE 选中同样按 RGBA8 解释的配置，导入 AwAUI 时也用 `Rgba8Unorm`，因此不需要交换 R/B 通道。
- **上下方向**：OpenGL 帧缓冲原点在左下角，而 D3D 纹理通常按左上角理解。导入描述里用 `TopLeftOrigin = false` 告知 AwAUI 采用 GL 方向采样；若写成 `true`，画面会上下颠倒。
- **同步语义**：`glFinish()` 保证 ANGLE 写完后 AwAUI 才采样；`ImplicitSameQueue` 表示与 AwAUI 所在设备/队列按提交顺序隐式同步。若改用 keyed mutex 共享，则需要额外 Acquire/Release。
- **句柄生命周期**：DXGI legacy 共享句柄不是内核句柄，不能传给 `CloseHandle`；`OwnsHandle = false` 表示由我们创建和释放纹理。`ImportedGpuTexture` 在尺寸变化或控件销毁时释放，不能每帧重新导入后立即释放。
- **尺寸变化与销毁**：视口尺寸变化时，`EnsureRenderTargets` 会释放旧导入纹理与旧共享纹理，重新创建共享纹理，并由 `AngleContext.SetSurface` 重建 EGL pbuffer 表面；同一个 `EGLConfig`/`EGLContext` 与已编译的 GL 程序、顶点缓冲会保留复用。销毁顺序为：GL 资源删除 → 解绑并销毁 EGL 表面 → 释放导入纹理与共享纹理 → 销毁 GL 上下文/终止 EGL display → 释放 D3D11 设备引用。

### 相关文件

- `Gpu/Angle/Egl.cs`：EGL 常量与 `av_libglesv2.dll` 的 `EGL_*` 导出函数绑定
- `Gpu/Angle/Gles.cs`：OpenGL ES 2.0 函数绑定、着色器编译/链接辅助
- `Gpu/Angle/AngleContext.cs`：EGL display/config/context 与共享句柄 pbuffer 表面管理
- `Gpu/AngleControl.cs`：共享纹理创建、每帧 GLES 渲染、导入与 `GpuSurface.Present` 合成
- `Gpu/AngleSpinningCubeControl.cs`：GLSL ES 立方体示例
- `Gpu/D3D11/D3D11Context.cs`：AwAUI `ID3D11Device` 上的共享渲染目标与共享句柄获取

## Vulkan 控件渲染原理

界面右侧的 `Gpu/VulkanSpinningCubeControl.cs` 继承 `Gpu/VulkanControl.cs`，直接用系统 `vulkan-1.dll` 的原生 Vulkan API 绘制同一个旋转立方体，再通过 D3D11 共享 NT 句柄交给 AwAUI 合成。

### 链路

```text
AwAUI 的 ID3D11Device（与 D3D11Control 相同的设备）
  │  1. 创建 R8G8B8A8_UNORM 纹理
  │     MiscFlags = D3D11_RESOURCE_MISC_SHARED | D3D11_RESOURCE_MISC_SHARED_NTHANDLE
  │     IDXGIResource1::CreateSharedHandle → NT 共享句柄
  │
  ├─ 2. AwAUI：ImportTexture(DxgiNtHandle, Rgba8Unorm, OwnsHandle = false)
  │        → 内部调用 ID3D11Device1::OpenSharedResource1 打开该句柄
  │
  ├─ 3. 原生 Vulkan：
  │      - 选择与 DXGI 适配器 LUID 相同的物理设备
  │      - vkCreateImage(handleTypes = VK_EXTERNAL_MEMORY_HANDLE_TYPE_D3D11_TEXTURE_BIT)
  │      - vkGetMemoryWin32HandlePropertiesKHR(D3D11_TEXTURE_BIT, NT 句柄) 获取兼容内存类型
  │      - vkAllocateMemory(VkImportMemoryWin32HandleInfoKHR + VkMemoryDedicatedAllocateInfo)
  │      - 渲染进该 VkImage（push constants 传矩阵，离屏 render pass + 自建深度缓冲）
  │      - vkQueueSubmit → vkWaitForFences 等待 GPU 完成
  │
  └─ 4. 关闭原始 NT 句柄
          AwAUI：GpuSurface.Present(ImportedGpuTexture, ImplicitSameQueue)
                 → 在 UI 渲染时采样同一张纹理，贴到 GpuViewport 区域
```

### 关键点

1. **必须选与 D3D11 相同的显卡**
   笔记本等双显卡机器上同时存在 AMD 核显和 NVIDIA 独显。AwAUI 的 D3D11 设备在哪个适配器上，Vulkan 就必须使用同一个物理设备，否则外部内存导入会直接失败（`vkGetMemoryWin32HandlePropertiesKHR` 返回 `VK_ERROR_INITIALIZATION_FAILED`）。
   做法是先通过 `IDXGIDevice::GetAdapter` → `IDXGIAdapter::GetDesc` 取 AwAUI D3D11 设备的 `AdapterLuid`，再在 Vulkan 中用 `vkGetPhysicalDeviceProperties2` + `VkPhysicalDeviceIDProperties` 读取每个物理设备的 `deviceLUID`，选 LUID 相同的那一个（并确认它支持图形队列与 `VK_KHR_external_memory_win32`）。

2. **D3D11 分配纹理，Vulkan 导入**
   `Gpu/D3D11/D3D11Context.cs` 的 `CreateSharedNtRenderTarget` 创建带 `SHARED | SHARED_NTHANDLE` 的 RGBA8 渲染目标，`IDXGIResource1::CreateSharedHandle` 生成 NT 句柄。Vulkan 侧 `vkCreateImage` 带 `VkExternalMemoryImageCreateInfo(handleTypes = D3D11_TEXTURE_BIT)`，用 `vkGetMemoryWin32HandlePropertiesKHR` 校验并取得可用的 `memoryTypeBits`，再在 `VkMemoryAllocateInfo` 的 `pNext` 链上同时挂 `VkImportMemoryWin32HandleInfoKHR`（`handleType = D3D11_TEXTURE_BIT`）和必需的 `VkMemoryDedicatedAllocateInfo`，最后 `vkBindImageMemory` 绑定到该 VkImage。

3. **离屏 Vulkan 渲染**
   设备启用 `VK_KHR_external_memory_win32` 扩展；没有窗口/交换链。`Gpu/Vulkan/VulkanContext.cs` 创建一个带颜色附件（导入的 RGBA8 图像，`GENERAL` 布局，`loadOp = CLEAR`）和自有 `D32_SFLOAT` 深度附件的 render pass，以及顶点布局为 pos/normal/color（stride 36）的图形管线。矩阵通过 128 字节 push constants（两个 `mat4`）传入，顶点/片元着色器是 `Gpu/Vulkan/Shaders/cube.vert/.frag` 经 glslang 预编译得到的 SPIR-V（内嵌在 `Gpu/Vulkan/CubeSpirv.cs`）。每帧用一个可复用的命令缓冲记录 render pass、绑定顶点/索引缓冲、`vkCmdDrawIndexed`，提交到图形队列后用 `vkWaitForFences` 等 GPU 完成，AwAUI 才采样纹理。

4. **上下方向**
   Vulkan 帧缓冲 Y 轴向下，与 D3D11/OpenGL 相反，因此顶点着色器里把裁剪空间 Y 取反（`gl_Position.y = -clip.y`），这样导入 AwAUI 时用 `TopLeftOrigin = true` 即可得到与另外两个控件一致的朝向。

5. **句柄与同步生命周期**
   `vkAllocateMemory` 导入 NT 句柄不会转移句柄所有权：Vulkan 内存对象持有 payload 引用，应用仍需在导入完成后 `CloseHandle` 原始句柄；AwAUI 的 `OpenSharedResource1` 也已经在导入时持有自己的资源引用（`OwnsHandle = false`，不需要 AwAUI 关闭）。Vulkan 渲染结束后通过 fence 等待完成，再由 `GpuSurface.Present` 提交给 AwAUI。尺寸变化时重建 D3D11 共享纹理、重新打开/导入句柄并重建 Vulkan 的 VkImage、深度附件和 framebuffer；管线、命令池和顶点/索引缓冲保持不变。

### 相关文件

- `Gpu/Vulkan/VkApi.cs`：`vulkan-1.dll` 函数与结构体绑定
- `Gpu/Vulkan/VulkanContext.cs`：Vulkan 实例/设备/管线、共享 NT 句柄导入与离屏渲染
- `Gpu/Vulkan/CubeSpirv.cs`：预编译的立方体 SPIR-V
- `Gpu/Vulkan/Shaders/cube.vert`、`cube.frag`：GLSL 450 源码
- `Gpu/VulkanControl.cs`：D3D11 共享纹理创建、NT 句柄导入与 `GpuSurface.Present` 合成
- `Gpu/VulkanSpinningCubeControl.cs`：原生 Vulkan 立方体示例

## 液态玻璃 / 折射效果原理

界面下方 `Gpu/LiquidGlassControl.cs` 继承 `Gpu/D3D11Control.cs`，在 AwAUI 的 `ID3D11Device` 上用一个全屏 Studio 风格像素着色器（`vs_4_0` + `ps_4_0`，运行时由 `D3DCompile` 编译）实时绘制动态背景和液态玻璃：一条缓慢浮动、呼吸的玻璃药丸，以及周围三颗漂浮的玻璃水珠。仍然走“共享 D3D11 纹理 → `GpuSurface` 合成”的零拷贝路径，没有额外设备或纹理。

### 着色器做了什么

1. **动态背景 `Background(q, t)`**：在高度归一化坐标（y ∈ [-0.5, 0.5]）中叠加渐变底色、4 个随时间移动的彩色高斯色团（蓝/品红/橙/紫）以及两组斜向移动条纹，条纹让折射扭曲一眼可见。
2. **圆角盒 SDF `SdRoundBox`**：药丸是圆角矩形（半高 0.285、圆角 0.275，近似胶囊），水珠是 `halfSize = radius` 的圆形特例；`SdGradient` 用有限差分求 SDF 梯度 `g`（边缘法线方向）。
3. **折射采样**：`sampleP = center + rel * 0.93 + g * bend * refr`。内部轻微放大（0.93），在宽度为 `0.62 * min(halfSize)` 的倒角带内 `bend = (1 - e)²` 从 1 衰减到 0，把背景采样点沿法线向外推，于是圆角边缘会“吸入”并挤压周围背景，呈现透镜/玻璃边缘的折射弯折；再叠加一点随时间变化的正弦微扰，让玻璃内部有轻微液态晃动。
4. **色散与磨砂**：R/B 通道沿梯度偏移 `±ca` 采样（边缘最大、内部很小），产生可见的色边；每组通道再取 2~3 个偏移样本平均，形成轻微磨砂模糊。
5. **高光与立体感**：
   - 按倒角朝向与左上光源方向的点积叠加白色高光弧和右下冷色反光；
   - 沿边缘的菲涅尔辉光和一条 1~2 像素的亮边；
   - 一条随时间横向扫过的镜面高光带（sheen）；
   - 顶部提亮、底部压暗的垂直光照渐变；
   - 向下偏移的两层柔和投影（药丸和水珠都有）。
6. **抗锯齿合成**：`alpha = 1 - smoothstep(-aa, aa, sd)` 在 SDF 边界做 1 像素多重采样式混合，玻璃与投影合成后输出不透明 RGBA8。

### 动画与交互

- 常量缓冲 `cbuffer Constants { float2 Resolution; float Time; float Pad; }` 每帧通过 `UpdateSubresource` 更新；`Time` 只在 `Paused == false` 时累加，因此“暂停旋转”也会暂停玻璃动画，“连续渲染：关”时仅在请求帧时推进。
- “重置角度”同时调用 `ResetAnimation()` 把液态玻璃动画时间归零。
- 顶点着色器不使用顶点缓冲，用 `SV_VertexID` 生成全屏三角形（`Draw(3)`，输入布局为 `null`）。

### 相关文件

- `Gpu/LiquidGlassControl.cs`：HLSL 全屏着色器、常量缓冲与动画时间管理
- `Gpu/D3D11/D3D11Context.cs`：新增 `SetPixelConstantBuffer`（`PSSetConstantBuffers`, slot 16）与 `Draw`（slot 13）
- `Gpu/D3D11/ComInterop.cs`：新增对应虚表索引
- `MainPage.awaui`：三个视口下方新增液态玻璃面板，并接入暂停/重置/连续渲染控制
