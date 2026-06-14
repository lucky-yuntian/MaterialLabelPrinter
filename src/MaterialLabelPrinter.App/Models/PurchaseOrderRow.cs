using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MaterialLabelPrinter.App.Models
{
    public sealed class PurchaseOrderRow : INotifyPropertyChanged
    {
        private int? _packageQuantity;
        private int _labelCount;
        private string _splitQuantities = "";

        public string 存货编码 { get; set; } = "";
        public string 存货名称 { get; set; } = "";
        public string 规格型号 { get; set; } = "";
        public string 图号 { get; set; } = "";
        public string 主产品图号 { get; set; } = "";
        public string 模具编号 { get; set; } = "";
        public string 单位 { get; set; } = "";
        public decimal 数量 { get; set; }
        public string 重量KG { get; set; } = "";
        public string 计划到货日期 { get; set; } = "";
        public string 备注1 { get; set; } = "";
        public string 备注2 { get; set; } = "";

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

        public Dictionary<string, string> ToFieldValues()
        {
            return new Dictionary<string, string>
            {
                ["存货编码"] = 存货编码,
                ["存货名称"] = 存货名称,
                ["规格型号"] = 规格型号,
                ["图号"] = 图号,
                ["主产品图号"] = 主产品图号,
                ["模具编号"] = 模具编号,
                ["单位"] = 单位,
                ["数量"] = 数量.ToString("0.##"),
                ["重量(KG)"] = 重量KG,
                ["计划到货日期"] = 计划到货日期,
                ["备注1"] = 备注1,
                ["备注2"] = 备注2,
                ["包装量"] = 包装量?.ToString() ?? "",
                ["打印张数"] = 打印张数.ToString(),
                ["拆分数量"] = 拆分数量
            };
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
