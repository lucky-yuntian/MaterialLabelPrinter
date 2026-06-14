using System;
using System.Globalization;
using System.IO;
using ExcelDataReader;
using MaterialLabelPrinter.App.Models;

namespace MaterialLabelPrinter.App.Services
{
    public sealed class PurchaseOrderExcelParser
    {
        public PurchaseOrderDocument Parse(string filePath)
        {
            using var stream = File.Open(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = ExcelReaderFactory.CreateReader(stream);
            var document = new PurchaseOrderDocument
            {
                SourceFile = filePath
            };

            var rowIndex = 0;
            do
            {
                while (reader.Read())
                {
                    rowIndex++;
                    if (rowIndex == 2)
                    {
                        document.Title = Cell(reader, 0);
                        continue;
                    }

                    if (rowIndex == 3)
                    {
                        document.BusinessType = StripPrefix(Cell(reader, 0), "业务类型");
                        document.OrderDate = StripPrefix(Cell(reader, 4), "采购订单日期");
                        document.SupplierName = StripPrefix(Cell(reader, 8), "供货单位");
                        continue;
                    }

                    if (rowIndex == 4)
                    {
                        document.Department = StripPrefix(Cell(reader, 0), "部门");
                        document.Buyer = StripPrefix(Cell(reader, 4), "业务员");
                        document.OrderNumber = StripPrefix(Cell(reader, 8), "采购订单编号");
                        continue;
                    }

                    if (rowIndex == 5)
                    {
                        document.Remark = StripPrefix(Cell(reader, 0), "备注");
                        continue;
                    }

                    if (rowIndex <= 7)
                    {
                        continue;
                    }

                    var firstCell = Cell(reader, 0);
                    if (string.Equals(firstCell, "合计", StringComparison.OrdinalIgnoreCase))
                    {
                        break;
                    }

                    if (string.IsNullOrWhiteSpace(firstCell))
                    {
                        continue;
                    }

                    document.Rows.Add(new PurchaseOrderRow
                    {
                        存货编码 = firstCell,
                        存货名称 = Cell(reader, 1),
                        规格型号 = Cell(reader, 2),
                        图号 = Cell(reader, 3),
                        主产品图号 = Cell(reader, 4),
                        模具编号 = Cell(reader, 5),
                        单位 = Cell(reader, 6),
                        数量 = DecimalCell(reader, 7),
                        重量KG = Cell(reader, 8),
                        计划到货日期 = DateCell(reader, 9),
                        备注1 = Cell(reader, 10),
                        备注2 = Cell(reader, 11)
                    });
                }

                break;
            } while (reader.NextResult());

            return document;
        }

        private static string Cell(IExcelDataReader reader, int index)
        {
            if (index >= reader.FieldCount) return "";
            var value = reader.GetValue(index);
            if (value == null) return "";
            if (value is DateTime date) return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (value is double number)
            {
                return Math.Abs(number % 1) < 0.0000001
                    ? number.ToString("0", CultureInfo.InvariantCulture)
                    : number.ToString(CultureInfo.InvariantCulture);
            }

            return Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() ?? "";
        }

        private static string DateCell(IExcelDataReader reader, int index)
        {
            if (index >= reader.FieldCount) return "";
            var value = reader.GetValue(index);
            if (value is DateTime date) return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return Cell(reader, index);
        }

        private static decimal DecimalCell(IExcelDataReader reader, int index)
        {
            var text = Cell(reader, index);
            return decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var value) ? value : 0;
        }

        private static string StripPrefix(string value, string prefix)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            return value.StartsWith(prefix, StringComparison.Ordinal)
                ? value.Substring(prefix.Length).Trim()
                : value.Trim();
        }
    }
}
