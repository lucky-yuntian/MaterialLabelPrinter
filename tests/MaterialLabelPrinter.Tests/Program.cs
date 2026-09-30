using System;
using System.Data.SQLite;
using System.IO;
using System.Linq;
using System.Printing;
using System.Text;
using MaterialLabelPrinter.App.Models;
using MaterialLabelPrinter.App.Services;

namespace MaterialLabelPrinter.Tests
{
    internal static class Program
    {
        [STAThread]
        private static int Main()
        {
            try
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                RunCoreTests();
                RunGeneratedFieldTests();
                RunExcelSampleTests();
                Console.WriteLine("All parser, packaging, layout, and printing checks passed.");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 1;
            }
        }

        private static void RunCoreTests()
        {
            var splitRow = new DynamicOrderRow();
            splitRow["数量"] = "300";
            splitRow.包装量 = 89;
            var splitLabels = PackagingService.Split(splitRow);
            AssertEqual(4, splitLabels.Count, "300/89 label count");
            AssertEqual("89,89,89,33", splitRow.拆分数量, "300/89 split quantities");
            AssertEqual("89,89,89,33", string.Join(",", splitLabels.Select(label => label.Quantity.ToString("0.##"))), "300/89 split labels");
            var expectedQuantities = new[] { "89", "89", "89", "33" };
            for (var index = 0; index < splitLabels.Count; index++)
            {
                var printRow = PrintService.CreatePrintRow(splitLabels[index]);
                AssertEqual(expectedQuantities[index], printRow["数量"], "split print row quantity");
                AssertEqual(expectedQuantities[index], printRow["本张数量"], "split print row per-label quantity");
                AssertEqual("89", printRow["包装量"], "split print row package quantity");
                AssertEqual("300", printRow["总数量"], "split print row total quantity");
                AssertEqual((index + 1) + "/4", printRow["流转张数"], "split print row flow number");
            }

            var printTemplate = new LabelTemplate
            {
                PaperWidth = 420,
                PaperHeight = 300,
                PrintWidthMm = 70,
                PrintHeightMm = 60
            };
            var document = PrintService.BuildDocument(printTemplate, splitLabels);
            AssertEqual(4, document.Pages.Count, "print document page count");

            var boxRow = new DynamicOrderRow();
            boxRow["数量"] = "300";
            boxRow.ApplyGeneratedDefaults();
            Assert(boxRow.IsSelected, "rows are selected by default");
            AssertEqual(300, boxRow.装箱量, "default box quantity");
            boxRow.包装量 = 100;
            boxRow.装箱量 = 89;
            var packageLabels = PackagingService.Split(boxRow);
            var boxLabels = PackagingService.SplitBox(boxRow);
            AssertEqual("100,100,100", boxRow.拆分数量, "package and box split are independent");
            AssertEqual("89,89,89,33", boxRow.装箱拆分数量, "box split quantities");
            AssertEqual(3, packageLabels.Count, "package split count remains independent");
            AssertEqual(4, boxLabels.Count, "box split count");
            boxLabels[3].Quantity = 31;
            AssertEqual("31", boxLabels[3].Quantity.ToString("0.##"), "editable box split quantity");
            var boxPrintRow = PrintService.CreatePrintRow(boxLabels[3]);
            AssertEqual("31", boxPrintRow["数量"], "edited box quantity is printed");
            AssertEqual("89", boxPrintRow["装箱量"], "box print row box quantity");
            AssertEqual("300", boxPrintRow["总数量"], "box print row total quantity");
            boxRow.IsSelected = false;
            Assert(!boxRow.IsSelected, "row can be deselected");

            var layoutRow = new DynamicOrderRow();
            var visibleSpec = "WIC202-504/\u00f816.5*50.75*41.5";
            layoutRow["规格型号"] = visibleSpec;
            var specElement = new TemplateElement
            {
                ElementType = TemplateElementType.Text,
                X = 10,
                Y = 100,
                Width = 260,
                Height = 100,
                BoundField = "规格型号",
                FormatText = "规格型号：{字段}",
                FontFamily = "Microsoft YaHei UI",
                FontSize = 16,
                UseGlobalFontStyle = true
            };
            var followingElement = new TemplateElement
            {
                ElementType = TemplateElementType.Text,
                X = 10,
                Y = 220,
                Width = 120,
                Height = 24,
                FixedText = "数量：100"
            };
            var independentQr = new TemplateElement
            {
                ElementType = TemplateElementType.QrCode,
                X = 300,
                Y = 220,
                Width = 80,
                Height = 80
            };
            var originalHeight = specElement.Height;
            var originalSpecX = specElement.X;
            var originalSpecY = specElement.Y;
            var originalFollowingY = followingElement.Y;
            var originalQrY = independentQr.Y;
            var layoutText = TemplateContentRenderer.AddLineBreakOpportunities("规格型号：" + visibleSpec);
            Assert(layoutText.Contains("\u200B"), "spec text has character break opportunities");
            AssertEqual("规格型号：" + visibleSpec, layoutText.Replace("\u200B", ""), "break opportunities are invisible");
            var measuredHeight = TemplateLayoutService.MeasureTextHeight(specElement, layoutRow);
            Assert(measuredHeight > TemplateLayoutService.MinimumElementSize, "text height follows measured lines");

            var shortRow = new DynamicOrderRow();
            shortRow["规格型号"] = "短文本";
            var shortMeasuredHeight = TemplateLayoutService.MeasureTextHeight(specElement, shortRow);
            Assert(measuredHeight >= shortMeasuredHeight, "short text uses no more measured height");
            AssertEqual(originalHeight, specElement.Height, "text element height stays fixed");
            AssertEqual(originalSpecX, specElement.X, "text element x stays fixed");
            AssertEqual(originalSpecY, specElement.Y, "text element y stays fixed");
            AssertEqual(originalFollowingY, followingElement.Y, "following element y stays fixed");
            AssertEqual(originalQrY, independentQr.Y, "independent qr position");

                RunContentPartTests();
                RunConfigurationPackageTests();
                RunUpdateServiceTests();
                RunTemplateMigrationTests();
                RunPrintDeviceTests();
        }

