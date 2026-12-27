# 3D 跳棋设计文档（AwAUI + ANGLE / GLES 3.0）

> 需求来源：`3d 跳棋.md`（架构与核心实现方案）
> 渲染基线：`F:\test\App1` 的 ANGLE 链路（EGL + OpenGL ES 3.0 → D3D11 → DXGI 共享纹理 → AwAUI `GpuSurface` 合成）
> 重点问题：ANGLE 的 DXGI 共享句柄**没有做适配器 LUID 匹配**——共享纹理必须落在一块确定的 GPU 上，否则在同机双显卡环境下 `OpenSharedResource` 失败（或取到错误的共享资源），表现为首帧黑屏或 EGL 表面创建失败。
> 任务计划见仓库 `.bdsharp` 中的 epic `hexorb-864ddf`（本文第 8 节列出拆解）。

---

## 1. 需求与约束

### 1.1 功能需求

- 3D 六角星（大卫之星）跳棋盘，共 **121 个孔位**，**6 阵营 × 10 颗棋子 = 60 颗**玻璃珠质感棋子。
- 视角：透视相机，右键拖拽 Orbit 环绕棋盘中心，滚轮缩放。
- 交互：点击棋子选中；点击空孔位落子；跳跃采用抛物线腾空动画，支持多段连续跳跃。
- 视觉（按 `3d 跳棋.md` 技术点二）：半透明彩色玻璃、锐利主高光 + 柔和光晕、边缘菲涅尔反射、选中脉动；棋子按相机距离从远到近排序后混合。
- 必须零 CPU 读回（无 `glReadPixels` / `Map`），最终在 AwAUI 界面中合成。

### 1.2 技术约束

- 宿主：AwAUI 0.3.25（`AwAUI.Desktop.App` + `AwAUI.Markup`，.NET 11，`AllowUnsafeBlocks`）。
- 不得复用 AwAUI 自己的 `ID3D11Device` 立即上下文给 ANGLE（ANGLE 内部缓存管线状态，外部改动会破坏其状态缓存）——沿用 `App1` 的“**独立 D3D11 设备 + DXGI 共享纹理交换**”模型。
- `App1` 的 `AngleContext` 目前用 `EGL_PLATFORM_ANGLE_ANGLE + EGL_PLATFORM_ANGLE_TYPE_D3D11_ANGLE + HARDWARE` 创建显示设备，**未做 LUID 匹配**；这是本次必须在 `HexOrb` 中修正的第一风险点（见第 2 节与 `hexorb-864ddf.1`）。

### 1.3 非目标

- 不做多人联网、AI 对手（保留接口，P2 以后）。
- 不做棋盘纹理贴图/后处理（Bloom 等）——首版用片元着色器完成高光与菲涅尔。
- 不追求完整 121 孔规则变体（首版实现标准 6 人 10 子布局 + 单步/跳跃/连跳）。

---

## 2. ANGLE 渲染链路（含 LUID 匹配修正）

### 2.1 链路总览

