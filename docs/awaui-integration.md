# HexOrb 与 AwAUI 集成说明

本文说明 3D 跳棋控件如何接入 AwAUI 0.3.25：页面挂载、渲染回调、**指针坐标换算**、**点击回调与拾取**、生命周期与已知约束。
坐标与输入部分是踩过的坑，按实测结论写，实现以本文为准。

相关源码：

| 文件 | 职责 |
|---|---|
| `Gpu/GpuControl.cs` | AwAUI `GpuViewport` 的托管封装：回调接线、生命周期、视口包围盒 |
| `Gpu/AngleControl.cs` | ANGLE（EGL + GLES 3.0）渲染到 DXGI 共享纹理并 `GpuSurface.Present` |
| `Gpu/Checkers/CheckersControl.cs` | 跳棋控件：绘制、相机、指针换算、拾取、选子/落子 |
| `Gpu/Checkers/Board.cs` / `Picker.cs` | 121 孔位拓扑 / 射线数学 |
| `MainPage.awaui` | 页面：`@_checkers.Viewport` + 状态栏 |
| `tests/HexOrb.Tests/` | Headless 测试与 GPU 冒烟（`--gpu`、`--pointerfix`） |

---

## 1. 页面挂载方式

`GpuControl` 持有一个 `GpuViewport` 节点，页面里直接把它放进树里：

```awaui
<div class="viewportFrame">
    <div class="viewport">@_checkers.Viewport</div>
</div>
```

```csharp
readonly CheckersControl _checkers = new();
```

要点：

1. **`GpuViewport` 是“固有尺寸”节点**，不像普通 `div` 会按百分比自适应。不设置尺寸时布局给它的 `BoundingRect` 是 `0×0`，`OnRenderTick` 的 `PixelSize` 恒为 `0`，于是 `AngleControl` 不会创建共享纹理、画面全黑。`GpuControl` 构造函数已给默认 `Width=900, Height=640`，可在页面创建控件时覆盖（`new CheckersControl { Width = 900, Height = 640 }`）。
2. 视口尺寸固定后，窗口放大不会自动撑满，需要时在 resize 时更新 `_checkers.Width/Height`。
3. 输入事件**不需要在 `.awaui` 上写**（`@onpointerdown` 等）：`GpuViewport` 自身就有 `OnPointerDown` / `OnPointerMove` / `OnPointerUp` / `OnWheel` 属性，控件在构造函数里直接挂上（见第 4 节）。外层再挂事件会与控件重复，且坐标空间不同。
4. 页面卸载时调用 `_checkers.Dispose()`（`MainPage.OnUnmount` 已做）。

---

## 2. 渲染回调与生命周期

`GpuControl` 构造函数把下列回调挂到 `GpuViewport` 上（`Gpu/GpuControl.cs`）：

| 回调 | 触发时机 | `GpuControl` 的处理 |
|---|---|---|
| `OnInteropReady(e)` | 视口拿到共享设备与 surface（`e.Interop`、`e.Surface`、`e.PixelSize`、`e.Element`） | 保存 `NativeDeviceHandle`、`PixelSize`，调用 `OnInitialize()` |
| `OnRenderTick(e)` | 每帧渲染前 | 设备变化则重建；未初始化则尝试初始化；调用 `OnRender(e.PixelSize, e.Timestamp)` |
| `OnViewportResize(size)` | 视口尺寸变化 | 更新 `PixelSize`，调用 `OnResize(size)` |
| `OnContextLost` | GPU 上下文丢失 | 拆除资源，调用 `OnLost()` |
| `OnResourcesInvalidated` | 资源失效 | 拆除资源，调用 `OnResourcesInvalidated()` |

`OnInitialize()` 里做的事（`AngleControl`）：

- `D3D11Context.Attach(NativeDeviceHandle)` 拿到 AwAUI 的 `ID3D11Device`（AddRef，不新建设备）。
- `D3D11Context.GetAdapterLuid()` 取 AwAUI 设备的 DXGI 适配器 LUID。
- `AngleContext.Create(luid)`：用 `EGL_PLATFORM_ANGLE_D3D_LUID_LOW/HIGH_ANGLE` 让 ANGLE 的 D3D11 设备落在**同一适配器**上（共享句柄只在同适配器设备间有效）。

