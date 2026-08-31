# DesktopIconManager

DesktopIconManager 是一个 Windows 桌面图标管理器。它用一个用户选择的本地根目录作为真实数据源，把根目录下的每个子文件夹映射为一个分类，并把拖入的文件、文件夹、快捷方式或网址快捷方式显示成可点击的图标卡片。

项目使用 C#、.NET 9 和 WPF 构建，定位是替代“桌面上堆满快捷方式”的使用方式：把不同场景的软件、文档、目录和链接收纳到一个透明、可移动、可换主题的桌面浮窗里。

## 主要作用

- 将文件系统目录组织成桌面图标分类。
- 通过拖拽导入文件、文件夹、`.lnk` 快捷方式和 `.url` 网址快捷方式。
- 双击图标打开真实目标，右键图标执行打开、重命名、复制、粘贴、删除、属性等操作。
- 支持按名称、大小、项目类型、修改日期排序，也支持自由放置并保存图标位置。
- 支持调整图标大小、图标行距列距、分类栏位置、窗口透明度、窗口圆角、主题和自定义颜色。
- 支持系统托盘入口和当前用户开机启动。

## 应用场景

- 把常用软件按“工作”“开发”“设计”“工具”等分类集中管理。
- 把项目文件夹、资料目录、脚本、文档入口放到一个固定浮窗里。
- 保持 Windows 桌面整洁，同时仍保留双击打开、右键属性等近似桌面图标的操作。
- 在多类任务之间快速切换常用入口，例如办公、开发、娱乐、客户资料、临时项目。

## 功能说明

### 分类管理

首次启动时，程序会要求选择一个“管理根目录”。根目录下的每个一级子文件夹就是一个分类。

示例：

```text
D:\DesktopIcons
├─ 工作
├─ 开发
├─ 文档
└─ 工具
```

程序中会显示 `工作`、`开发`、`文档`、`工具` 四个分类标签。

分类支持：

- 新建分类：点击窗口上的 `+` 按钮。
- 重命名分类：右键分类标签，选择 `重命名分类`。
- 删除分类：右键分类标签，选择 `删除分类`。
- 分类排序：右键分类标签，选择 `排序`，可移动到最前、前移、后移或移动到最后。
- 切换根目录：打开设置窗口，重新选择管理根目录。

### 图标管理

当前分类为空时，界面提示可以拖入文件或文件夹。导入逻辑如下：

- 拖入普通文件或文件夹：在当前分类目录内创建 `.lnk` 快捷方式。
- 拖入 `.lnk` 或 `.url`：直接复制该快捷方式文件到当前分类目录。
- 如果目标文件名已存在，会自动追加 `_1`、`_2` 等后缀避免覆盖。

图标支持：

- 单击选择。
- 双击打开文件、文件夹或快捷方式目标。
- 右键图标打开菜单：`打开`、`重命名`、`复制`、`粘贴`、`删除`、`属性`。
- 按 `Delete` 删除已选图标。
- 在自由放置模式下拖动图标，位置会保存到配置文件。

### 显示和布局

图标区域右键菜单支持：

- 查看：`大图标`、`中等图标`、`小图标`。
- 排列方式：`名称`、`大小`、`项目类型`、`修改日期`、`自由放置`。
- 刷新：重新扫描分类目录和图标。

设置窗口支持：

- 管理根目录。
- 分类布局：顶部、底部、左侧、右侧。
- 内置主题：午夜蓝、森林绿、日落橙、烈焰红、樱花粉、紫罗兰、水泥灰、纯黑。
- 背景透明度。
- 窗口圆角。
- 分类字号。
- 图标列距和行距。
- 主题颜色细项自定义。

### 托盘和开机启动

程序启动时会创建系统托盘图标，托盘菜单包含：

- `显示窗口`
- `退出`

程序还会写入当前用户的 Windows Run 注册表项，实现当前用户登录后的自动启动：

```text
HKCU\Software\Microsoft\Windows\CurrentVersion\Run
Key: DHL-DesktopIcons
```

## 安装和部署

### 环境要求

- Windows 10/11
- .NET 9 SDK，用于源码构建
- .NET 9 Desktop Runtime，用于运行发布后的 WPF 程序

项目文件目标框架：

```xml
<TargetFramework>net9.0-windows</TargetFramework>
<UseWPF>true</UseWPF>
```

主要依赖：

- `Hardcodet.NotifyIcon.Wpf`：系统托盘图标。
- `System.Drawing.Common`：图标相关处理。
- `Microsoft.WindowsDesktop.App.WindowsForms`：颜色选择器等 Windows 桌面能力。

### 从源码运行

在项目根目录执行：

```powershell
dotnet restore .\DesktopIconManager.csproj
dotnet run --project .\DesktopIconManager.csproj
```

### 构建 Release

```powershell
dotnet build .\DesktopIconManager.csproj -c Release
```

构建产物默认位于：

```text
bin\Release\net9.0-windows\
```

### 发布可执行程序

框架依赖发布：

```powershell
dotnet publish .\DesktopIconManager.csproj -c Release -r win-x64 --self-contained false -o .\publish
```

自包含发布：

```powershell
dotnet publish .\DesktopIconManager.csproj -c Release -r win-x64 --self-contained true -o .\publish
```

发布后运行：

```powershell
.\publish\DesktopIconManager.exe
```

## 使用说明

