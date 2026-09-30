using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace MaterialLabelPrinter.App.Services
{
    public sealed class AppSettingsService
    {
        private const string HideEmptyFieldsKey = "HideEmptyFields";
        private const string HideEmptyFieldsInRowsKey = "HideEmptyFieldsInRows";
        private const string HideEmptyFieldsInProfileKey = "HideEmptyFieldsInProfile";
        private const string MergeImportsKey = "MergeImports";
        private const string WindowWidthKey = "WindowWidth";
        private const string WindowHeightKey = "WindowHeight";
        private const string UpdateServerUrlKey = "UpdateServerUrl";
        private const string UpdateAppIdKey = "UpdateAppId";
        private const string PrinterProfileNameKey = "PrinterDriverProfile.Name";
        private const string PrinterProfileDevModeKey = "PrinterDriverProfile.DevMode";
        private static readonly object UpdateSettingsLock = new object();
        private UpdateSettingsFile? _updateSettings;

        public bool HideEmptyFields
        {
            get => string.Equals(Get(HideEmptyFieldsKey, "true"), "true", StringComparison.OrdinalIgnoreCase);
            set => Set(HideEmptyFieldsKey, value ? "true" : "false");
        }

        public bool HideEmptyFieldsInRows
        {
            // 新安装默认隐藏空字段；已有用户保存的值仍按保存值恢复。
            get => string.Equals(Get(HideEmptyFieldsInRowsKey, Get(HideEmptyFieldsKey, "true")), "true", StringComparison.OrdinalIgnoreCase);
            set => Set(HideEmptyFieldsInRowsKey, value ? "true" : "false");
        }

        public bool HideEmptyFieldsInProfile
        {
            get => string.Equals(Get(HideEmptyFieldsInProfileKey, Get(HideEmptyFieldsKey, "true")), "true", StringComparison.OrdinalIgnoreCase);
            set => Set(HideEmptyFieldsInProfileKey, value ? "true" : "false");
        }

        /// <summary>控制后续 Excel 导入是否追加到当前数据列表。</summary>
        public bool MergeImports
        {
            get => string.Equals(Get(MergeImportsKey, "false"), "true", StringComparison.OrdinalIgnoreCase);
            set => Set(MergeImportsKey, value ? "true" : "false");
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

        public string UpdateServerUrl
        {
            get => LoadUpdateSettings().ServerUrl;
            set
            {
                var settings = LoadUpdateSettings();
                settings.ServerUrl = string.IsNullOrWhiteSpace(value) ? "http://192.168.110.20:5189" : value.Trim();
                SaveUpdateSettings(settings);
            }
        }

        public string UpdateAppId
        {
            get => LoadUpdateSettings().AppId;
            set
            {
                var settings = LoadUpdateSettings();
                settings.AppId = string.IsNullOrWhiteSpace(value) ? "MaterialLabelPrinter" : value.Trim();
                SaveUpdateSettings(settings);
            }
        }

        /// <summary>已保存驱动配置对应的打印机名称。</summary>
        public string SavedPrinterProfileName => Get(PrinterProfileNameKey, "");

        /// <summary>读取当前打印机的完整 DEVMODE。</summary>
        public string GetSavedPrinterDevMode(string printerName)
        {
            if (string.IsNullOrWhiteSpace(printerName) || !string.Equals(printerName, SavedPrinterProfileName, StringComparison.OrdinalIgnoreCase)) return "";
            return Get(PrinterProfileDevModeKey, "");
        }

        /// <summary>读取保存的打印机名称，不要求目标打印机已出现在枚举列表中。</summary>
        public string GetSavedPrinterDevModeForQueue(string printerName)
        {
            return GetSavedPrinterDevMode(printerName);
        }

        /// <summary>保存当前打印机的完整 DEVMODE。</summary>
        public void SavePrinterDevMode(string printerName, string base64)
        {
            if (string.IsNullOrWhiteSpace(printerName) || string.IsNullOrWhiteSpace(base64)) throw new ArgumentException("打印机名称和驱动配置不能为空。");
            Set(PrinterProfileNameKey, printerName.Trim());
            Set(PrinterProfileDevModeKey, base64.Trim());
        }

        /// <summary>清除已保存的驱动配置。</summary>
        public void ClearPrinterDevMode()
        {
            Set(PrinterProfileNameKey, "");
            Set(PrinterProfileDevModeKey, "");
        }

        internal static string UpdateSettingsPath
        {
            get
            {
                var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(root, "MaterialLabelPrinter", "settings.json");
            }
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

        private UpdateSettingsFile LoadUpdateSettings()
        {
            if (_updateSettings != null) return _updateSettings;

            lock (UpdateSettingsLock)
            {
                if (_updateSettings != null) return _updateSettings;

                var path = UpdateSettingsPath;
                if (File.Exists(path))
                {
                    try
                    {
                        var loaded = new JavaScriptSerializer().Deserialize<UpdateSettingsFile>(File.ReadAllText(path));
                        if (loaded != null)
                        {
                            _updateSettings = loaded.Normalize();
                            return _updateSettings;
                        }
                    }
                    catch
                    {
                        // 配置损坏时回退到默认值，不影响标签数据。
                    }
                }

                _updateSettings = new UpdateSettingsFile
                {
                    ServerUrl = Get(UpdateServerUrlKey, "http://localhost:5189"),
                    AppId = Get(UpdateAppIdKey, "material-label-printer")
                }.Normalize();
                return _updateSettings;
            }
        }

        private void SaveUpdateSettings(UpdateSettingsFile settings)
        {
            lock (UpdateSettingsLock)
            {
                settings = settings.Normalize();
                _updateSettings = settings;
                var path = UpdateSettingsPath;
                var directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);

                var temporaryPath = path + ".tmp";
                File.WriteAllText(temporaryPath, new JavaScriptSerializer().Serialize(settings));
                if (File.Exists(path))
                {
                    File.Replace(temporaryPath, path, null);
                }
                else
                {
                    File.Move(temporaryPath, path);
                }
            }
        }

        private sealed class UpdateSettingsFile
        {
            public string ServerUrl { get; set; } = "http://localhost:5189";
            public string AppId { get; set; } = "material-label-printer";

            public UpdateSettingsFile Normalize()
            {
                ServerUrl = string.IsNullOrWhiteSpace(ServerUrl) ? "http://localhost:5189" : ServerUrl.Trim();
                AppId = string.IsNullOrWhiteSpace(AppId) ? "material-label-printer" : AppId.Trim();
                return this;
            }
        }
    }
}
