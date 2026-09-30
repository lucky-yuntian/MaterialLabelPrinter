using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Printing;
using ZXing;
using MaterialLabelPrinter.App.Models;
using MaterialLabelPrinter.App.Services;

namespace MaterialLabelPrinter.App.Services
{
    public sealed class PrintService
    {
        private const double DipsPerMm = 96.0 / 25.4;
        private const double MediaSizeToleranceMm = 2.0;

        public void Print(FrameworkElement visual)
        {
            var dialog = new PrintDialog();
            if (dialog.ShowDialog() != true) return;

            var page = new FixedPage
            {
                Width = dialog.PrintableAreaWidth,
                Height = dialog.PrintableAreaHeight
            };
            var clone = new Border
            {
                Width = visual.ActualWidth,
                Height = visual.ActualHeight,
                Background = Brushes.White,
                Child = new RectanglePreview(visual)
            };
            page.Children.Add(clone);

            var document = new FixedDocument();
            document.DocumentPaginator.PageSize = new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight);
            var content = new PageContent();
            ((System.Windows.Markup.IAddChild)content).AddChild(page);
            document.Pages.Add(content);
            dialog.PrintDocument(document.DocumentPaginator, "物料标签打印");
        }

        public void Print(
            LabelTemplate template,
            System.Collections.Generic.IEnumerable<DynamicPrintLabel> labels,
            Func<string, string>? getSavedProfile = null,
            Action? clearSavedProfile = null)
        {
            var labelList = labels.ToList();
            if (labelList.Count == 0) return;

            var pageWidth = MmToDip(template.PrintWidthMm <= 0 ? 100 : template.PrintWidthMm);
            var pageHeight = MmToDip(template.PrintHeightMm <= 0 ? 70 : template.PrintHeightMm);
            var dialog = new PrintDialog();
            if (dialog.ShowDialog() != true) return;
            if (dialog.PrintQueue == null)
            {
                throw new InvalidOperationException("未能从打印机驱动获取有效的打印设置。");
            }

            dialog.PrintQueue.Refresh();
            var expectedWidthMm = template.PrintWidthMm <= 0 ? 100 : template.PrintWidthMm;
            var expectedHeightMm = template.PrintHeightMm <= 0 ? 70 : template.PrintHeightMm;
            var selectedTicket = dialog.PrintTicket;
            // 配置按打印机名称绑定，打印对话框选择网络队列后再读取对应的完整 DEVMODE。
            var savedProfile = getSavedProfile?.Invoke(dialog.PrintQueue.FullName);
            // 优先复用当前打印机保存的完整 DEVMODE，避免驱动回到 USER 默认纸型。
            PrintTicket driverTicket;
            try
            {
                driverTicket = NativePrinterMediaService.CreateDriverTicket(
                    dialog.PrintQueue, expectedWidthMm, expectedHeightMm, savedProfile);
            }
            catch (InvalidOperationException) when (!string.IsNullOrWhiteSpace(savedProfile))
            {
                clearSavedProfile?.Invoke();
                throw new InvalidOperationException(
                    $"打印机“{dialog.PrintQueue.FullName}”保存的驱动配置已失效，请到“设置 -> 打印机驱动设置”重新选择并保存 70×70 mm 纸型。");
            }

            if (string.IsNullOrWhiteSpace(savedProfile) && IsMatchingMedia(selectedTicket?.PageMediaSize, expectedWidthMm, expectedHeightMm))
            {
                driverTicket = selectedTicket!;
            }

            var document = BuildDocument(template, labelList);
            // 使用驱动确认后的票据直接写入队列，防止 PrintDialog 再次套用默认纸张缩放标签。
            var writer = PrintQueue.CreateXpsDocumentWriter(dialog.PrintQueue);
            writer.Write(document.DocumentPaginator, driverTicket);
        }