```text
UI 线程：AwAUI GpuViewport.OnRenderTick
  │
  ▼
CheckersControl.OnRender(PixelSize, TimeSpan)            （继承 AngleControl）
  │
  ├─ 1. D3D11Context.Attach(NativeDeviceHandle)
  │      取得 AwAUI 自己的 ID3D11Device + ImmediateContext
  │      D3D11Context.GetAdapterLuid() → LUID_0 （来自 IDXGIAdapter::GetDesc）
  │
  ├─ 2. AngleContext(luid: LUID_0)
  │      EGL_ANGLE_platform_angle_d3d:
  │        EGL_PLATFORM_ANGLE_TYPE_ANGLE = D3D11
  │        EGL_PLATFORM_ANGLE_DEVICE_TYPE_ANGLE = HARDWARE
  │        EGL_PLATFORM_ANGLE_D3D11_DEVICE_ANGLE / EGL_PLATFORM_ANGLE_NATIVE_PLATFORM_TYPE_ANGLE?
  │        → 用 EGL_PLATFORM_ANGLE_D3D11_DEVICE_ANGLE + ID3D11Device* 或
  │          EGL_PLATFORM_ANGLE_D3D11_DEVICE_LUID_ANGLE? （以实际 ANGLE 头文件为准）
  │
  ├─ 3. EnsureRenderTargets(width, height)
  │      在 AwAUI 的 ID3D11Device 上 CreateSharedRenderTarget
  │      （R8G8B8A8_UNORM + RENDER_TARGET + SHADER_RESOURCE + MISC_SHARED）
  │      IDXGIResource::GetSharedHandle() → legacy DXGI 全局共享句柄
  │
  ├─ 4. angle.SetSurface(sharedHandle, width, height)
  │      eglCreatePbufferFromClientBuffer(EGL_D3D_TEXTURE_2D_SHARE_HANDLE_ANGLE, ...)
  │      ANGLE 用同一 LUID 的 D3D11 设备 OpenSharedResource 打开该纹理，
  │      当作 SwapChain11 的 mOffscreenTexture（离屏 render target）
  │
  ├─ 5. MakeCurrent → glViewport / 深度测试 / 清屏
  │      OnCreateResources(ctx) / OnDraw(ctx, size, elapsed)
  │        ├─ Pass1 棋盘底座（不透明，深度写入）
  │        ├─ Pass2 落子提示光圈（可选，半透明）
  │        └─ Pass3 glDrawElementsInstanced 60 棋子（混合、排序）
  │      glFinish()  ← 保证 ANGLE 的 D3D11 工作完成后 AwAUI 才采样
  │
  └─ 6. ActiveSurface.Present(importedTexture, ImplicitSameQueue, null)
         ExternalGpuTextureDesc { HandleKind = DxgiGlobalHandle, Format = Rgba8Unorm,
                                  TopLeftOrigin = false, IsPremultiplied = true, OwnsHandle = false }
```

### 2.2 为什么 LUID 必须匹配（根因分析）

1. **共享资源是“按适配器 + 进程”索引的。** `IDXGIResource::GetSharedHandle` 得到的 legacy 句柄，只对**同一适配器**（DXGI LUID 相同）上的设备有意义；`OpenSharedResource` 会用调用方设备的适配器去解析该句柄。
2. **`App1` 的 `AngleContext` 创建显示设备时没有指定适配器。** ANGLE 的 D3D11 后端会自行枚举适配器并选择默认设备（通常是显示器所在适配器），而 AwAUI 的 `ID3D11Device` 可能创建在**另一块适配器**上（笔记本双显卡：核显 + 独显，或远程桌面/虚拟显卡切换）。两边 LUID 不一致 → ANGLE `OpenSharedResource` 失败或取到错误资源。
3. **ANGLE 自身不做 LUID 校验。** `SwapChain11::resetOffscreenColorBuffer` 对外部共享句柄只做 `OpenSharedResource`（失败再试 `OpenSharedResource1`），然后检查 `D3D11_BIND_RENDER_TARGET`；**没有 `GetAdapterLuid` 比较**。因此错误不会以清晰的诊断出现，而是 `EGL_BAD_SURFACE` / 黑纹理，问题极难定位。
4. **共享句柄的两种形态不要混用。** `App1` 的 `AngleControl` 用的是 legacy `D3D11_RESOURCE_MISC_SHARED` + `GetSharedHandle`（配合 `EGL_D3D_TEXTURE_2D_SHARE_HANDLE_ANGLE`）；`CreateSharedNtRenderTarget` 走的是 `MISC_SHARED_NTHANDLE` + `IDXGIResource1::CreateSharedHandle`，是给 Vulkan 用的。ANGLE 的 `EGL_D3D_TEXTURE_2D_SHARE_HANDLE_ANGLE` 只接受前者；若误用 NT 句柄会在 `OpenSharedResource` 上失败。

### 2.3 修正方案（`hexorb-864ddf.1` 的验收核心）

`AngleContext` 构造时接收 AwAUI 设备的适配器 LUID，并在创建 EGL display 时显式绑定：

