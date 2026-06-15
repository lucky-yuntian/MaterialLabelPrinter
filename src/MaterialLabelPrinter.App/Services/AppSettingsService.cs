using System;
using System.Data.SQLite;

namespace MaterialLabelPrinter.App.Services
{
    public sealed class AppSettingsService
    {
        private const string HideEmptyFieldsKey = "HideEmptyFields";
        private const string HideEmptyFieldsInRowsKey = "HideEmptyFieldsInRows";
        private const string HideEmptyFieldsInProfileKey = "HideEmptyFieldsInProfile";

        public bool HideEmptyFields
        {
            get => string.Equals(Get(HideEmptyFieldsKey, "false"), "true", StringComparison.OrdinalIgnoreCase);
            set => Set(HideEmptyFieldsKey, value ? "true" : "false");
        }

        public bool HideEmptyFieldsInRows
        {
            get => string.Equals(Get(HideEmptyFieldsInRowsKey, Get(HideEmptyFieldsKey, "false")), "true", StringComparison.OrdinalIgnoreCase);
            set => Set(HideEmptyFieldsInRowsKey, value ? "true" : "false");
        }

        public bool HideEmptyFieldsInProfile
        {
            get => string.Equals(Get(HideEmptyFieldsInProfileKey, Get(HideEmptyFieldsKey, "false")), "true", StringComparison.OrdinalIgnoreCase);
            set => Set(HideEmptyFieldsInProfileKey, value ? "true" : "false");
        }

        public string Get(string key, string defaultValue)
        {
            using var connection = DatabaseService.OpenConnection();
            using var command = new SQLiteCommand("SELECT Value FROM AppSettings WHERE Key = @Key;", connection);
            command.Parameters.AddWithValue("@Key", key);
            var value = command.ExecuteScalar();
            return value == null || value == DBNull.Value ? defaultValue : Convert.ToString(value) ?? defaultValue;
        }

        public void Set(string key, string value)
        {
            using var connection = DatabaseService.OpenConnection();
            using var command = new SQLiteCommand(@"
INSERT INTO AppSettings (Key, Value) VALUES (@Key, @Value)
ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value;", connection);
            command.Parameters.AddWithValue("@Key", key);
            command.Parameters.AddWithValue("@Value", value);
            command.ExecuteNonQuery();
        }
    }
}