        internal static FixedDocument BuildDocument(LabelTemplate template, IEnumerable<DynamicPrintLabel> labels)
        {
            var labelList = labels.ToList();
            var pageWidth = MmToDip(template.PrintWidthMm <= 0 ? 100 : template.PrintWidthMm);
            var pageHeight = MmToDip(template.PrintHeightMm <= 0 ? 70 : template.PrintHeightMm);
            var document = new FixedDocument();
            document.DocumentPaginator.PageSize = new Size(pageWidth, pageHeight);
            foreach (var label in labelList)
            {
                var page = new FixedPage
                {
                    Width = pageWidth,
                    Height = pageHeight,
                    Background = Brushes.White
                };
                page.Children.Add(CreateLabelVisual(template, label, pageWidth, pageHeight));
                page.Measure(new Size(pageWidth, pageHeight));
                page.Arrange(new Rect(0, 0, pageWidth, pageHeight));
                page.UpdateLayout();

                var content = new PageContent();
                ((System.Windows.Markup.IAddChild)content).AddChild(page);
                document.Pages.Add(content);
            }

            return document;
        }

        public static Canvas CreatePreviewVisual(LabelTemplate template, DynamicOrderRow row)
        {
            var pageWidth = Math.Max(1, template.PaperWidth);
            var pageHeight = Math.Max(1, template.PaperHeight);
            return CreateLabelVisual(template, row, pageWidth, pageHeight);
        }

        private static Canvas CreateLabelVisual(LabelTemplate template, DynamicPrintLabel label, double pageWidth, double pageHeight)
        {
            var row = CreatePrintRow(label);
            return CreateLabelVisual(template, row, pageWidth, pageHeight);
        }

        private static Canvas CreateLabelVisual(LabelTemplate template, DynamicOrderRow row, double pageWidth, double pageHeight)
        {
            var layoutTemplate = TemplateCloneService.Clone(template);
            var canvas = new Canvas
            {
                Width = pageWidth,
                Height = pageHeight,
                Background = Brushes.White,
                ClipToBounds = true
            };
            var scaleX = pageWidth / Math.Max(1, layoutTemplate.PaperWidth);
            var scaleY = pageHeight / Math.Max(1, layoutTemplate.PaperHeight);

            foreach (var element in layoutTemplate.Elements)
            {
                var control = CreateElementControl(element, row, scaleX, scaleY);
                canvas.Children.Add(control);
                Canvas.SetLeft(control, element.X * scaleX);
                Canvas.SetTop(control, element.Y * scaleY);
            }

            return canvas;
        }

        private static FrameworkElement CreateElementControl(TemplateElement element, DynamicOrderRow row, double scaleX, double scaleY)
        {
            var width = Math.Max(1, element.Width * scaleX);
            var height = Math.Max(1, element.Height * scaleY);
            if (element.ElementType == TemplateElementType.Text)
            {
                var textBlock = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = TemplateTextAlignment.ToVerticalAlignment(element.VerticalTextAlignment),
                    TextAlignment = TemplateTextAlignment.ToTextAlignment(element.HorizontalTextAlignment)
                };
                TemplateLayoutService.ApplyTextBlockContent(textBlock, element, row, Math.Min(scaleX, scaleY));
                // 让打印驱动使用灰度矢量文字，避免 ClearType 子像素颜色进入热敏输出。
                TextOptions.SetTextFormattingMode(textBlock, TextFormattingMode.Ideal);
                TextOptions.SetTextRenderingMode(textBlock, TextRenderingMode.Grayscale);
                return new Border
                {
                    Width = width,
                    Height = height,
                    Background = Brushes.Transparent,
                    Child = textBlock
                };
            }

