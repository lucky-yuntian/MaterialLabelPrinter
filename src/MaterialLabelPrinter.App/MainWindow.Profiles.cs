using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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
using ZXing;

namespace MaterialLabelPrinter.App
{
    public partial class MainWindow
    {
        private static IReadOnlyList<FieldDefinition> FieldProfileServiceFields()
        {
            return new[]
            {
                new FieldDefinition("采购订单编号", "采购订单编号", "订单级字段", "CG202606034"),
                new FieldDefinition("供货单位", "供货单位", "订单级字段", "福建恒力汽车空调配件有限公司"),
                new FieldDefinition("存货编码", "存货编码", "物料/存货唯一编码", "30501000632"),
                new FieldDefinition("存货名称", "存货名称", "物料名称", "进液管"),
                new FieldDefinition("规格型号", "规格型号", "规格型号", "WIC202-504/ø16.5*50.75*41.5"),
                new FieldDefinition("图号", "图号", "物料图号", "HL-WIC202-504"),
                new FieldDefinition("主产品图号", "主产品图号", "主产品图号", "HL-WIC202"),
                new FieldDefinition("模具编号", "模具编号", "模具编号", ""),
                new FieldDefinition("单位", "单位", "计量单位", "个"),
                new FieldDefinition("数量", "数量", "采购数量", "1000"),
                new FieldDefinition("重量(KG)", "重量(KG)", "重量", ""),
                new FieldDefinition("计划到货日期", "计划到货日期", "计划到货日期", "2026-06-30"),
                new FieldDefinition("备注1", "备注1", "备注", ""),
                new FieldDefinition("备注2", "备注2", "备注", ""),
                new FieldDefinition("包装量", "包装量", "每包数量", "300"),
                new FieldDefinition("装箱量", "装箱量", "每箱数量", "300"),
                new FieldDefinition("打印张数", "打印张数", "标签张数", "4"),
                new FieldDefinition("拆分数量", "拆分数量", "每张标签数量列表", "300,300,300,100"),
                new FieldDefinition("装箱打印张数", "装箱打印张数", "装箱标签张数", "4"),
                new FieldDefinition("装箱拆分数量", "装箱拆分数量", "每箱标签数量列表", "300,300,300,100"),
                new FieldDefinition("本张数量", "本张数量", "当前标签数量", "300"),
                new FieldDefinition("总数量", "总数量", "原始总数量", "1000"),
                new FieldDefinition("标签序号", "标签序号", "当前标签序号", "1"),
                new FieldDefinition("标签总张数", "标签总张数", "当前明细标签总张数", "4"),
                new FieldDefinition("日期", "日期", "程序生成日期，格式为 yyMMdd", "260908"),
                new FieldDefinition("流水号", "流水号", "程序生成的三位流水号", "001"),
                new FieldDefinition("流转张数", "流转张数", "当前包装标签序号/标签总数", "1/4"),
                new FieldDefinition("装箱流转张数", "装箱流转张数", "当前装箱标签序号/标签总数", "1/4")
            };
        }

        private void SelectProfile(FieldProfile? profile)
        {
            if (profile == null) return;
            var selectedProfile = _profiles.FirstOrDefault(x => x.Id == profile.Id) ?? profile;
            if (_currentProfile != null && _currentProfile.Id == selectedProfile.Id && ReferenceEquals(SettingsProfileCombo.SelectedItem, selectedProfile) && ReferenceEquals(PrintProfileCombo.SelectedItem, selectedProfile))
            {
                FieldCombo.ItemsSource = GetBindableFields(selectedProfile);
                return;
            }

            _syncingProfileSelection = true;
            _currentProfile = selectedProfile;
            _forceVisibleFieldKeys.Clear();
            try
            {
                SettingsProfileCombo.SelectedItem = selectedProfile;
                PrintProfileCombo.SelectedItem = selectedProfile;
                SettingsProfileCombo.SelectedValue = selectedProfile.Id;
                PrintProfileCombo.SelectedValue = selectedProfile.Id;
                RefreshProfileFieldsView();
                FieldCombo.ItemsSource = GetBindableFields(selectedProfile);
                FieldCombo.SelectedValue = selectedProfile.Fields.FirstOrDefault()?.Key;
            }
            finally
            {
                _syncingProfileSelection = false;
            }

            EnsureRowsGridForCurrentProfile();
        }

        private static IReadOnlyList<FieldDefinition> GetBindableFields(FieldProfile profile)
        {
            var fields = profile.Fields
                .OrderBy(x => x.SortOrder)
                .Select(x => new FieldDefinition(x.Key, x.DisplayName, x.HeaderAliases, x.Example))
                .ToList();
            fields.AddRange(FieldProfileServiceFields().Where(x => fields.All(existing => existing.Key != x.Key)));
            return fields;
        }

