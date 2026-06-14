using System.Collections.ObjectModel;

namespace MaterialLabelPrinter.App.Models
{
    public sealed class LabelTemplate
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
        public bool IsDefault { get; set; }
        public double PaperWidth { get; set; } = 420;
        public double PaperHeight { get; set; } = 300;
        public double PrintWidthMm { get; set; } = 100;
        public double PrintHeightMm { get; set; } = 70;
        public ObservableCollection<TemplateElement> Elements { get; } = new ObservableCollection<TemplateElement>();

        public override string ToString() => IsDefault ? Name + "（默认）" : Name;
    }
}
