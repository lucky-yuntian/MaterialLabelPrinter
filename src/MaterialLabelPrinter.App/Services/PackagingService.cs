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
            row.ApplyGeneratedDefaults();
            if (!row.包装量.HasValue || row.包装量.Value <= 0)
            {
                row.打印张数 = 0;
                row.拆分数量 = "";
                row.流转张数 = "";
                return Array.Empty<DynamicPrintLabel>();
            }

            var totalText = row["数量"];
            if (!decimal.TryParse(totalText, NumberStyles.Any, CultureInfo.InvariantCulture, out var total) &&
                !decimal.TryParse(totalText, NumberStyles.Any, CultureInfo.CurrentCulture, out total))
            {
                row.打印张数 = 0;
                row.拆分数量 = "";
                row.流转张数 = "";
                return Array.Empty<DynamicPrintLabel>();
            }

            if (total <= 0)
            {
                row.打印张数 = 0;
                row.拆分数量 = "";
                row.流转张数 = "";
                return Array.Empty<DynamicPrintLabel>();
            }

            var packageQuantity = row.包装量.Value;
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
            row.流转张数 = labels.Count > 0 ? $"1/{labels.Count}" : "";
            return labels;
        }
    }
}
