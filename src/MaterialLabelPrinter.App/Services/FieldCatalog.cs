using System.Collections.Generic;
using MaterialLabelPrinter.App.Models;

namespace MaterialLabelPrinter.App.Services
{
    public static class FieldCatalog
    {
        public static IReadOnlyList<FieldDefinition> DetailFields { get; } = new[]
        {
            new FieldDefinition("存货编码", "存货编码", "物料/存货唯一编码", "30501000632"),
            new FieldDefinition("存货名称", "存货名称", "物料名称", "进液管"),
            new FieldDefinition("规格型号", "规格型号", "规格、尺寸、型号描述", "WIC202-504/ø16.5*50.75*41.5"),
            new FieldDefinition("图号", "图号", "物料图号", "HL-WIC202-504"),
            new FieldDefinition("主产品图号", "主产品图号", "主产品图号", "HL-WIC202"),
            new FieldDefinition("模具编号", "模具编号", "模具编号，可为空", ""),
            new FieldDefinition("单位", "单位", "计量单位", "个"),
            new FieldDefinition("数量", "数量", "采购数量", "1000"),
            new FieldDefinition("重量(KG)", "重量(KG)", "重量，可为空", ""),
            new FieldDefinition("计划到货日期", "计划到货日期", "计划到货日期", "2026-06-30"),
            new FieldDefinition("备注1", "备注1", "Excel 第 11 列备注，原表头为“备注”", ""),
            new FieldDefinition("备注2", "备注2", "Excel 第 12 列备注，原表头为“备注”", ""),
            new FieldDefinition("包装量", "包装量", "供应商录入的每包数量", "300"),
            new FieldDefinition("装箱量", "装箱量", "供应商录入的每箱数量", "300"),
            new FieldDefinition("打印张数", "打印张数", "按数量和包装量计算出的标签张数", "4"),
            new FieldDefinition("拆分数量", "拆分数量", "每张标签对应数量列表", "300,300,300,100"),
            new FieldDefinition("装箱打印张数", "装箱打印张数", "按数量和装箱量计算出的标签张数", "4"),
            new FieldDefinition("装箱拆分数量", "装箱拆分数量", "每箱标签对应数量列表", "300,300,300,100"),
            new FieldDefinition("日期", "日期", "程序生成日期，格式为 yyMMdd", "260908"),
            new FieldDefinition("流水号", "流水号", "程序生成的三位流水号", "001"),
            new FieldDefinition("流转张数", "流转张数", "当前包装标签序号/标签总数", "1/4"),
            new FieldDefinition("装箱流转张数", "装箱流转张数", "当前装箱标签序号/标签总数", "1/4")
        };
    }
}