`OnRender(size, timestamp)` 每帧流程：

1. `EnsureRenderTargets`：在 AwAUI 设备上建 `R8G8B8A8_UNORM` 共享纹理（`MISC_SHARED`），`IDXGIResource::GetSharedHandle` 得 legacy 共享句柄。
2. `AngleContext.SetSurface(sharedHandle, w, h)`：`eglCreatePbufferFromClientBuffer(EGL_D3D_TEXTURE_2D_SHARE_HANDLE_ANGLE, ...)` 把共享纹理包成 pbuffer。
3. `Gles.Viewport` / 清屏（`ClearColor(0.07, 0.09, 0.14, 1)`）/ `OnDraw`。
4. `glFinish()` 等 ANGLE 的 D3D11 工作完成。
5. `ActiveSurface.Present(importedTexture, ImplicitSameQueue, null)` 交给 AwAUI 合成。

> Headless 测试注意：`HeadlessPlatform` 默认是软件渲染，没有 `GpuInteropFeature`，`GpuViewport` 永远拿到 `0×0`、不会初始化。要跑 GPU 路径必须 `AwAppBuilder.Create().UsePlatform(platform).UseGpuRenderer()`（`--gpu` 冒烟就是这么做的）。

---

## 3. 坐标系统（重点）

真实窗口（150% DPI 实测）存在**三套互相不同尺度的坐标**，混用就会“点不中”：

| 空间 | 数值范围（实测） | 来源 |
|---|---|---|
| 渲染像素空间 | `1575×1120` | `OnRenderTick` 的 `PixelSize`（= 逻辑尺寸 × DPI 1.75） |
| 视口逻辑空间 | `900×640` | `GpuViewport.Width/Height`（控件设的固有尺寸，单位是逻辑像素） |
| 窗口客户区逻辑空间 | `1100×720` | `OnPointerDown(e)` 的 `e.Position`（**不是视口本地坐标**） |

### 3.1 指针事件坐标是什么

**实测结论**：`GpuViewport` 的 `OnPointerDown` / `OnPointerMove` 的 `e.Position` 是**窗口客户区逻辑坐标**，原点在窗口客户区左上角，**没有减去视口元素原点**。

实测数据（150% DPI，窗口 1100×720，视口元素 `BoundingRect = [24,105,900×640]`）：

- 鼠标点窗口客户区 `(1028, 586)` → `OnPointerDown` 收到 `e.Position = (852, 441)`。
- 视口元素在客户区的原点 `(24, 105)`：`852 - 24 = 828`，`441 - 105 = 336`。
- 用 `(828, 336)` 走拾取得到 `pick = 9`（红方棋子），`SELECT 9` 发生，选中成功。

若不做减法直接用 `(852, 441)` 当视口本地坐标，射线整体偏移 1.75 倍左右，表现为“偶尔碰巧点中、视角一动就完全点不中”。

### 3.2 三套空间的换算链路

```text
e.Position (客户区逻辑)           (852, 441)
  ├─ 减视口元素原点 (BoundingRect.X, .Y)   (-24, -105)
  ▼
视口本地逻辑坐标                  (828, 336)    0..900 / 0..640
  ├─ 归一化: ndc = (2*x/W - 1, 1 - 2*y/H)
  ▼
NDC 空间                          (-0.16, -0.05)
  ├─ inv(ViewProj) 反投影（矩阵的宽高比用逻辑尺寸 W/H）
  ▼
世界射线 → 与球体/平面求交
```

渲染侧（`AngleControl.OnDraw`）用 `PixelSize` 做 `glViewport` 和投影宽高比（`1575/1120 = 1.40625`），与逻辑尺寸的宽高比（`900/640 = 1.40625`）一致，所以 **宽高比可以通用，但归一化要用逻辑尺寸**。`MakeRay` 用 `Viewport.Width/Height`（逻辑）归一化，而不是 `PixelSize`。

### 3.3 代码实现

`GpuControl.TryGetViewportBounds` 读 `GpuViewportElement.BoundingRect` 拿视口原点：

```csharp
protected bool TryGetViewportBounds(out float x, out float y, out float width, out float height)
{
    var rect = _element.BoundingRect;
    x = rect.X; y = rect.Y; width = rect.Width; height = rect.Height;
    return width > 0 && height > 0;
}
```

