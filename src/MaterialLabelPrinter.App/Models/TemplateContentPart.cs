namespace MaterialLabelPrinter.App.Models
{
    public enum TemplateContentPartType
    {
        FixedText,
        Field,
        Separator
    }

    public sealed class TemplateContentPart
    {
        public TemplateContentPartType PartType { get; set; }
        public string Value { get; set; } = "";
        public int SortOrder { get; set; }
        public string FontFamily { get; set; } = "";
        public double FontSize { get; set; }
        public bool? IsBold { get; set; }
        public bool? IsItalic { get; set; }
        public string Foreground { get; set; } = "";

        public string TypeName
        {
            get => PartType.ToString();
            set
            {
                if (System.Enum.TryParse(value, out TemplateContentPartType type))
                {
                    PartType = type;
                }
            }
        }
    }
}