1. **取 LUID**：`D3D11Context.GetAdapterLuid()` 已实现（`IDXGIDevice::GetAdapter` + `IDXGIAdapter::GetDesc`，LUID 位于 `DXGI_ADAPTER_DESC` 偏移 296）。返回值是 `ulong`，低 32 位、高 32 位即 `LUID.LowPart` / `LUID.HighPart`。
2. **EGL 侧绑定**：`eglGetPlatformDisplayEXT(EGL_PLATFORM_ANGLE_ANGLE, ..., attribs)` 的属性表里加入适配器选择项（具体常量名以实际 `av_libglesv2.dll` 版本导出的 ANGLE 头文件为准，候选有 `EGL_PLATFORM_ANGLE_D3D11_DEVICE_ANGLE`、`EGL_PLATFORM_ANGLE_DEVICE_LUID_ANGLE` 等）。**实现时先枚举 `eglQueryString(display, EGL_EXTENSIONS)` 确认该 ANGLE 版本支持哪些属性**，不支持时回退到第 3 步。
3. **打开后的强校验**：`eglInitialize` 后调用 `eglQueryDisplayAttribANGLE`（或同版本提供的等价查询）读取 ANGLE 实际使用的设备 LUID，与 `AwAUI LUID` 比较；**不一致直接抛出带两个 LUID 的明确异常**，而不是静默渲染黑屏。这是“ANGLE 的共享句柄未做 LUID 匹配”在应用层的兜底闭环。
4. **失败降级**：若该 ANGLE 版本无法绑定 LUID，采用备选顺序——①尝试 `EGL_PLATFORM_ANGLE_D3D11_DEVICE_ANGLE` 直接传 `ID3D11Device*`；②两者都不可用时记录告警并在 `AngleControl` 上暴露 `LuidMismatch` 状态，让上层选择换设备或报错；**不允许带着不确定的 LUID 继续渲染并静默黑屏**。

> 注：`App1/Gpu/Angle/Egl.cs` 中当前只声明了 `PLATFORM_ANGLE_ANGLE`、`PLATFORM_ANGLE_TYPE_ANGLE`、`PLATFORM_ANGLE_DEVICE_TYPE_ANGLE`、`PLATFORM_ANGLE_TYPE_D3D11_ANGLE`、`PLATFORM_ANGLE_DEVICE_TYPE_HARDWARE_ANGLE`；`HexOrb` 需补充新常量与 `QueryDisplayAttribANGLE` 的 P/Invoke。

### 2.4 与 `App1` 的具体差异（移植时逐条对齐）

| 项 | App1 | HexOrb（本次） |
|---|---|---|
| 设备绑定 | 不指定适配器（缺陷） | `AngleContext(luid)` + `eglQueryDisplayAttribANGLE` 强校验 |
| 上下文版本 | `EGL_CONTEXT_CLIENT_VERSION = 2`（GLES 2.0） | **3.0**（`3, EGL_NONE`），着色器用 `#version 300 es` |
| EGLConfig | RGBA8 + depth≥24 + 无 MSAA，逐个尝试 | 保留“逐个尝试”策略，另偏好 `EGL_SURFACE_TYPE = PBUFFER_BIT`、`EGL_RENDERABLE_TYPE = OPENGL_ES3_BIT` |
| 共享纹理 | `R8G8B8A8_UNORM` + `MISC_SHARED` | 同左（legacy `GetSharedHandle`，绝不误用 NT 句柄） |
| 合成 | `TopLeftOrigin = false`、`IsPremultiplied = true` | 同左；每帧 `glFinish()` 后 `Present(ImplicitSameQueue)` |
| 资源尺寸变化 | 重建共享纹理 + `SetSurface` | 同左；保留 GL 程序与 VBO |
| 深度/模板 | ANGLE 按 EGLConfig 自建，不共享 | 同左；跳棋只需 depth 24 |

### 2.5 生命周期与销毁顺序（沿用 `AngleControl`）

