using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using MaterialLabelPrinter.App.Models;

namespace MaterialLabelPrinter.App.Services
{
    public static class TemplateContentRenderer
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        public sealed class RenderedPart
        {
            public string Text { get; set; } = "";
            public TemplateContentPart Source { get; set; } = new TemplateContentPart();
        }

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

        public static List<RenderedPart> RenderParts(TemplateElement element, DynamicOrderRow? row)
        {
            var parts = ParseParts(element.ContentPartsJson);
            if (parts.Count == 0)
            {
                parts = FromLegacy(element);
            }

            return parts
                .OrderBy(x => x.SortOrder)
                .Select(part => new RenderedPart
                {
                    Text = RenderPart(part, row),
                    Source = part
                })
                .ToList();
        }

        internal static string AddLineBreakOpportunities(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";

            var builder = new StringBuilder(text.Length + Math.Max(0, text.Length / 2));
            for (var index = 0; index < text.Length;)
            {
                var characterLength = 1;
                if (char.IsHighSurrogate(text[index])
                    && index + 1 < text.Length
                    && char.IsLowSurrogate(text[index + 1]))
                {
                    characterLength = 2;
                }

                builder.Append(text, index, characterLength);
                var nextIndex = index + characterLength;
                if (nextIndex < text.Length
                    && IsBreakableCharacter(text[index])
                    && IsBreakableCharacter(text[nextIndex]))
                {
                    builder.Append('\u200B');
                }

                index = nextIndex;
            }

            return builder.ToString();
        }

        internal static bool NeedsLineBreakOpportunity(string leftText, string rightText)
        {
            if (string.IsNullOrEmpty(leftText) || string.IsNullOrEmpty(rightText)) return false;

            var leftIndex = leftText.Length - 1;
            while (leftIndex >= 0 && leftText[leftIndex] == '\u200B')
            {
                leftIndex--;
            }

            var rightIndex = 0;
            while (rightIndex < rightText.Length && rightText[rightIndex] == '\u200B')
            {
                rightIndex++;
            }

            return leftIndex >= 0
                && rightIndex < rightText.Length
                && IsBreakableCharacter(leftText[leftIndex])
                && IsBreakableCharacter(rightText[rightIndex]);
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
            var orderedParts = parts.Select((part, index) =>
            {
                part.SortOrder = index;
                return part;
            }).ToList();
            return Serializer.Serialize(orderedParts);
        }

        public static List<TemplateContentPart> FromLegacy(TemplateElement element)
        {
            var parts = new List<TemplateContentPart>();
            if (!string.IsNullOrWhiteSpace(element.FixedText))
            {
                parts.Add(CreateLegacyPart(element, TemplateContentPartType.FixedText, element.FixedText, parts.Count));
            }
            if (!string.IsNullOrWhiteSpace(element.BoundField))
            {
                if (parts.Count > 0) parts.Add(CreateLegacyPart(element, TemplateContentPartType.Separator, " ", parts.Count));
                parts.Add(CreateLegacyPart(element, TemplateContentPartType.Field, element.BoundField, parts.Count));
            }
            if (parts.Count == 0 && !string.IsNullOrWhiteSpace(element.FormatText))
            {
                parts.Add(CreateLegacyPart(element, TemplateContentPartType.FixedText, element.FormatText, 0));
            }
            return parts;
        }

        private static TemplateContentPart CreateLegacyPart(TemplateElement element, TemplateContentPartType type, string value, int sortOrder)
        {
            return new TemplateContentPart
            {
                PartType = type,
                Value = value,
                SortOrder = sortOrder,
                FontFamily = element.FontFamily,
                FontSize = element.FontSize,
                IsBold = element.IsBold,
                IsItalic = element.IsItalic,
                Foreground = element.Foreground
            };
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

        private static bool IsBreakableCharacter(char value)
        {
            return value != '\u200B' && !char.IsWhiteSpace(value);
        }
    }
}
