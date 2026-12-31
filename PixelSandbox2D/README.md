# PixelSandbox2D

轻量级纯代码 C# + WPF 2D 生存沙盒控件库（目标框架 `net10.0-windows`，兼容 `PublishSingleFile` 单文件打包，无任何外部图片、音频、第三方 NuGet 或网络依赖）。

## 目录结构

```text
PixelSandbox2D/
├── PixelSandbox2D.csproj     # .NET 10 WPF 控件库配置（OutputType=Library）
├── Core/                     # 方块/物品注册、背包、2×2/3×3 合成、国际输入法兼容、交互与主引擎
├── World/                    # 双层 360×96 地图、群系/地形/矿脉/建筑生成、箱子/熔炉、昼夜与单文件安全 JSON 存档
├── Entities/                 # 玩家状态、物理与空气墙碰撞、动物/怪物 AI 与 2D A* 寻路
├── Circuit/                  # 10 Hz 赤晶电路仿真（0~15 衰减、非门、1-4 刻中继器、活塞/粘性活塞、发射器/投掷器）
├── Rendering/                # 2D 跟随摄像机、粒子系统、高分屏 DPI 纯代码渲染器（红心/红苹果 HUD、悬停预览框）
└── UI/                       # 唯一公开控件 SandboxGameControl（XAML + 代码）与内部画布 GameViewportCanvas
```

## 嵌入主启动器示例

在主启动器项目引用 `PixelSandbox2D.csproj` 后，直接嵌入 `SandboxGameControl` 并监听 `ExitRequested`：

```xml
<Window x:Class="MyLauncher.MainWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:sandbox="clr-namespace:PixelSandbox2D.UI;assembly=PixelSandbox2D"
        Title="主启动器" Width="1120" Height="680">
    <Grid>
        <!-- 启动器主界面内容 ... -->

        <!-- 彩蛋沙盒层：切换 Visibility 时自动启停渲染循环并自动存取 sandbox_egg.json -->
        <sandbox:SandboxGameControl x:Name="EggSandbox"
                                    Visibility="Collapsed"
                                    ExitRequested="OnEggSandboxExitRequested" />
    </Grid>
</Window>
```

```csharp
private void OpenEasterEgg()
{
    EggSandbox.Visibility = Visibility.Visible; // 自动读档、启动渲染循环并获取焦点
}

private void OnEggSandboxExitRequested(object? sender, EventArgs e)
{
    EggSandbox.Visibility = Visibility.Collapsed; // 自动保存 sandbox_egg.json 并彻底停止渲染循环
}
```

> 可选通过 `SaveFilePath` 属性自定义 JSON 存档路径；默认保存至 `Path.Combine(AppContext.BaseDirectory, "sandbox_egg.json")`，完全兼容 `PublishSingleFile` 单文件发布。
