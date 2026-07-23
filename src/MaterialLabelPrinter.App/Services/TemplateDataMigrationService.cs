using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Linq;
using MaterialLabelPrinter.App.Models;

namespace MaterialLabelPrinter.App.Services
{
    internal static class TemplateDataMigrationService
    {
        private const string PackageQuantityField = "\u5305\u88c5\u91cf";
        private const string PerLabelQuantityField = "\u672c\u5f20\u6570\u91cf";
        private const string TotalQuantityField = "\u603b\u6570\u91cf";

        internal static int MigrateLegacyQuantityBindings(SQLiteConnection connection, SQLiteTransaction transaction)
        {
            var updates = new List<TemplateElementUpdate>();
            using (var query = new SQLiteCommand(@"
SELECT Id, BoundField, ContentPartsJson
FROM TemplateElements
WHERE ElementType = @ElementType
  AND ContentPartsJson IS NOT NULL
  AND ContentPartsJson <> '';", connection, transaction))
            {
                query.Parameters.AddWithValue("@ElementType", TemplateElementType.Text.ToString());
                using var reader = query.ExecuteReader();
                while (reader.Read())
                {
                    var element = new TemplateElement
                    {
                        ElementType = TemplateElementType.Text,
                        BoundField = Convert.ToString(reader["BoundField"]) ?? "",
                        ContentPartsJson = Convert.ToString(reader["ContentPartsJson"]) ?? ""
                    };
                    if (!TryMigrateLegacyQuantityBinding(element)) continue;

                    updates.Add(new TemplateElementUpdate
                    {
                        Id = Convert.ToInt64(reader["Id"]),
                        BoundField = element.BoundField,
                        ContentPartsJson = element.ContentPartsJson
                    });
                }
            }

            foreach (var update in updates)
            {
                using var command = new SQLiteCommand(@"
UPDATE TemplateElements
SET BoundField = @BoundField, ContentPartsJson = @ContentPartsJson
WHERE Id = @Id;", connection, transaction);
                command.Parameters.AddWithValue("@Id", update.Id);
                command.Parameters.AddWithValue("@BoundField", update.BoundField);
                command.Parameters.AddWithValue("@ContentPartsJson", update.ContentPartsJson);
                command.ExecuteNonQuery();
            }

            return updates.Count;
        }

        internal static bool TryMigrateLegacyQuantityBinding(TemplateElement element)
        {
            if (element == null || element.ElementType != TemplateElementType.Text) return false;

            var parts = TemplateContentRenderer.ParseParts(element.ContentPartsJson)
                .OrderBy(part => part.SortOrder)
                .ToList();
            if (parts.Count != 4
                || !IsQuantityLabel(parts[0])
                || !IsField(parts[1], PackageQuantityField)
                || !IsSlash(parts[2])
                || !IsField(parts[3], TotalQuantityField))
            {
                return false;
            }

            parts[1].Value = PerLabelQuantityField;
            element.ContentPartsJson = TemplateContentRenderer.SerializeParts(parts);
            element.BoundField = PerLabelQuantityField;
            return true;
        }

        private static bool IsQuantityLabel(TemplateContentPart part)
        {
            if (part.PartType != TemplateContentPartType.FixedText) return false;
            var value = (part.Value ?? "").Trim();
            return string.Equals(value, "\u6570\u91cf\uff1a", StringComparison.Ordinal)
                || string.Equals(value, "\u6570\u91cf:", StringComparison.Ordinal);
        }

        private static bool IsField(TemplateContentPart part, string field)
        {
            return part.PartType == TemplateContentPartType.Field
                && string.Equals(part.Value ?? "", field, StringComparison.Ordinal);
        }

        private static bool IsSlash(TemplateContentPart part)
        {
            if (part.PartType != TemplateContentPartType.FixedText
                && part.PartType != TemplateContentPartType.Separator)
            {
                return false;
            }

            var value = new string((part.Value ?? "")
                .Where(character => !char.IsWhiteSpace(character))
                .ToArray());
            return value == "/";
        }

        private sealed class TemplateElementUpdate
        {
            internal long Id { get; set; }
            internal string BoundField { get; set; } = "";
            internal string ContentPartsJson { get; set; } = "";
        }
    }
}
