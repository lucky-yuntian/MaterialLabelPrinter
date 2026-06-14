using System.Collections.ObjectModel;

namespace MaterialLabelPrinter.App.Models
{
    public sealed class DynamicOrderDocument
    {
        public string SourceFile { get; set; } = "";
        public string SheetName { get; set; } = "";
        public int HeaderRowNumber { get; set; }
        public string ParseMessage { get; set; } = "";
        public ObservableCollection<DynamicOrderRow> Rows { get; } = new ObservableCollection<DynamicOrderRow>();
    }
}