```text
OnInitialize:    D3D11Context.Attach → AngleContext(luid) → （延迟）EGL display 创建
OnRender:        EnsureRenderTargets（尺寸变化重建）→ MakeCurrent → OnCreateResources（一次）
                 → OnDraw → glFinish → Present
OnDeinitialize:  OnDestroyResources（GL 删除）→ ReleaseRenderTargets
                 → AngleContext.Dispose → D3D11Context.Dispose
```

- 销毁顺序必须保持 `AngleControl` 的顺序（GL 资源 → EGL 表面 → 导入纹理/共享纹理 → GL 上下文/EGL display → D3D11 设备引用）。
- `ImportedGpuTexture` 与共享纹理**不能每帧重新导入**；只在尺寸变化或控件销毁时释放。

---

## 3. 棋盘与逻辑坐标系

### 3.1 轴向坐标与世界坐标

逻辑坐标 \((q, r)\) 使用六边形轴向坐标；世界坐标（孔位间距 \(d\)，棋盘表面高度 \(Y_0\)，棋子半径 \(R\)）：

\[
X = d \cdot \left(q + \frac{r}{2}\right), \qquad
Z = d \cdot \left(\frac{\sqrt{3}}{2} r\right), \qquad
Y = Y_0 + R
\]

- 反向映射（用于拾取落点）：
\[
r_f = \frac{2 Z}{\sqrt{3}\, d}, \qquad q_f = \frac{X}{d} - \frac{r_f}{2}
\]
- 最近孔位用 Cube Rounding：
\[
x = q_f,\ y = -q_f - r_f,\ z = r_f
\]
对 \(x, y, z\) 各自取整得 \(rx, ry, rz\)；若四舍五入误差最大者修正一次，再还原 \(q = rx,\ r = rz\)。

### 3.2 121 孔位几何定义

六角星（大卫之星）由两个半径 \(4d\) 的等边三角形叠加构成，星内及 6 个尖角共 **121 个合法孔位**：

- 以轴向坐标为中心点，逐层枚举半径 0..4 的六边形环，再取“属于两个大三角形之一”的孔位集合；
- 生成结果需满足：孔位总数 = 121，且每个孔位有稳定索引 `holeIndex = 0..120` 与 `(q, r)` 双向映射表（`Dictionary<(int,int), int>` 在初始化阶段构建一次，渲染与逻辑都查表，避免重复计算）；
- 每个孔位在世界坐标中是一个凹槽（小圆环/六边形凹坑），底座网格与凹槽顶点数据一起生成并写入**静态 VBO**。

### 3.3 孔径与容差

- 孔位间距 \(d\) 取 1.0（世界单位），\(Y_0 = 0\)，棋子半径 \(R = 0.36 d\)。
- 拾取时要求落点到孔位中心的距离 \(< 0.45 d\) 才判定为有效落子（与需求文档一致）。

---

## 4. 核心渲染实现

### 4.1 切换 GLES 3.0 的必要改动

`App1` 的 `AngleContext` 用 `EGL_CONTEXT_CLIENT_VERSION = 2` 且着色器是 GLSL ES 100；`3d 跳棋.md` 的着色器是 `#version 300 es`（ES 3.0）。因此：

- 上下文属性改为 `EGL_CONTEXT_CLIENT_VERSION = 3`（EGLConfig 的 `EGL_RENDERABLE_TYPE` 用 `EGL_OPENGL_ES3_BIT`，值 `0x0040`）；
- `Gles` 需补充 ES 3.0 入口：`glVertexAttribDivisor`、`glDrawElementsInstanced`、`glBindVertexArray`、`glGenVertexArrays`、`glDeleteVertexArrays`、`glBufferSubData`、`glBlendFunc`、`glDepthMask`、`glUniform1f`/`glUniform3f`/`glUniform4f`、`glUniformMatrix4fv`（已有）等；
- 若 ANGLE 版本对 ES3 的 `EGL_RENDERABLE_TYPE` 位有差异，需要与 `App1` 一样“逐个 config 尝试”直到 pbuffer 创建成功。

