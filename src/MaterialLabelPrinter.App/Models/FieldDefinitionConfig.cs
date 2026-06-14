namespace MaterialLabelPrinter.App.Models
{
    public sealed class FieldDefinitionConfig
    {
        public long Id { get; set; }
        public long ProfileId { get; set; }
        public string Key { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public string HeaderAliases { get; set; } = "";
        public string DataType { get; set; } = "Text";
        public string FieldScope { get; set; } = "Detail";
        public bool IsRequired { get; set; }
        public bool IsKeyField { get; set; }
        public int SortOrder { get; set; }
        public string Example { get; set; } = "";

        public override string ToString() => DisplayName;
    }
}
