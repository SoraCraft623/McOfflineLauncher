# McOfflineLauncher

一款基于 **C# (.NET 10) + 原生 WPF** 开发的现代、简洁的 **Minecraft Java 版离线本地启动器**。  
不做微软正版认证、不下载游戏本体核心，专注于本地版本扫描启动、可视化 Mod/资源/光影管理，并可选接入 **Modrinth API v2** 与 **ModDex API v2** 聚合搜索与智能下载，可打包为自包含单文件 `.exe` 绿色运行。

## 功能特性

- **现代原生深色界面与直观主页**
  - 使用 .NET 10 原生 WPF 深色主题（`ThemeMode="Dark"`）搭配深色圆角卡片与分段胶囊导航，零第三方 UI 依赖。
  - **启动概览卡与快捷操作**：顶部一眼呈现当前游戏版本、加载器（Fabric / NeoForge / Forge / Quilt / 原版）、离线玩家、Java 状态、内存与 GC 策略、隔离模式、独立配置与直连状态，附带 **`桌面快捷方式`** / `管理 Mod` / `打开目录` 快捷入口；右上角支持**静默检查 GitHub Release 新版本**，有新版时温和提示并一键跳转。
  - **实时日志与控制台输入框**：可折叠实时日志面板支持异步 UTF-8/兼容编码输出、批量刷新、一键复制、`latest.log` 与最新崩溃报告定位；底部自带终端同款输入框（支持 `↑`/`↓` 历史记录、向运行中游戏写入 `stdin`，以及 `help` / `status` / `uptime` / `stop` / `restart` / `clear` 本地指令）。
  - 内置专属高清多分辨率程序图标。