### 4.2 实例化渲染（技术点一）

每个棋子是一个单位球体（经纬度划分生成，含 `aPos` / `aNormal`，`divisor = 0`），所有 60 颗共享同一份 VBO/EBO，通过 `glDrawElementsInstanced` **一次提交**。

实例数据布局（28 字节，紧密排列）：

```csharp
[StructLayout(LayoutKind.Sequential)]
public struct PieceInstanceData
{
    public Vector3 WorldPos; // location = 2
    public Vector4 Color;    // location = 3（xyz 颜色，w 高亮/脉冲强度）
}
```

VAO 设置（与 `3d 跳棋.md` 一致）：

```csharp
Gles.BindVertexArray(vao);

// 静态球体顶点：location 0 = Pos, location 1 = Normal
Gles.BindBuffer(Gles.ARRAY_BUFFER, sphereVbo);
Gles.EnableVertexAttribArray(0);
Gles.VertexAttribPointer(0, 3, Gles.FLOAT, 0, 6 * sizeof(float), IntPtr.Zero);
Gles.EnableVertexAttribArray(1);
Gles.VertexAttribPointer(1, 3, Gles.FLOAT, 0, 6 * sizeof(float), (IntPtr)(3 * sizeof(float)));

// 动态实例数据：location 2 = InstancePos, location 3 = InstanceColor
Gles.BindBuffer(Gles.ARRAY_BUFFER, instanceVbo);
Gles.EnableVertexAttribArray(2);
Gles.VertexAttribPointer(2, 3, Gles.FLOAT, 0, 7 * sizeof(float), IntPtr.Zero);
Gles.VertexAttribDivisor(2, 1);
Gles.EnableVertexAttribArray(3);
Gles.VertexAttribPointer(3, 4, Gles.FLOAT, 0, 7 * sizeof(float), (IntPtr)(3 * sizeof(float)));
Gles.VertexAttribDivisor(3, 1);

Gles.BindBuffer(Gles.ELEMENT_ARRAY_BUFFER, sphereEbo);
Gles.BindVertexArray(0);
```

每帧上传：**先 `glBufferData(target, size, null, GL_DYNAMIC_DRAW)` 做缓冲区孤立，再 `glBufferSubData` 写入实例数组**，避免 GPU 管线停顿；`glDrawElementsInstanced(GL_TRIANGLES, indexCount, GL_UNSIGNED_INT, 0, count)` 一次性提交。实例数组按相机距离**降序**排序（远 → 近）。

### 4.3 玻璃珠着色器（技术点二）

完整 GLSL ES 3.0 源码见 `3d 跳棋.md`：顶点着色器完成 `aPos * uRadius + iWorldPos` 与 `uViewProj`；片段着色器实现：

- 菲涅尔：`fresnel = pow(1 - max(dot(N,V),0), 3)`；
- 内部透射/次表面：`internalGlow = pow(max(dot(N,-L),0), 2) * 0.45`；
- 双层高光：主高光指数 128 × 1.5，柔和光晕指数 16 × 0.25；
- 选中脉动：`vColor.w > 0.5` 时 `fresnel * (0.6 + 0.4 * sin(uTime * 6))`；
- 输出 alpha = `clamp(0.55 + fresnel * 0.4 + specPrimary, 0, 1)`。

渲染状态顺序（严格）：

1. **Pass 1 棋盘底座**：`glDepthMask(GL_TRUE)`、`glDisable(GL_BLEND)`、`glEnable(GL_DEPTH_TEST)`，绘制不透明底座与凹槽。
2. **Pass 2 落子提示光圈**（可选）：半透明，贴合棋盘表面。
3. **Pass 3 玻璃棋子**：`glEnable(GL_BLEND)`、`glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA)`、保持深度测试但 `glDepthMask(GL_FALSE)`，按远到近排序后实例化绘制。

`glClear`：`glClearColor(0.04f, 0.06f, 0.12f, 1f)` + `glClear(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT)`（沿用 `AngleControl` 的清屏色）。

