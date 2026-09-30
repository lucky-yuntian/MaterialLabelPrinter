using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using MaterialLabelPrinter.App.Models;
using MaterialLabelPrinter.App.Services;
using MaterialLabelPrinter.Core.Models;
using System.Web.Script.Serialization;
using ZXing;

namespace MaterialLabelPrinter.App
{
    public partial class MainWindow
    {
        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            RootTabs.SelectedIndex = 1;
        }

        private void GeneralSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            RootTabs.SelectedIndex = 2;
        }

        private void MergeImportsCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (IsUpdatingUi) return;
            _settingsService.MergeImports = MergeImportsCheckBox.IsChecked == true;
        }

        private void OpenDriverSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            var printerName = (DriverPrinterCombo.SelectedItem as string ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(printerName))
            {
                DriverSettingsStatusText.Text = "请先选择打印机。";
                return;
            }
            try
            {
                var bytes = NativePrinterMediaService.ShowDriverSettings(new System.Windows.Interop.WindowInteropHelper(this).Handle, printerName);
                _settingsService.SavePrinterDevMode(printerName, Convert.ToBase64String(bytes));
                LoadDriverPrinters();
            }
            catch (Exception ex) { DriverSettingsStatusText.Text = ex.Message; }
        }

        private void ClearDriverSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            _settingsService.ClearPrinterDevMode();
            DriverSettingsStatusText.Text = "已清除保存的驱动配置。";
        }

        private void ShowHomeTab()
        {
            if (RootTabs == null) return;
            RootTabs.SelectedIndex = 0;
            SyncNavigationSelection();
        }

        private void NavigationButton_Checked(object sender, RoutedEventArgs e)
        {
            if (_syncingNavigation) return;
            if (RootTabs == null) return;
            if (sender is not RadioButton button || button.Tag == null) return;
            if (!int.TryParse(Convert.ToString(button.Tag, CultureInfo.InvariantCulture), out var index)) return;
            if (index < 0 || index >= RootTabs.Items.Count) return;

            RootTabs.SelectedIndex = index;
        }

        private void SyncNavigationSelection()
        {
            if (HomeNavButton == null) return;

            _syncingNavigation = true;
            try
            {
                HomeNavButton.IsChecked = RootTabs.SelectedIndex == 0;
                SettingsNavButton.IsChecked = RootTabs.SelectedIndex == 1;
                GeneralSettingsNavButton.IsChecked = RootTabs.SelectedIndex == 2;
                RecordsNavButton.IsChecked = RootTabs.SelectedIndex == 3;
                HelpNavButton.IsChecked = RootTabs.SelectedIndex == 4;
                AboutNavButton.IsChecked = RootTabs.SelectedIndex == 5;
            }
            finally
            {
                _syncingNavigation = false;
            }
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (!IsTemplateEditorActive() || IsTextInputFocused())
            {
                return;
            }

            if (_selectedElement == null) return;
            var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
            if (e.Key == Key.Delete)
            {
                DeleteSelectedElement();
                e.Handled = true;
                return;
            }
            switch (e.Key)
            {
                case Key.Left: _selectedElement.X = Math.Max(0, _selectedElement.X - step); break;
                case Key.Right: _selectedElement.X = _selectedElement.X + step; break;
                case Key.Up: _selectedElement.Y = Math.Max(0, _selectedElement.Y - step); break;
                case Key.Down: _selectedElement.Y = _selectedElement.Y + step; break;
                default: return;
            }
            ClampElementBounds(_selectedElement);
            e.Handled = true;
            RefreshSelectedElementVisual();
            DrawSelectionAdorner();
            SyncSelectedElementUi(_selectedElement);
        }

        private bool IsTemplateEditorActive()
        {
            return RootTabs.SelectedIndex == 1 && (EditorCanvas.IsKeyboardFocusWithin || AdornerCanvas.IsKeyboardFocusWithin || IsEditorElementFocused());
        }

        private bool IsEditorElementFocused()
        {
            var focused = Keyboard.FocusedElement as DependencyObject;
            while (focused != null)
            {
                if (ReferenceEquals(focused, EditorCanvas) || ReferenceEquals(focused, AdornerCanvas))
                {
                    return true;
                }
                focused = VisualTreeHelper.GetParent(focused);
            }
            return RootTabs.SelectedIndex == 1 && _selectedElement != null;
        }

        private static bool IsTextInputFocused()
        {
            return Keyboard.FocusedElement is TextBox || Keyboard.FocusedElement is ComboBox || Keyboard.FocusedElement is DataGrid;
        }

        private void ClearEditorSelectionIfNotInSettings()
        {
            if (RootTabs.SelectedIndex == 1) return;
            _selectedElement = null;
            CancelElementDrag();
            _resizeElement = null;
            _resizeThumb = null;
            _isResizingElement = false;
            if (AdornerCanvas != null)
            {
                AdornerCanvas.Children.Clear();
            }
        }

        private void RootTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!ReferenceEquals(e.OriginalSource, RootTabs)) return;
            SyncNavigationSelection();
            ClearEditorSelectionIfNotInSettings();
        }

        private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_isClosing) return;
            _isClosing = true;
            try
            {
                if (WindowState == WindowState.Maximized) return;
                if (Width >= MinWidth && Height >= MinHeight)
                {
                    _settingsService.WindowWidth = Width;
                    _settingsService.WindowHeight = Height;
                }
            }
            catch (Exception ex)
            {
                // 关闭阶段不能让窗口尺寸设置异常阻止进程退出。
                System.Diagnostics.Debug.WriteLine("保存窗口尺寸失败：" + ex);
            }
        }

        private void UpdateSettingsUi()
        {
            UpdateServerUrlBox.Text = _settingsService.UpdateServerUrl;
            UpdateAppIdBox.Text = _settingsService.UpdateAppId;
            UpdateStatusText.Text = "尚未检查更新。";
            UpdateReleaseNotesText.Text = "";
            _availableUpdateManifest = null;
            InstallUpdateButton.Visibility = Visibility.Collapsed;
        }

        private void SaveUpdateSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                UpdateService.BuildCheckUri(
                    UpdateServerUrlBox.Text,
                    string.IsNullOrWhiteSpace(UpdateAppIdBox.Text) ? "material-label-printer" : UpdateAppIdBox.Text,
                    "Windows",
                    Environment.Is64BitProcess ? "X64" : "X86",
                    GetCurrentAppVersion(),
                    "stable");
                _settingsService.UpdateServerUrl = UpdateServerUrlBox.Text;
                _settingsService.UpdateAppId = string.IsNullOrWhiteSpace(UpdateAppIdBox.Text) ? "material-label-printer" : UpdateAppIdBox.Text;
                UpdateAppIdBox.Text = _settingsService.UpdateAppId;
                UpdateStatusText.Text = "更新服务设置已保存。";
            }
            catch (Exception ex)
            {
                UpdateStatusText.Text = "保存失败：" + ex.Message;
            }
        }

        private async void CheckUpdateButton_Click(object sender, RoutedEventArgs e)
        {
            SaveUpdateSettingsButton_Click(sender, e);
            if (UpdateStatusText.Text.StartsWith("保存失败：", StringComparison.Ordinal)) return;

            CheckUpdateButton.IsEnabled = false;
            InstallUpdateButton.Visibility = Visibility.Collapsed;
            _availableUpdateManifest = null;
            try
            {
                UpdateStatusText.Text = "正在检查更新...";
                var manifest = await _updateService.CheckAsync(
                    _settingsService.UpdateServerUrl,
                    _settingsService.UpdateAppId,
                    GetCurrentAppVersion(),
                    "stable");
                if (manifest == null)
                {
                    UpdateStatusText.Text = "当前已是最新版本。";
                    return;
                }

                _availableUpdateManifest = manifest;
                UpdateStatusText.Text = manifest.Mandatory
                    ? "发现强制更新 " + manifest.Version + "。"
                    : "发现新版本 " + manifest.Version + "。";
                InstallUpdateButton.Visibility = Visibility.Visible;
                if (!string.IsNullOrWhiteSpace(manifest.ReleaseNotes))
                {
                    UpdateReleaseNotesText.Text = manifest.ReleaseNotes;
                }
            }
            catch (Exception ex)
            {
                UpdateStatusText.Text = "检查失败：" + ex.Message;
            }
            finally
            {
                CheckUpdateButton.IsEnabled = true;
            }
        }

        private async void InstallUpdateButton_Click(object sender, RoutedEventArgs e)
        {
            var manifest = _availableUpdateManifest;
            if (manifest == null) return;

            InstallUpdateButton.IsEnabled = false;
            CheckUpdateButton.IsEnabled = false;
            try
            {
                SaveUpdateSettingsButton_Click(sender, e);
                if (UpdateStatusText.Text.StartsWith("保存失败：", StringComparison.Ordinal)) return;

                if (!UpdateService.IsSetupPackage(manifest.PackageType))
                    throw new InvalidOperationException("当前发布包不是 Windows setup.exe 安装包，请重新发布 Windows 安装包。");

                var updaterPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MaterialLabelPrinter.Updater.exe");
                if (!File.Exists(updaterPath))
                    throw new InvalidOperationException("当前程序目录缺少独立更新器。");

                var root = Path.Combine(Path.GetTempPath(), "MaterialLabelPrinter", "updates", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(root);
                var taskPath = Path.Combine(root, "update.json");
                var task = new UpdateTask
                {
                    DownloadUrl = UpdateService.BuildDownloadUri(_settingsService.UpdateServerUrl, manifest.DownloadUrl).ToString(),
                    SigningKeyUrl = UpdateService.BuildDownloadUri(_settingsService.UpdateServerUrl, "/api/v1/signing-key").ToString(),
                    PackageFileName = string.IsNullOrWhiteSpace(manifest.FileName) ? "setup.exe" : Path.GetFileName(manifest.FileName),
                    FileSize = manifest.FileSize,
                    Sha256 = manifest.Sha256,
                    Signature = manifest.Signature,
                    ParentProcessId = Process.GetCurrentProcess().Id,
                    CurrentVersion = GetCurrentAppVersion()
                };
                File.WriteAllText(taskPath, new JavaScriptSerializer().Serialize(task), new UTF8Encoding(false));
                var copiedUpdater = Path.Combine(root, "MaterialLabelPrinter.Updater.exe");
                File.Copy(updaterPath, copiedUpdater, true);
                var corePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MaterialLabelPrinter.Core.dll");
                if (!File.Exists(corePath)) throw new InvalidOperationException("当前程序目录缺少更新器依赖文件。");
                File.Copy(corePath, Path.Combine(root, "MaterialLabelPrinter.Core.dll"), true);
                Process.Start(new ProcessStartInfo
                {
                    FileName = copiedUpdater,
                    Arguments = QuoteUpdaterArgument("--task") + " " + QuoteUpdaterArgument(taskPath),
                    WorkingDirectory = root,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });

                UpdateStatusText.Text = "更新任务已创建，安装程序即将启动。";
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                UpdateStatusText.Text = "更新失败：" + ex.Message;
                InstallUpdateButton.IsEnabled = true;
                CheckUpdateButton.IsEnabled = true;
            }
        }

        private static string QuoteUpdaterArgument(string value)
        {
            var builder = new StringBuilder("\"");
            var backslashes = 0;
            foreach (var character in value)
            {
                if (character == '\\')
                {
                    backslashes++;
                    continue;
                }

                if (character == '"')
                {
                    builder.Append('\\', backslashes * 2 + 1);
                    builder.Append('"');
                    backslashes = 0;
                    continue;
                }

                builder.Append('\\', backslashes);
                builder.Append(character);
                backslashes = 0;
            }

            builder.Append('\\', backslashes * 2);
            builder.Append('"');
            return builder.ToString();
        }

        private static string GetCurrentAppVersion()
        {
            return System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.3";
        }

        private void CollapseSettingsCardButton_Click(object sender, RoutedEventArgs e)
        {
            SetSettingsCardCollapsed(Convert.ToString((sender as FrameworkElement)?.Tag), true);
        }

        private void ExpandSettingsCardButton_Click(object sender, RoutedEventArgs e)
        {
            SetSettingsCardCollapsed(Convert.ToString((sender as FrameworkElement)?.Tag), false);
        }

        private void SetSettingsCardCollapsed(string? card, bool collapsed)
        {
            switch (card)
            {
                case "Profile":
                    _profileCardCollapsed = collapsed;
                    break;
                case "Template":
                    _templateCardCollapsed = collapsed;
                    break;
                case "Element":
                    _elementCardCollapsed = collapsed;
                    break;
            }

            ApplySettingsCardLayout();
        }

        private void ApplySettingsCardLayout()
        {
            if (FieldProfileExpandedContent == null) return;

            const double collapsedWidth = 58;
            FieldProfileExpandedContent.Visibility = _profileCardCollapsed ? Visibility.Collapsed : Visibility.Visible;
            FieldProfileCollapsedContent.Visibility = _profileCardCollapsed ? Visibility.Visible : Visibility.Collapsed;
            TemplateEditorExpandedContent.Visibility = _templateCardCollapsed ? Visibility.Collapsed : Visibility.Visible;
            TemplateEditorCollapsedContent.Visibility = _templateCardCollapsed ? Visibility.Visible : Visibility.Collapsed;
            ElementSettingsExpandedContent.Visibility = _elementCardCollapsed ? Visibility.Collapsed : Visibility.Visible;
            ElementSettingsCollapsedContent.Visibility = _elementCardCollapsed ? Visibility.Visible : Visibility.Collapsed;

            FieldProfileCard.Padding = _profileCardCollapsed ? new Thickness(4) : new Thickness(14);
            TemplateEditorCard.Padding = _templateCardCollapsed ? new Thickness(4) : new Thickness(14);
            ElementSettingsCard.Padding = _elementCardCollapsed ? new Thickness(4) : new Thickness(14);

            FieldProfileColumn.MinWidth = _profileCardCollapsed ? collapsedWidth : 320;
            FieldProfileColumn.Width = _profileCardCollapsed ? new GridLength(collapsedWidth) : new GridLength(0.95, GridUnitType.Star);
            TemplateEditorColumn.MinWidth = _templateCardCollapsed ? collapsedWidth : 430;
            TemplateEditorColumn.Width = _templateCardCollapsed ? new GridLength(collapsedWidth) : new GridLength(1.25, GridUnitType.Star);
            ElementSettingsColumn.MinWidth = _elementCardCollapsed ? collapsedWidth : 330;
            ElementSettingsColumn.MaxWidth = _elementCardCollapsed ? collapsedWidth : 330;
            ElementSettingsColumn.Width = _elementCardCollapsed ? new GridLength(collapsedWidth) : new GridLength(330);

            var splitterEnabled = !_profileCardCollapsed && !_templateCardCollapsed;
            SettingsMiddleSplitter.Visibility = splitterEnabled ? Visibility.Visible : Visibility.Collapsed;
            SettingsMiddleSplitter.IsEnabled = splitterEnabled;
            SettingsSplitterColumn.Width = splitterEnabled ? new GridLength(8) : new GridLength(0);
        }
    }
}
