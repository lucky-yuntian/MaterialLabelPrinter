using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using MaterialLabelPrinter.App.Models;

namespace MaterialLabelPrinter.App.Services
{
    public static class TemplateContentRenderer
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        public static string Render(TemplateElement element, DynamicOrderRow? row)
        {
            var parts = ParseParts(element.ContentPartsJson);
            if (parts.Count > 0)
            {
                return string.Concat(parts.OrderBy(x => x.SortOrder).Select(part => RenderPart(part, row)));
            }

            var fieldValue = "";
            if (row != null && !string.IsNullOrWhiteSpace(element.BoundField))
            {
                row.ToFieldValues().TryGetValue(element.BoundField, out fieldValue);
            }

            if (!string.IsNullOrWhiteSpace(element.FormatText))
            {
                return element.FormatText.Replace("{固定文本}", element.FixedText).Replace("{字段}", fieldValue ?? "");
            }

            return string.IsNullOrWhiteSpace(element.BoundField) ? element.FixedText : fieldValue ?? "";
        }

        public static List<TemplateContentPart> ParseParts(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new List<TemplateContentPart>();
            try
            {
                return Serializer.Deserialize<List<TemplateContentPart>>(json) ?? new List<TemplateContentPart>();
            }
            catch
            {
                return new List<TemplateContentPart>();
            }
        }

        public static string SerializeParts(IEnumerable<TemplateContentPart> parts)
        {
            return Serializer.Serialize(parts.OrderBy(x => x.SortOrder).ToList());
        }

        public static List<TemplateContentPart> FromLegacy(TemplateElement element)
        {
            var parts = new List<TemplateContentPart>();
            if (!string.IsNullOrWhiteSpace(element.FixedText))
            {
                parts.Add(new TemplateContentPart { PartType = TemplateContentPartType.FixedText, Value = element.FixedText, SortOrder = parts.Count });
            }
            if (!string.IsNullOrWhiteSpace(element.BoundField))
            {
                if (parts.Count > 0) parts.Add(new TemplateContentPart { PartType = TemplateContentPartType.Separator, Value = " ", SortOrder = parts.Count });
                parts.Add(new TemplateContentPart { PartType = TemplateContentPartType.Field, Value = element.BoundField, SortOrder = parts.Count });
            }
            if (parts.Count == 0 && !string.IsNullOrWhiteSpace(element.FormatText))
            {
                parts.Add(new TemplateContentPart { PartType = TemplateContentPartType.FixedText, Value = element.FormatText, SortOrder = 0 });
            }
            return parts;
        }

        private static string RenderPart(TemplateContentPart part, DynamicOrderRow? row)
        {
            if (part.PartType == TemplateContentPartType.Field)
            {
                if (row != null && row.ToFieldValues().TryGetValue(part.Value, out var value))
                {
                    return value ?? "";
                }
                return "";
            }

            return part.Value ?? "";
        }
    }
}
