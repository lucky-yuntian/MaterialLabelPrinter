# 物料标签打印
物料标签打印是一个本地离线 Windows 桌面程序，用于导入采购订单 Excel、解析字段数据、按包装量拆分标签，并通过预设模板打印物料来料标签。

设计服务于任务效率：界面应保持清晰、稳定、可扫描，主打印页只暴露日常导入、确认、预览和打印流程；设置页用于内部配置字段方案和打印模板。标签模板逻辑尺寸固定为 420 x 300，窗口大小只影响编辑和预览的视觉显示，不改变打印坐标。
## 功能概览

- 导入 `.xls/.xlsx` 采购订单，支持文件选择和拖拽导入。
- 通过“字段方案”配置要识别的明细字段和订单级字段，导入时按表头别名自动匹配。
- 字段分析与录入表格支持类 Excel 操作，方向键移动，回车向下。
- 可在设置中隐藏全空字段，导入后全空明细行不会进入字段分析表格。
- 按 `数量 / 包装量` 自动拆分标签，打印时 `数量` 字段使用当前标签数量，同时保留 `总数量`。
- 标签模板使用 WPF Canvas 编辑，支持文本、二维码、条码元素。
- 模板元素可拖拽、缩放、吸附对齐、方向键微调，可设置字体、字号、粗体、斜体和颜色。
- 组合内容支持文本片段和字段片段，按顺序拼接，可右键删除片段并上移/下移排序。
- 模板支持设置真实纸宽/纸高毫米尺寸，适配常用标签打印机。
- 本地 SQLite 保存字段方案、模板、元素和设置，不启动 HTTP 服务。

## 技术栈

- C# WPF
- .NET Framework 4.8
- SQLite
- ExcelDataReader
- ZXing.Net

项目优先兼容 Windows 7 SP1 / Windows 8.1 / Windows 10+。目标电脑需要安装 .NET Framework 4.8 Runtime。

## 项目结构

```text
MaterialLabelPrinter.sln
src/MaterialLabelPrinter.App/      WPF 主程序
tests/MaterialLabelPrinter.Tests/  控制台回归测试
docs/                              项目说明、字段、数据库、环境文档
```

## 构建

如果 `msbuild` 不在 PATH，可先用 `vswhere` 定位 MSBuild：

```powershell
& 'C:\Program Files (x86)\Microsoft Visual Studio\Installer\vswhere.exe' -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe
```

当前机器可用构建命令：

```powershell
& 'C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe' MaterialLabelPrinter.sln /p:Configuration=Debug /m /v:minimal
```

## 测试

```powershell
& '.\tests\MaterialLabelPrinter.Tests\bin\Debug\net48\MaterialLabelPrinter.Tests.exe'
```

测试覆盖：

- 样例 Excel 解析 3 条明细。
- 提取 `采购订单编号=CG202606034` 和供货单位。
- `规格型号` 中 `ø` 不乱码。
- 包装量 `1000 / 300` 拆分为 `300,300,300,100`。
- 打印专用行中 `数量=当前拆分数量`，`总数量=原始数量`。

## 数据库

默认数据库路径：

```text
data/MaterialLabelPrinter.db
```

连接示例：

```text
Data Source=.\data\MaterialLabelPrinter.db;Version=3;
```

可选环境变量：

```text
MATERIAL_LABEL_DB_PATH=D:\somewhere\MaterialLabelPrinter.db
```

未设置环境变量时，程序使用运行目录下的 `data/MaterialLabelPrinter.db`。

## 使用流程

1. 在“设置”页维护字段方案和打印模板，并设置默认方案、默认模板。
2. 在“打印”页导入 Excel。
3. 检查“字段分析与录入”表格中的解析结果，必要时手工修正。
4. 填写包装量并计算拆分。
5. 选择模板，确认首张预览。
6. 点击打印，程序按拆分结果批量生成标签页并调用 Windows 打印对话框。

## Git 仓库

计划默认远端：

```text
http://192.168.31.17:3000
```

仓库名：`物料标签打印`。访问权限按 Gitea 私有仓库管理。