1. 启动 `DesktopIconManager.exe`。
2. 首次启动时选择一个本地文件夹作为管理根目录。
3. 在窗口顶部或侧边点击 `+` 创建分类。
4. 将文件、文件夹、快捷方式或网址快捷方式拖入当前分类。
5. 双击图标打开对应目标。
6. 右键图标进行重命名、复制、粘贴、删除或查看属性。
7. 右键空白图标区域调整图标大小或排列方式。
8. 点击设置按钮打开设置窗口，调整主题、透明度、圆角、分类布局和根目录。
9. 通过托盘图标显示窗口或退出程序。

## 输入输出示例

### 示例 1：选择管理根目录

输入：

```text
用户选择根目录：
D:\DesktopIcons
```

根目录结构：

```text
D:\DesktopIcons
├─ 工作
└─ 开发
```

输出：

```text
程序显示两个分类：
工作
开发
```

### 示例 2：创建新分类

输入：

```text
点击 + 按钮
输入分类名称：工具
```

输出：

```text
D:\DesktopIcons\工具\
```

程序界面新增 `工具` 分类标签。

### 示例 3：拖入普通程序

输入：

```text
当前分类：工具
拖入文件：C:\Program Files\ExampleApp\Example.exe
```

输出：

```text
D:\DesktopIcons\工具\Example.lnk
```

程序在 `工具` 分类中显示 `Example` 图标，双击图标会打开 `Example.exe`。

### 示例 4：拖入文件夹

输入：

```text
当前分类：开发
拖入文件夹：E:\Projects\DesktopIconManager
```

输出：

```text
D:\DesktopIcons\开发\DesktopIconManager.lnk
```

程序在 `开发` 分类中显示 `DesktopIconManager` 图标，双击后打开该项目文件夹。

### 示例 5：拖入已有快捷方式

输入：

```text
当前分类：工作
拖入文件：%USERPROFILE%\Desktop\Notion.lnk
```

输出：

```text
D:\DesktopIcons\工作\Notion.lnk
```

程序复制原快捷方式文件，并在 `工作` 分类中显示对应图标。

### 示例 6：保存自由摆放位置

输入：

```text
排列方式：自由放置
将图标拖到窗口中的新位置
```

输出配置：

```json
{
  "icon_positions": {
    "D:\\DesktopIcons\\开发\\DesktopIconManager.lnk": {
      "x": 172,
      "y": 86
    }
  }
}
```

下次启动或刷新后，该图标会按保存的位置显示。

## 配置和数据位置

程序配置保存在当前用户 AppData 目录：

```text
%APPDATA%\DHL-DesktopIcons\config.json
```

异常日志写入：

```text
%APPDATA%\DHL-DesktopIcons\crash.log
```

配置文件包含：

- 管理根目录。
- 窗口坐标、尺寸、透明度、圆角。
- 分类字号、分类布局。
- 图标大小、行距、列距、排列方式。
- 主题和自定义颜色。
- 分类排序。
- 自由放置模式下的图标坐标。

## 项目结构

```text
.
├─ App.xaml                         # WPF 应用资源入口
├─ App.xaml.cs                      # 应用启动、异常日志、主窗口创建
├─ AssemblyInfo.cs                  # WPF 程序集属性
├─ DesktopIconManager.csproj        # .NET 9 WPF 项目文件
├─ MainWindow.xaml                  # 主窗口布局和基础样式
├─ MainWindow.xaml.cs               # 主窗口交互、分类、图标区、托盘、拖拽、排序
├─ MainWindow.Settings.cs           # 设置窗口、主题、布局、透明度、颜色定制
├─ icon.ico                         # 应用图标
├─ Controls
│  ├─ IconCard.xaml                 # 图标卡片 UI
│  └─ IconCard.xaml.cs              # 图标卡片打开、重命名、复制、粘贴、删除、属性
├─ Helpers
│  └─ DialogHelper.cs               # 文本输入弹窗
├─ Models
│  ├─ Category.cs                   # 分类模型
│  ├─ Config.cs                     # 配置模型
│  ├─ IconItem.cs                   # 图标项模型
│  ├─ IconPosition.cs               # 自由放置坐标模型
│  └─ ThemeColors.cs                # 内置主题和自定义主题合并
├─ Resources
│  ├─ Styles.xaml                   # 通用 WPF 样式
│  └─ Themes                        # 内置主题资源
│     ├─ Blaze.xaml
│     ├─ Concrete.xaml
│     ├─ Forest.xaml
│     ├─ Midnight.xaml
│     ├─ Onyx.xaml
│     ├─ Sakura.xaml
│     ├─ Sunset.xaml
│     └─ Violet.xaml
└─ Services
   ├─ ConfigManager.cs              # 配置持久化、根目录扫描、分类和图标 CRUD
   ├─ FileWatcherService.cs         # 文件系统监听和轮询刷新
   ├─ IconExtractor.cs              # Windows Shell 图标提取、快捷方式解析和创建
   └─ StartupManager.cs             # 当前用户开机启动注册表管理
```

## 开发说明

此项目是 Windows-only WPF 应用，不适用于 Linux/macOS 构建运行。仓库中应提交源码、资源文件和项目文件；`bin/`、`obj/`、`.codegraph/`、`.planning/` 等本地构建或工具状态已通过 `.gitignore` 忽略。

开发时建议使用正常 Windows 终端、PowerShell 或 Visual Studio 打开项目。如果在自动化 shell 中遇到 `SystemRoot`、`windir`、`APPDATA` 等环境变量缺失，可能导致 .NET CLI、NuGet 或其他 Windows 组件初始化失败；这属于运行环境问题，不是项目源码依赖变更。
