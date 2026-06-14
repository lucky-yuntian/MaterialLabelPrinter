using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MaterialLabelPrinter.App.Models
{
    public sealed class DynamicOrderRow : INotifyPropertyChanged
    {
        private int? _packageQuantity;
        private int _labelCount;
        private string _splitQuantities = "";

        public Dictionary<string, string> Values { get; } = new Dictionary<string, string>();

        public int? 包装量
        {
            get => _packageQuantity;
            set
            {
                if (_packageQuantity == value) return;
                _packageQuantity = value;
                OnPropertyChanged();
            }
        }

        public int 打印张数
        {
            get => _labelCount;
            set
            {
                if (_labelCount == value) return;
                _labelCount = value;
                OnPropertyChanged();
            }
        }

        public string 拆分数量
        {
            get => _splitQuantities;
            set
            {
                if (_splitQuantities == value) return;
                _splitQuantities = value;
                OnPropertyChanged();
            }
        }

        public string this[string key]
        {
            get => Values.TryGetValue(key, out var value) ? value : "";
            set
            {
                Values[key] = value ?? "";
                OnPropertyChanged("Item[]");
            }
        }

        public Dictionary<string, string> ToFieldValues()
        {
            var values = new Dictionary<string, string>(Values)
            {
                ["包装量"] = 包装量?.ToString() ?? "",
                ["打印张数"] = 打印张数.ToString(),
                ["拆分数量"] = 拆分数量
            };
            return values;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