### 4.4 矩阵约定（与 `App1` 一致）

`System.Numerics` 是行主序矩阵；`App1/AngleSpinningCubeControl.cs` 直接 `UniformMatrix4fv(..., transpose=0, (float*)&matrix)` 上传，并在注释中说明这与 GLSL 的列主序 + 行向量约定匹配。`HexOrb` 的 `ViewProj = World * View * Proj` 逐字节上传，**保持一致，不要额外转置**。

`Matrix4x4.CreateLookAt` / `CreatePerspectiveFieldOfView` 与 `3d 跳棋.md` 的 NDC 推导（`y_ndc = 1 - 2*y_screen/H`）配套使用。

---

## 5. 交互与拾取

### 5.1 屏幕坐标 → 射线

输入坐标需从**控件本地坐标**换算：`PixelSize`（`GpuViewport` 的渲染尺寸）与 `MainPage` 中的控件显示尺寸可能不同，需乘以缩放比（设备像素比）。随后：

\[
x_{ndc} = \frac{2x_{screen}}{W} - 1, \qquad
y_{ndc} = 1 - \frac{2y_{screen}}{H}
\]

用 `Matrix4x4.Invert(viewProj)` 反投影近/远平面点，做透视除法得到 `Origin` / `Direction`（代码见 `3d 跳棋.md` 第 3 节）。

### 5.2 球体求交与棋盘平面求交

- 遍历 60 颗棋子：`tca = dot(C - O, D)`，`tca < 0` 跳过；`d² = dot(L,L) - tca²`，`d² > R²` 跳过；`t = tca - sqrt(R² - d²)`，取最小 `t`。
- 未命中棋子：与平面 \(Y = Y_0\) 求交，`t = (Y_0 - O_y) / D_y`；`|D_y| < 1e-5` 或 `t < 0` 视为无效点击；`P_hit = O + t·D`，反算 `(q, r)` 后 Cube Rounding，距离 `< 0.45 d` 才判定为有效孔位。

### 5.3 交互状态机

```text
Idle ──点击己方棋子──▶ Selected(pieceId)
  ▲                        │
  │ 点击其它己方棋子/空白     ├── 点击合法目标孔位 ──▶ 触发移动（动画）──▶ Idle
  └────────────────────────┘
```

- 选中棋子高亮：`PieceInstanceData.Color.w = 1.0`（像素着色器根据 `w > 0.5` 做脉动）。
- 合法落子提示：由规则引擎返回的可落子孔位集合驱动 Pass 2 光圈。

### 5.4 AwAUI 输入接线（`hexorb-864ddf.8` 需先验证）

`App1` 只用了 `GpuViewport` 的渲染回调，没有输入示例。`AwAUI.UI`（0.3.25）中存在指针与滚轮事件（`OnPointerDown/Up/Move`、`OnWheel`、`OnPointerCancel`、`PointerId`/`PointerType`/`WheelDeltaY` 等）。实现时：

1. 通过 `GpuControl.Viewport` 挂到 `.awaui` 页面后，在组件中注册指针/滚轮处理（具体 API 以 0.3.25 编译期校验为准）；
2. 左键：选中/落子；右键拖拽：Orbit；滚轮：缩放；
3. 指针坐标换算到 `PixelSize` 空间的缩放比要统一在 `CheckersControl` 内处理，不要散落在页面代码里。

---

## 6. 游戏逻辑

### 6.1 数据模型

```csharp
enum Faction : byte { None = 0, Red, Orange, Yellow, Green, Cyan, Blue } // 6 阵营
struct Hole { int Q; int R; int Index; }        // 121 个孔位
BoardState: Hole[121] + int[] pieceAtHole + PieceState[60] { Id, Faction, HoleIndex }
```

- 6 阵营各 10 子：把 121 孔位按 6 个星角区域分配，每个星角 10 孔（起始位）；布局需保证每阵营初始 10 子互不重叠且彼此相连（初始化时用几何判定，参考 `3d 跳棋.md` 的 121 孔位集合）。
- 移动规则：单步移动到相邻空孔；跳跃需跨过恰好一颗棋子（任意阵营）落在其正对的空孔；支持多段连续跳跃，整条路径合并为一次动画。

