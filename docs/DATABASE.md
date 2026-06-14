# 本地数据库说明

## 数据库位置

默认路径：

```text
data/MaterialLabelPrinter.db
```

连接字符串：

```text
Data Source=.\data\MaterialLabelPrinter.db;Version=3;
```

可选环境变量：

```text
MATERIAL_LABEL_DB_PATH=D:\somewhere\MaterialLabelPrinter.db
```

如果设置该变量，程序优先使用变量指定的 SQLite 文件。

## 表结构

### LabelTemplates

保存标签模板主表。

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| Id | INTEGER | 主键 |
| Name | TEXT | 模板名称 |
| IsDefault | INTEGER | 是否默认模板 |
| PaperWidth | REAL | 标签纸宽度 |
| PaperHeight | REAL | 标签纸高度 |
| CreatedAt | TEXT | 创建时间 |
| UpdatedAt | TEXT | 更新时间 |

### TemplateElements

保存模板画布元素。

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| Id | INTEGER | 主键 |
| TemplateId | INTEGER | 所属模板 |
| ElementType | TEXT | Text / QrCode / Barcode |
| X | REAL | 画布 X 坐标 |
| Y | REAL | 画布 Y 坐标 |
| Width | REAL | 元素宽度 |
| Height | REAL | 元素高度 |
| FixedText | TEXT | 固定文本 |
| BoundField | TEXT | 绑定字段 |
| FormatText | TEXT | 兼容旧模板的组合格式 |
| ContentPartsJson | TEXT | 文本片段和字段片段组成的多段组合 JSON |
| FontSize | REAL | 字号 |
| FontFamily | TEXT | 字体 |
| IsBold | INTEGER | 是否粗体 |
| IsItalic | INTEGER | 是否斜体 |
| Foreground | TEXT | 字体颜色 |
| BarcodeFormat | TEXT | 条码类型 |

### ImportBatches

保存导入批次。

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| Id | INTEGER | 主键 |
| SourceFile | TEXT | 原始 Excel 文件名 |
| OrderNumber | TEXT | 采购订单编号 |
| SupplierName | TEXT | 供货单位 |
| ImportedAt | TEXT | 导入时间 |

### OrderRows

保存采购订单明细和拆分结果。

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| Id | INTEGER | 主键 |
| ImportBatchId | INTEGER | 所属导入批次 |
| RowIndex | INTEGER | Excel 明细行序号 |
| RawJson | TEXT | 明细字段 JSON |
| PackageQuantity | INTEGER | 包装量 |
| LabelCount | INTEGER | 标签张数 |
| SplitQuantities | TEXT | 拆分数量列表 |

### FieldProfiles

保存字段方案。

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| Id | INTEGER | 主键 |
| Name | TEXT | 方案名称 |
| IsDefault | INTEGER | 是否默认方案 |
| CreatedAt | TEXT | 创建时间 |
| UpdatedAt | TEXT | 更新时间 |

### FieldDefinitions

保存字段方案中的字段定义。

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| Id | INTEGER | 主键 |
| ProfileId | INTEGER | 所属字段方案 |
| FieldKey | TEXT | 字段 Key |
| DisplayName | TEXT | 中文显示名 |
| HeaderAliases | TEXT | 表头别名，逗号/分号/竖线分隔 |
| DataType | TEXT | Text / Number / Date |
| IsRequired | INTEGER | 是否必填 |
| IsKeyField | INTEGER | 是否关键字段 |
| SortOrder | INTEGER | 排序 |
| Example | TEXT | 示例值 |

## 关系

- `TemplateElements.TemplateId` -> `LabelTemplates.Id`
- `OrderRows.ImportBatchId` -> `ImportBatches.Id`
- `FieldDefinitions.ProfileId` -> `FieldProfiles.Id`

### AppSettings

保存全局应用设置。

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| Key | TEXT | 设置键 |
| Value | TEXT | 设置值 |
