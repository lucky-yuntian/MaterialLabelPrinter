using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MaterialLabelPrinter.App.Models
{
    public sealed class DynamicPrintLabel : INotifyPropertyChanged
    {
        private decimal _quantity;
        public DynamicOrderRow SourceRow { get; set; } = new DynamicOrderRow();
        public int LabelIndex { get; set; }
        public int LabelTotal { get; set; }
        public bool IsBoxSplit { get; set; }
        public decimal Quantity
        {
            get => _quantity;
            set
            {
                if (_quantity == value) return;
                _quantity = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Quantity)));
            }
        }
        public string 流转张数 => $"{LabelIndex}/{LabelTotal}";

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
