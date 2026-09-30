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
        private void ImportButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Filter = "Excel files (*.xls;*.xlsx)|*.xls;*.xlsx|All files (*.*)|*.*",
                Title = "选择采购订单 Excel"
            };
            try
            {
                if (dialog.ShowDialog() != true) return;
                ImportExcelFile(dialog.FileName);
            }
            catch (Exception ex)
            {
                MessageBox.Show("打开导入文件失败：" + ex.Message, "物料标签打印", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ImportExcelFile(string fileName)
        {
            if (_currentProfile == null)
            {
                MessageBox.Show("请先选择字段方案。", "物料标签打印");
                return;
            }

            try
            {
                var importedDocument = _excelParser.Parse(fileName, _currentProfile);
                foreach (var row in importedDocument.Rows)
                {
                    row.ApplyGeneratedDefaults();
                }
                if (importedDocument.Rows.Count == 0)
                {
                    MessageBox.Show("未从文件中解析到可导入的数据行。", "物料标签打印", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                if (_settingsService.MergeImports && _currentDocument.Rows.Count > 0)
                {
                    foreach (var row in importedDocument.Rows)
                    {
                        _currentDocument.Rows.Add(row);
                    }
                    _currentDocument.ParseMessage = $"已合并导入 {Path.GetFileName(fileName)}，当前共 {_currentDocument.Rows.Count} 行。";
                    StatusText.Text = Path.GetFileName(fileName) + " 已追加导入。";
                }
                else
                {
                    _currentDocument = importedDocument;
                    StatusText.Text = Path.GetFileName(fileName) + " 已导入。";
                }

                RowsGrid.ItemsSource = _currentDocument.Rows;
                RebuildRowsGridColumns();
                UpdateRowSelectionHeader();
                RefreshProfileFieldsView();
                ParseInfoText.Text = _currentDocument.ParseMessage;
                RebuildLabels();
                RefreshDefaultRowSelection();
                SyncLabelGrid();
                PreviewCurrentLabel();
                ShowHomeTab();
            }
            catch (Exception ex)
            {
                MessageBox.Show("导入失败：" + ex.Message, "物料标签打印", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Window_DragEnter(object sender, DragEventArgs e)
        {
            HandleExcelDrag(e);
        }

        private void Window_DragOver(object sender, DragEventArgs e)
        {
            HandleExcelDrag(e);
        }

        private void Window_DragLeave(object sender, DragEventArgs e)
        {
            DropImportOverlay.Visibility = Visibility.Collapsed;
        }

        private void Window_Drop(object sender, DragEventArgs e)
        {
            DropImportOverlay.Visibility = Visibility.Collapsed;
            var file = GetDraggedExcelFile(e);
            if (file == null)
            {
                MessageBox.Show("请拖入 .xls 或 .xlsx 文件。", "物料标签打印");
                return;
            }

            ImportExcelFile(file);
        }

        private void HandleExcelDrag(DragEventArgs e)
        {
            if (GetDraggedExcelFile(e) != null)
            {
                e.Effects = DragDropEffects.Copy;
                DropImportOverlay.Visibility = Visibility.Visible;
            }
            else
            {
                e.Effects = DragDropEffects.None;
                DropImportOverlay.Visibility = Visibility.Collapsed;
            }

            e.Handled = true;
        }

        private static string? GetDraggedExcelFile(DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return null;
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return null;
            return files.FirstOrDefault(IsExcelFile);
        }

        private static bool IsExcelFile(string path)
        {
            var extension = Path.GetExtension(path);
            return string.Equals(extension, ".xls", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".xlsx", StringComparison.OrdinalIgnoreCase);
        }

        private void BuildDynamicColumns()
        {
            if (_currentProfile == null) return;
            _gridColumnBuilder!.BuildRowsColumns(RowsGrid, _currentProfile, ShouldHideField);
        }

        private void ApplyGridTextTrimmingStyles()
        {
            _gridColumnBuilder!.ApplyTextStyles(new[] { RowsGrid, LabelsGrid, ProfileFieldsGrid, ContentPartsGrid });
        }

        private void EnsureRowsGridForCurrentProfile()
        {
            RowsGrid.ItemsSource = _currentDocument.Rows;
            RebuildRowsGridColumns();
        }

        private void RebuildRowsGridColumns()
        {
            var selectedRow = RowsGrid.SelectedItem as DynamicOrderRow;
            RowsGrid.Columns.Clear();
            BuildDynamicColumns();
            _gridColumnBuilder!.ApplyTextStyle(RowsGrid);
            RestoreRowsColumnOrder();
            RowsGrid.SelectedItem = selectedRow;
        }

        private void RestoreRowsColumnOrder()
        {
            if (_currentProfile == null || _currentProfile.Id <= 0) return;
            var savedKeys = _settingsService.GetRowsColumnOrder(_currentProfile.Id);
            if (savedKeys.Count == 0) return;

            _restoringRowsColumnOrder = true;
            try
            {
                var columnsByKey = RowsGrid.Columns
                    .Where(column => !string.IsNullOrWhiteSpace(column.SortMemberPath))
                    .GroupBy(column => column.SortMemberPath, StringComparer.Ordinal)
                    .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
                var orderedColumns = new List<DataGridColumn>();
                if (columnsByKey.TryGetValue("__selected", out var selectionColumn))
                {
                    orderedColumns.Add(selectionColumn);
                }

                if (columnsByKey.TryGetValue("__row_number", out var numberColumn))
                {
                    orderedColumns.Add(numberColumn);
                }

                if (columnsByKey.TryGetValue("包装量", out var packageColumn))
                {
                    orderedColumns.Add(packageColumn);
                }

                if (columnsByKey.TryGetValue("装箱量", out var boxColumn))
                {
                    orderedColumns.Add(boxColumn);
                }

                foreach (var key in savedKeys)
                {
                    if (key != "__row_number" && key != "包装量" && key != "装箱量" && columnsByKey.TryGetValue(key, out var column))
                    {
                        orderedColumns.Add(column);
                    }
                }

                var missingFieldColumns = _currentProfile.Fields
                    .OrderBy(field => field.SortOrder)
                    .Select(field => columnsByKey.TryGetValue(field.Key, out var column) ? column : null)
                    .Where(column => column != null && !orderedColumns.Contains(column))
                    .Cast<DataGridColumn>()
                    .ToList();
                var fieldEndIndex = orderedColumns.FindLastIndex(column =>
                    column.SortMemberPath != "__row_number"
                    && column.SortMemberPath != "包装量"
                    && column.SortMemberPath != "装箱量"
                    && column.SortMemberPath != "打印张数"
                    && column.SortMemberPath != "拆分数量");
                var insertionIndex = fieldEndIndex < 0 ? Math.Min(4, orderedColumns.Count) : fieldEndIndex + 1;
                orderedColumns.InsertRange(insertionIndex, missingFieldColumns);
                orderedColumns.AddRange(RowsGrid.Columns.Where(column => !orderedColumns.Contains(column)));
                for (var index = 0; index < orderedColumns.Count; index++)
                {
                    orderedColumns[index].DisplayIndex = index;
                }
            }
            finally
            {
                _restoringRowsColumnOrder = false;
            }
        }

        private void RowsGrid_ColumnReordered(object sender, DataGridColumnEventArgs e)
        {
            if (_restoringRowsColumnOrder || _currentProfile == null || _currentProfile.Id <= 0) return;
            var numberColumn = RowsGrid.Columns.FirstOrDefault(column => column.SortMemberPath == "__row_number");
            var selectionColumn = RowsGrid.Columns.FirstOrDefault(column => column.SortMemberPath == "__selected");
            if ((selectionColumn != null && selectionColumn.DisplayIndex != 0)
                || (numberColumn != null && numberColumn.DisplayIndex != 1))
            {
                _restoringRowsColumnOrder = true;
                try
                {
                    if (selectionColumn != null) selectionColumn.DisplayIndex = 0;
                    if (numberColumn != null) numberColumn.DisplayIndex = 1;
                }
                finally
                {
                    _restoringRowsColumnOrder = false;
                }
            }

            var keys = RowsGrid.Columns
                .OrderBy(column => column.DisplayIndex)
                .Select(column => column.SortMemberPath)
                .Where(key => !string.IsNullOrWhiteSpace(key)
                    && !string.Equals(key, "__selected", StringComparison.Ordinal)
                    && !string.Equals(key, "__row_number", StringComparison.Ordinal))
                .Cast<string>()
                .ToList();
            _settingsService.SetRowsColumnOrder(_currentProfile.Id, keys);
        }

        private void ReplaceRowsColumnOrderKey(string oldKey, string newKey)
        {
            if (_currentProfile == null || _currentProfile.Id <= 0 || string.Equals(oldKey, newKey, StringComparison.Ordinal)) return;
            var keys = _settingsService.GetRowsColumnOrder(_currentProfile.Id)
                .Select(key => string.Equals(key, oldKey, StringComparison.Ordinal) ? newKey : key)
                .ToList();
            _settingsService.SetRowsColumnOrder(_currentProfile.Id, keys);
        }

        private void PruneRowsColumnOrder()
        {
            if (_currentProfile == null || _currentProfile.Id <= 0) return;
            var validKeys = new HashSet<string>(_currentProfile.Fields.Select(field => field.Key), StringComparer.Ordinal)
            {
                "包装量",
                "装箱量",
                "日期",
                "流水号",
                "流转张数",
                "打印张数",
                "拆分数量"
                , "装箱打印张数"
                , "装箱拆分数量"
            };
            var keys = _settingsService.GetRowsColumnOrder(_currentProfile.Id)
                .Where(validKeys.Contains)
                .ToList();
            _settingsService.SetRowsColumnOrder(_currentProfile.Id, keys);
        }

        private void CalculateButton_Click(object sender, RoutedEventArgs e)
        {
            CommitRowsGridEdit();
            RebuildLabels();
            UpdateRowSelectionHeader();
            SyncLabelGrid();
            StatusText.Text = "已完成包装拆分。";
        }

        private List<DynamicPrintLabel> RebuildLabels()
        {
            var previous = _labels.ToDictionary(x => Tuple.Create(x.SourceRow, x.LabelIndex), x => x.Quantity);
            _labels.Clear();
            foreach (var row in _currentDocument.Rows.Where(row => row.IsSelected))
            {
                foreach (var label in PackagingService.Split(row))
                {
                    if (previous.TryGetValue(Tuple.Create(label.SourceRow, label.LabelIndex), out var quantity))
                    {
                        label.Quantity = quantity;
                    }
                    _labels.Add(label);
                }
                PackagingService.UpdateSplitValues(row, _labels.ToList());
            }
            return _labels.ToList();
        }

        private List<DynamicPrintLabel> RebuildBoxLabels()
        {
            var labels = new List<DynamicPrintLabel>();
            foreach (var row in _currentDocument.Rows.Where(row => row.IsSelected))
            {
                labels.AddRange(PackagingService.SplitBox(row));
            }
            return labels;
        }

        private void RefreshDefaultRowSelection()
        {
            _selectedRow = _currentDocument.Rows.FirstOrDefault();
            if (_selectedRow != null)
            {
                PackagingService.Split(_selectedRow);
            }
        }

        private void PreviewCurrentLabel()
        {
            PrintPreviewCanvas.Children.Clear();
            if (_currentTemplate == null || _currentDocument.Rows.Count == 0) return;
            var row = GetPreviewPrintRow();
            if (row == null) return;

            var previewTemplate = TemplateService.Clone(_currentTemplate);
            PrintPreviewCanvas.Width = previewTemplate.PaperWidth;
            PrintPreviewCanvas.Height = previewTemplate.PaperHeight;

            foreach (var element in previewTemplate.Elements)
            {
                var control = CreatePreviewElementControl(element, row);
                PrintPreviewCanvas.Children.Add(control);
                Canvas.SetLeft(control, element.X);
                Canvas.SetTop(control, element.Y);
            }
        }

        private void SyncLabelGrid()
        {
            LabelsGrid.ItemsSource = null;
            LabelsGrid.ItemsSource = _labels;
            UpdateRowSelectionHeader();
        }

        private void NumberedGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            e.Row.Header = e.Row.GetIndex() + 1;
        }

        private static void RefreshRowNumbers(DataGrid grid)
        {
            foreach (var item in grid.Items)
            {
                if (grid.ItemContainerGenerator.ContainerFromItem(item) is DataGridRow row)
                {
                    row.Header = row.GetIndex() + 1;
                }
            }
        }

        private void PrintButton_Click(object sender, RoutedEventArgs e)
        {
            ClearEditorSelectionIfNotInSettings();
            if (_currentTemplate == null)
            {
                MessageBox.Show("请先选择打印模板。", "物料标签打印");
                return;
            }

            CommitRowsGridEdit();
            var labels = RebuildLabels();
            SyncLabelGrid();
            if (labels.Count == 0)
            {
                MessageBox.Show("没有可打印的拆分标签。请先导入数据，并为需要打印的行填写有效包装量。", "物料标签打印");
                return;
            }

            PreviewCurrentLabel();
            try
            {
                new PrintService().Print(
                    _currentTemplate,
                    labels,
                    _settingsService.GetSavedPrinterDevMode,
                    _settingsService.ClearPrinterDevMode);
                StatusText.Text = "打印任务已提交到打印机。";
            }
            catch (Exception ex)
            {
                StatusText.Text = "打印失败：" + ex.Message;
                MessageBox.Show(StatusText.Text, "物料标签打印", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void PrintBoxButton_Click(object sender, RoutedEventArgs e)
        {
            ClearEditorSelectionIfNotInSettings();
            if (_currentTemplate == null)
            {
                MessageBox.Show("请先选择打印模板。", "物料标签打印");
                return;
            }

            CommitRowsGridEdit();
            var labels = RebuildBoxLabels();
            if (labels.Count == 0)
            {
                MessageBox.Show("没有可打印的装箱拆分标签，请先填写有效装箱量。", "物料标签打印");
                return;
            }

            try
            {
                new PrintService().Print(
                    _currentTemplate,
                    labels,
                    _settingsService.GetSavedPrinterDevMode,
                    _settingsService.ClearPrinterDevMode);
                StatusText.Text = "装箱量打印任务已提交到打印机。";
            }
            catch (Exception ex)
            {
                StatusText.Text = "装箱量打印失败：" + ex.Message;
                MessageBox.Show(StatusText.Text, "物料标签打印", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void CommitRowsGridEdit()
        {
            RowsGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            RowsGrid.CommitEdit(DataGridEditingUnit.Row, true);
        }

        private void RowsGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_isClosing) return;
                if (e.Row.Item is DynamicOrderRow row)
                {
                    var key = e.Column?.SortMemberPath;
                    if (key == "包装量" || key == "数量")
                    {
                        _labels.Clear();
                    }
                    PackagingService.Split(row);
                    PackagingService.SplitBox(row);
                }
                RebuildLabels();
                SyncLabelGrid();
                PreviewCurrentLabel();
            }));
        }

        private void LabelsGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_isClosing || e.Row.Item is not DynamicPrintLabel label) return;
                if (e.EditingElement is TextBox textBox
                    && (!decimal.TryParse(textBox.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var quantity)
                        && !decimal.TryParse(textBox.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out quantity)
                        || quantity < 0))
                {
                    MessageBox.Show("拆分数量必须是非负数字。", "物料标签打印", MessageBoxButton.OK, MessageBoxImage.Information);
                    RebuildLabels();
                    SyncLabelGrid();
                    return;
                }

                if (e.EditingElement is TextBox valueBox)
                {
                    label.Quantity = decimal.Parse(valueBox.Text, NumberStyles.Number, CultureInfo.CurrentCulture);
                }

                PackagingService.UpdateSplitValues(label.SourceRow, _labels.ToList());
                PreviewCurrentLabel();
            }));
        }

        private void RowsGrid_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            // 包装量是高频修改字段，单击即进入编辑并全选，便于直接输入新数值。
            if (e.ChangedButton != MouseButton.Left || e.OriginalSource is not DependencyObject source)
            {
                return;
            }

            var cell = FindVisualParent<DataGridCell>(source);
            if ((cell?.Column?.SortMemberPath != "包装量" && cell?.Column?.SortMemberPath != "装箱量") || cell.DataContext is not DynamicOrderRow row)
            {
                return;
            }

            RowsGrid.CurrentCell = new DataGridCellInfo(row, cell.Column);
            RowsGrid.BeginEdit();
            e.Handled = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_isClosing) return;
                if (FindVisualChild<TextBox>(cell) is { } textBox)
                {
                    textBox.Focus();
                    textBox.SelectAll();
                }
            }), System.Windows.Threading.DispatcherPriority.Input);
        }

        private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            {
                var child = VisualTreeHelper.GetChild(parent, index);
                if (child is T value) return value;
                if (FindVisualChild<T>(child) is { } nested) return nested;
            }

            return null;
        }

        private void RowsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _selectedRow = RowsGrid.SelectedItem as DynamicOrderRow;
            PreviewCurrentLabel();
        }

        private void RowsGrid_SelectedCellsChanged(object sender, SelectedCellsChangedEventArgs e)
        {
            UpdateRowSelectionHeader();
        }

        private void UpdateRowSelectionHeader()
        {
            var column = RowsGrid.Columns.FirstOrDefault(x => x.SortMemberPath == "__selected");
            if (column == null) return;
            var header = new CheckBox
            {
                IsThreeState = true,
                // 表头复选框与行复选框使用同一套标准外观，避免继承页面的自定义主题。
                Style = CreateSelectionCheckBoxStyle(),
                IsChecked = _currentDocument.Rows.Count == 0 ? false :
                    _currentDocument.Rows.All(x => x.IsSelected) ? true :
                    _currentDocument.Rows.Any(x => x.IsSelected) ? (bool?)null : false
            };
            header.Checked += (_, __) => SetAllRowsSelected(true);
            header.Unchecked += (_, __) => SetAllRowsSelected(false);
            header.Indeterminate += (_, __) => { };
            column.Header = header;
        }

        private static Style CreateSelectionCheckBoxStyle()
        {
            var style = new Style(typeof(CheckBox));
            style.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center));
            style.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
            return style;
        }

        private void SetAllRowsSelected(bool selected)
        {
            foreach (var row in _currentDocument.Rows) row.IsSelected = selected;
            RebuildLabels();
            SyncLabelGrid();
            UpdateRowSelectionHeader();
        }

        private void RowsGrid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            var source = e.OriginalSource as DependencyObject;
            var header = FindVisualParent<DataGridColumnHeader>(source);
            if (header != null)
            {
                e.Handled = false;
                return;
            }

            var row = FindVisualParent<DataGridRow>(source);
            if (row == null)
            {
                RowsGrid.SelectedItem = null;
                return;
            }

            row.Focus();
            row.IsSelected = true;
            RowsGrid.SelectedItem = row.Item;
            _selectedRow = row.Item as DynamicOrderRow;
        }

        private void RowsGrid_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var source = e.OriginalSource as DependencyObject;
            RowsGrid.ContextMenu = FindVisualParent<DataGridColumnHeader>(source) != null
                ? CreateRowsHeaderContextMenu()
                : CreateRowsBodyContextMenu();
        }

        private ContextMenu CreateRowsHeaderContextMenu()
        {
            return Ui.ContextMenuFactory.CreateRowsHeaderMenu(AddRowsFieldMenuItem_Click);
        }

        private ContextMenu CreateRowsBodyContextMenu()
        {
            return Ui.ContextMenuFactory.CreateRowsBodyMenu(AddRowsRowMenuItem_Click, DeleteRowsRowMenuItem_Click);
        }

        private void AddRowsFieldMenuItem_Click(object sender, RoutedEventArgs e)
        {
            AddFieldToCurrentProfile(focusProfileGrid: false);
        }

        private void AddRowsRowMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var row = CreateEmptyRowForCurrentProfile();
            _currentDocument.Rows.Add(row);
            row.IsSelected = true;
            RowsGrid.ItemsSource = _currentDocument.Rows;
            RowsGrid.SelectedItem = row;
            RowsGrid.ScrollIntoView(row);
            RefreshRowNumbers(RowsGrid);
            PreviewCurrentLabel();

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_isClosing) return;
                var firstEditableColumn = RowsGrid.Columns.FirstOrDefault(column => !column.IsReadOnly);
                if (firstEditableColumn == null) return;
                RowsGrid.CurrentCell = new DataGridCellInfo(row, firstEditableColumn);
                RowsGrid.BeginEdit();
            }));
        }

        private void DeleteRowsRowMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (RowsGrid.SelectedItem is not DynamicOrderRow row) return;
            _currentDocument.Rows.Remove(row);
            if (ReferenceEquals(_selectedRow, row))
            {
                _selectedRow = _currentDocument.Rows.FirstOrDefault();
            }

            RefreshRowNumbers(RowsGrid);
            RebuildLabels();
            UpdateRowSelectionHeader();
            SyncLabelGrid();
            RefreshProfileFieldsView();
            PreviewCurrentLabel();
        }

        private void RowsGrid_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                RowsGrid.CommitEdit(DataGridEditingUnit.Cell, true);
                RowsGrid.MoveFocus(new TraversalRequest(FocusNavigationDirection.Down));
                return;
            }

            if (e.Key == Key.Up || e.Key == Key.Down || e.Key == Key.Left || e.Key == Key.Right)
            {
                RowsGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            }
        }

        private DynamicOrderRow? GetPreviewPrintRow()
        {
            if (_selectedRow == null) return _currentDocument.Rows.FirstOrDefault() ?? _designPreviewRow;
            var labels = _labels.Where(label => ReferenceEquals(label.SourceRow, _selectedRow)).ToList();
            if (labels.Count == 0)
            {
                labels = PackagingService.Split(_selectedRow).ToList();
            }
            if (labels.Count == 0) return _selectedRow;
            return PrintService.CreatePrintRow(labels[0]);
        }

        private static void SetPackageQuantity(DynamicOrderRow row, int quantity)
        {
            row.包装量 = quantity;
        }
    }
}
