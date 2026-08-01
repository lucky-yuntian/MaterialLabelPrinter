using MaterialLabelPrinter.App.Models;

namespace MaterialLabelPrinter.App.Services
{
    public static class TemplateCloneService
    {
        public static LabelTemplate Clone(LabelTemplate template)
        {
            var copy = new LabelTemplate
            {
                Id = template.Id,
                Name = template.Name,
                IsDefault = template.IsDefault,
                PaperWidth = template.PaperWidth,
                PaperHeight = template.PaperHeight,
                PrintWidthMm = template.PrintWidthMm,
                PrintHeightMm = template.PrintHeightMm
            };

            foreach (var element in template.Elements)
            {
                copy.Elements.Add(Clone(element));
            }

            return copy;
        }

        public static TemplateElement Clone(TemplateElement element)
        {
            return new TemplateElement
            {
                ElementType = element.ElementType,
                X = element.X,
                Y = element.Y,
                Width = element.Width,
                Height = element.Height,
                FixedText = element.FixedText,
                BoundField = element.BoundField,
                FormatText = element.FormatText,
                ContentPartsJson = element.ContentPartsJson,
                UseGlobalFontStyle = element.UseGlobalFontStyle,
                FontSize = element.FontSize,
                FontFamily = element.FontFamily,
                IsBold = element.IsBold,
                IsItalic = element.IsItalic,
                Foreground = element.Foreground,
                BarcodeFormat = element.BarcodeFormat,
                HorizontalTextAlignment = element.HorizontalTextAlignment,
                VerticalTextAlignment = element.VerticalTextAlignment
            };
        }
    }
}
