using System.Collections.ObjectModel;

namespace MaterialLabelPrinter.App.Models
{
    public sealed class FieldProfile
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
        public bool IsDefault { get; set; }
        public ObservableCollection<FieldDefinitionConfig> Fields { get; } = new ObservableCollection<FieldDefinitionConfig>();

        public override string ToString() => Name;
    }
}
