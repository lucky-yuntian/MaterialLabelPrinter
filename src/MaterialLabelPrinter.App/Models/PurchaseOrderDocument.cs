using System.Collections.ObjectModel;

namespace MaterialLabelPrinter.App.Models
{
    public sealed class PurchaseOrderDocument
    {
        public string SourceFile { get; set; } = "";
        public string Title { get; set; } = "";
        public string BusinessType { get; set; } = "";
        public string OrderDate { get; set; } = "";
        public string SupplierName { get; set; } = "";
        public string Department { get; set; } = "";
        public string Buyer { get; set; } = "";
        public string OrderNumber { get; set; } = "";
        public string Remark { get; set; } = "";
        public ObservableCollection<PurchaseOrderRow> Rows { get; } = new ObservableCollection<PurchaseOrderRow>();
    }
}