`CheckersControl.ToLocal` 做客户区 → 视口本地的减法：

```csharp
private (float X, float Y) ToLocal(float x, float y)
{
    if (TryGetViewportBounds(out float ox, out float oy, out _, out _))
        return (x - ox, y - oy);
    return (x, y);
}
```

`MakeRay` 用逻辑尺寸归一化：

```csharp
private Ray3D MakeRay(float x, float y)
{
    float w = Viewport.Width ?? _viewportWidth;   // 逻辑尺寸 900
    float h = Viewport.Height ?? _viewportHeight; // 逻辑尺寸 640
    return Picker.ScreenPointToRay(x, y, w, h, _camera.ViewProj(w / h));
}
```

> `_viewportWidth/_viewportHeight` 只在 `OnRender` 里被 `PixelSize` 覆盖，作为 `Width/Height` 未设时的兜底；两者在无 DPI 缩放时相同。

### 3.4 坐标系使用规则（给后续改动的人）

1. **指针事件 → 拾取**：`e.Position` 必须先 `ToLocal` 减视口原点，再用逻辑尺寸归一化。两步都不能省。
2. **Orbit 拖拽**：同样走 `ToLocal` 再算增量（`BeginOrbit/OrbitTo`）。
3. **不要用 `PixelSize` 归一化指针坐标**（差 DPI 倍）。
4. **不要把 `e.Position` 当视口本地坐标**（差视口原点）。
5. 窗口移动/缩放后 `BoundingRect` 会变，`TryGetViewportBounds` 每次回调时现读，不要缓存。

---

## 4. 点击回调与拾取（重点）

### 4.1 事件接线

`GpuViewport` 的指针事件是普通委托属性，控件在构造函数中赋值：

```csharp
Viewport.OnPointerDown = e =>
{
    var p = ToLocal(e.Position.X, e.Position.Y);   // 客户区 → 视口本地逻辑
    var b = e.Buttons;
    if ((b & PointerButtons.Right) != 0) BeginOrbit(p.X, p.Y);
    else if ((b & PointerButtons.Left) != 0) OnPrimaryClick(p.X, p.Y);
};
Viewport.OnPointerMove = e =>
{
    if (_orbiting) { var p = ToLocal(e.Position.X, e.Position.Y); OrbitTo(p.X, p.Y); }
};
Viewport.OnPointerUp = e =>
{
    if ((e.Buttons & PointerButtons.Right) == 0) EndOrbit();
};
Viewport.OnWheel = e => OnWheel((float)e.DeltaY);   // >0 放大、<0 缩小
```

要点：

- **没有 `OnClick`**：`GpuViewport` 只暴露 `OnPointerDown/Up/Move` 等原始事件，点击（按下+抬起）要自己判断，这里直接用 `OnPointerDown` 的 `ChangedButton` 语义处理（按下即响应，手感更跟手）。
- **`e.Buttons` 是位标志**（`PointerButtons` 枚举：`Left` / `Right` / `Middle`），不是单个按钮。同时判断按下的是哪个键用 `(b & PointerButtons.Left) != 0`。
- **`OnPointerUp`**：松开右键后 `e.Buttons` 中不再有 `Right`，所以用 `(e.Buttons & Right) == 0` 结束 Orbit。
- **滚轮**：`WheelEvent.DeltaY`（正=向上滚=放大），不经过 `ToLocal`（滚轮没有位置依赖，只有方向；若要用位置做缩放锚点，同样要 `ToLocal`）。

### 4.2 拾取流程

```text
OnPrimaryClick(x, y)
 ├─ PickPieceAt(x, y)              // 先打 60 颗棋子（球体求交，取最近 t）
 │    ├─ 命中棋子 → SelectOrMove(piece, -1)
 │    └─ 未命中（-1）→ 继续
 └─ PickHoleAt(x, y, out hole)     // 再打棋盘平面 Y = SurfaceY，Cube Rounding 取最近孔位（0.45·d 容差）
      └─ 命中孔位 → SelectOrMove(-1, hole)
```

