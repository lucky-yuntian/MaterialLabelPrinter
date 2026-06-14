namespace MaterialLabelPrinter.App.Models
{
    public sealed class FieldDefinition
    {
        public FieldDefinition(string key, string displayName, string description, string example)
        {
            Key = key;
            DisplayName = displayName;
            Description = description;
            Example = example;
        }

        public string Key { get; }
        public string DisplayName { get; }
        public string Description { get; }
        public string Example { get; }
    }
}
