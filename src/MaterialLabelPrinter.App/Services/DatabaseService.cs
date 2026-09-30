using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data.SQLite;
using System.IO;
using System.Linq;
using MaterialLabelPrinter.App.Models;

namespace MaterialLabelPrinter.App.Services
{
    public static class DatabaseService
    {
        public static string DatabasePath
        {
            get
            {
                var overridePath = Environment.GetEnvironmentVariable("MATERIAL_LABEL_DB_PATH");
                if (!string.IsNullOrWhiteSpace(overridePath)) return overridePath;
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "MaterialLabelPrinter.db");
            }
        }

        public static string ConnectionString => $"Data Source={DatabasePath};Version=3;";

        public static void Initialize()
        {
            var directory = Path.GetDirectoryName(DatabasePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            if (!File.Exists(DatabasePath))
            {
                SQLiteConnection.CreateFile(DatabasePath);
            }
            using var connection = new SQLiteConnection(ConnectionString);
            connection.Open();
            Execute(connection, @"
CREATE TABLE IF NOT EXISTS LabelTemplates (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL,
    IsDefault INTEGER NOT NULL DEFAULT 0,
    PaperWidth REAL NOT NULL,
    PaperHeight REAL NOT NULL,
    PrintWidthMm REAL NOT NULL DEFAULT 100,
    PrintHeightMm REAL NOT NULL DEFAULT 70,
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL
);");
            Execute(connection, @"
CREATE TABLE IF NOT EXISTS TemplateElements (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    TemplateId INTEGER NOT NULL,
    ElementType TEXT NOT NULL,
    X REAL NOT NULL,
    Y REAL NOT NULL,
    Width REAL NOT NULL,
    Height REAL NOT NULL,
    FixedText TEXT,
    BoundField TEXT,
    FormatText TEXT,
    ContentPartsJson TEXT,
    UseGlobalFontStyle INTEGER NOT NULL DEFAULT 1,
    FontSize REAL NOT NULL,
    FontFamily TEXT,
    IsBold INTEGER NOT NULL DEFAULT 0,
    IsItalic INTEGER NOT NULL DEFAULT 0,
    Foreground TEXT,
    BarcodeFormat TEXT,
    HorizontalTextAlignment TEXT NOT NULL DEFAULT 'Left',
    VerticalTextAlignment TEXT NOT NULL DEFAULT 'Top',
    FOREIGN KEY (TemplateId) REFERENCES LabelTemplates(Id)
);");
            Execute(connection, @"
CREATE TABLE IF NOT EXISTS FieldProfiles (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL,
    IsDefault INTEGER NOT NULL DEFAULT 0,
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL
);");
            Execute(connection, @"
CREATE TABLE IF NOT EXISTS FieldDefinitions (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    ProfileId INTEGER NOT NULL,
    FieldKey TEXT NOT NULL,
    DisplayName TEXT NOT NULL,
    HeaderAliases TEXT,
    DataType TEXT NOT NULL,
    FieldScope TEXT NOT NULL DEFAULT 'Detail',
    IsRequired INTEGER NOT NULL DEFAULT 0,
    IsKeyField INTEGER NOT NULL DEFAULT 0,
    SortOrder INTEGER NOT NULL,
    Example TEXT,
    FOREIGN KEY (ProfileId) REFERENCES FieldProfiles(Id)
);");
            Execute(connection, @"
CREATE TABLE IF NOT EXISTS AppSettings (
    Key TEXT PRIMARY KEY,
    Value TEXT NOT NULL
);");
            Execute(connection, @"
CREATE TABLE IF NOT EXISTS ImportBatches (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    SourceFile TEXT NOT NULL,
    OrderNumber TEXT,
    SupplierName TEXT,
    ImportedAt TEXT NOT NULL
);");
            Execute(connection, @"
CREATE TABLE IF NOT EXISTS OrderRows (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    ImportBatchId INTEGER NOT NULL,
    RowIndex INTEGER NOT NULL,
    RawJson TEXT NOT NULL,
    PackageQuantity INTEGER,
    LabelCount INTEGER,
    SplitQuantities TEXT,
    FOREIGN KEY (ImportBatchId) REFERENCES ImportBatches(Id)
);");

            // 新数据库必须一次性具备当前版本使用的全部基础表和默认数据。
            SeedDefaultData(connection);
            EnsureColumn(connection, "LabelTemplates", "IsDefault", "INTEGER NOT NULL DEFAULT 0");
            EnsureColumn(connection, "LabelTemplates", "PrintWidthMm", "REAL NOT NULL DEFAULT 100");
            EnsureColumn(connection, "LabelTemplates", "PrintHeightMm", "REAL NOT NULL DEFAULT 70");
            EnsureColumn(connection, "TemplateElements", "FontFamily", "TEXT");
            EnsureColumn(connection, "TemplateElements", "IsBold", "INTEGER NOT NULL DEFAULT 0");
            EnsureColumn(connection, "TemplateElements", "IsItalic", "INTEGER NOT NULL DEFAULT 0");
            EnsureColumn(connection, "TemplateElements", "Foreground", "TEXT");
            EnsureColumn(connection, "TemplateElements", "ContentPartsJson", "TEXT");
            EnsureColumn(connection, "TemplateElements", "UseGlobalFontStyle", "INTEGER NOT NULL DEFAULT 1");
            EnsureColumn(connection, "TemplateElements", "HorizontalTextAlignment", "TEXT NOT NULL DEFAULT 'Left'");
            EnsureColumn(connection, "TemplateElements", "VerticalTextAlignment", "TEXT NOT NULL DEFAULT 'Top'");
            EnsureColumn(connection, "FieldDefinitions", "FieldScope", "TEXT NOT NULL DEFAULT 'Detail'");

            using (var transaction = connection.BeginTransaction())
            {
                TemplateDataMigrationService.MigrateLegacyQuantityBindings(connection, transaction);
                transaction.Commit();
            }
        }

        private static void Execute(SQLiteConnection connection, string sql)
        {
            using var command = new SQLiteCommand(sql, connection);
            command.ExecuteNonQuery();
        }

        private static void SeedDefaultData(SQLiteConnection connection)
        {
            using var profileCount = new SQLiteCommand("SELECT COUNT(*) FROM FieldProfiles;", connection);
            if (Convert.ToInt32(profileCount.ExecuteScalar()) == 0)
            {
                var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                using var insert = new SQLiteCommand(@"INSERT INTO FieldProfiles (Name, IsDefault, CreatedAt, UpdatedAt) VALUES ('默认采购订单字段', 1, @Now, @Now);", connection);
                insert.Parameters.AddWithValue("@Now", now);
                insert.ExecuteNonQuery();
            }

            using var templateCount = new SQLiteCommand("SELECT COUNT(*) FROM LabelTemplates;", connection);
            if (Convert.ToInt32(templateCount.ExecuteScalar()) == 0)
            {
                var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                using var insert = new SQLiteCommand(@"INSERT INTO LabelTemplates (Name, IsDefault, PaperWidth, PaperHeight, PrintWidthMm, PrintHeightMm, CreatedAt, UpdatedAt) VALUES ('默认来料标签', 1, 264.5669291338583, 264.5669291338583, 70, 70, @Now, @Now);", connection);
                insert.Parameters.AddWithValue("@Now", now);
                insert.ExecuteNonQuery();
            }

            using var templateIdCommand = new SQLiteCommand("SELECT Id FROM LabelTemplates WHERE IsDefault = 1 ORDER BY Id LIMIT 1;", connection);
            var templateId = Convert.ToInt64(templateIdCommand.ExecuteScalar());
            using var elementCount = new SQLiteCommand("SELECT COUNT(*) FROM TemplateElements WHERE TemplateId = @TemplateId;", connection);
            elementCount.Parameters.AddWithValue("@TemplateId", templateId);
            if (Convert.ToInt32(elementCount.ExecuteScalar()) == 0)
            {
                SeedDefaultTemplateElements(connection, templateId);
            }
        }

        private static void SeedDefaultTemplateElements(SQLiteConnection connection, long templateId)
        {
            InsertDefaultElement(connection, templateId, "Text", 6.566929133858309, 60.67, 188.03522504892368, 21.78, "存货名称", "存货名称：{字段}", "", 0, 18, "Microsoft YaHei UI", false, false, "#111827", "CODE_128", "Left", "Top", "[{\"PartType\":0,\"Value\":\"存货名称：\",\"SortOrder\":0,\"FontFamily\":\"Microsoft YaHei UI\",\"FontSize\":14,\"IsBold\":true,\"IsItalic\":false,\"Foreground\":\"#111827\",\"TypeName\":\"FixedText\"},{\"PartType\":1,\"Value\":\"存货名称\",\"SortOrder\":1,\"FontFamily\":\"Microsoft YaHei UI\",\"FontSize\":14,\"IsBold\":false,\"IsItalic\":false,\"Foreground\":\"#111827\",\"TypeName\":\"Field\"}]");
            InsertDefaultElement(connection, templateId, "Text", 7.57, 129.0473099415204, 251.8105511811023, 39.56, "规格型号", "规格型号：{字段}", "", 0, 16, "Microsoft YaHei UI", false, false, "#111827", "CODE_128", "Left", "Top", "[{\"PartType\":0,\"Value\":\"规格型号：\",\"SortOrder\":0},{\"PartType\":1,\"Value\":\"规格型号\",\"SortOrder\":1}]");
            InsertDefaultElement(connection, templateId, "QrCode", 193.602154182782, 36.52371021775538, 63.5129549745096, 63.91978343015748, "存货编码", "{字段}|{字段}{字段}|{字段}", "", 1, 14, "Microsoft YaHei UI", false, false, "#111827", "CODE_128", "Left", "Top", "[{\"PartType\":1,\"Value\":\"存货编码\",\"SortOrder\":0},{\"PartType\":0,\"Value\":\"|\",\"SortOrder\":1},{\"PartType\":1,\"Value\":\"日期\",\"SortOrder\":2},{\"PartType\":1,\"Value\":\"流水号\",\"SortOrder\":3},{\"PartType\":0,\"Value\":\"|\",\"SortOrder\":4},{\"PartType\":1,\"Value\":\"采购订单编号\",\"SortOrder\":5}]");
            InsertDefaultElement(connection, templateId, "Text", 7.57, 0, 236.15, 35.71339382940111, "图号", "{字段}", "", 1, 26, "Microsoft YaHei UI", true, false, "#111827", "CODE_128", "Left", "Top", "[{\"PartType\":1,\"Value\":\"图号\",\"SortOrder\":0}]");
            InsertDefaultElement(connection, templateId, "Text", 7.57, 37.52371021775538, 176.42, 21.78, "存货编码", "存货编码：{字段}", "", 0, 14, "Microsoft YaHei UI", false, false, "#111827", "CODE_128", "Left", "Top", "[{\"PartType\":0,\"Value\":\"存货编码：\",\"SortOrder\":0},{\"PartType\":1,\"Value\":\"存货编码\",\"SortOrder\":1}]");
            InsertDefaultElement(connection, templateId, "Text", 17.635318389849573, 171.75730994152042, 229.29629235415916, 24.32, "供货单位", "{字段}", "", 1, 16, "Microsoft YaHei UI", true, false, "#111827", "CODE_128", "Center", "Top", "[{\"PartType\":1,\"Value\":\"供货单位\",\"SortOrder\":0}]");
            InsertDefaultElement(connection, templateId, "Text", 7.57, 82.66349364791286, 145.57168784029056, 21.78, "本张数量", "数量：{字段}/{字段}", "", 0, 14, "Microsoft YaHei UI", false, false, "#111827", "CODE_128", "Left", "Top", "[{\"PartType\":0,\"Value\":\"数量：\",\"SortOrder\":0},{\"PartType\":1,\"Value\":\"本张数量\",\"SortOrder\":1},{\"PartType\":0,\"Value\":\"/\",\"SortOrder\":2},{\"PartType\":1,\"Value\":\"总数量\",\"SortOrder\":3}]");
            InsertDefaultElement(connection, templateId, "Text", 190.99, 97.45, 66.96736842105261, 12.89, "存货编码", "{字段}", "", 1, 8, "Microsoft YaHei UI", true, false, "#111827", "CODE_128", "Center", "Center", "[{\"PartType\":1,\"Value\":\"存货编码\",\"SortOrder\":0}]");
            InsertDefaultElement(connection, templateId, "Text", 141.5989655172413, 83.48346456692916, 47.942068965517336, 26.3, "流转张数", "{字段}", "", 1, 14, "Microsoft YaHei UI", true, false, "#111827", "CODE_128", "Center", "Top", "[{\"PartType\":1,\"Value\":\"流转张数\",\"SortOrder\":0}]");
            InsertDefaultElement(connection, templateId, "Text", 7.57, 105.78346456692915, 160, 21.5, "日期", "批次：{字段}{字段}", "", 0, 14, "Microsoft YaHei UI", false, false, "#111827", "CODE_128", "Left", "Top", "[{\"PartType\":0,\"Value\":\"批次：\",\"SortOrder\":0},{\"PartType\":1,\"Value\":\"日期\",\"SortOrder\":1},{\"PartType\":1,\"Value\":\"流水号\",\"SortOrder\":2}]");
        }

        private static void InsertDefaultElement(SQLiteConnection connection, long templateId, string type, double x, double y, double width, double height, string field, string format, string fixedText, int useGlobal, double fontSize, string fontFamily, bool bold, bool italic, string foreground, string barcodeFormat, string horizontal, string vertical, string contentParts)
        {
            using var insert = new SQLiteCommand(@"INSERT INTO TemplateElements
(TemplateId, ElementType, X, Y, Width, Height, FixedText, BoundField, FormatText, ContentPartsJson, UseGlobalFontStyle, FontSize, FontFamily, IsBold, IsItalic, Foreground, BarcodeFormat, HorizontalTextAlignment, VerticalTextAlignment)
VALUES (@TemplateId, @ElementType, @X, @Y, @Width, @Height, @FixedText, @BoundField, @FormatText, @ContentPartsJson, @UseGlobalFontStyle, @FontSize, @FontFamily, @IsBold, @IsItalic, @Foreground, @BarcodeFormat, @HorizontalTextAlignment, @VerticalTextAlignment);", connection);
            insert.Parameters.AddWithValue("@TemplateId", templateId);
            insert.Parameters.AddWithValue("@ElementType", type);
            insert.Parameters.AddWithValue("@X", x);
            insert.Parameters.AddWithValue("@Y", y);
            insert.Parameters.AddWithValue("@Width", width);
            insert.Parameters.AddWithValue("@Height", height);
            insert.Parameters.AddWithValue("@FixedText", fixedText);
            insert.Parameters.AddWithValue("@BoundField", field);
            insert.Parameters.AddWithValue("@FormatText", format);
            insert.Parameters.AddWithValue("@ContentPartsJson", contentParts);
            insert.Parameters.AddWithValue("@UseGlobalFontStyle", useGlobal);
            insert.Parameters.AddWithValue("@FontSize", fontSize);
            insert.Parameters.AddWithValue("@FontFamily", fontFamily);
            insert.Parameters.AddWithValue("@IsBold", bold ? 1 : 0);
            insert.Parameters.AddWithValue("@IsItalic", italic ? 1 : 0);
            insert.Parameters.AddWithValue("@Foreground", foreground);
            insert.Parameters.AddWithValue("@BarcodeFormat", barcodeFormat);
            insert.Parameters.AddWithValue("@HorizontalTextAlignment", horizontal);
            insert.Parameters.AddWithValue("@VerticalTextAlignment", vertical);
            insert.ExecuteNonQuery();
        }

        private static void EnsureColumn(SQLiteConnection connection, string tableName, string columnName, string definition)
        {
            using var query = new SQLiteCommand($"PRAGMA table_info({tableName});", connection);
            using var reader = query.ExecuteReader();
            while (reader.Read())
            {
                if (string.Equals(Convert.ToString(reader["name"]), columnName, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            Execute(connection, $"ALTER TABLE {tableName} ADD COLUMN {columnName} {definition};");
        }

        public static long SaveTemplate(string name, double paperWidth, double paperHeight, IEnumerable<TemplateElement> elements)
        {
            return SaveTemplate(new LabelTemplate
            {
                Name = name,
                PaperWidth = paperWidth,
                PaperHeight = paperHeight,
                PrintWidthMm = 100,
                PrintHeightMm = 70
            }, elements);
        }

        public static long SaveTemplate(LabelTemplate template, IEnumerable<TemplateElement> elements)
        {
            Initialize();
            using var connection = new SQLiteConnection(ConnectionString);
            connection.Open();
            using var transaction = connection.BeginTransaction();

            var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            if (template.IsDefault)
            {
                using var resetDefault = new SQLiteCommand("UPDATE LabelTemplates SET IsDefault = 0;", connection, transaction);
                resetDefault.ExecuteNonQuery();
            }

            var isUpdate = template.Id > 0;
            using var templateCommand = new SQLiteCommand(isUpdate
                ? @"UPDATE LabelTemplates SET Name = @Name, IsDefault = @IsDefault, PaperWidth = @PaperWidth, PaperHeight = @PaperHeight, PrintWidthMm = @PrintWidthMm, PrintHeightMm = @PrintHeightMm, UpdatedAt = @UpdatedAt WHERE Id = @Id;"
                : @"INSERT INTO LabelTemplates (Name, IsDefault, PaperWidth, PaperHeight, PrintWidthMm, PrintHeightMm, CreatedAt, UpdatedAt)
VALUES (@Name, @IsDefault, @PaperWidth, @PaperHeight, @PrintWidthMm, @PrintHeightMm, @CreatedAt, @UpdatedAt);
SELECT last_insert_rowid();", connection, transaction);
            templateCommand.Parameters.AddWithValue("@Id", template.Id);
            templateCommand.Parameters.AddWithValue("@Name", template.Name);
            templateCommand.Parameters.AddWithValue("@IsDefault", template.IsDefault ? 1 : 0);
            templateCommand.Parameters.AddWithValue("@PaperWidth", template.PaperWidth);
            templateCommand.Parameters.AddWithValue("@PaperHeight", template.PaperHeight);
            templateCommand.Parameters.AddWithValue("@PrintWidthMm", template.PrintWidthMm <= 0 ? 100 : template.PrintWidthMm);
            templateCommand.Parameters.AddWithValue("@PrintHeightMm", template.PrintHeightMm <= 0 ? 70 : template.PrintHeightMm);
            templateCommand.Parameters.AddWithValue("@CreatedAt", now);
            templateCommand.Parameters.AddWithValue("@UpdatedAt", now);
            long templateId;
            if (isUpdate)
            {
                var affectedRows = templateCommand.ExecuteNonQuery();
                if (affectedRows == 0)
                {
                    throw new InvalidOperationException($"Template {template.Id} was not found.");
                }
                templateId = template.Id;
            }
            else
            {
                templateId = (long)templateCommand.ExecuteScalar();
            }

            using (var deleteCommand = new SQLiteCommand("DELETE FROM TemplateElements WHERE TemplateId = @TemplateId;", connection, transaction))
            {
                deleteCommand.Parameters.AddWithValue("@TemplateId", templateId);
                deleteCommand.ExecuteNonQuery();
            }

            foreach (var element in elements)
            {
                using var elementCommand = new SQLiteCommand(@"
INSERT INTO TemplateElements
(TemplateId, ElementType, X, Y, Width, Height, FixedText, BoundField, FormatText, ContentPartsJson, UseGlobalFontStyle, FontSize, FontFamily, IsBold, IsItalic, Foreground, BarcodeFormat, HorizontalTextAlignment, VerticalTextAlignment)
VALUES
(@TemplateId, @ElementType, @X, @Y, @Width, @Height, @FixedText, @BoundField, @FormatText, @ContentPartsJson, @UseGlobalFontStyle, @FontSize, @FontFamily, @IsBold, @IsItalic, @Foreground, @BarcodeFormat, @HorizontalTextAlignment, @VerticalTextAlignment);", connection, transaction);
                elementCommand.Parameters.AddWithValue("@TemplateId", templateId);
                elementCommand.Parameters.AddWithValue("@ElementType", element.ElementType.ToString());
                elementCommand.Parameters.AddWithValue("@X", element.X);
                elementCommand.Parameters.AddWithValue("@Y", element.Y);
                elementCommand.Parameters.AddWithValue("@Width", element.Width);
                elementCommand.Parameters.AddWithValue("@Height", element.Height);
                elementCommand.Parameters.AddWithValue("@FixedText", element.FixedText);
                elementCommand.Parameters.AddWithValue("@BoundField", element.BoundField);
                elementCommand.Parameters.AddWithValue("@FormatText", element.FormatText);
                elementCommand.Parameters.AddWithValue("@ContentPartsJson", element.ContentPartsJson);
                elementCommand.Parameters.AddWithValue("@UseGlobalFontStyle", element.UseGlobalFontStyle ? 1 : 0);
                elementCommand.Parameters.AddWithValue("@FontSize", element.FontSize);
                elementCommand.Parameters.AddWithValue("@FontFamily", element.FontFamily);
                elementCommand.Parameters.AddWithValue("@IsBold", element.IsBold ? 1 : 0);
                elementCommand.Parameters.AddWithValue("@IsItalic", element.IsItalic ? 1 : 0);
                elementCommand.Parameters.AddWithValue("@Foreground", element.Foreground);
                elementCommand.Parameters.AddWithValue("@BarcodeFormat", element.BarcodeFormat);
                elementCommand.Parameters.AddWithValue("@HorizontalTextAlignment", element.HorizontalTextAlignment.ToString());
                elementCommand.Parameters.AddWithValue("@VerticalTextAlignment", element.VerticalTextAlignment.ToString());
                elementCommand.ExecuteNonQuery();
            }

            transaction.Commit();
            return templateId;
        }

        public static SQLiteConnection OpenConnection()
        {
            Initialize();
            var connection = new SQLiteConnection(ConnectionString);
            connection.Open();
            return connection;
        }
    }
}
