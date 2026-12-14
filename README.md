# DeskNotice - 桌面置顶提示

**简体中文** | [English](README.en.md)

轻量级 Windows 桌面透明置顶文字提示工具（基于 WPF + Fluent Design），用于在屏幕任意位置常驻显示醒目的大标题与副标题提醒（如「测试中勿动」「请勿锁屏」「日程提醒」等），支持鼠标穿透、多显示器与自由拖拽定位。

## 界面快照

**主界面与桌面悬浮效果（提示列表 + 样式编辑 + 位置控制）**

![DeskNotice 中文主界面与桌面悬浮效果](snapshots/main-zh.jpg)

**应用设置（外观主题 + 界面语言 + 检查更新与备用源策略）**

![DeskNotice 中文应用设置页](snapshots/settings-zh.jpg)

**系统托盘图标与右键菜单**

![DeskNotice 中文系统托盘右键菜单](snapshots/tray-zh.jpg)

## 核心功能

### 1. 桌面透明置顶文字（大标题 + 副标题）
- **无边框透明悬浮**：全透明背景悬浮窗口（`OverlayWindow`），不占用任务栏空间，不影响桌面其他操作。
- **双行结构与多行文本**：支持独立配置**大标题**与可选**副标题**（均支持回车换行多行显示），并提供靠左 / 居中 / 靠右对齐切换。
- **实时预览生效**：所有文字、样式与位置修改均实时反映到桌面悬浮层，无需手动点击保存。

### 2. 独立样式自定义
可分别在「大标题样式」与「副标题样式」标签页中独立调整：
- **字体选择**：自动枚举系统已安装字体，优先置顶常用中文字体（微软雅黑、思源黑体、黑体、宋体、楷体、仿宋、等线等）。
- **字重调节**：支持 常规 (Normal)、中等 (Medium)、半粗 (SemiBold)、粗体 (Bold)、特粗 (ExtraBold)。
- **字号设定**：
  - 大标题：支持 `12` – `400` pt，提供快捷字号按钮（32 / 48 / 64 / 80 / 96 / 120 / 150 / 200）。
  - 副标题：支持 `10` – `300` pt，提供快捷字号按钮（20 / 24 / 32 / 40 / 48 / 64 / 80 / 96）。
- **颜色选择**：内置 8 种常用预设色块（警示红、活力橙、醒目黄、翡翠绿、科技蓝、深邃紫、纯白色、深炭黑），并支持输入任意十六进制颜色值（如 `#E81123`）。
- **不透明度**：`10%` – `100%` 滑块精细调节。

### 3. 多显示器与灵活定位
- **多屏幕支持**：自动识别当前连接的全部显示器（主屏优先排序），支持在不同 DPI 缩放比例的屏幕间准确计算物理像素位置。
- **九宫格快速固定**：提供「左上 / 上中 / 右上 / 左中 / 居中 / 右中 / 左下 / 下中 / 右下」九宫格一键定位，非中心位置默认保留 `28px` 安全边距。
- **自由拖动定位**：关闭「鼠标穿透」后，可直接用鼠标按住桌面提示文字自由拖动到任意屏幕和任意坐标并自动记录位置。

### 4. 窗口行为与外观主题
- **鼠标穿透**：开启后基于 Win32 扩展窗口样式（`WS_EX_TRANSPARENT | WS_EX_NOACTIVATE`）完全不拦截任何鼠标点击；关闭后可拖拽调整文字位置。
- **始终置顶**：控制悬浮提示是否永远保持在所有窗口最上层（与托盘菜单状态同步）。
- **显示 / 隐藏开关**：快速切换桌面悬浮提示的显隐状态（与托盘菜单状态同步）。
- **应用主题与多语言**：基于 WPF-UI（Mica 背景材质 + 可折叠 `NavigationView` 左侧导航栏），独立「应用设置」页，支持「浅色 / 深色 / 跟随系统」主题，以及**简体中文（默认）/ English / 跟随系统**界面热切换。