        private bool IsFieldEmpty(string key)
        {
            if (_currentDocument.Rows.Count == 0) return false;
            return _currentDocument.Rows.All(row => string.IsNullOrWhiteSpace(row[key]));
        }

        private bool ShouldHideField(FieldDefinitionConfig field)
        {
            return _settingsService.HideEmptyFieldsInRows && !_forceVisibleFieldKeys.Contains(field.Key) && IsFieldEmpty(field.Key);
        }

        private bool ShouldHideProfileField(FieldDefinitionConfig field)
        {
            return _settingsService.HideEmptyFieldsInProfile && !_forceVisibleFieldKeys.Contains(field.Key) && IsFieldEmpty(field.Key);
        }

        private void RefreshProfileFieldsView()
        {
            _visibleProfileFields.Clear();
            if (_currentProfile != null)
            {
                foreach (var field in _currentProfile.Fields.OrderBy(x => x.SortOrder).Where(field => !ShouldHideProfileField(field)))
                {
                    _visibleProfileFields.Add(field);
                }
            }

            ProfileFieldsGrid.ItemsSource = _visibleProfileFields;
            ProfileFieldsGrid.Items.Refresh();
            RefreshRowNumbers(ProfileFieldsGrid);
        }

        private DynamicOrderRow CreateEmptyRowForCurrentProfile()
        {
            var row = new DynamicOrderRow();
            row.ApplyGeneratedDefaults();
            if (_currentProfile != null)
            {
                foreach (var field in _currentProfile.Fields)
                {
                    row[field.Key] = "";
                }
            }

            return row;
        }

        private void ProfileFieldsGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            NumberedGrid_LoadingRow(sender, e);
        }

        private void ProfileFieldsGrid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            var row = FindVisualParent<DataGridRow>(e.OriginalSource as DependencyObject);
            if (row == null)
            {
                ProfileFieldsGrid.SelectedItem = null;
                _profileFieldContextTarget = null;
                return;
            }

