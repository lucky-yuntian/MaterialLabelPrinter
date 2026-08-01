using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using MaterialLabelPrinter.App.Models;

namespace MaterialLabelPrinter.App.Services
{
    public static class PrintConfigurationPackageService
    {
        public const int CurrentFormatVersion = 1;
        public const string FileExtension = ".mlpconfig";

        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        public static void Save(string filePath, FieldProfile profile, LabelTemplate template)
        {
            if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("配置文件路径不能为空。", nameof(filePath));
            var package = Create(profile, template);
            Validate(package);

            var directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(filePath, Serializer.Serialize(package), new UTF8Encoding(false));
        }

        public static PrintConfigurationPackage Load(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                throw new FileNotFoundException("找不到外发配置文件。", filePath);
            }

            PrintConfigurationPackage? package;
            try
            {
                package = Serializer.Deserialize<PrintConfigurationPackage>(File.ReadAllText(filePath, Encoding.UTF8));
            }
            catch (Exception ex)
            {
                throw new InvalidDataException("外发配置文件不是有效的 JSON。", ex);
            }

            if (package == null) throw new InvalidDataException("外发配置文件为空。\n");
            Validate(package);
            return package;
        }

        public static PrintConfigurationPackage Create(FieldProfile profile, LabelTemplate template)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (template == null) throw new ArgumentNullException(nameof(template));

