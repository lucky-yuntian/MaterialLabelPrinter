using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ExcelDataReader;
using MaterialLabelPrinter.App.Models;

namespace MaterialLabelPrinter.App.Services
{
    public sealed class GenericExcelParser
    {
        private const int MaxHeaderScanRows = 30;

        public DynamicOrderDocument Parse(string filePath, FieldProfile profile)
        {
            using var stream = File.Open(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = ExcelReaderFactory.CreateReader(stream);
            var rows = ReadFirstSheet(reader, out var sheetName);
            var document = new DynamicOrderDocument
            {
                SourceFile = filePath,
                SheetName = sheetName
            };

            if (rows.Count == 0 || profile.Fields.Count == 0)
            {
                document.ParseMessage = "Excel 为空或字段方案未配置。";
                return document;
            }

            var headerValues = ExtractHeaderValues(rows, profile);
            var match = FindHeaderRow(rows, profile);
            if (match.HeaderRowIndex < 0)
            {
                document.ParseMessage = "未识别到表头，请检查字段方案的表头别名。";
                return document;
            }

            document.HeaderRowNumber = match.HeaderRowIndex + 1;
            for (var r = match.HeaderRowIndex + 1; r < rows.Count; r++)
            {
                var row = rows[r];
                if (IsEmptyRow(row) || IsStopRow(row, profile, match.FieldColumns))
                {
                    break;
                }

                var dynamicRow = new DynamicOrderRow();
                foreach (var field in profile.Fields.OrderBy(x => x.SortOrder))
                {
                    if (IsHeaderField(field))
                    {
                        dynamicRow[field.Key] = headerValues.TryGetValue(field.Key, out var headerValue) ? headerValue : "";
                    }
                    else if (match.FieldColumns.TryGetValue(field.Key, out var columnIndex))
                    {
                        dynamicRow[field.Key] = columnIndex < row.Count ? row[columnIndex] : "";
                    }
                    else
                    {
                        dynamicRow[field.Key] = "";
                    }
                }

                if (IsMappedDetailRowEmpty(dynamicRow, profile))
                {
                    continue;
                }

                document.Rows.Add(dynamicRow);
            }

            var missing = profile.Fields.Where(x => x.IsRequired && !IsHeaderField(x) && !match.FieldColumns.ContainsKey(x.Key))
                .Select(x => x.DisplayName)
                .ToList();
            document.ParseMessage = missing.Count == 0
                ? $"已识别第 {document.HeaderRowNumber} 行为表头，解析 {document.Rows.Count} 行。"
                : $"已识别第 {document.HeaderRowNumber} 行为表头，解析 {document.Rows.Count} 行；缺少必填字段：{string.Join("、", missing)}。";
            return document;
        }

        private static List<List<string>> ReadFirstSheet(IExcelDataReader reader, out string sheetName)
        {
            sheetName = reader.Name;
            var rows = new List<List<string>>();
            while (reader.Read())
            {
                var row = new List<string>();
                for (var c = 0; c < reader.FieldCount; c++)
                {
                    row.Add(Cell(reader, c));
                }
                rows.Add(row);
            }

            return rows;
        }

        private static HeaderMatch FindHeaderRow(IReadOnlyList<List<string>> rows, FieldProfile profile)
        {
            var best = new HeaderMatch { HeaderRowIndex = -1, Score = 0 };
            var scanRows = Math.Min(MaxHeaderScanRows, rows.Count);
            for (var r = 0; r < scanRows; r++)
            {
                var columns = MatchColumns(rows[r], profile);
                var score = columns.Count;
                if (score > best.Score)
                {
                    best = new HeaderMatch
                    {
                        HeaderRowIndex = r,
                        Score = score,
                        FieldColumns = columns
                    };
                }
            }

            return best.Score == 0 ? new HeaderMatch { HeaderRowIndex = -1 } : best;
        }

        private static Dictionary<string, int> MatchColumns(IReadOnlyList<string> headerRow, FieldProfile profile)
        {
            var result = new Dictionary<string, int>();
            var usedColumns = new HashSet<int>();
            foreach (var field in profile.Fields.OrderBy(x => x.SortOrder))
            {
                if (IsHeaderField(field)) continue;
                var aliases = GetAliases(field).Select(Normalize).Where(x => x.Length > 0).ToList();
                for (var c = 0; c < headerRow.Count; c++)
                {
                    if (usedColumns.Contains(c)) continue;
                    var header = Normalize(headerRow[c]);
                    if (aliases.Contains(header))
                    {
                        result[field.Key] = c;
                        usedColumns.Add(c);
                        break;
                    }
                }
            }

            return result;
        }

        private static IEnumerable<string> GetAliases(FieldDefinitionConfig field)
        {
            yield return field.DisplayName;
            yield return field.Key;
            foreach (var alias in (field.HeaderAliases ?? "").Split(new[] { ',', '，', ';', '；', '|', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                yield return alias.Trim();
            }
        }

        private static bool IsStopRow(IReadOnlyList<string> row, FieldProfile profile, IReadOnlyDictionary<string, int> columns)
        {
            var first = row.Count > 0 ? row[0].Trim() : "";
            if (first.Contains("合计") || first.Equals("总计", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var keyFields = profile.Fields.Where(x => x.IsKeyField).ToList();
            if (keyFields.Count == 0) return false;

            foreach (var field in keyFields)
            {
                if (columns.TryGetValue(field.Key, out var columnIndex))
                {
                    var value = columnIndex < row.Count ? row[columnIndex] : "";
                    if (string.IsNullOrWhiteSpace(value)) return true;
                    if (value.Contains("合计") || value.Equals("总计", StringComparison.OrdinalIgnoreCase)) return true;
                }
            }

            return false;
        }

        private static bool IsEmptyRow(IEnumerable<string> row)
        {
            return row.All(string.IsNullOrWhiteSpace);
        }

        private static bool IsMappedDetailRowEmpty(DynamicOrderRow row, FieldProfile profile)
        {
            var detailFields = profile.Fields.Where(field => !IsHeaderField(field)).ToList();
            if (detailFields.Count == 0)
            {
                return row.Values.Values.All(string.IsNullOrWhiteSpace);
            }

            return detailFields.All(field => string.IsNullOrWhiteSpace(row[field.Key]));
        }

        private static Dictionary<string, string> ExtractHeaderValues(IReadOnlyList<List<string>> rows, FieldProfile profile)
        {
            var values = new Dictionary<string, string>();
            var scanRows = Math.Min(MaxHeaderScanRows, rows.Count);
            foreach (var field in profile.Fields.Where(IsHeaderField).OrderBy(x => x.SortOrder))
            {
                var aliases = GetAliases(field).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
                for (var r = 0; r < scanRows && !values.ContainsKey(field.Key); r++)
                {
                    foreach (var cell in rows[r])
                    {
                        var value = ExtractInlineHeaderValue(cell, aliases);
                        if (!string.IsNullOrWhiteSpace(value))
                        {
                            values[field.Key] = value;
                            break;
                        }
                    }
                }
            }

            return values;
        }

        private static string ExtractInlineHeaderValue(string cell, IEnumerable<string> aliases)
        {
            var text = (cell ?? "").Trim();
            if (string.IsNullOrWhiteSpace(text)) return "";
            foreach (var alias in aliases.OrderByDescending(x => x.Length))
            {
                if (string.IsNullOrWhiteSpace(alias)) continue;
                var index = text.IndexOf(alias, StringComparison.OrdinalIgnoreCase);
                if (index < 0) continue;
                var value = text.Remove(index, alias.Length);
                return TrimHeaderValue(value);
            }

            return "";
        }

        private static string TrimHeaderValue(string value)
        {
            return (value ?? "").Trim().Trim(':', '：', ' ', '\t', '-', '—').Trim();
        }

        private static bool IsHeaderField(FieldDefinitionConfig field)
        {
            if (field.Key == "包装量" || field.Key == "装箱量" || field.Key == "打印张数" || field.Key == "拆分数量"
                || field.Key == "装箱打印张数" || field.Key == "装箱拆分数量" || field.Key == "日期"
                || field.Key == "流水号" || field.Key == "流转张数" || field.Key == "装箱流转张数")
            {
                return false;
            }
            return string.Equals(field.FieldScope, "Header", StringComparison.OrdinalIgnoreCase);
        }

        private static string Normalize(string value)
        {
            return (value ?? "").Trim().Replace(" ", "").Replace("\t", "");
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

        private sealed class HeaderMatch
        {
            public int HeaderRowIndex { get; set; }
            public int Score { get; set; }
            public Dictionary<string, int> FieldColumns { get; set; } = new Dictionary<string, int>();
        }
    }
}
