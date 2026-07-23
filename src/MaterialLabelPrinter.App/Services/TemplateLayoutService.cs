using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using MaterialLabelPrinter.App.Models;

namespace MaterialLabelPrinter.App.Services
{
    internal static class TemplateLayoutService
    {
        internal const double MinimumElementSize = 12.0;
        internal const double ElementGap = 4.0;

        internal static void Reflow(LabelTemplate template, DynamicOrderRow? row)
        {
            if (template == null) return;

            var textElements = template.Elements
                .Where(element => element.ElementType == TemplateElementType.Text)
                .OrderBy(element => element.Y)
                .ThenBy(element => element.X)
                .ToList();

            foreach (var element in textElements)
            {
                var oldBottom = element.Y + element.Height;
                var oldHeight = element.Height;
                var measuredHeight = MeasureTextHeight(element, row);
                var newHeight = Math.Max(MinimumElementSize, measuredHeight);
                if (Math.Abs(newHeight - oldHeight) <= 0.01)
                {
                    continue;
                }

                element.Height = newHeight;
                var heightDelta = newHeight - oldHeight;
                foreach (var following in template.Elements)
                {
                    if (ReferenceEquals(following, element)
                        || following.Y < oldBottom - 0.01
                        || !HasHorizontalOverlap(element, following))
                    {
                        continue;
                    }

                    following.Y = Math.Max(
                        following.Y + heightDelta,
                        element.Y + element.Height + ElementGap);
                }
            }

            ClampElements(template);
        }

        internal static double MeasureTextHeight(TemplateElement element, DynamicOrderRow? row)
        {
            var textBlock = CreateTextBlock(element, row);
            textBlock.Measure(new Size(textBlock.Width, double.PositiveInfinity));
            var desiredHeight = textBlock.DesiredSize.Height;
            return Math.Max(MinimumElementSize, desiredHeight + 4);
        }

        internal static TextBlock CreateTextBlock(TemplateElement element, DynamicOrderRow? row)
        {
            var textBlock = new TextBlock
            {
                Width = Math.Max(1, element.Width - 4),
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = TemplateTextAlignment.ToVerticalAlignment(element.VerticalTextAlignment),
                TextAlignment = TemplateTextAlignment.ToTextAlignment(element.HorizontalTextAlignment)
            };

            ApplyTextBlockContent(textBlock, element, row, 1.0);
            return textBlock;
        }

        internal static void ApplyTextBlockContent(TextBlock textBlock, TemplateElement element, DynamicOrderRow? row, double fontScale)
        {
            var safeFontScale = fontScale > 0 ? fontScale : 1.0;
            textBlock.TextWrapping = TextWrapping.Wrap;
            textBlock.TextAlignment = TemplateTextAlignment.ToTextAlignment(element.HorizontalTextAlignment);
            textBlock.VerticalAlignment = TemplateTextAlignment.ToVerticalAlignment(element.VerticalTextAlignment);
            textBlock.HorizontalAlignment = HorizontalAlignment.Stretch;
            textBlock.Inlines.Clear();
            textBlock.Text = "";

            if (element.UseGlobalFontStyle)
            {
                textBlock.FontFamily = new FontFamily(element.FontFamily);
                textBlock.FontSize = Math.Max(1, element.FontSize) * safeFontScale;
                textBlock.FontWeight = element.IsBold ? FontWeights.Bold : FontWeights.Normal;
                textBlock.FontStyle = element.IsItalic ? FontStyles.Italic : FontStyles.Normal;
                textBlock.Foreground = SafeBrush(element.Foreground);
                textBlock.Text = TemplateContentRenderer.AddLineBreakOpportunities(TemplateContentRenderer.Render(element, row));
                return;
            }

            var previousText = "";
            foreach (var renderedPart in TemplateContentRenderer.RenderParts(element, row))
            {
                var part = renderedPart.Source;
                var visibleText = renderedPart.Text ?? "";
                var layoutText = TemplateContentRenderer.AddLineBreakOpportunities(visibleText);
                if (TemplateContentRenderer.NeedsLineBreakOpportunity(previousText, visibleText))
                {
                    layoutText = "\u200B" + layoutText;
                }

                if (layoutText.Length > 0)
                {
                    textBlock.Inlines.Add(new Run(layoutText)
                    {
                        FontFamily = new FontFamily(!string.IsNullOrWhiteSpace(part.FontFamily) ? part.FontFamily : element.FontFamily),
                        FontSize = (part.FontSize > 0 ? part.FontSize : Math.Max(1, element.FontSize)) * safeFontScale,
                        FontWeight = (part.IsBold ?? element.IsBold) ? FontWeights.Bold : FontWeights.Normal,
                        FontStyle = (part.IsItalic ?? element.IsItalic) ? FontStyles.Italic : FontStyles.Normal,
                        Foreground = SafeBrush(!string.IsNullOrWhiteSpace(part.Foreground) ? part.Foreground : element.Foreground)
                    });
                }

                if (!string.IsNullOrEmpty(visibleText))
                {
                    previousText = visibleText;
                }
            }
        }

        private static bool HasHorizontalOverlap(TemplateElement first, TemplateElement second)
        {
            return first.X < second.X + second.Width - 0.01
                && second.X < first.X + first.Width - 0.01;
        }

        private static void ClampElements(LabelTemplate template)
        {
            var paperWidth = Math.Max(MinimumElementSize, template.PaperWidth);
            var paperHeight = Math.Max(MinimumElementSize, template.PaperHeight);
            foreach (var element in template.Elements)
            {
                element.Width = Math.Max(MinimumElementSize, Math.Min(paperWidth, element.Width));
                element.Height = Math.Max(MinimumElementSize, Math.Min(paperHeight, element.Height));
                element.X = Math.Max(0, Math.Min(paperWidth - element.Width, element.X));
                element.Y = Math.Max(0, Math.Min(paperHeight - element.Height, element.Y));
            }
        }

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
    }
}
