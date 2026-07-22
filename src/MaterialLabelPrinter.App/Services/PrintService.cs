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

namespace MaterialLabelPrinter.App.Services
{
    public sealed class PrintService
    {
        private const double DipsPerMm = 96.0 / 25.4;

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

        public void Print(LabelTemplate template, System.Collections.Generic.IEnumerable<DynamicPrintLabel> labels)
        {
            var labelList = labels.ToList();
            if (labelList.Count == 0) return;

            var pageWidth = MmToDip(template.PrintWidthMm <= 0 ? 100 : template.PrintWidthMm);
            var pageHeight = MmToDip(template.PrintHeightMm <= 0 ? 70 : template.PrintHeightMm);
            var dialog = new PrintDialog();
            dialog.PrintTicket.PageMediaSize = new PageMediaSize(pageWidth, pageHeight);
            if (dialog.ShowDialog() != true) return;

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

                var content = new PageContent();
                ((System.Windows.Markup.IAddChild)content).AddChild(page);
                document.Pages.Add(content);
            }

            dialog.PrintDocument(document.DocumentPaginator, "物料标签打印");
        }

        private static Canvas CreateLabelVisual(LabelTemplate template, DynamicPrintLabel label, double pageWidth, double pageHeight)
        {
            var row = CreatePrintRow(label);
            var canvas = new Canvas
            {
                Width = pageWidth,
                Height = pageHeight,
                Background = Brushes.White,
                ClipToBounds = true
            };
            var scaleX = pageWidth / template.PaperWidth;
            var scaleY = pageHeight / template.PaperHeight;

            foreach (var element in template.Elements)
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
                ApplyTextBlockContent(textBlock, element, row, Math.Min(scaleX, scaleY));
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
                Stretch = Stretch.Uniform,
                Source = BarcodeService.Generate(value, format, (int)Math.Max(1, width), (int)Math.Max(1, height))
            };
        }

        private static void ApplyTextBlockContent(TextBlock textBlock, TemplateElement element, DynamicOrderRow row, double fontScale)
        {
            textBlock.TextAlignment = TemplateTextAlignment.ToTextAlignment(element.HorizontalTextAlignment);
            textBlock.VerticalAlignment = TemplateTextAlignment.ToVerticalAlignment(element.VerticalTextAlignment);
            textBlock.HorizontalAlignment = HorizontalAlignment.Stretch;
            textBlock.Inlines.Clear();
            textBlock.Text = "";
            if (element.UseGlobalFontStyle)
            {
                textBlock.FontFamily = new FontFamily(element.FontFamily);
                textBlock.FontSize = element.FontSize * fontScale;
                textBlock.FontWeight = element.IsBold ? FontWeights.Bold : FontWeights.Normal;
                textBlock.FontStyle = element.IsItalic ? FontStyles.Italic : FontStyles.Normal;
                textBlock.Foreground = SafeBrush(element.Foreground);
                textBlock.Text = TemplateContentRenderer.Render(element, row);
                return;
            }

            foreach (var renderedPart in TemplateContentRenderer.RenderParts(element, row))
            {
                var part = renderedPart.Source;
                textBlock.Inlines.Add(new Run(renderedPart.Text ?? "")
                {
                    FontFamily = new FontFamily(!string.IsNullOrWhiteSpace(part.FontFamily) ? part.FontFamily : element.FontFamily),
                    FontSize = (part.FontSize > 0 ? part.FontSize : element.FontSize) * fontScale,
                    FontWeight = (part.IsBold ?? element.IsBold) ? FontWeights.Bold : FontWeights.Normal,
                    FontStyle = (part.IsItalic ?? element.IsItalic) ? FontStyles.Italic : FontStyles.Normal,
                    Foreground = SafeBrush(!string.IsNullOrWhiteSpace(part.Foreground) ? part.Foreground : element.Foreground)
                });
            }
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
            row.包装量 = label.SourceRow.包装量;
            row.打印张数 = label.SourceRow.打印张数;
            row.拆分数量 = label.SourceRow.拆分数量;
            return row;
        }

        private static double MmToDip(double value) => value * DipsPerMm;

        private static Brush SafeBrush(string? color)
        {
            try
            {
                var normalized = string.IsNullOrWhiteSpace(color) ? "#111827" : color!.Trim();
                return new BrushConverter().ConvertFromString(normalized) as SolidColorBrush ?? Brushes.Black;
            }
            catch
            {
                return Brushes.Black;
            }
        }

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