        private static void RunGeneratedFieldTests()
        {
            var row = new DynamicOrderRow();
            row["数量"] = "300";
            row.ApplyGeneratedDefaults();
            AssertEqual(300, row.包装量, "default package quantity");
            Assert(row.日期.Length == 6 && row.日期.All(char.IsDigit), "generated date format");
            AssertEqual("001", row.流水号, "default serial number");

            row.流水号 = "017";
            row.ApplyGeneratedDefaults();
            AssertEqual("017", row.流水号, "edited serial number remains");
            AssertEqual("300", row.ToFieldValues()["包装量"], "generated package field value");
            AssertEqual(row.日期, row.ToFieldValues()["日期"], "generated date field value");
            AssertEqual("017", row.ToFieldValues()["流水号"], "generated serial field value");

            var labels = PackagingService.Split(row);
            AssertEqual("1/1", labels[0].流转张数, "single label flow number");
            AssertEqual("1/1", PrintService.CreatePrintRow(labels[0])["流转张数"], "print flow field value");
        }

        private static void RunPrintDeviceTests()
        {
            const double dipsPerMm = 96d / 25.4d;
            var expectedWidth = 100d * dipsPerMm;
            var expectedHeight = 70d * dipsPerMm;

            AssertEqual(
                null,
                PrintService.ValidateSelectedMedia(new PageMediaSize(expectedWidth, expectedHeight), 0, 0, expectedWidth, expectedHeight),
                "matching print media");
            AssertEqual(
                null,
                PrintService.ValidateSelectedMedia(new PageMediaSize(expectedHeight, expectedWidth), 0, 0, expectedWidth, expectedHeight),
                "rotated print media");
            Assert(
                !string.IsNullOrWhiteSpace(PrintService.ValidateSelectedMedia(new PageMediaSize(210d * dipsPerMm, 297d * dipsPerMm), 0, 0, expectedWidth, expectedHeight)),
                "reject mismatched print media");
            AssertEqual(
                null,
                PrintService.ValidateSelectedMedia(null, 0, 0, expectedWidth, expectedHeight),
                "unknown legacy driver media");

            var barcode = BarcodeService.GenerateVector("30501000632", ZXing.BarcodeFormat.CODE_128, 200, 60);
            var qrCode = BarcodeService.GenerateVector("30501000632", ZXing.BarcodeFormat.QR_CODE, 80, 60);
            Assert(barcode.Drawing != null && barcode.Drawing.Bounds.Width > barcode.Drawing.Bounds.Height, "vector barcode drawing");
            Assert(qrCode.Drawing != null && Math.Abs(qrCode.Drawing.Bounds.Width - 80) < 0.01 && Math.Abs(qrCode.Drawing.Bounds.Height - 60) < 0.01, "vector qr drawing boundary");
        }

