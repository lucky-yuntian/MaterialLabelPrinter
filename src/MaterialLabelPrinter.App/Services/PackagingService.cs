using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MaterialLabelPrinter.App.Models;

namespace MaterialLabelPrinter.App.Services
{
    public static class PackagingService
    {
        public static IReadOnlyList<PrintLabel> Split(PurchaseOrderRow row)
        {
            if (!row.包装量.HasValue || row.包装量.Value <= 0)
            {
                row.打印张数 = 0;
                row.拆分数量 = "";
                return Array.Empty<PrintLabel>();
            }

            var packageQuantity = row.包装量.Value;
            var total = row.数量;
            if (total <= 0)
            {
                row.打印张数 = 0;
                row.拆分数量 = "";
                return Array.Empty<PrintLabel>();
            }

            var labels = new List<PrintLabel>();
            var remaining = total;
            var index = 1;
            while (remaining > 0)
            {
                var current = remaining > packageQuantity ? packageQuantity : remaining;
                labels.Add(new PrintLabel
                {
                    SourceRow = row,
                    LabelIndex = index,
                    Quantity = current
                });
                remaining -= current;
                index++;
            }

            foreach (var label in labels)
            {
                label.LabelTotal = labels.Count;
            }

            row.打印张数 = labels.Count;
            row.拆分数量 = string.Join(",", labels.Select(x => x.Quantity.ToString("0.##")));
            return labels;
        }

        public static IReadOnlyList<DynamicPrintLabel> Split(DynamicOrderRow row)
        {
            return Split(row, false);
        }

        public static IReadOnlyList<DynamicPrintLabel> SplitBox(DynamicOrderRow row)
        {
            return Split(row, true);
        }

        private static IReadOnlyList<DynamicPrintLabel> Split(DynamicOrderRow row, bool isBoxSplit)
        {
            row.ApplyGeneratedDefaults();
            var splitQuantity = isBoxSplit ? row.装箱量 : row.包装量;
            if (!splitQuantity.HasValue || splitQuantity.Value <= 0)
            {
                if (isBoxSplit)
                {
                    row.装箱打印张数 = 0;
                    row.装箱拆分数量 = "";
                    row.装箱流转张数 = "";
                }
                else
                {
                    row.打印张数 = 0;
                    row.拆分数量 = "";
                    row.流转张数 = "";
                }
                return Array.Empty<DynamicPrintLabel>();
            }

            var totalText = row["数量"];
            if (!decimal.TryParse(totalText, NumberStyles.Any, CultureInfo.InvariantCulture, out var total) &&
                !decimal.TryParse(totalText, NumberStyles.Any, CultureInfo.CurrentCulture, out total))
            {
                SetSplitValues(row, isBoxSplit, Array.Empty<DynamicPrintLabel>());
                return Array.Empty<DynamicPrintLabel>();
            }

            if (total <= 0)
            {
                SetSplitValues(row, isBoxSplit, Array.Empty<DynamicPrintLabel>());
                return Array.Empty<DynamicPrintLabel>();
            }

            var packageQuantity = splitQuantity.Value;
            var labels = new List<DynamicPrintLabel>();
            var remaining = total;
            var index = 1;
            while (remaining > 0)
            {
                var current = remaining > packageQuantity ? packageQuantity : remaining;
                labels.Add(new DynamicPrintLabel
                {
                    SourceRow = row,
                    LabelIndex = index,
                    Quantity = current,
                    IsBoxSplit = isBoxSplit
                });
                remaining -= current;
                index++;
            }

            foreach (var label in labels)
            {
                label.LabelTotal = labels.Count;
            }

            SetSplitValues(row, isBoxSplit, labels);
            return labels;
        }

        public static void UpdateSplitValues(DynamicOrderRow row, IReadOnlyList<DynamicPrintLabel> labels)
        {
            var rowLabels = labels.Where(x => ReferenceEquals(x.SourceRow, row)).ToList();
            SetSplitValues(row, rowLabels.Count > 0 && rowLabels[0].IsBoxSplit, rowLabels);
        }

        private static void SetSplitValues(DynamicOrderRow row, bool isBoxSplit, IReadOnlyList<DynamicPrintLabel> labels)
        {
            var quantities = string.Join(",", labels.Select(x => x.Quantity.ToString("0.##", CultureInfo.InvariantCulture)));
            if (isBoxSplit)
            {
                row.装箱打印张数 = labels.Count;
                row.装箱拆分数量 = quantities;
                row.装箱流转张数 = labels.Count > 0 ? $"1/{labels.Count}" : "";
            }
            else
            {
                row.打印张数 = labels.Count;
                row.拆分数量 = quantities;
                row.流转张数 = labels.Count > 0 ? $"1/{labels.Count}" : "";
            }
        }
    }
}
