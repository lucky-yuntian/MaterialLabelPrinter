using System;
using System.Collections.ObjectModel;
using System.Data.SQLite;
using MaterialLabelPrinter.App.Models;

namespace MaterialLabelPrinter.App.Services
{
    public sealed class TemplateService
    {
        public ObservableCollection<LabelTemplate> LoadTemplates()
        {
            EnsureSeedTemplate();
            var templates = new ObservableCollection<LabelTemplate>();
            using var connection = DatabaseService.OpenConnection();
            using var command = new SQLiteCommand("SELECT Id, Name, IsDefault, PaperWidth, PaperHeight, PrintWidthMm, PrintHeightMm FROM LabelTemplates ORDER BY IsDefault DESC, Name;", connection);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var template = new LabelTemplate
                {
                    Id = Convert.ToInt64(reader["Id"]),
                    Name = Convert.ToString(reader["Name"]) ?? "",
                    IsDefault = Convert.ToInt32(reader["IsDefault"]) == 1,
                    PaperWidth = Convert.ToDouble(reader["PaperWidth"]),
                    PaperHeight = Convert.ToDouble(reader["PaperHeight"]),
                    PrintWidthMm = Convert.ToDouble(reader["PrintWidthMm"]),
                    PrintHeightMm = Convert.ToDouble(reader["PrintHeightMm"])
                };
                LoadElements(connection, template);
                templates.Add(template);
            }

            return templates;
        }

        public long SaveTemplate(LabelTemplate template)
        {
            var id = DatabaseService.SaveTemplate(template, template.Elements);
            template.Id = id;
            return id;
        }

        public long SaveAsTemplate(LabelTemplate template, string newName)
        {
            var copy = Clone(template);
            copy.Id = 0;
            copy.Name = newName;
            copy.IsDefault = false;
            return SaveTemplate(copy);
        }

        public void DeleteTemplate(LabelTemplate template)
        {
            if (template.Id <= 0) return;
            using var connection = DatabaseService.OpenConnection();
            using var transaction = connection.BeginTransaction();
            using (var deleteElements = new SQLiteCommand("DELETE FROM TemplateElements WHERE TemplateId = @TemplateId;", connection, transaction))
            {
                deleteElements.Parameters.AddWithValue("@TemplateId", template.Id);
                deleteElements.ExecuteNonQuery();
            }
            using (var deleteTemplate = new SQLiteCommand("DELETE FROM LabelTemplates WHERE Id = @Id;", connection, transaction))
            {
                deleteTemplate.Parameters.AddWithValue("@Id", template.Id);
                deleteTemplate.ExecuteNonQuery();
            }
            transaction.Commit();
        }

        public static LabelTemplate Clone(LabelTemplate template)
        {
            var copy = new LabelTemplate
            {
                Id = template.Id,
                Name = template.Name,
                IsDefault = template.IsDefault,
                PaperWidth = template.PaperWidth,
                PaperHeight = template.PaperHeight,
                PrintWidthMm = template.PrintWidthMm,
                PrintHeightMm = template.PrintHeightMm
            };
            foreach (var element in template.Elements)
            {
                copy.Elements.Add(Clone(element));
            }
            return copy;
        }

        public static TemplateElement Clone(TemplateElement element)
        {
            return new TemplateElement
            {
                ElementType = element.ElementType,
                X = element.X,
                Y = element.Y,
                Width = element.Width,
                Height = element.Height,
                FixedText = element.FixedText,
                BoundField = element.BoundField,
                FormatText = element.FormatText,
                ContentPartsJson = element.ContentPartsJson,
                UseGlobalFontStyle = element.UseGlobalFontStyle,
                FontSize = element.FontSize,
                FontFamily = element.FontFamily,
                IsBold = element.IsBold,
                IsItalic = element.IsItalic,
                Foreground = element.Foreground,
                BarcodeFormat = element.BarcodeFormat,
                HorizontalTextAlignment = element.HorizontalTextAlignment,
                VerticalTextAlignment = element.VerticalTextAlignment
            };
        }