        private static void RunTemplateMigrationTests()
        {
            var legacyElement = new TemplateElement
            {
                ElementType = TemplateElementType.Text,
                BoundField = "包装量",
                ContentPartsJson = CreateLegacyQuantityPartsJson()
            };

            Assert(TemplateDataMigrationService.TryMigrateLegacyQuantityBinding(legacyElement), "legacy quantity template migration");
            var migratedParts = TemplateContentRenderer.ParseParts(legacyElement.ContentPartsJson)
                .OrderBy(part => part.SortOrder)
                .ToList();
            AssertEqual("本张数量", legacyElement.BoundField, "migrated bound field");
            AssertEqual("本张数量", migratedParts[1].Value, "migrated per-label field");
            Assert(!TemplateDataMigrationService.TryMigrateLegacyQuantityBinding(legacyElement), "migration is idempotent");

            var ordinaryPackageElement = new TemplateElement
            {
                ElementType = TemplateElementType.Text,
                BoundField = "包装量",
                ContentPartsJson = TemplateContentRenderer.SerializeParts(new[]
                {
                    new TemplateContentPart
                    {
                        PartType = TemplateContentPartType.FixedText,
                        Value = "包装量：",
                        SortOrder = 0
                    },
                    new TemplateContentPart
                    {
                        PartType = TemplateContentPartType.Field,
                        Value = "包装量",
                        SortOrder = 1
                    }
                })
            };
            Assert(!TemplateDataMigrationService.TryMigrateLegacyQuantityBinding(ordinaryPackageElement), "ordinary package field is unchanged");
            AssertEqual("包装量", TemplateContentRenderer.ParseParts(ordinaryPackageElement.ContentPartsJson)[1].Value, "ordinary package binding");

            RunDatabaseMigrationTest();
        }

        private static string CreateLegacyQuantityPartsJson()
        {
            return TemplateContentRenderer.SerializeParts(new[]
            {
                new TemplateContentPart
                {
                    PartType = TemplateContentPartType.FixedText,
                    Value = "数量：",
                    SortOrder = 0
                },
                new TemplateContentPart
                {
                    PartType = TemplateContentPartType.Field,
                    Value = "包装量",
                    SortOrder = 1
                },
                new TemplateContentPart
                {
                    PartType = TemplateContentPartType.FixedText,
                    Value = " / ",
                    SortOrder = 2
                },
                new TemplateContentPart
                {
                    PartType = TemplateContentPartType.Field,
                    Value = "总数量",
                    SortOrder = 3
                }
            });
        }