### 5. 提示列表与系统托盘
- **提示列表自动保存**：关闭设置窗口时自动将当前非空提示（含样式与位置配置）保存至左侧「提示列表」（最多保留 50 条，自动去重并置顶最新项），点击即可一键切换回历史提示，也支持单条删除。
- **本地配置持久化**：所有配置自动防抖保存至 `%LocalApplicationData%\DeskNotice\config.json`。
- **单实例与托盘驻留**：关闭主窗口后自动隐藏至系统托盘；再次启动程序会自动唤醒已运行的设置窗口。托盘右键菜单支持「打开主界面」「显示/隐藏置顶文字」「始终置顶」「退出」。
- **在线检查与一键更新**：内置 GitHub Releases 检查更新能力（启动静默检查 + 手动检查），支持 **GitHub 优先 + PocketBase 局域网兜底**、仅 GitHub 或仅 PocketBase 三种更新源策略，自动识别 `Standalone` / `Lite` 版本并支持下载进度展示与单文件自替换重启。

## 技术栈与环境要求

- **操作系统**：Windows 10 / Windows 11
- **运行框架**：.NET 8.0 Windows（启用 `RollForward=Major`）
- **UI 与架构**：
  - WPF + WinForms（系统托盘 `NotifyIcon` 与屏幕枚举）
  - [WPF-UI](https://github.com/lepoco/wpfui)（Fluent Design / Mica 窗口外观）
  - [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet)（MVVM 数据绑定与命令）

## 构建与运行

确保本地已安装 [.NET 8.0 SDK](https://dotnet.microsoft.com/download)：

```bash
# 还原并运行
dotnet run --project DeskNotice/DeskNotice.csproj

# 发布单文件可执行程序（框架依赖，Lite 版）
dotnet publish DeskNotice/DeskNotice.csproj -c Release -r win-x64 --self-contained false

# 发布独立单文件可执行程序（无需目标机器安装 .NET 运行时，Standalone 版）
dotnet publish DeskNotice/DeskNotice.csproj -c Release -r win-x64 --self-contained true
```

## 项目结构

```text
DeskNotice/
├── deploy/
│   ├── pocketbase-collections.json# PocketBase v0.23+ 一键导入建表配置
│   └── update-config.json         # 客户端更新源配置模板（默认 GitHub + PocketBase 兜底）
├── snapshots/
│   ├── main-zh.jpg                # 中文主界面与桌面悬浮效果快照
│   ├── main-en.jpg                # 英文主界面与桌面悬浮效果快照
│   ├── settings-zh.jpg            # 中文应用设置页快照
│   ├── settings-en.jpg            # 英文应用设置页快照
│   ├── tray-zh.jpg                # 中文系统托盘右键菜单快照
│   └── tray-en.jpg                # 英文系统托盘右键菜单快照
├── DeskNotice/
│   ├── Assets/                    # 应用图标资源 (app.ico, icon.png)
│   ├── Models/
│   │   ├── AppSettings.cs         # 全局应用设置与历史记录模型
│   │   └── NoticeConfig.cs        # 单条提示内容、样式、位置与行为配置
│   ├── Resources/
│   │   ├── Strings.resx           # 默认简体中文多语言资源
│   │   └── Strings.en-US.resx     # 英文多语言资源（编译嵌入单文件）
│   ├── Services/
│   │   ├── LocalizationManager.cs # 基于 .resx 的运行时多语言热切换管理器
│   │   ├── NativeMethods.cs       # Win32 窗口穿透样式、物理坐标定位与 DPI 获取
│   │   ├── ScreenHelper.cs        # 多显示器枚举与目标屏幕解析
│   │   ├── SettingsService.cs     # JSON 配置本地读写持久化
│   │   ├── TrayIconService.cs     # 系统托盘图标与右键菜单管理
│   │   └── UpdateService.cs       # GitHub Releases 检查更新与单文件自替换重启
│   ├── ViewModels/
│   │   └── MainViewModel.cs       # 主设置窗口业务逻辑、字体枚举与实时同步
│   ├── Views/
│   │   ├── MainWindow.xaml(.cs)   # 设置主界面 (FluentWindow + Mica)
│   │   └── OverlayWindow.xaml(.cs)# 桌面透明悬浮提示窗口
│   ├── App.xaml(.cs)              # 应用生命周期、单实例控制与状态协调
│   └── DeskNotice.csproj          # 项目配置与依赖声明
└── DeskNotice.sln                 # Visual Studio 解决方案文件
```
