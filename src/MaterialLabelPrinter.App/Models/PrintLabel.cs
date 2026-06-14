namespace MaterialLabelPrinter.App.Models
{
    public sealed class PrintLabel
    {
        public PurchaseOrderRow SourceRow { get; set; } = new PurchaseOrderRow();
        public int LabelIndex { get; set; }
        public int LabelTotal { get; set; }
        public decimal Quantity { get; set; }
    }
}