        private static void RunDatabaseMigrationTest()
        {
            var originalDatabasePath = Environment.GetEnvironmentVariable("MATERIAL_LABEL_DB_PATH");
            var testDirectory = Path.Combine(Path.GetTempPath(), "MaterialLabelPrinter.Tests");
            Directory.CreateDirectory(testDirectory);
            var testDatabasePath = Path.Combine(testDirectory, "migration-" + Guid.NewGuid().ToString("N") + ".db");
            try
            {
                Environment.SetEnvironmentVariable("MATERIAL_LABEL_DB_PATH", testDatabasePath);
                DatabaseService.Initialize();

                using (var connection = new SQLiteConnection(DatabaseService.ConnectionString))
                {
                    connection.Open();
                    using var transaction = connection.BeginTransaction();
                    using (var templateCommand = new SQLiteCommand(@"
INSERT INTO LabelTemplates
(Name, IsDefault, PaperWidth, PaperHeight, CreatedAt, UpdatedAt)
VALUES (@Name, 0, 420, 300, @CreatedAt, @UpdatedAt);
SELECT last_insert_rowid();", connection, transaction))
                    {
                        templateCommand.Parameters.AddWithValue("@Name", "migration-test");
                        templateCommand.Parameters.AddWithValue("@CreatedAt", "now");
                        templateCommand.Parameters.AddWithValue("@UpdatedAt", "now");
                        var templateId = Convert.ToInt64(templateCommand.ExecuteScalar());
                        InsertTemplateElement(connection, transaction, templateId, CreateLegacyQuantityPartsJson(), "包装量");
                        InsertTemplateElement(
                            connection,
                            transaction,
                            templateId,
                            TemplateContentRenderer.SerializeParts(new[]
                            {
                                new TemplateContentPart
                                {
                                    PartType = TemplateContentPartType.Field,
                                    Value = "包装量",
                                    SortOrder = 0
                                }
                            }),
                            "包装量");
                    }

                    transaction.Commit();
                }

                DatabaseService.Initialize();
                AssertDatabaseMigrationResult(testDatabasePath);
                DatabaseService.Initialize();
                AssertDatabaseMigrationResult(testDatabasePath);
            }
            finally
            {
                Environment.SetEnvironmentVariable("MATERIAL_LABEL_DB_PATH", originalDatabasePath);
                if (File.Exists(testDatabasePath))
                {
                    File.Delete(testDatabasePath);
                }
            }
        }

        private static void InsertTemplateElement(SQLiteConnection connection, SQLiteTransaction transaction, long templateId, string contentPartsJson, string boundField)
        {
            using var elementCommand = new SQLiteCommand(@"
INSERT INTO TemplateElements
(TemplateId, ElementType, X, Y, Width, Height, FixedText, BoundField, FormatText, ContentPartsJson, UseGlobalFontStyle, FontSize, FontFamily, IsBold, IsItalic, Foreground, BarcodeFormat)
VALUES (@TemplateId, 'Text', 0, 0, 200, 40, '', @BoundField, '', @ContentPartsJson, 1, 14, 'Microsoft YaHei UI', 0, 0, '#111827', 'CODE_128');", connection, transaction);
            elementCommand.Parameters.AddWithValue("@TemplateId", templateId);
            elementCommand.Parameters.AddWithValue("@BoundField", boundField);
            elementCommand.Parameters.AddWithValue("@ContentPartsJson", contentPartsJson);
            elementCommand.ExecuteNonQuery();
        }

        private static void AssertDatabaseMigrationResult(string databasePath)
        {
            using var connection = new SQLiteConnection("Data Source=" + databasePath + ";Version=3;");
            connection.Open();
            using var query = new SQLiteCommand(@"
SELECT BoundField, ContentPartsJson
FROM TemplateElements
ORDER BY Id;", connection);
            using var reader = query.ExecuteReader();
            Assert(reader.Read(), "migrated template row exists");
            AssertEqual("本张数量", Convert.ToString(reader["BoundField"]), "database migrated bound field");
            AssertEqual("本张数量", TemplateContentRenderer.ParseParts(Convert.ToString(reader["ContentPartsJson"]) ?? "")[1].Value, "database migrated content part");
            Assert(reader.Read(), "ordinary template row exists");
            AssertEqual("包装量", Convert.ToString(reader["BoundField"]), "database ordinary bound field");
            Assert(!reader.Read(), "database migration row count");
        }

        private static void RunExcelSampleTests()
        {
            var sample = Directory.GetFiles(@"D:\demo", "*_1.XLS").FirstOrDefault();
            if (sample == null)
            {
                Console.WriteLine("Sample Excel not found; parser sample checks skipped.");
                return;
            }

            var profile = new FieldProfileService().GetDefaultProfile();
            var document = new GenericExcelParser().Parse(sample, profile);
            Assert(document.Rows.Count == 3, "detail row count");
            AssertEqual("CG202606034", document.Rows[0]["采购订单编号"], "header order number");
            Assert(!string.IsNullOrWhiteSpace(document.Rows[0]["供货单位"]), "header supplier name");
            Assert(document.ParseMessage.Contains("表头"), "parse message");
            Assert(document.Rows[0]["数量"] == "1000", "first row quantity");
            Assert(document.Rows[0]["规格型号"].Contains("ø"), "special char spec");

            document.Rows[0].包装量 = 300;
            var labels = PackagingService.Split(document.Rows[0]);
            AssertEqual(4, labels.Count, "label count");
            AssertEqual("300,300,300,100", document.Rows[0].拆分数量, "split quantities");
            AssertEqual("300", labels[0].Quantity.ToString("0.##"), "first split label quantity");
            AssertEqual("100", labels[3].Quantity.ToString("0.##"), "last split label quantity");
            var printRow = PrintService.CreatePrintRow(labels[0]);
            AssertEqual("300", printRow["数量"], "print row split quantity");
            AssertEqual("1000", printRow["总数量"], "print row total quantity");
        }

        private static void RunContentPartTests()
        {
            var invalidRow = new DynamicOrderRow();
            invalidRow["数量"] = "1000";
            invalidRow.包装量 = 0;
            AssertEqual(0, PackagingService.Split(invalidRow).Count, "invalid package split");

            var orderedParts = new[]
            {
                new TemplateContentPart { PartType = TemplateContentPartType.FixedText, Value = "A", SortOrder = 20 },
                new TemplateContentPart { PartType = TemplateContentPartType.FixedText, Value = "B", SortOrder = 1 },
                new TemplateContentPart { PartType = TemplateContentPartType.FixedText, Value = "C", SortOrder = 9 }
            };
            var partsJson = TemplateContentRenderer.SerializeParts(orderedParts);
            var reloadedParts = TemplateContentRenderer.ParseParts(partsJson);
            AssertEqual("ABC", string.Concat(reloadedParts.Select(part => part.Value)), "content part collection order");
            AssertEqual(0, reloadedParts[0].SortOrder, "content part first sort order");
            AssertEqual(1, reloadedParts[1].SortOrder, "content part second sort order");
            AssertEqual(2, reloadedParts[2].SortOrder, "content part third sort order");
            var orderedElement = new TemplateElement { ContentPartsJson = partsJson };
            AssertEqual("ABC", TemplateContentRenderer.Render(orderedElement, null), "content part render order");
        }

        private static void RunConfigurationPackageTests()
        {
            var profile = new FieldProfile { Name = "外发测试方案" };
            profile.Fields.Add(new FieldDefinitionConfig
            {
                Key = "编号",
                DisplayName = "编号",
                HeaderAliases = "编号,物料编号",
                DataType = "Text",
                FieldScope = "Detail",
                SortOrder = 0,
                Example = "A-001"
            });
            profile.Fields.Add(new FieldDefinitionConfig
            {
                Key = "数量",
                DisplayName = "数量",
                HeaderAliases = "数量",
                DataType = "Number",
                FieldScope = "Detail",
                IsRequired = true,
                SortOrder = 1,
                Example = "10"
            });

            var template = new LabelTemplate
            {
                Name = "外发测试模板",
                PaperWidth = 420,
                PaperHeight = 300,
                PrintWidthMm = 100,
                PrintHeightMm = 70
            };
            template.Elements.Add(new TemplateElement
            {
                ElementType = TemplateElementType.Text,
                X = 12,
                Y = 18,
                Width = 220,
                Height = 42,
                ContentPartsJson = TemplateContentRenderer.SerializeParts(new[]
                {
                    new TemplateContentPart { PartType = TemplateContentPartType.FixedText, Value = "编号：" },
                    new TemplateContentPart { PartType = TemplateContentPartType.Field, Value = "编号" }
                }),
                HorizontalTextAlignment = TemplateHorizontalTextAlignment.Center,
                VerticalTextAlignment = TemplateVerticalTextAlignment.Bottom,
                FontFamily = "Microsoft YaHei UI",
                FontSize = 16,
                Foreground = "#2563EB"
            });

            var directory = Path.Combine(Path.GetTempPath(), "MaterialLabelPrinter.Tests");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "configuration-" + Guid.NewGuid().ToString("N") + ".mlpconfig");
            try
            {
                PrintConfigurationPackageService.Save(path, profile, template);
                var package = PrintConfigurationPackageService.Load(path);
                var loadedProfile = PrintConfigurationPackageService.CreateProfile(package);
                var loadedTemplate = PrintConfigurationPackageService.CreateTemplate(package);

                AssertEqual(1, package.FormatVersion, "configuration format version");
                AssertEqual("外发测试方案", loadedProfile.Name, "configuration profile name");
                AssertEqual(2, loadedProfile.Fields.Count, "configuration field count");
                AssertEqual("编号", loadedProfile.Fields[0].Key, "configuration field key");
                AssertEqual("外发测试模板", loadedTemplate.Name, "configuration template name");
                AssertEqual(1, loadedTemplate.Elements.Count, "configuration element count");
                AssertEqual(TemplateHorizontalTextAlignment.Center, loadedTemplate.Elements[0].HorizontalTextAlignment, "configuration horizontal alignment");
                AssertEqual(TemplateVerticalTextAlignment.Bottom, loadedTemplate.Elements[0].VerticalTextAlignment, "configuration vertical alignment");
                AssertEqual(0L, loadedProfile.Id, "configuration profile id is not persisted");
                AssertEqual(0L, loadedTemplate.Id, "configuration template id is not persisted");
                Assert(!loadedProfile.IsDefault && !loadedTemplate.IsDefault, "configuration default state is not persisted");

                var duplicate = new FieldProfile { Name = "重复字段" };
                duplicate.Fields.Add(new FieldDefinitionConfig { Key = "重复", DisplayName = "重复", SortOrder = 0 });
                duplicate.Fields.Add(new FieldDefinitionConfig { Key = "重复", DisplayName = "重复2", SortOrder = 1 });
                AssertThrows<InvalidDataException>(() => PrintConfigurationPackageService.Save(path, duplicate, template), "duplicate configuration field key");

                File.WriteAllText(path, "{\"FormatVersion\":2}", Encoding.UTF8);
                AssertThrows<InvalidDataException>(() => PrintConfigurationPackageService.Load(path), "unsupported configuration version");
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        private static void RunUpdateServiceTests()
        {
            var uri = UpdateService.BuildCheckUri(
                "http://localhost:5189/",
                "物料标签&client",
                "Windows",
                "X64",
                "1.0.0",
                "stable");
            AssertEqual(
                "http://localhost:5189/api/v1/updates/check?appId=%E7%89%A9%E6%96%99%E6%A0%87%E7%AD%BE%26client&platform=Windows&architecture=X64&currentVersion=1.0.0&channel=stable",
                uri.AbsoluteUri,
                "update check uri encoding");
            AssertEqual(
                "http://localhost:5189/api/v1/releases/abc/download",
                UpdateService.BuildDownloadUri("http://localhost:5189", "/api/v1/releases/abc/download").AbsoluteUri,
                "relative update download uri");
            Assert(UpdateService.IsSetupPackage("windows-setup-exe"), "setup package is supported");
            Assert(!UpdateService.IsSetupPackage("windows-directory-zip"), "directory zip is rejected");
        }

        private static void Assert(bool condition, string name)
        {
            if (!condition)
            {
                throw new InvalidOperationException(name);
            }
        }

        private static void AssertEqual<T>(T expected, T actual, string name)
        {
            if (!Equals(expected, actual))
            {
                throw new InvalidOperationException($"{name}: expected '{expected}', actual '{actual}'");
            }
        }

        private static void AssertThrows<T>(Action action, string name) where T : Exception
        {
            try
            {
                action();
            }
            catch (T)
            {
                return;
            }

            throw new InvalidOperationException(name);
        }
    }
}