- **自动环境扫描与加速启动**
  - **Java 扫描、自动选择与智能补齐**：自动搜索 `JAVA_HOME`、`PATH`、`Program Files`（Java / Eclipse Adoptium / Zulu / Microsoft）、`.minecraft\runtime` 与启动器同级 `runtime`，支持“随版本自动选择 Java”。本地已有兼容的 `>= 所需版本` Java 时直接静默使用；缺少合适版本或版本差距过大（如旧版需 Java 8 而本机仅有 Java 21）时，支持询问并从 **Eclipse Adoptium 官方 API** 一键下载 SHA-256 校验过的绿色便携版 **Java 8 / 11 / 17 / 21 / 25**（解压至 `runtime\` 目录，不写注册表）。
  - **版本与加载器识别**：按 `versions/<名>/<名>.json` 识别版本（兼容官方、Fabric、Forge、NeoForge、Quilt、PCL2 / HMCL `patches` 与 `inheritsFrom`），自动识别所需 Java 主版本、MC 版本号与加载器类型。
  - **`.natives.stamp` 原生库指纹缓存**：首次解压后记录源 `.jar` 指纹与每个 `.dll` 文件清单大小，二次启动零磁盘写入秒跳过重复解压；文件缺失、损坏或版本变动时自动重解。
- **完整的本地启动参数解析**
  - 标准离线 UUID（UTF-8 `OfflinePlayer:<昵称>` MD5 + UUID v3 / RFC 4122 变体，严格按字节序转换）。
  - 完整支持 `inheritsFrom` 递归合并（含循环与缺失父版本检测）、`rules` 条件求值、`libraries` 去重与 Maven 路径推导、按所选 Java 架构（`x64` / `arm64`）匹配并安全解压原生库（`natives`）（防路径穿越、防占用崩溃）、旧版 `virtual`/`map_to_resources` 资源处理。
  - 使用 `ProcessStartInfo.ArgumentList` 安全传参，缺失核心 jar、库或资源索引时列出具体缺失文件并中止启动。
- **在线资源聚合搜索与智能下载（可选 · 合规公共 API）**
  - **并发聚合秒开（Mod）**：同时并发请求 [Modrinth API v2](https://api.modrinth.com/v2) 与 [ModDex API v2](https://moddex.gg/api/v2)（均免 API Key），Modrinth 毫秒级先渲染，后台自动去重补充 CurseForge 源并标注来源徽章；切换分类瞬间清空防串台。
  - **中文搜索与中文副标题**：内置 200+ 高频 Mod / 光影包 / 资源包 / 题材词中英对照词典（如搜“钠”、“机械动力”、“小地图”、“补全光影”、“鲜活动画”等自动映射英文搜索），并在项目标题旁展示中文副标题，支持外部 JSON 词典扩展。
  - **智能版本适配与前置依赖补全**：自动同步当前选中游戏版本的 MC 版本与加载器，在版本列表置顶高亮 **`★ 推荐`** 版本；下载 Mod 时自动检测必需前置依赖（支持传递依赖并按本地 `mods/` 内 Mod ID 去重），缺失时一键连同前置批量下载。
  - **资源包与光影包**：直连 Modrinth 官方 API v2，一键下载 `.zip` 至当前版本的 `resourcepacks/` 或 `shaderpacks/` 目录，与「本地管理」页一一对应。
  - 所有直链下载均采用 `.part` 原子写入与 **SHA-1 完整性校验**，自动标注本地已安装状态；CurseForge 独占源提供一键跳转官方网页下载。
- **可视化本地管理（Mod / 资源包 / 光影包 / 存档 / 截图）**
  - 自动读取 `.jar` 内真实图标（`fabric.mod.json` `icon` / `mods.toml` `logoFile`）与资源包 `pack.png`、版本号、加载器徽章及简介；启用项以翠绿状态条高亮，禁用项直观变暗。
  - 支持实时搜索、`全部 / 已启用 / 已禁用` 状态筛选、`全部启用 / 全部禁用` 批量排查、按钮多选或直接拖拽添加、安全删除与一键打开目录。
  - **可选 Mod 批量更新与忽略管理**：进入 Mod 列表时后台通过 Modrinth 官方 `/v2/version_files/update` 哈希接口检测支持当前版本的最新版；有新版时在「删除」前按需显示 **`更新`** 与 **`忽略`** 按钮（更新后保留原启禁用状态并校验 SHA-1），忽略的项收纳在列表底部可折叠的 **`已忽略的更新`** 下拉框中可随时恢复；无新版且无忽略项时界面保持极简，仅显示 `删除`。
  - **🌍 存档（Saves）可视化管理与备份恢复**：纯原生零依赖解析 `saves/*/level.dat`（GZip NBT）与 `icon.png`，展示世界名称、游戏模式（生存/创造/冒险/旁观/极限）、MC 版本、上次游玩时间、体积与种子；支持**一键打包备份**到 `saves_backups/`、**从备份恢复**（覆盖或另存为副本）、**拖入 `.zip` 导入存档**、一键复制种子、打开目录与安全删档。
  - **🖼️ 截图相册预览（Screenshots）**：按最新时间网格预览当前版本 `screenshots/` 下的游戏截图，点击缩略图打开深色大图预览窗，支持**一键复制图片到剪贴板**、调用系统看图打开、定位文件与删除。
- **多离线账户、版本独立配置、直连服务器与命令行直启**
  - **按版本记住独立配置**：开启后，不同版本可各自记住独立的内存（`-Xmx`）、GC 策略、自定义 JVM 参数、分辨率、版本隔离、边界之地与直连服务器地址，切换版本自动同步恢复。
  - **服务器直连**：启动页可选填局域网或离线服地址（如 `127.0.0.1:25565`），自动按 MC 版本注入 `--quickPlayMultiplayer`（1.20+）或 `--server` / `--port`（1.19.4 及以下），启动后直接进服。
  - **命令行直启与桌面快捷方式**：支持 `--launch "<版本名>"`（可选 `--server` / `--demo`），启动页可**一键生成桌面 `.lnk` 快捷方式**，双击桌面图标直接启动对应版本。
  - 离线昵称框支持直接输入与下拉展开切换，自动记录最近使用过的 **5 个离线名称**（含当前昵称）并实时预览对应离线 UUID。
  - 根据物理内存自适应上限的 `-Xmx` 滑块（步进 512MB）与 **内存优化（GC 回收策略）** 预设（自动推荐 Java 21+ 分代 ZGC / Java 25+ 紧凑对象头，Java 8–20 经典 G1GC）。
  - **进阶启动设置**：自定义额外 JVM 参数、自定义窗口分辨率（`--width`/`--height`）、启动后自动最小化、**高性能显卡优先**、**启动前内存优化**。
  - **实验性选项（LAB）**：支持独立 **`以试玩模式启动`** 按钮（附加官方 `--demo` 参数，不影响正常配置）、可选 **`允许边界之地（Far Lands）`** 开关（注入 `-DMC_DEBUG_ENABLED=true -DMC_DEBUG_ENABLE_FARLANDS=true`，适用于 MC 26.3+），以及可选 **`第三方外置登录（Yggdrasil / authlib-injector）`**（支持 LittleSkin / Blessing Skin / 自建 Yggdrasil 皮肤站，认证服务器地址与账号均支持最近 **10 个**下拉记忆，支持 ALI 自动识别、多角色切换、密码不落盘与开源 `authlib-injector.jar` 自动下载校验）。
  - **🎄 节日彩蛋**：每年 **12 月 24 日 – 12 月 31 日**自动切换圣诞节限定涂装与轻柔飘雪特效。
  - **跨区域/非系统盘中文路径兼容**：在非中文 Windows 代码页（如 `Cp1252`）下自动依次通过 NTFS 8.3 短路径、NTFS 目录联接（Junction）与纯 ASCII 临时镜像兜底，避免 Java 命令行与 Fabric `Knot` 加载中文路径时出现 `???` 报错。
  - 纯外置配置：配置仅保存在 exe 同目录下的 `launcher_config.json`（不向 `%APPDATA%` 写入隐藏存档，删掉该文件即可重置），单实例防重复启动。

## 系统要求

- **操作系统**：Windows 10 / 11（**64 位 x64**）或 Windows 11（**ARM64 独立原生版**）
- **运行环境**：
  - 使用发布的自包含单文件 `McOfflineLauncher.exe`：**无需安装 .NET 运行时**
  - 需本机自行准备完整的本地 `.minecraft` 文件；若缺少对应 Minecraft 版本的 Java，可直接在启动器内一键补齐绿色版 Java（8 / 11 / 17 / 21 / 25）

## 使用方法

1. 从 Releases 下载 `McOfflineLauncher.exe`（可单独放到任意有写入权限的文件夹，放在 `.minecraft` 同级目录时会自动优先识别）。
2. 双击运行，选择或确认 `.minecraft` 目录、游戏版本与 Java 运行环境。
3. 填写离线昵称、调整内存大小与内存优化模式（默认“自动推荐”），按需开启版本隔离。
4. 点击 **启动游戏** 即可，可随时展开底部 **实时日志** 查看运行输出。

## 项目结构

```text
McOfflineLauncher/
├── McOfflineLauncher/          # WPF 主程序
│   ├── Models/                 # 配置、版本 JSON、启动计划等数据模型
│   ├── Services/               # UUID、规则求值、继承合并、库/原生库解析、GC 优化、进程管理
│   └── Views/                  # 原生深色主题 WPF 界面
├── PixelSandbox2D/             # 纯代码 WPF 2D 像素沙盒彩蛋控件库（零外部素材依赖）
└── McOfflineLauncher.Tests/    # xUnit 单元测试（UUID、继承、规则、参数拼接、原生库、GC、配置）
```

## 从源码构建与发布

需要安装 **.NET 10 SDK**（Windows x64 / ARM64），可直接双击根目录脚本一键生成对应架构单文件：
- `build-win-x64.bat`：生成 Windows x64 单文件 `.exe`
- `build-win-arm64.bat`：生成 Windows ARM64 原生单文件 `.exe`

或手动运行命令：

```powershell
# 编译
dotnet build McOfflineLauncher\McOfflineLauncher.csproj

# 运行单元测试
dotnet test McOfflineLauncher.Tests\McOfflineLauncher.Tests.csproj

# 发布 Windows x64 自包含单文件 exe
dotnet publish McOfflineLauncher\McOfflineLauncher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true

# 发布 Windows ARM64 独立原生版单文件 exe
dotnet publish McOfflineLauncher\McOfflineLauncher.csproj -c Release -r win-arm64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
```

## 已知限制

- 纯离线模式，不提供微软正版登录，也不自动下载缺失的 Minecraft 游戏本体或核心库文件（仅在用户确认后可选补齐开源 Eclipse Adoptium 绿色版 Java 与公开 Mod/资源/光影）。
- 仅支持 Windows x64 与 Windows 11 ARM64（不支持 32 位 Windows 或 Win7/8；在 Windows ARM64 上运行较旧 MC 版本时，若无原生 ARM64 Java/LWJGL 原生库，可搭配 x64 Java 通过 Windows Prism 兼容层运行）。
- 若 Windows 系统非 Unicode 区域为非中文代码页（如 `Cp1252`）且将游戏放在未开启 8.3 短文件名的分区，建议使用纯英文版本文件夹名或开启系统 UTF-8 区域支持。
