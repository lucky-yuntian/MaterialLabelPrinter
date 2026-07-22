using System;
using System.IO;
using System.Linq;
using System.Text;
using MaterialLabelPrinter.App.Models;
using MaterialLabelPrinter.App.Services;

namespace MaterialLabelPrinter.Tests
{
    internal static class Program
    {
        private static int Main()
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            var sample = Directory.GetFiles(@"D:\demo", "*_1.XLS").FirstOrDefault();
            if (sample == null)
            {
                Console.Error.WriteLine("Sample Excel not found.");
                return 1;
            }

            var profile = new FieldProfileService().GetDefaultProfile();
            var document = new GenericExcelParser().Parse(sample, profile);
            Assert(document.Rows.Count == 3, "detail row count");
            AssertEqual("CG202606034", document.Rows[0]["采购订单编号"], "header order number");
            Assert(!string.IsNullOrWhiteSpace(document.Rows[0]["供货单位"]), "header supplier name");
            Assert(document.ParseMessage.Contains("表头"), "parse message");
            Assert(document.Rows[0]["数量"] == "1000", "first row quantity");
            Assert(document.Rows[0]["规格型号"].Contains("ø"), "special char spec");

            document.Rows[0].包装量 = 300;
            var labels = PackagingService.Split(document.Rows[0]);
            AssertEqual(4, labels.Count, "label count");
            AssertEqual("300,300,300,100", document.Rows[0].拆分数量, "split quantities");
            AssertEqual("300", labels[0].Quantity.ToString("0.##"), "first split label quantity");
            AssertEqual("100", labels[3].Quantity.ToString("0.##"), "last split label quantity");
            var printRow = PrintService.CreatePrintRow(labels[0]);
            AssertEqual("300", printRow["数量"], "print row split quantity");
            AssertEqual("1000", printRow["总数量"], "print row total quantity");

            var invalidRow = new DynamicOrderRow();
            invalidRow["数量"] = "1000";
            invalidRow.包装量 = 0;
            AssertEqual(0, PackagingService.Split(invalidRow).Count, "invalid package split");

            var orderedParts = new[]
            {
                new TemplateContentPart { PartType = TemplateContentPartType.FixedText, Value = "A", SortOrder = 20 },
                new TemplateContentPart { PartType = TemplateContentPartType.FixedText, Value = "B", SortOrder = 1 },
                new TemplateContentPart { PartType = TemplateContentPartType.FixedText, Value = "C", SortOrder = 9 }
            };
            var partsJson = TemplateContentRenderer.SerializeParts(orderedParts);
            var reloadedParts = TemplateContentRenderer.ParseParts(partsJson);
            AssertEqual("ABC", string.Concat(reloadedParts.Select(part => part.Value)), "content part collection order");
            AssertEqual(0, reloadedParts[0].SortOrder, "content part first sort order");
            AssertEqual(1, reloadedParts[1].SortOrder, "content part second sort order");
            AssertEqual(2, reloadedParts[2].SortOrder, "content part third sort order");
            var orderedElement = new TemplateElement { ContentPartsJson = partsJson };
            AssertEqual("ABC", TemplateContentRenderer.Render(orderedElement, null), "content part render order");

            Console.WriteLine("All parser and packaging checks passed.");
            return 0;
        }

        private static void Assert(bool condition, string name)
        {
            if (!condition)
            {
                throw new InvalidOperationException(name);
            }
        }

        private static void AssertEqual<T>(T expected, T actual, string name)
        {
            if (!Equals(expected, actual))
            {
                throw new InvalidOperationException($"{name}: expected '{expected}', actual '{actual}'");
            }
        }
    }
}
