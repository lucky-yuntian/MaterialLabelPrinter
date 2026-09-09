using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using MaterialLabelPrinter.App.Models;
using MaterialLabelPrinter.App.Services;

namespace MaterialLabelPrinter.External
{
    public partial class MainWindow : Window
    {
        private readonly GenericExcelParser _excelParser = new GenericExcelParser();
        private readonly ObservableCollection<DynamicPrintLabel> _labels = new ObservableCollection<DynamicPrintLabel>();
        private FieldProfile? _profile;
        private LabelTemplate? _template;
        private DynamicOrderDocument _document = new DynamicOrderDocument();
        private DynamicOrderRow? _selectedRow;

        public MainWindow()
        {
            InitializeComponent();
            TryLoadDefaultConfiguration();
        }

        private void TryLoadDefaultConfiguration()
        {
            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MaterialLabelPrinter.External.mlpconfig");
            if (File.Exists(path)) TryLoadConfiguration(path);
        }

        private void LoadConfigurationButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Filter = "物料标签外发配置 (*.mlpconfig)|*.mlpconfig|所有文件 (*.*)|*.*",
                DefaultExt = ".mlpconfig",
                Title = "加载外发配置"
            };
            if (dialog.ShowDialog() == true) TryLoadConfiguration(dialog.FileName);
        }

        private void TryLoadConfiguration(string path)
        {
            try
            {
                var package = PrintConfigurationPackageService.Load(path);
                _profile = PrintConfigurationPackageService.CreateProfile(package);
                _template = PrintConfigurationPackageService.CreateTemplate(package);
                _document = new DynamicOrderDocument();
                _selectedRow = null;
                _labels.Clear();
                RowsGrid.ItemsSource = _document.Rows;
                BuildRowsColumns();
                PrintPreviewCanvas.Children.Clear();
                ProfileNameText.Text = _profile.Name;
                TemplateNameText.Text = _template.Name;
                ConfigurationPathText.Text = path;
                ParseInfoText.Text = "配置已加载，可导入订单。包装量需要在表格中填写。";
                LabelSummaryText.Text = "";
                ImportButton.IsEnabled = true;
                PrintButton.IsEnabled = false;
                StatusText.Text = "配置加载成功。";
            }
            catch (Exception ex)
            {
                ClearConfigurationState();
                StatusText.Text = "配置加载失败。";
                MessageBox.Show("加载外发配置失败：" + ex.Message, "物料标签打印", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ClearConfigurationState()
        {
            _profile = null;
            _template = null;
            _document = new DynamicOrderDocument();
            _selectedRow = null;
            _labels.Clear();
            RowsGrid.ItemsSource = _document.Rows;
            RowsGrid.Columns.Clear();
            PrintPreviewCanvas.Children.Clear();
            ProfileNameText.Text = "未加载";
            TemplateNameText.Text = "未加载";
            ConfigurationPathText.Text = "";
            ParseInfoText.Text = "";
            LabelSummaryText.Text = "";
            ImportButton.IsEnabled = false;
            PrintButton.IsEnabled = false;
        }

        private void ImportButton_Click(object sender, RoutedEventArgs e)
        {
            if (_profile == null) return;
            var dialog = new OpenFileDialog
            {
                Filter = "Excel files (*.xls;*.xlsx)|*.xls;*.xlsx|All files (*.*)|*.*",
                Title = "选择采购订单 Excel"
            };
            if (dialog.ShowDialog() == true) ImportExcel(dialog.FileName);
        }

        private void ImportExcel(string path)
        {
            try
            {
                if (_profile == null) return;
                _document = _excelParser.Parse(path, _profile);
                foreach (var row in _document.Rows)
                {
                    row.ApplyGeneratedDefaults();
                }
                _selectedRow = _document.Rows.FirstOrDefault();
                RowsGrid.ItemsSource = _document.Rows;
                BuildRowsColumns();
                RebuildLabels();
                ParseInfoText.Text = _document.ParseMessage + " 包装量已按数量初始化，可直接单击修改。";
                StatusText.Text = Path.GetFileName(path) + " 已导入。";
                RefreshPreview();
            }
            catch (Exception ex)
            {
                MessageBox.Show("导入失败：" + ex.Message, "物料标签打印", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BuildRowsColumns()
        {
            RowsGrid.Columns.Clear();
            RowsGrid.Columns.Add(new DataGridTextColumn
            {
                Header = "序号",
                IsReadOnly = true,
                Width = DataGridLength.Auto,
                MinWidth = 48,
                Binding = new Binding
                {
                    RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(DataGridRow), 1),
                    Path = new PropertyPath("Header")
                }
            });
            RowsGrid.Columns.Add(CreatePackageColumn());
            if (_profile == null) return;
            foreach (var field in _profile.Fields.OrderBy(x => x.SortOrder))
            {
                RowsGrid.Columns.Add(CreateColumn(
                    string.IsNullOrWhiteSpace(field.DisplayName) ? field.Key : field.DisplayName,
                    "Values[" + field.Key + "]",
                    true,
                    110));
            }
            RowsGrid.Columns.Add(CreateColumn("日期", "日期", false, 72));
            RowsGrid.Columns.Add(CreateColumn("流水号", "流水号", false, 72));
            RowsGrid.Columns.Add(CreateColumn("流转张数", "流转张数", true, 88));
            RowsGrid.Columns.Add(CreateColumn("打印张数", "打印张数", true, 82));
            RowsGrid.Columns.Add(CreateColumn("拆分数量", "拆分数量", true, 120));
        }

        private DataGridTextColumn CreatePackageColumn()
        {
            var column = CreateColumn("包装量", "包装量", false, 82);
            var style = new Style(typeof(TextBlock), (Style)Application.Current.FindResource("GridCellTextBlockStyle"));
            style.Setters.Add(new Setter(TextBlock.ForegroundProperty, new SolidColorBrush(Color.FromRgb(37, 99, 235))));
            style.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.Bold));
            column.ElementStyle = style;
            return column;
        }

        private static DataGridTextColumn CreateColumn(string header, string path, bool readOnly, double minWidth)
        {
            return new DataGridTextColumn
            {
                Header = header,
                Binding = new Binding(path)
                {
                    Mode = readOnly ? BindingMode.OneWay : BindingMode.TwoWay,
                    UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                },
                IsReadOnly = readOnly,
                Width = DataGridLength.Auto,
                MinWidth = minWidth,
                ElementStyle = (Style)Application.Current.FindResource("GridCellTextBlockStyle"),
                EditingElementStyle = (Style)Application.Current.FindResource("GridEditingTextBoxStyle")
            };
        }

        private void RowsGrid_LoadingRow(object sender, DataGridRowEventArgs e) => e.Row.Header = e.Row.GetIndex() + 1;

        private void RowsGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                RebuildLabels();
                RefreshPreview();
            }));
        }

        private void RowsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _selectedRow = RowsGrid.SelectedItem as DynamicOrderRow;
            RefreshPreview();
        }

        private void RowsGrid_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            // 外发版与主程序保持相同的包装量快捷编辑行为。
            if (e.ChangedButton != MouseButton.Left || e.OriginalSource is not DependencyObject source)
            {
                return;
            }

            var cell = FindVisualParent<DataGridCell>(source);
            if (cell?.Column?.SortMemberPath != "包装量" || cell.DataContext is not DynamicOrderRow row)
            {
                return;
            }

            RowsGrid.CurrentCell = new DataGridCellInfo(row, cell.Column);
            RowsGrid.BeginEdit();
            e.Handled = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (FindVisualChild<TextBox>(cell) is { } textBox)
                {
                    textBox.Focus();
                    textBox.SelectAll();
                }
            }), System.Windows.Threading.DispatcherPriority.Input);
        }

        private static T? FindVisualParent<T>(DependencyObject? source) where T : DependencyObject
        {
            for (var current = source; current != null; current = VisualTreeHelper.GetParent(current))
            {
                if (current is T value) return value;
            }

            return null;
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

        private void RebuildLabels()
        {
            _labels.Clear();
            foreach (var row in _document.Rows)
            {
                foreach (var label in PackagingService.Split(row)) _labels.Add(label);
            }

            PrintButton.IsEnabled = _profile != null && _template != null && _document.Rows.Count > 0
                && _document.Rows.All(row => row.包装量.HasValue && row.包装量.Value > 0)
                && _labels.Count > 0;
            LabelSummaryText.Text = _labels.Count == 0 ? "" : "可打印 " + _labels.Count + " 张标签。";
        }

        private void RefreshPreview()
        {
            PrintPreviewCanvas.Children.Clear();
            if (_template == null) return;
            var row = _selectedRow ?? _document.Rows.FirstOrDefault();
            if (row == null) return;
            var labels = PackagingService.Split(row);
            var previewRow = labels.Count > 0 ? PrintService.CreatePrintRow(labels[0]) : row;
            var canvas = PrintService.CreatePreviewVisual(_template, previewRow);
            PrintPreviewCanvas.Width = _template.PaperWidth;
            PrintPreviewCanvas.Height = _template.PaperHeight;
            foreach (var child in canvas.Children.OfType<FrameworkElement>().ToList())
            {
                canvas.Children.Remove(child);
                PrintPreviewCanvas.Children.Add(child);
            }
        }

        private void PrintButton_Click(object sender, RoutedEventArgs e)
        {
            if (_template == null) return;
            RowsGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            RowsGrid.CommitEdit(DataGridEditingUnit.Row, true);
            RebuildLabels();
            if (_labels.Count == 0 || _document.Rows.Any(row => !row.包装量.HasValue || row.包装量 <= 0))
            {
                MessageBox.Show("请为所有订单行填写有效包装量。", "物料标签打印", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            try
            {
                new PrintService().Print(_template, _labels);
                StatusText.Text = "打印任务已提交到打印机。";
            }
            catch (Exception ex)
            {
                StatusText.Text = "打印失败：" + ex.Message;
                MessageBox.Show(StatusText.Text, "物料标签打印", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
