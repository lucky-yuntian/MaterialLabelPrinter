namespace MaterialLabelPrinter.App.Models
{
    public enum TemplateElementType
    {
        Text,
        QrCode,
        Barcode
    }

    public enum TemplateHorizontalTextAlignment
    {
        Left,
        Center,
        Right
    }

    public enum TemplateVerticalTextAlignment
    {
        Top,
        Center,
        Bottom
    }

    public sealed class TemplateElement
    {
        public TemplateElementType ElementType { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; } = 120;
        public double Height { get; set; } = 36;
        public string FixedText { get; set; } = "";
        public string BoundField { get; set; } = "";
        public string FormatText { get; set; } = "";
        public string ContentPartsJson { get; set; } = "";
        public bool UseGlobalFontStyle { get; set; } = true;
        public double FontSize { get; set; } = 14;
        public string FontFamily { get; set; } = "Microsoft YaHei UI";
        public bool IsBold { get; set; }
        public bool IsItalic { get; set; }
        public string Foreground { get; set; } = "#111827";
        public string BarcodeFormat { get; set; } = "CODE_128";
        public TemplateHorizontalTextAlignment HorizontalTextAlignment { get; set; } = TemplateHorizontalTextAlignment.Left;
        public TemplateVerticalTextAlignment VerticalTextAlignment { get; set; } = TemplateVerticalTextAlignment.Top;
    }
}