- `PickPieceAt`：`Picker.IntersectRaySphere`，`t = tca - sqrt(R² - d²)`，取最小正 `t`（被遮挡的远棋子不会抢先）。半径 `Board.PieceRadius = 0.36`。
- `PickHoleAt`：`Picker.IntersectRayPlaneY(ray, Board.SurfaceY)` → `Picker.TryFindHole`（轴向坐标 + Cube Rounding + 距离 `< 0.45`）。
- **优先级**：先棋子后孔位；点中棋子永远优先于孔位。
- 射线数学见 `Gpu/Checkers/Picker.cs`，与 `3d 跳棋.md` 第 3 节一致。

### 4.3 选子 / 落子状态机

`CheckersControl.SelectOrMove(piece, hole)`：

| 当前状态 | 点击内容 | 行为 |
|---|---|---|
| 无选中 | 己方棋子（`Faction == CurrentTurn`） | 选中，`MoveTargets` = 该棋子所有合法移动的终点（单步 + 跳） |
| 无选中 | 对方棋子 / 空孔 | 保持无选中 |
| 有选中 | `MoveTargets` 中的孔位 | 执行 `FindMove`（优先最远跳）→ `GameState.Apply` → 清选中 → `AdvanceTurn` |
| 有选中 | 己方另一颗棋子 | 切换选中 |
| 有选中 | 其他位置 | 取消选中 |

- `StateChanged` 事件（页面刷新回合/选中/胜负文案）在选子、落子、取消选中后触发。
- 选中棋子的高亮：`SyncInstances` 里给该棋子 `Color.W = 1`，片元着色器据此做金色脉动；合法目标孔位由 `DrawMoveHints` 画脉动金环（独立 shader/VAO，Pass 1.5）。
- `OnWheel(deltaY)`：`> 0` 放大，`< 0` 缩小（`Camera.Zoom`，距离夹在 `MinDistance..MaxDistance`）。

### 4.4 常见坑

| 现象 | 原因 | 处理 |
|---|---|---|
| 画面全黑、`PixelSize` 恒为 0 | `GpuViewport` 未设尺寸（固有尺寸节点） | `GpuControl` 构造给默认 900×640，或页面创建时设 `Width/Height` |
| 视图全黑、`OnInteropReady` 从未触发 | Headless + 软件渲染没有 `GpuInteropFeature` | 测试用 `UseGpuRenderer()`；真实桌面默认是 D3D11 |
| 点击整体偏移、视角一动就点不中 | `e.Position` 是客户区坐标却当视口本地坐标 | `ToLocal` 减 `BoundingRect` 原点 |
| 点击偏移约 1.75 倍 | 用 `PixelSize` 归一化逻辑坐标 | 用 `Viewport.Width/Height` 归一化 |
| `HRESULT 0x80070057` | `CreateTexture2D` 参数少传（`Call4Out` 错位） | `Call3Out(desc, null, &texture)` |
| 点击“无反应” | 点的是对方阵营棋子（当前回合只允许己方） | 状态栏会显示回合；点己方棋子才选中 |
| 着色器改动后画面没变 | GLSL 非法字面量（如 `0.94f`）导致编译失败、回退旧程序 | 编译后检查 `Gles.BuildShader` 的异常日志 |

---

## 5. 状态展示与页面联动

- `MainPage.awaui` 底部状态栏由控件属性驱动：`CurrentTurn`、`HasWinner`、`WinnerText`、`SelectedPiece`、`MoveTargets.Count`。
- 刷新时机：`_checkers.StateChanged += (_, _) => RefreshGameState()`；`Initialized/ContextReady/InitializationFailed/ContextLost` 更新 ANGLE 与设备诊断文案。
- `ANGLE 初始化失败：{InitializationError}` 会显示在状态栏，便于定位 LUID/EGL 问题。

## 6. 输入与渲染尺寸约定

| 项目 | 约定 |
|---|---|
| 视口默认尺寸 | 900×640（逻辑像素） |
| 拾取归一化 | `Viewport.Width/Height`（逻辑） |
| 渲染 viewport/宽高比 | `PixelSize`（= 逻辑 × DPI，宽高比相同） |
| `GpuViewport` 指针事件坐标 | 窗口客户区逻辑坐标 |
| 视口元素原点 | `GpuViewportElement.BoundingRect`（客户区坐标系） |
| 相机 | `ViewProj = View * Proj`（`System.Numerics` 行向量约定，直接 `UniformMatrix4fv` 上传，不转置） |
