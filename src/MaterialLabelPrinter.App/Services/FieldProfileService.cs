using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data.SQLite;
using MaterialLabelPrinter.App.Models;

namespace MaterialLabelPrinter.App.Services
{
    public sealed class FieldProfileService
    {
        public ObservableCollection<FieldProfile> LoadProfiles()
        {
            EnsureSeedProfile();
            var profiles = new ObservableCollection<FieldProfile>();
            using var connection = DatabaseService.OpenConnection();
            using var command = new SQLiteCommand("SELECT Id, Name, IsDefault FROM FieldProfiles ORDER BY IsDefault DESC, Name;", connection);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var profile = new FieldProfile
                {
                    Id = Convert.ToInt64(reader["Id"]),
                    Name = Convert.ToString(reader["Name"]) ?? "",
                    IsDefault = Convert.ToInt32(reader["IsDefault"]) == 1
                };
                LoadFields(connection, profile);
                profiles.Add(profile);
            }

            return profiles;
        }

        public FieldProfile GetDefaultProfile()
        {
            var profiles = LoadProfiles();
            foreach (var profile in profiles)
            {
                if (profile.IsDefault) return profile;
            }

            return profiles.Count > 0 ? profiles[0] : CreateDefaultProfile();
        }

        public long SaveProfile(FieldProfile profile)
        {
            using var connection = DatabaseService.OpenConnection();
            using var transaction = connection.BeginTransaction();
            var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            if (profile.IsDefault)
            {
                using var resetDefault = new SQLiteCommand("UPDATE FieldProfiles SET IsDefault = 0;", connection, transaction);
                resetDefault.ExecuteNonQuery();
            }

            var isUpdate = profile.Id > 0;
            using var profileCommand = new SQLiteCommand(isUpdate
                ? "UPDATE FieldProfiles SET Name = @Name, IsDefault = @IsDefault, UpdatedAt = @UpdatedAt WHERE Id = @Id;"
                : @"INSERT INTO FieldProfiles (Name, IsDefault, CreatedAt, UpdatedAt)
VALUES (@Name, @IsDefault, @CreatedAt, @UpdatedAt);
SELECT last_insert_rowid();", connection, transaction);
            profileCommand.Parameters.AddWithValue("@Id", profile.Id);
            profileCommand.Parameters.AddWithValue("@Name", profile.Name);
            profileCommand.Parameters.AddWithValue("@IsDefault", profile.IsDefault ? 1 : 0);
            profileCommand.Parameters.AddWithValue("@CreatedAt", now);
            profileCommand.Parameters.AddWithValue("@UpdatedAt", now);
            var profileId = isUpdate ? profile.Id : (long)profileCommand.ExecuteScalar();

            using (var deleteFields = new SQLiteCommand("DELETE FROM FieldDefinitions WHERE ProfileId = @ProfileId;", connection, transaction))
            {
                deleteFields.Parameters.AddWithValue("@ProfileId", profileId);
                deleteFields.ExecuteNonQuery();
            }

            var order = 0;
            foreach (var field in profile.Fields)
            {
                using var fieldCommand = new SQLiteCommand(@"
INSERT INTO FieldDefinitions
(ProfileId, FieldKey, DisplayName, HeaderAliases, DataType, FieldScope, IsRequired, IsKeyField, SortOrder, Example)
VALUES
(@ProfileId, @FieldKey, @DisplayName, @HeaderAliases, @DataType, @FieldScope, @IsRequired, @IsKeyField, @SortOrder, @Example);", connection, transaction);
                fieldCommand.Parameters.AddWithValue("@ProfileId", profileId);
                fieldCommand.Parameters.AddWithValue("@FieldKey", field.Key);
                fieldCommand.Parameters.AddWithValue("@DisplayName", field.DisplayName);
                fieldCommand.Parameters.AddWithValue("@HeaderAliases", field.HeaderAliases);
                field.DataType = NormalizeDataType(field.DataType);
                field.FieldScope = NormalizeFieldScope(field.FieldScope);
                fieldCommand.Parameters.AddWithValue("@DataType", field.DataType);
                fieldCommand.Parameters.AddWithValue("@FieldScope", field.FieldScope);
                fieldCommand.Parameters.AddWithValue("@IsRequired", field.IsRequired ? 1 : 0);
                fieldCommand.Parameters.AddWithValue("@IsKeyField", field.IsKeyField ? 1 : 0);
                fieldCommand.Parameters.AddWithValue("@SortOrder", order++);
                fieldCommand.Parameters.AddWithValue("@Example", field.Example);
                fieldCommand.ExecuteNonQuery();
            }

            transaction.Commit();
            profile.Id = profileId;
            return profileId;
        }

        public void DeleteProfile(FieldProfile profile)
        {
            if (profile.Id <= 0) return;
            using var connection = DatabaseService.OpenConnection();
            using var transaction = connection.BeginTransaction();
            using (var deleteFields = new SQLiteCommand("DELETE FROM FieldDefinitions WHERE ProfileId = @ProfileId;", connection, transaction))
            {
                deleteFields.Parameters.AddWithValue("@ProfileId", profile.Id);
                deleteFields.ExecuteNonQuery();
            }
            using (var deleteProfile = new SQLiteCommand("DELETE FROM FieldProfiles WHERE Id = @Id;", connection, transaction))
            {
                deleteProfile.Parameters.AddWithValue("@Id", profile.Id);
                deleteProfile.ExecuteNonQuery();
            }
            transaction.Commit();
        }

        private static void LoadFields(SQLiteConnection connection, FieldProfile profile)
        {
            using var command = new SQLiteCommand(@"
SELECT Id, ProfileId, FieldKey, DisplayName, HeaderAliases, DataType, FieldScope, IsRequired, IsKeyField, SortOrder, Example
FROM FieldDefinitions
WHERE ProfileId = @ProfileId
ORDER BY SortOrder;", connection);
            command.Parameters.AddWithValue("@ProfileId", profile.Id);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                profile.Fields.Add(new FieldDefinitionConfig
                {
                    Id = Convert.ToInt64(reader["Id"]),
                    ProfileId = Convert.ToInt64(reader["ProfileId"]),
                    Key = Convert.ToString(reader["FieldKey"]) ?? "",
                    DisplayName = Convert.ToString(reader["DisplayName"]) ?? "",
                    HeaderAliases = Convert.ToString(reader["HeaderAliases"]) ?? "",
                    DataType = NormalizeDataType(Convert.ToString(reader["DataType"])),
                    FieldScope = NormalizeFieldScope(Convert.ToString(reader["FieldScope"])),
                    IsRequired = Convert.ToInt32(reader["IsRequired"]) == 1,
                    IsKeyField = Convert.ToInt32(reader["IsKeyField"]) == 1,
                    SortOrder = Convert.ToInt32(reader["SortOrder"]),
                    Example = Convert.ToString(reader["Example"]) ?? ""
                });
            }
        }

        private static string NormalizeDataType(string? value)
        {
            return string.Equals(value, "Number", StringComparison.OrdinalIgnoreCase)
                ? "Number"
                : string.Equals(value, "Date", StringComparison.OrdinalIgnoreCase)
                    ? "Date"
                    : "Text";
        }

        private static string NormalizeFieldScope(string? value)
        {
            return string.Equals(value, "Header", StringComparison.OrdinalIgnoreCase) ? "Header" : "Detail";
        }

        private void EnsureSeedProfile()
        {
            using var connection = DatabaseService.OpenConnection();
            using var countCommand = new SQLiteCommand("SELECT COUNT(*) FROM FieldProfiles;", connection);
            var count = Convert.ToInt32(countCommand.ExecuteScalar());
            if (count > 0)
            {
                EnsureDefaultProfileState(connection);
                return;
            }

            SaveProfile(CreateDefaultProfile());
        }

        private void EnsureDefaultProfileState(SQLiteConnection connection)
        {
            using (var defaultCount = new SQLiteCommand("SELECT COUNT(*) FROM FieldProfiles WHERE IsDefault = 1;", connection))
            {
                if (Convert.ToInt32(defaultCount.ExecuteScalar()) == 0)
                {
                    using var setFirst = new SQLiteCommand("UPDATE FieldProfiles SET IsDefault = 1 WHERE Id = (SELECT Id FROM FieldProfiles ORDER BY Id LIMIT 1);", connection);
                    setFirst.ExecuteNonQuery();
                }
            }

            using var profileCommand = new SQLiteCommand("SELECT Id FROM FieldProfiles WHERE IsDefault = 1 ORDER BY Id LIMIT 1;", connection);
            var profileIdObj = profileCommand.ExecuteScalar();
            if (profileIdObj == null) return;
            var profileId = Convert.ToInt64(profileIdObj);
            foreach (var field in DefaultFields())
            {
                using var exists = new SQLiteCommand("SELECT COUNT(*) FROM FieldDefinitions WHERE ProfileId = @ProfileId AND FieldKey = @FieldKey;", connection);
                exists.Parameters.AddWithValue("@ProfileId", profileId);
                exists.Parameters.AddWithValue("@FieldKey", field.Key);
                if (Convert.ToInt32(exists.ExecuteScalar()) > 0) continue;

                using var maxOrder = new SQLiteCommand("SELECT COALESCE(MAX(SortOrder), -1) + 1 FROM FieldDefinitions WHERE ProfileId = @ProfileId;", connection);
                maxOrder.Parameters.AddWithValue("@ProfileId", profileId);
                var order = Convert.ToInt32(maxOrder.ExecuteScalar());
                using var insert = new SQLiteCommand(@"
INSERT INTO FieldDefinitions
(ProfileId, FieldKey, DisplayName, HeaderAliases, DataType, FieldScope, IsRequired, IsKeyField, SortOrder, Example)
VALUES
(@ProfileId, @FieldKey, @DisplayName, @HeaderAliases, @DataType, @FieldScope, @IsRequired, @IsKeyField, @SortOrder, @Example);", connection);
                insert.Parameters.AddWithValue("@ProfileId", profileId);
                insert.Parameters.AddWithValue("@FieldKey", field.Key);
                insert.Parameters.AddWithValue("@DisplayName", field.DisplayName);
                insert.Parameters.AddWithValue("@HeaderAliases", field.HeaderAliases);
                insert.Parameters.AddWithValue("@DataType", field.DataType);
                insert.Parameters.AddWithValue("@FieldScope", field.FieldScope);
                insert.Parameters.AddWithValue("@IsRequired", field.IsRequired ? 1 : 0);
                insert.Parameters.AddWithValue("@IsKeyField", field.IsKeyField ? 1 : 0);
                insert.Parameters.AddWithValue("@SortOrder", order);
                insert.Parameters.AddWithValue("@Example", field.Example);
                insert.ExecuteNonQuery();
            }
        }

        private static FieldProfile CreateDefaultProfile()
        {
            var profile = new FieldProfile
            {
                Name = "默认采购订单字段",
                IsDefault = true
            };
            foreach (var field in DefaultFields())
            {
                profile.Fields.Add(field);
            }
            return profile;
        }

        private static IEnumerable<FieldDefinitionConfig> DefaultFields()
        {
            yield return Field("采购订单编号", "采购订单编号", "采购订单编号,订单编号", "Text", false, false, "CG202606034", "Header");
            yield return Field("供货单位", "供货单位", "供货单位,供应商", "Text", false, false, "福建恒力汽车空调配件有限公司", "Header");
            yield return Field("存货编码", "存货编码", "存货编码,物料编码,物料编号", "Text", true, true, "30501000632");
            yield return Field("存货名称", "存货名称", "存货名称,物料名称,品名", "Text", true, false, "进液管");
            yield return Field("规格型号", "规格型号", "规格型号,规格,型号", "Text", false, false, "WIC202-504/ø16.5*50.75*41.5");
            yield return Field("图号", "图号", "图号,产品图号", "Text", false, false, "HL-WIC202-504");
            yield return Field("主产品图号", "主产品图号", "主产品图号,主图号", "Text", false, false, "HL-WIC202");
            yield return Field("模具编号", "模具编号", "模具编号,模具号", "Text", false, false, "");
            yield return Field("单位", "单位", "单位,计量单位", "Text", false, false, "个");
            yield return Field("数量", "数量", "数量,订单数量,采购数量", "Number", true, false, "1000");
            yield return Field("重量(KG)", "重量(KG)", "重量(KG),重量,KG", "Text", false, false, "");
            yield return Field("计划到货日期", "计划到货日期", "计划到货日期,到货日期,交货日期", "Date", false, false, "2026-06-30");
            yield return Field("备注1", "备注1", "备注,备注1", "Text", false, false, "");
            yield return Field("备注2", "备注2", "备注,备注2", "Text", false, false, "");
            yield return Field("装箱量", "装箱量", "装箱量,每箱数量", "Number", false, false, "300");
        }

        private static FieldDefinitionConfig Field(string key, string displayName, string aliases, string type, bool required, bool keyField, string example, string scope = "Detail")
        {
            return new FieldDefinitionConfig
            {
                Key = key,
                DisplayName = displayName,
                HeaderAliases = aliases,
                DataType = type,
                FieldScope = scope,
                IsRequired = required,
                IsKeyField = keyField,
                Example = example
            };
        }
    }
}
