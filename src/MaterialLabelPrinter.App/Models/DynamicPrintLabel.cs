namespace MaterialLabelPrinter.App.Models
{
    public sealed class DynamicPrintLabel
    {
        public DynamicOrderRow SourceRow { get; set; } = new DynamicOrderRow();
        public int LabelIndex { get; set; }
        public int LabelTotal { get; set; }
        public decimal Quantity { get; set; }
        public string 流转张数 => $"{LabelIndex}/{LabelTotal}";
    }
}