            row.Focus();
            row.IsSelected = true;
            ProfileFieldsGrid.SelectedItem = row.Item;
            _profileFieldContextTarget = row.Item as FieldDefinitionConfig;
        }

        private void ProfileFieldsGrid_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var source = e.OriginalSource as DependencyObject;
            var row = FindVisualParent<DataGridRow>(source);
            ProfileFieldsGrid.ContextMenu = Ui.ContextMenuFactory.CreateProfileFieldsMenu(
                AddProfileFieldMenuItem_Click,
                DeleteProfileFieldMenuItem_Click,
                row != null);
        }

        private void ProfileFieldsGrid_BeginningEdit(object sender, DataGridBeginningEditEventArgs e)
        {
            if (e.Row.Item is not FieldDefinitionConfig field) return;
            _editingProfileFieldKey = field.Key;
            _editingProfileFieldDisplayName = field.DisplayName;
        }

        private void ProfileFieldsGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_isClosing) return;
                if (e.Row.Item is FieldDefinitionConfig field)
                {
                    SyncEditedProfileField(field, _editingProfileFieldKey, _editingProfileFieldDisplayName);
                }

                RefreshFieldBindingsAfterProfileChange();
            }));
        }

        private void PrintProfileCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingProfileSelection) return;
            if (PrintProfileCombo.SelectedItem is FieldProfile profile)
            {
                SelectProfile(profile);
            }
        }

        private void SettingsProfileCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingProfileSelection) return;
            if (SettingsProfileCombo.SelectedItem is FieldProfile profile)
            {
                SelectProfile(profile);
            }
        }

        private void NewProfileButton_Click(object sender, RoutedEventArgs e)
        {
            var profile = new FieldProfile
            {
                Name = "新字段方案",
                IsDefault = false
            };
            _profiles.Add(profile);
            SettingsProfileCombo.ItemsSource = _profiles;
            SelectProfile(profile);
            AddFieldToCurrentProfile(focusProfileGrid: true);
        }

        private void AddProfileFieldMenuItem_Click(object sender, RoutedEventArgs e)
        {
            AddFieldToCurrentProfile(focusProfileGrid: true);
        }

        private FieldDefinitionConfig? AddFieldToCurrentProfile(bool focusProfileGrid)
        {
            if (_currentProfile == null) return null;

            var index = _currentProfile.Fields.Count + 1;
            var key = NextFieldKey(index);
            var field = new FieldDefinitionConfig
            {
                Key = key,
                DisplayName = key,
                HeaderAliases = key,
                DataType = "Text",
                FieldScope = "Detail",
                SortOrder = _currentProfile.Fields.Count,
                Example = ""
            };

            _currentProfile.Fields.Add(field);
            _forceVisibleFieldKeys.Add(field.Key);
            InitializeExistingRowsForField(field.Key);
            RefreshProfileFieldSortOrders();
            RefreshFieldBindingsAfterProfileChange();

            if (focusProfileGrid)
            {
                ProfileFieldsGrid.SelectedItem = field;
                ProfileFieldsGrid.ScrollIntoView(field);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_isClosing) return;
                    var keyColumn = ProfileFieldsGrid.Columns.FirstOrDefault(column => Equals(column.Header, "字段Key")) ?? ProfileFieldsGrid.Columns.FirstOrDefault();
                    if (keyColumn == null) return;
                    ProfileFieldsGrid.CurrentCell = new DataGridCellInfo(field, keyColumn);
                    ProfileFieldsGrid.BeginEdit();
                }));
            }

            StatusText.Text = $"{key} 已添加到当前字段方案。";
            return field;
        }

        private string NextFieldKey(int startIndex)
        {
            if (_currentProfile == null) return "字段1";

            var index = Math.Max(1, startIndex);
            string key;
            do
            {
                key = "字段" + index.ToString(CultureInfo.InvariantCulture);
                index++;
            }
            while (_currentProfile.Fields.Any(field => string.Equals(field.Key, key, StringComparison.OrdinalIgnoreCase)));

            return key;
        }

        private void DeleteProfileFieldMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (_currentProfile == null) return;
            var field = _profileFieldContextTarget ?? ProfileFieldsGrid.SelectedItem as FieldDefinitionConfig;
            if (field == null) return;

            _currentProfile.Fields.Remove(field);
            RefreshProfileFieldSortOrders();
            PruneRowsColumnOrder();

            foreach (var row in _currentDocument.Rows)
            {
                row.Values.Remove(field.Key);
            }

            RefreshFieldBindingsAfterProfileChange();
            _profileFieldContextTarget = null;
        }

        private void RefreshProfileFieldSortOrders()
        {
            if (_currentProfile == null) return;
            var order = 0;
            foreach (var item in _currentProfile.Fields)
            {
                item.SortOrder = order++;
            }
        }

        private void InitializeExistingRowsForField(string key)
        {
            foreach (var row in _currentDocument.Rows)
            {
                if (!row.Values.ContainsKey(key))
                {
                    row[key] = "";
                }
            }
        }

        private void SyncEditedProfileField(FieldDefinitionConfig field, string oldKey, string oldDisplayName)
        {
            field.Key = string.IsNullOrWhiteSpace(field.Key) ? oldKey : field.Key.Trim();
            field.Key = EnsureUniqueFieldKey(field, field.Key);
            field.DisplayName = string.IsNullOrWhiteSpace(field.DisplayName) ? field.Key : field.DisplayName.Trim();

            if (string.IsNullOrWhiteSpace(field.HeaderAliases) || string.Equals(field.HeaderAliases, oldKey, StringComparison.Ordinal) || string.Equals(field.HeaderAliases, oldDisplayName, StringComparison.Ordinal))
            {
                field.HeaderAliases = field.DisplayName;
            }

            if (!string.Equals(oldKey, field.Key, StringComparison.Ordinal))
            {
                ReplaceRowsColumnOrderKey(oldKey, field.Key);
                if (_forceVisibleFieldKeys.Remove(oldKey))
                {
                    _forceVisibleFieldKeys.Add(field.Key);
                }

                foreach (var row in _currentDocument.Rows)
                {
                    if (row.Values.TryGetValue(oldKey, out var value) && !row.Values.ContainsKey(field.Key))
                    {
                        row[field.Key] = value;
                    }
                    row.Values.Remove(oldKey);
                }

                UpdateTemplateFieldReferences(oldKey, field.Key);
            }
        }

        private string EnsureUniqueFieldKey(FieldDefinitionConfig currentField, string desiredKey)
        {
            if (_currentProfile == null) return desiredKey;
            var baseKey = string.IsNullOrWhiteSpace(desiredKey) ? "字段" : desiredKey.Trim();
            var key = baseKey;
            var index = 2;
            while (_currentProfile.Fields.Any(field => !ReferenceEquals(field, currentField) && string.Equals(field.Key, key, StringComparison.OrdinalIgnoreCase)))
            {
                key = baseKey + index.ToString(CultureInfo.InvariantCulture);
                index++;
            }

            return key;
        }

        private void UpdateTemplateFieldReferences(string oldKey, string newKey)
        {
            if (_currentTemplate == null || string.IsNullOrWhiteSpace(oldKey) || string.IsNullOrWhiteSpace(newKey)) return;
            foreach (var element in _currentTemplate.Elements)
            {
                if (string.Equals(element.BoundField, oldKey, StringComparison.Ordinal))
                {
                    element.BoundField = newKey;
                }

                var parts = GetPartsForElement(element);
                var changed = false;
                foreach (var part in parts.Where(part => part.PartType == TemplateContentPartType.Field && string.Equals(part.Value, oldKey, StringComparison.Ordinal)))
                {
                    part.Value = newKey;
                    changed = true;
                }

                if (changed)
                {
                    element.ContentPartsJson = TemplateContentRenderer.SerializeParts(parts);
                    element.BoundField = parts.FirstOrDefault(part => part.PartType == TemplateContentPartType.Field)?.Value ?? element.BoundField;
                }
            }
        }

        private void RefreshFieldBindingsAfterProfileChange()
        {
            if (_currentProfile == null) return;
            RefreshProfileFieldsView();
            FieldCombo.ItemsSource = GetBindableFields(_currentProfile);
            RebuildRowsGridColumns();
            RenderTemplateEditor();
            PreviewCurrentLabel();
        }

        private void SaveProfileButton_Click(object sender, RoutedEventArgs e)
        {
            if (_currentProfile == null) return;
            _fieldProfileService.SaveProfile(_currentProfile);
            _forceVisibleFieldKeys.Clear();
            _profiles = _fieldProfileService.LoadProfiles();
            SettingsProfileCombo.ItemsSource = _profiles;
            PrintProfileCombo.ItemsSource = _profiles;
            SelectProfile(_profiles.FirstOrDefault(x => x.Id == _currentProfile.Id) ?? _fieldProfileService.GetDefaultProfile());
            StatusText.Text = "字段方案已保存。";
        }

        private void SetDefaultProfileButton_Click(object sender, RoutedEventArgs e)
        {
            if (_currentProfile == null) return;
            _currentProfile.IsDefault = true;
            _fieldProfileService.SaveProfile(_currentProfile);
            _forceVisibleFieldKeys.Clear();
            _profiles = _fieldProfileService.LoadProfiles();
            SettingsProfileCombo.ItemsSource = _profiles;
            PrintProfileCombo.ItemsSource = _profiles;
            SelectProfile(_profiles.FirstOrDefault(x => x.Id == _currentProfile.Id) ?? _fieldProfileService.GetDefaultProfile());
            StatusText.Text = "默认字段方案已更新。";
        }

        private void HideEmptyFieldsCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (IsUpdatingUi) return;
            _settingsService.HideEmptyFieldsInProfile = HideEmptyFieldsCheckBox.IsChecked == true;
            BeginUiUpdate();
            try
            {
                ProfileHideEmptyFieldsCheckBox.IsChecked = HideEmptyFieldsCheckBox.IsChecked;
            }
            finally
            {
                EndUiUpdate();
            }
            RefreshProfileFieldsView();
        }

        private void RowsHideEmptyFieldsCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (IsUpdatingUi) return;
            _settingsService.HideEmptyFieldsInRows = RowsHideEmptyFieldsCheckBox.IsChecked == true;
            RebuildRowsGridColumns();
        }

        private void ProfileHideEmptyFieldsCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (IsUpdatingUi) return;
            _settingsService.HideEmptyFieldsInProfile = ProfileHideEmptyFieldsCheckBox.IsChecked == true;
            BeginUiUpdate();
            try
            {
                HideEmptyFieldsCheckBox.IsChecked = ProfileHideEmptyFieldsCheckBox.IsChecked;
            }
            finally
            {
                EndUiUpdate();
            }
            RefreshProfileFieldsView();
        }

        private void DeleteProfileButton_Click(object sender, RoutedEventArgs e)
        {
            if (_currentProfile == null) return;
            _fieldProfileService.DeleteProfile(_currentProfile);
            _forceVisibleFieldKeys.Clear();
            _profiles = _fieldProfileService.LoadProfiles();
            SettingsProfileCombo.ItemsSource = _profiles;
            PrintProfileCombo.ItemsSource = _profiles;
            SelectProfile(_fieldProfileService.GetDefaultProfile());
            StatusText.Text = "字段方案已删除。";
        }

        private string GetDefaultFieldKey()
        {
            var selected = Convert.ToString(FieldCombo.SelectedValue);
            if (!string.IsNullOrWhiteSpace(selected)) return selected;
            return _currentProfile?.Fields.FirstOrDefault()?.Key ?? "";
        }
    }
}