### 6.2 移动路径

- `MoveRequest { pieceId, List<int> pathHoles }`，第一个元素是起点、最后一个是终点。
- 动画：每一跳用抛物线 \(Y(t) = Y_0 + R + 4H \cdot t(1-t)\)，水平方向线性插值，`t ∈ [0,1]`；多段连跳时每段时间依次衔接，可加缓动（`smoothstep`）。
- 动画期间逻辑状态立即更新（不等动画结束），渲染层用 `WorldPos` 插值表现。

### 6.3 胜负

- 某阵营全部 10 子进入其对角星角区域 → 获胜；无合法移动的阵营跳过。首版实现基础胜负判定并在 UI 状态栏显示。

---

## 7. 目录结构与模块划分（建议）

```text
HexOrb/
├─ HexOrb.csproj                  # 参考 App1.csproj（AwAUI.Desktop.App 0.3.25 + AwAUI.Markup）
├─ Program.cs                     # AwAppBuilder.Create().Run<App>(args)
├─ MainPage.awaui                 # 页面：GpuViewport + 状态栏 + 控制按钮
├─ Gpu/
│  ├─ GpuControl.cs               # 迁移自 App1
│  ├─ AngleControl.cs             # 迁移自 App1，保持生命周期
│  ├─ Angle/
│  │  ├─ Egl.cs                   # 补充 ES3 / LUID 相关常量与 P/Invoke
│  │  ├─ Gles.cs                  # 补充 ES3 入口
│  │  └─ AngleContext.cs          # 新增 LUID 绑定与强校验
│  ├─ D3D11/
│  │  ├─ ComInterop.cs            # 迁移自 App1
│  │  └─ D3D11Context.cs          # 迁移自 App1（含 GetAdapterLuid）
│  └─ Checkers/
│     ├─ CheckersControl.cs       # 继承 AngleControl：渲染 Passes + 拾取 + 相机
│     ├─ CheckersRenderer.cs      # VAO/VBO/EBO、实例渲染、着色器
│     ├─ BoardGeometry.cs         # 六角星底座 + 凹槽 + 球体网格
│     ├─ Shaders.cs               # GLSL ES 300 es 源码
│     ├─ Picker.cs                # ScreenPointToRay / IntersectRaySphere / Plane / CubeRound
│     ├─ Board.cs                 # 121 孔位拓扑 + 规则引擎
│     └─ Camera.cs                # Orbit / Zoom / ViewProj
└─ docs/3d-checkers-design.md     # 本文
```

---

## 8. 任务拆解与验收（对应 `.bdsharp` epic `hexorb-864ddf`）

| 任务 ID | 标题 | 产出 | 验收 |
|---|---|---|---|
| hexorb-864ddf.1 | 接入 ANGLE 渲染基础设施（LUID 匹配、ES3、共享句柄 OpenSharedResource） | `AngleContext`（LUID 绑定 + 强校验）、`Egl`/`Gles` 扩展、`AngleControl` 移植 | 能在双显卡/单显卡环境创建 ES3 上下文；LUID 不一致时抛出明确异常；`glFinish` 后纹理可见 |
| hexorb-864ddf.2 | 六角星棋盘几何与 121 孔位拓扑 | `BoardGeometry`、轴向坐标映射、孔位索引表 | 121 孔位数量正确；坐标往返映射误差 < 1e-5 |
| hexorb-864ddf.3 | 跳棋规则引擎 | `Board`、6 阵营 × 10 子、单步/跳跃/连跳 | 单元测试覆盖初始布局、合法步、连跳路径、胜负 |
| hexorb-864ddf.4 | GLSL ES 3.0 玻璃珠棋子与棋盘着色器 | `Shaders`、编译/链接封装 | ES3 编译通过；高光/菲涅尔/选中脉动参数与设计一致 |
| hexorb-864ddf.5 | 实例化渲染：60 棋子单次 `glDrawElementsInstanced` | `CheckersRenderer`、`PieceInstanceData`、Back-to-Front 排序 | 60 棋子 1 次 draw call；实例布局 28 字节无错位 |
| hexorb-864ddf.6 | 射线拾取 | `Picker` | 球体求交取最近；平面求交 + Cube Rounding 正确反算孔位 |
| hexorb-864ddf.7 | 相机轨道控制与跳跃动画 | `Camera`、动画时间线 | 右键 Orbit、滚轮缩放；抛物线连跳动画流畅 |
| hexorb-864ddf.8 | AwAUI 页面集成 | `MainPage.awaui`、指针/滚轮接线、状态显示 | 窗口内可选中、落子、旋转缩放；无 CPU 读回 |
| hexorb-864ddf.9 | 测试与验证 | 构建、单元测试、运行检查、性能基线 | `dotnet build` 通过；规则/拾取单元测试全绿；记录帧率与 draw call |

