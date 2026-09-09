using System.Collections.Generic;
using System.ComponentModel;
using System;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace MaterialLabelPrinter.App.Models
{
    public sealed class DynamicOrderRow : INotifyPropertyChanged
    {
        private int? _packageQuantity;
        private int _labelCount;
        private string _splitQuantities = "";
        private string _date = DateTime.Now.ToString("yyMMdd");
        private string _serialNumber = "001";
        private string _flowLabelNumber = "";

        public Dictionary<string, string> Values { get; } = new Dictionary<string, string>();

        // 导入或新建数据行时只补空值，避免覆盖用户已经修改的字段。
        public void ApplyGeneratedDefaults()
        {
            if (string.IsNullOrWhiteSpace(日期))
            {
                日期 = DateTime.Now.ToString("yyMMdd", CultureInfo.InvariantCulture);
            }

            if (string.IsNullOrWhiteSpace(流水号))
            {
                流水号 = "001";
            }

            if (!包装量.HasValue &&
                int.TryParse(this["数量"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var quantity) &&
                quantity > 0)
            {
                包装量 = quantity;
            }
        }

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

        public string 日期
        {
            get => _date;
            set
            {
                value ??= "";
                if (_date == value) return;
                _date = value;
                OnPropertyChanged();
            }
        }

        public string 流水号
        {
            get => _serialNumber;
            set
            {
                value ??= "";
                if (_serialNumber == value) return;
                _serialNumber = value;
                OnPropertyChanged();
            }
        }

        public string 流转张数
        {
            get => _flowLabelNumber;
            set
            {
                value ??= "";
                if (_flowLabelNumber == value) return;
                _flowLabelNumber = value;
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
                ["日期"] = 日期,
                ["流水号"] = 流水号,
                ["流转张数"] = 流转张数,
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
