# 环境与发布说明

## 目标系统

- Windows 7 SP1
- Windows 8.1
- Windows 10+

为兼容较低版本 Windows，项目使用 WPF + .NET Framework 4.8，不使用 WinUI 3。

## 开发环境

- Visual Studio / Build Tools，需包含 MSBuild 和 .NET 桌面开发能力
- .NET Framework 4.8 Developer Pack
- NuGet 包：
  - `ExcelDataReader`
  - `System.Text.Encoding.CodePages`
  - `System.Data.SQLite.Core`
  - `ZXing.Net`

当前机器 `msbuild` 不在 PATH，可通过 `vswhere` 定位：

```powershell
& 'C:\Program Files (x86)\Microsoft Visual Studio\Installer\vswhere.exe' -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe
```

## 运行环境

- 目标电脑需要安装 .NET Framework 4.8 Runtime。
- 程序为本地离线桌面程序，不启动 HTTP 服务，不占用端口。
- 默认数据库保存在程序目录 `data/MaterialLabelPrinter.db`。

## 绿色发布

发布包应包含：

- 主程序 exe 和依赖 dll
- `data/` 目录，可为空
- `docs/` 目录，可随包附带给维护人员
- .NET Framework 4.8 Runtime 安装说明

## 环境变量

默认不需要环境变量。

可选：

```text
MATERIAL_LABEL_DB_PATH
```

用于覆盖 SQLite 数据库路径。