依赖关系：`.1 → .2 → .3`；`.1 → .4 → .5`、`.2 → .5`；`.2 → .6`；`.1 → .7`；`.8` 依赖 `.3/.5/.6/.7`；`.9` 依赖 `.8`。

---

## 9. 风险与待验证项

| 风险 | 影响 | 应对 |
|---|---|---|
| ANGLE 版本不支持 LUID 绑定属性 | 无法保证共享纹理与 AwAUI 同适配器 | 先枚举 `eglQueryString(display, EGL_EXTENSIONS)`；尝试 `EGL_PLATFORM_ANGLE_D3D11_DEVICE_ANGLE` 传 `ID3D11Device*`；仍失败则暴露 `LuidMismatch` 让上层报错（不静默黑屏） |
| `EGL_PLATFORM_ANGLE_D3D11_DEVICE_ANGLE` 传入 AwAUI 设备与 ANGLE 期望的设备类型不符 | 上下文创建失败 | 该设备只用于 LUID 选择，实际 `OpenSharedResource` 仍走 ANGLE 自己的设备；以 `eglInitialize` 返回值判定 |
| ES3 的 `EGL_RENDERABLE_TYPE` 在特定 ANGLE 版本下无匹配 config | pbuffer 创建失败 | 保留“候选 config 逐个尝试”循环，并放宽到 `EGL_OPENGL_ES2_BIT`（ES3 兼容 ES2 config） |
| AwAUI 0.3.25 的 `GpuViewport` 指针/滚轮事件 API 与预期不符 | 交互接线阻塞 | 在 `.8` 开始时先做一次编译期验证；必要时改为在 `.awaui` 外层容器上挂事件并做坐标换算 |
| 半透明棋子排序每帧 `O(n log n)`（60 项） | 可忽略 | 保持每帧排序，`Array.Sort` + 比较器无分配 |
| 共享句柄误用 NT 形态 | ANGLE 打不开纹理 | 只用 `CreateSharedRenderTarget`（legacy）；`CreateSharedNtRenderTarget` 不引入跳棋链路 |
| 窗口缩放触发共享纹理重建 | 画面闪烁/资源泄漏 | 沿用 `AngleControl.EnsureRenderTargets`：旧导入纹理 → 旧共享纹理 → `SetSurface`；GL 程序/球体 VBO 保留复用 |

---

## 10. 参考

- `3d 跳棋.md`：架构与核心实现（实例化、着色器、拾取、主循环）。
- `F:\test\App1\README.md`：ANGLE 控件渲染原理（共享纹理 → `GpuSurface` 合成链路、易踩坑细节）。
- `F:\test\App1\Gpu\Angle\AngleContext.cs`、`Egl.cs`、`Gles.cs`、`Gpu\AngleControl.cs`、`Gpu\D3D11\D3D11Context.cs`、`Gpu\D3D11\ComInterop.cs`。
- ANGLE `SwapChain11::resetOffscreenColorBuffer`（外部共享句柄经 `OpenSharedResource` / `OpenSharedResource1` 打开，无 LUID 校验）。