        private static void LoadElements(SQLiteConnection connection, LabelTemplate template)
        {
            using var command = new SQLiteCommand(@"
SELECT ElementType, X, Y, Width, Height, FixedText, BoundField, FormatText, ContentPartsJson, UseGlobalFontStyle, FontSize, FontFamily, IsBold, IsItalic, Foreground, BarcodeFormat, HorizontalTextAlignment, VerticalTextAlignment
FROM TemplateElements
WHERE TemplateId = @TemplateId
ORDER BY Id;", connection);
            command.Parameters.AddWithValue("@TemplateId", template.Id);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                Enum.TryParse(Convert.ToString(reader["ElementType"]), out TemplateElementType type);
                var horizontalAlignment = ParseHorizontalTextAlignment(Convert.ToString(reader["HorizontalTextAlignment"]));
                var verticalAlignment = ParseVerticalTextAlignment(Convert.ToString(reader["VerticalTextAlignment"]));
                template.Elements.Add(new TemplateElement
                {
                    ElementType = type,
                    X = Convert.ToDouble(reader["X"]),
                    Y = Convert.ToDouble(reader["Y"]),
                    Width = Convert.ToDouble(reader["Width"]),
                    Height = Convert.ToDouble(reader["Height"]),
                    FixedText = Convert.ToString(reader["FixedText"]) ?? "",
                    BoundField = Convert.ToString(reader["BoundField"]) ?? "",
                    FormatText = Convert.ToString(reader["FormatText"]) ?? "",
                    ContentPartsJson = Convert.ToString(reader["ContentPartsJson"]) ?? "",
                    UseGlobalFontStyle = Convert.ToInt32(reader["UseGlobalFontStyle"]) == 1,
                    FontSize = Convert.ToDouble(reader["FontSize"]),
                    FontFamily = Convert.ToString(reader["FontFamily"]) ?? "Microsoft YaHei UI",
                    IsBold = Convert.ToInt32(reader["IsBold"]) == 1,
                    IsItalic = Convert.ToInt32(reader["IsItalic"]) == 1,
                    Foreground = Convert.ToString(reader["Foreground"]) ?? "#111827",
                    BarcodeFormat = Convert.ToString(reader["BarcodeFormat"]) ?? "CODE_128",
                    HorizontalTextAlignment = horizontalAlignment,
                    VerticalTextAlignment = verticalAlignment
                });
            }
        }

        private static TemplateHorizontalTextAlignment ParseHorizontalTextAlignment(string? value)
        {
            return Enum.TryParse(value, true, out TemplateHorizontalTextAlignment alignment)
                ? alignment
                : TemplateHorizontalTextAlignment.Left;
        }

        private static TemplateVerticalTextAlignment ParseVerticalTextAlignment(string? value)
        {
            return Enum.TryParse(value, true, out TemplateVerticalTextAlignment alignment)
                ? alignment
                : TemplateVerticalTextAlignment.Top;
        }

        private void EnsureSeedTemplate()
        {
            using var connection = DatabaseService.OpenConnection();
            using var countCommand = new SQLiteCommand("SELECT COUNT(*) FROM LabelTemplates;", connection);
            var count = Convert.ToInt32(countCommand.ExecuteScalar());
            if (count > 0) return;

            var template = new LabelTemplate
            {
                Name = "默认来料标签",
                IsDefault = true,
                PaperWidth = 420,
                PaperHeight = 300,
                PrintWidthMm = 100,
                PrintHeightMm = 70
            };
            template.Elements.Add(new TemplateElement
            {
                ElementType = TemplateElementType.Text,
                X = 24,
                Y = 24,
                Width = 260,
                Height = 34,
                BoundField = "存货名称",
                FormatText = "品名：{字段}",
                FontSize = 18,
                IsBold = true
            });
            template.Elements.Add(new TemplateElement
            {
                ElementType = TemplateElementType.Text,
                X = 24,
                Y = 68,
                Width = 340,
                Height = 30,
                BoundField = "规格型号",
                FormatText = "规格：{字段}",
                FontSize = 14
            });
            template.Elements.Add(new TemplateElement
            {
                ElementType = TemplateElementType.Barcode,
                X = 24,
                Y = 120,
                Width = 220,
                Height = 72,
                BoundField = "存货编码"
            });
            template.Elements.Add(new TemplateElement
            {
                ElementType = TemplateElementType.QrCode,
                X = 300,
                Y = 28,
                Width = 88,
                Height = 88,
                BoundField = "存货编码"
            });
            SaveTemplate(template);
        }
    }
}
