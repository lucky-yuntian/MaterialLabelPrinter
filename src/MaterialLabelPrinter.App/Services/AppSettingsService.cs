using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Linq;
using System.Web.Script.Serialization;

namespace MaterialLabelPrinter.App.Services
{
    public sealed class AppSettingsService
    {
        private const string HideEmptyFieldsKey = "HideEmptyFields";
        private const string HideEmptyFieldsInRowsKey = "HideEmptyFieldsInRows";
        private const string HideEmptyFieldsInProfileKey = "HideEmptyFieldsInProfile";
        private const string WindowWidthKey = "WindowWidth";
        private const string WindowHeightKey = "WindowHeight";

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

        public double WindowWidth
        {
            get => GetDimension(WindowWidthKey, 1320, 980);
            set => Set(WindowWidthKey, value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        public double WindowHeight
        {
            get => GetDimension(WindowHeightKey, 860, 640);
            set => Set(WindowHeightKey, value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        public IReadOnlyList<string> GetRowsColumnOrder(long profileId)
        {
            if (profileId <= 0) return Array.Empty<string>();
            var json = Get("RowsColumnOrder:" + profileId, "");
            if (string.IsNullOrWhiteSpace(json)) return Array.Empty<string>();
            try
            {
                return new JavaScriptSerializer().Deserialize<List<string>>(json)?.Where(x => !string.IsNullOrWhiteSpace(x)).ToList()
                    ?? (IReadOnlyList<string>)Array.Empty<string>();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        public void SetRowsColumnOrder(long profileId, IEnumerable<string> keys)
        {
            if (profileId <= 0) return;
            var orderedKeys = keys.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToList();
            Set("RowsColumnOrder:" + profileId, new JavaScriptSerializer().Serialize(orderedKeys));
        }

        private double GetDimension(string key, double fallback, double minimum)
        {
            var text = Get(key, "");
            return double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value)
                && !double.IsNaN(value)
                && !double.IsInfinity(value)
                && value >= minimum
                ? value
                : fallback;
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