            return new PrintConfigurationPackage
            {
                FormatVersion = CurrentFormatVersion,
                Profile = new FieldProfilePackage
                {
                    Name = profile.Name,
                    Fields = profile.Fields
                        .OrderBy(field => field.SortOrder)
                        .Select((field, index) => new FieldDefinitionPackage
                        {
                            Key = field.Key,
                            DisplayName = field.DisplayName,
                            HeaderAliases = field.HeaderAliases,
                            DataType = field.DataType,
                            FieldScope = field.FieldScope,
                            IsRequired = field.IsRequired,
                            IsKeyField = field.IsKeyField,
                            SortOrder = index,
                            Example = field.Example
                        })
                        .ToList()
                },
                Template = new LabelTemplatePackage
                {
                    Name = template.Name,
                    PaperWidth = template.PaperWidth,
                    PaperHeight = template.PaperHeight,
                    PrintWidthMm = template.PrintWidthMm,
                    PrintHeightMm = template.PrintHeightMm,
                    Elements = template.Elements.Select(element => new TemplateElementPackage
                    {
                        ElementType = element.ElementType.ToString(),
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
                        HorizontalTextAlignment = element.HorizontalTextAlignment.ToString(),
                        VerticalTextAlignment = element.VerticalTextAlignment.ToString()
                    }).ToList()
                }
            };
        }

        public static FieldProfile CreateProfile(PrintConfigurationPackage package)
        {
            Validate(package);
            var profile = new FieldProfile { Name = package.Profile.Name };
            foreach (var field in package.Profile.Fields.OrderBy(x => x.SortOrder))
            {
                profile.Fields.Add(new FieldDefinitionConfig
                {
                    ProfileId = 0,
                    Key = field.Key,
                    DisplayName = field.DisplayName,
                    HeaderAliases = field.HeaderAliases,
                    DataType = field.DataType,
                    FieldScope = field.FieldScope,
                    IsRequired = field.IsRequired,
                    IsKeyField = field.IsKeyField,
                    SortOrder = field.SortOrder,
                    Example = field.Example
                });
            }

            return profile;
        }

        public static LabelTemplate CreateTemplate(PrintConfigurationPackage package)
        {
            Validate(package);
            var template = new LabelTemplate
            {
                Name = package.Template.Name,
                PaperWidth = package.Template.PaperWidth,
                PaperHeight = package.Template.PaperHeight,
                PrintWidthMm = package.Template.PrintWidthMm,
                PrintHeightMm = package.Template.PrintHeightMm
            };

            foreach (var item in package.Template.Elements)
            {
                if (!Enum.TryParse(item.ElementType, true, out TemplateElementType elementType))
                {
                    throw new InvalidDataException("模板包含不支持的元素类型：" + item.ElementType);
                }

                if (!Enum.TryParse(item.HorizontalTextAlignment, true, out TemplateHorizontalTextAlignment horizontal))
                {
                    throw new InvalidDataException("模板包含不支持的水平对齐方式：" + item.HorizontalTextAlignment);
                }

                if (!Enum.TryParse(item.VerticalTextAlignment, true, out TemplateVerticalTextAlignment vertical))
                {
                    throw new InvalidDataException("模板包含不支持的垂直对齐方式：" + item.VerticalTextAlignment);
                }

                template.Elements.Add(new TemplateElement
                {
                    ElementType = elementType,
                    X = item.X,
                    Y = item.Y,
                    Width = item.Width,
                    Height = item.Height,
                    FixedText = item.FixedText ?? "",
                    BoundField = item.BoundField ?? "",
                    FormatText = item.FormatText ?? "",
                    ContentPartsJson = item.ContentPartsJson ?? "",
                    UseGlobalFontStyle = item.UseGlobalFontStyle,
                    FontSize = item.FontSize,
                    FontFamily = string.IsNullOrWhiteSpace(item.FontFamily) ? "Microsoft YaHei UI" : item.FontFamily,
                    IsBold = item.IsBold,
                    IsItalic = item.IsItalic,
                    Foreground = string.IsNullOrWhiteSpace(item.Foreground) ? "#111827" : item.Foreground,
                    BarcodeFormat = string.IsNullOrWhiteSpace(item.BarcodeFormat) ? "CODE_128" : item.BarcodeFormat,
                    HorizontalTextAlignment = horizontal,
                    VerticalTextAlignment = vertical
                });
            }

            return template;
        }

        private static void Validate(PrintConfigurationPackage package)
        {
            if (package.FormatVersion != CurrentFormatVersion)
            {
                throw new InvalidDataException("不支持的外发配置版本：" + package.FormatVersion);
            }

            if (package.Profile == null || package.Template == null)
            {
                throw new InvalidDataException("外发配置缺少字段方案或模板。\n");
            }

            if (string.IsNullOrWhiteSpace(package.Profile.Name) || package.Profile.Fields == null || package.Profile.Fields.Count == 0)
            {
                throw new InvalidDataException("外发配置中的字段方案不能为空。\n");
            }

            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var field in package.Profile.Fields)
            {
                if (string.IsNullOrWhiteSpace(field.Key)) throw new InvalidDataException("字段 Key 不能为空。\n");
                if (!keys.Add(field.Key)) throw new InvalidDataException("字段 Key 重复：" + field.Key);
            }

            if (string.IsNullOrWhiteSpace(package.Template.Name)) throw new InvalidDataException("模板名称不能为空。\n");
            EnsurePositiveFinite(package.Template.PaperWidth, "模板纸张宽度");
            EnsurePositiveFinite(package.Template.PaperHeight, "模板纸张高度");
            EnsurePositiveFinite(package.Template.PrintWidthMm, "打印纸宽");
            EnsurePositiveFinite(package.Template.PrintHeightMm, "打印纸高");

            if (package.Template.Elements == null) throw new InvalidDataException("模板元素列表不能为空。\n");
            foreach (var element in package.Template.Elements)
            {
                EnsureFiniteNonNegative(element.X, "元素 X");
                EnsureFiniteNonNegative(element.Y, "元素 Y");
                EnsurePositiveFinite(element.Width, "元素宽度");
                EnsurePositiveFinite(element.Height, "元素高度");
                if (string.IsNullOrWhiteSpace(element.ElementType)) throw new InvalidDataException("模板元素类型不能为空。\n");
            }
        }

        private static void EnsurePositiveFinite(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0)
            {
                throw new InvalidDataException(name + "必须是大于 0 的有效数字。\n");
            }
        }

        private static void EnsureFiniteNonNegative(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0)
            {
                throw new InvalidDataException(name + "必须是有效的非负数字。\n");
            }
        }
    }

    public sealed class PrintConfigurationPackage
    {
        public int FormatVersion { get; set; }
        public FieldProfilePackage Profile { get; set; } = new FieldProfilePackage();
        public LabelTemplatePackage Template { get; set; } = new LabelTemplatePackage();
    }

    public sealed class FieldProfilePackage
    {
        public string Name { get; set; } = "";
        public List<FieldDefinitionPackage> Fields { get; set; } = new List<FieldDefinitionPackage>();
    }

    public sealed class FieldDefinitionPackage
    {
        public string Key { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public string HeaderAliases { get; set; } = "";
        public string DataType { get; set; } = "Text";
        public string FieldScope { get; set; } = "Detail";
        public bool IsRequired { get; set; }
        public bool IsKeyField { get; set; }
        public int SortOrder { get; set; }
        public string Example { get; set; } = "";
    }

    public sealed class LabelTemplatePackage
    {
        public string Name { get; set; } = "";
        public double PaperWidth { get; set; }
        public double PaperHeight { get; set; }
        public double PrintWidthMm { get; set; }
        public double PrintHeightMm { get; set; }
        public List<TemplateElementPackage> Elements { get; set; } = new List<TemplateElementPackage>();
    }

    public sealed class TemplateElementPackage
    {
        public string ElementType { get; set; } = "Text";
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public string FixedText { get; set; } = "";
        public string BoundField { get; set; } = "";
        public string FormatText { get; set; } = "";
        public string ContentPartsJson { get; set; } = "";
        public bool UseGlobalFontStyle { get; set; }
        public double FontSize { get; set; }
        public string FontFamily { get; set; } = "Microsoft YaHei UI";
        public bool IsBold { get; set; }
        public bool IsItalic { get; set; }
        public string Foreground { get; set; } = "#111827";
        public string BarcodeFormat { get; set; } = "CODE_128";
        public string HorizontalTextAlignment { get; set; } = "Left";
        public string VerticalTextAlignment { get; set; } = "Top";
    }
}