            var value = TemplateContentRenderer.Render(element, row);
            var format = element.ElementType == TemplateElementType.QrCode ? BarcodeFormat.QR_CODE : BarcodeFormat.CODE_128;
            return new Image
            {
                Width = width,
                Height = height,
                Stretch = Stretch.Fill,
                SnapsToDevicePixels = true,
                UseLayoutRounding = true,
                Source = BarcodeService.GenerateVector(value, format, width, height)
            };
        }

        public static DynamicOrderRow CreatePrintRow(DynamicPrintLabel label)
        {
            var row = new DynamicOrderRow();
            foreach (var item in label.SourceRow.ToFieldValues())
            {
                row[item.Key] = item.Value;
            }
            row["总数量"] = label.SourceRow["数量"];
            row["数量"] = label.Quantity.ToString("0.##");
            row["本张数量"] = label.Quantity.ToString("0.##");
            row["标签序号"] = label.LabelIndex.ToString();
            row["标签总张数"] = label.LabelTotal.ToString();
            row["流转张数"] = label.流转张数;
            row["装箱流转张数"] = label.流转张数;
            row.包装量 = label.SourceRow.包装量;
            row.装箱量 = label.SourceRow.装箱量;
            row.日期 = label.SourceRow.日期;
            row.流水号 = label.SourceRow.流水号;
            row.流转张数 = label.流转张数;
            row.打印张数 = label.SourceRow.打印张数;
            row.拆分数量 = label.SourceRow.拆分数量;
            row.装箱打印张数 = label.SourceRow.装箱打印张数;
            row.装箱拆分数量 = label.SourceRow.装箱拆分数量;
            row.装箱流转张数 = label.SourceRow.装箱流转张数;
            if (label.IsBoxSplit)
            {
                row["流转张数"] = label.流转张数;
                row["装箱流转张数"] = label.流转张数;
                row["装箱量"] = label.SourceRow.装箱量?.ToString() ?? "";
            }
            return row;
        }

        private static double MmToDip(double value) => value * DipsPerMm;

        internal static string? ValidateSelectedMedia(
            PageMediaSize? selectedMedia,
            double printableAreaWidth,
            double printableAreaHeight,
            double expectedWidth,
            double expectedHeight)
        {
            var selectedWidth = selectedMedia?.Width ?? printableAreaWidth;
            var selectedHeight = selectedMedia?.Height ?? printableAreaHeight;
            if (selectedWidth <= 0 || selectedHeight <= 0)
            {
                // 少数旧驱动不返回纸张尺寸，交由驱动处理，不能因此阻断合法的标签打印。
                return null;
            }

            if (MatchesMedia(selectedWidth, selectedHeight, expectedWidth, expectedHeight)
                || MatchesMedia(selectedHeight, selectedWidth, expectedWidth, expectedHeight))
            {
                return null;
            }

            return $"打印机当前纸张为 {DipToMm(selectedWidth):0.##}×{DipToMm(selectedHeight):0.##} mm，"
                + $"与模板 {DipToMm(expectedWidth):0.##}×{DipToMm(expectedHeight):0.##} mm 不一致。"
                + "请在打印机首选项中选择对应的标签纸尺寸后重试。";
        }

        internal static bool IsMatchingMedia(PageMediaSize? selectedMedia, double expectedWidthMm, double expectedHeightMm)
        {
            if (selectedMedia?.Width == null || selectedMedia.Height == null
                || selectedMedia.Width.Value <= 0 || selectedMedia.Height.Value <= 0)
            {
                return false;
            }

            return MatchesMedia(selectedMedia.Width.Value, selectedMedia.Height.Value,
                       MmToDip(expectedWidthMm), MmToDip(expectedHeightMm))
                || MatchesMedia(selectedMedia.Height.Value, selectedMedia.Width.Value,
                       MmToDip(expectedWidthMm), MmToDip(expectedHeightMm));
        }

        private static bool MatchesMedia(double actualWidth, double actualHeight, double expectedWidth, double expectedHeight)
        {
            return Math.Abs(DipToMm(actualWidth) - DipToMm(expectedWidth)) <= MediaSizeToleranceMm
                && Math.Abs(DipToMm(actualHeight) - DipToMm(expectedHeight)) <= MediaSizeToleranceMm;
        }

        private static double DipToMm(double value) => value / DipsPerMm;

        private sealed class RectanglePreview : FrameworkElement
        {
            private readonly VisualBrush _brush;
            private readonly FrameworkElement _source;

            public RectanglePreview(FrameworkElement source)
            {
                _source = source;
                _brush = new VisualBrush(source);
            }

            protected override void OnRender(DrawingContext drawingContext)
            {
                drawingContext.DrawRectangle(_brush, null, new Rect(0, 0, _source.ActualWidth, _source.ActualHeight));
            }
        }
    }
}
