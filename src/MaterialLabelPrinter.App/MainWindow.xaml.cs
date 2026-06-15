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
    public partial class MainWindow : Window
    {
        private const double DipsPerMm = 96.0 / 25.4;

        private readonly FieldProfileService _fieldProfileService = new FieldProfileService();
        private readonly TemplateService _templateService = new TemplateService();
        private readonly AppSettingsService _settingsService = new AppSettingsService();
        private readonly GenericExcelParser _excelParser = new GenericExcelParser();
        private readonly ObservableCollection<DynamicPrintLabel> _labels = new ObservableCollection<DynamicPrintLabel>();
        private readonly ObservableCollection<FrameworkElement> _canvasElements = new ObservableCollection<FrameworkElement>();
        private readonly ObservableCollection<TemplateContentPart> _currentContentParts = new ObservableCollection<TemplateContentPart>();
        private readonly ObservableCollection<FieldDefinitionConfig> _visibleProfileFields = new ObservableCollection<FieldDefinitionConfig>();
        private readonly HashSet<string> _forceVisibleFieldKeys = new HashSet<string>(StringComparer.Ordinal);

        private ObservableCollection<FieldProfile> _profiles = new ObservableCollection<FieldProfile>();
        private ObservableCollection<LabelTemplate> _templates = new ObservableCollection<LabelTemplate>();
        private FieldProfile? _currentProfile;
        private LabelTemplate? _currentTemplate;
        private DynamicOrderDocument _currentDocument = new DynamicOrderDocument();
        private DynamicOrderRow? _selectedRow;
        private TemplateElement? _selectedElement;
        private FrameworkElement? _dragElement;
        private FrameworkElement? _resizeElement;
        private Thumb? _resizeThumb;
        private string _resizeDirection = "";
        private Rect _dragStart;
        private Rect _resizeStart;
        private Point _dragStartMouse;
        private Point _resizeStartMouse;
        private int _updatingUiDepth;
        private bool _isDraggingElement;
        private bool _isResizingElement;
        private bool _syncingProfileSelection;
        private bool _syncingTemplateSelection;
        private bool _syncingNavigation;
        private bool _profileCardCollapsed;
        private bool _templateCardCollapsed;
        private bool _elementCardCollapsed;
        private FieldDefinitionConfig? _profileFieldContextTarget;
        private string _editingProfileFieldKey = "";
        private string _editingProfileFieldDisplayName = "";
        private TemplateContentPart? _selectedContentPart;
        private readonly DynamicOrderRow _designPreviewRow = CreateDesignPreviewRow();

        private bool IsUpdatingUi => _updatingUiDepth > 0;

        private void BeginUiUpdate()
        {
            _updatingUiDepth++;
        }

        private void EndUiUpdate()
        {
            if (_updatingUiDepth > 0)
            {
                _updatingUiDepth--;
            }
        }

        public MainWindow()
        {
            InitializeComponent();
            Title = $"物料标签打印 - Debug {File.GetLastWriteTime(System.Reflection.Assembly.GetExecutingAssembly().Location):yyyy-MM-dd HH:mm}";
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            FontFamilyCombo.ItemsSource = Fonts.SystemFontFamilies.Select(x => x.Source).OrderBy(x => x).ToList();
            FontFamilyCombo.SelectedItem = "Microsoft YaHei UI";
            BeginUiUpdate();
            try
            {
                RowsHideEmptyFieldsCheckBox.IsChecked = _settingsService.HideEmptyFieldsInRows;
                ProfileHideEmptyFieldsCheckBox.IsChecked = _settingsService.HideEmptyFieldsInProfile;
                HideEmptyFieldsCheckBox.IsChecked = _settingsService.HideEmptyFieldsInProfile;
            }
            finally
            {
                EndUiUpdate();
            }
            LoadInitialData();
            ShowHomeTab();
            ApplySettingsCardLayout();
            ApplyGridTextTrimmingStyles();
            SyncNavigationSelection();
        }

        private void LoadInitialData()
        {
            _profiles = _fieldProfileService.LoadProfiles();
            _templates = _templateService.LoadTemplates();
            SettingsProfileCombo.ItemsSource = _profiles;
            PrintProfileCombo.ItemsSource = _profiles;
            SettingsTemplateCombo.ItemsSource = _templates;
            PrintTemplateCombo.ItemsSource = _templates;

            var defaultProfile = _profiles.FirstOrDefault(x => x.IsDefault) ?? _profiles.FirstOrDefault();
            SelectProfile(defaultProfile);
            SelectTemplate(_templates.FirstOrDefault(x => x.IsDefault) ?? _templates.FirstOrDefault());
            SyncTemplateEditor();
        }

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
                new FieldDefinition("打印张数", "打印张数", "标签张数", "4"),
                new FieldDefinition("拆分数量", "拆分数量", "每张标签数量列表", "300,300,300,100"),
                new FieldDefinition("本张数量", "本张数量", "当前标签数量", "300"),
                new FieldDefinition("总数量", "总数量", "原始总数量", "1000"),
                new FieldDefinition("标签序号", "标签序号", "当前标签序号", "1"),
                new FieldDefinition("标签总张数", "标签总张数", "当前明细标签总张数", "4")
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

        private void SelectTemplate(LabelTemplate? template)
        {
            if (template == null) return;
            var selectedTemplate = _templates.FirstOrDefault(x => x.Id == template.Id) ?? template;
            _syncingTemplateSelection = true;
            _currentTemplate = selectedTemplate;
            try
            {
                SettingsTemplateCombo.SelectedItem = selectedTemplate;
                PrintTemplateCombo.SelectedItem = selectedTemplate;
                TemplateNameBox.Text = selectedTemplate.Name;
                TemplatePrintWidthBox.Text = selectedTemplate.PrintWidthMm.ToString("0.##", CultureInfo.InvariantCulture);
                TemplatePrintHeightBox.Text = selectedTemplate.PrintHeightMm.ToString("0.##", CultureInfo.InvariantCulture);
            }
            finally
            {
                _syncingTemplateSelection = false;
            }

            ApplyTemplateCanvasSize(selectedTemplate);
            RenderTemplateEditor();
            PreviewCurrentLabel();
        }

        private void RenderTemplateEditor()
        {
            EditorCanvas.Children.Clear();
            _canvasElements.Clear();
            if (_currentTemplate == null) return;

            foreach (var element in _currentTemplate.Elements)
            {
                var control = CreateElementControl(element);
                AddCanvasElement(control, element);
            }
            HighlightSelectedElement();
        }

        private void ApplyTemplateCanvasSize(LabelTemplate template)
        {
            var width = MmToDip(template.PrintWidthMm > 0 ? template.PrintWidthMm : 100);
            var height = MmToDip(template.PrintHeightMm > 0 ? template.PrintHeightMm : 70);
            width = Math.Max(12, width);
            height = Math.Max(12, height);

            template.PaperWidth = width;
            template.PaperHeight = height;

            EditorSurface.Width = width;
            EditorSurface.Height = height;
            EditorCanvas.Width = width;
            EditorCanvas.Height = height;
            AdornerCanvas.Width = width;
            AdornerCanvas.Height = height;
            GuideCanvas.Width = width;
            GuideCanvas.Height = height;
            VerticalGuide.Y2 = height;
            HorizontalGuide.X2 = width;
            PrintPreviewCanvas.Width = width;
            PrintPreviewCanvas.Height = height;

            foreach (var element in template.Elements)
            {
                ClampElementBounds(element);
            }
        }

        private FrameworkElement CreateElementControl(TemplateElement element)
        {
            FrameworkElement control;
            if (element.ElementType == TemplateElementType.Text)
            {
                control = new Border
                {
                    Width = element.Width,
                    Height = element.Height,
                    BorderBrush = Brushes.Transparent,
                    BorderThickness = new Thickness(2),
                    Background = Brushes.Transparent,
                    Child = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap }
                };
            }
            else
            {
                control = new Border
                {
                    Width = element.Width,
                    Height = element.Height,
                    BorderBrush = Brushes.Transparent,
                    BorderThickness = new Thickness(2),
                    Background = Brushes.Transparent,
                    Child = new Image { Stretch = Stretch.Uniform }
                };
            }

            control.Tag = element;
            control.Cursor = Cursors.SizeAll;
            control.MouseLeftButtonDown += Element_MouseLeftButtonDown;
            control.MouseMove += Element_MouseMove;
            control.MouseLeftButtonUp += Element_MouseLeftButtonUp;
            control.MouseRightButtonDown += Element_MouseRightButtonDown;
            ApplyElementContent(control, element, GetEditorPreviewRow());
            return control;
        }

        private FrameworkElement CreatePreviewElementControl(TemplateElement element, DynamicOrderRow? row)
        {
            var copy = TemplateService.Clone(element);
            FrameworkElement control;
            if (copy.ElementType == TemplateElementType.Text)
            {
                control = new Border
                {
                    Width = copy.Width,
                    Height = copy.Height,
                    Background = Brushes.Transparent,
                    Child = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap }
                };
            }
            else
            {
                control = new Border
                {
                    Width = copy.Width,
                    Height = copy.Height,
                    Background = Brushes.Transparent,
                    Child = new Image { Stretch = Stretch.Uniform }
                };
            }

            control.IsHitTestVisible = false;
            ApplyElementContent(control, copy, row);
            return control;
        }

        private void AddCanvasElement(FrameworkElement control, TemplateElement element)
        {
            EditorCanvas.Children.Add(control);
            _canvasElements.Add(control);
            Canvas.SetLeft(control, element.X);
            Canvas.SetTop(control, element.Y);
        }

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
                _currentDocument = _excelParser.Parse(fileName, _currentProfile);
                RowsGrid.ItemsSource = _currentDocument.Rows;
                RebuildRowsGridColumns();
                RefreshProfileFieldsView();
                ParseInfoText.Text = _currentDocument.ParseMessage;
                StatusText.Text = Path.GetFileName(fileName) + " 已导入。";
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

            RowsGrid.Columns.Add(CreateTextColumn(
                "序号",
                new System.Windows.Data.Binding
                {
                    RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(DataGridRow), 1),
                    Path = new PropertyPath("Header")
                },
                isReadOnly: true,
                minWidth: 44));

            foreach (var field in _currentProfile.Fields.OrderBy(x => x.SortOrder))
            {
                if (ShouldHideField(field))
                {
                    continue;
                }

                RowsGrid.Columns.Add(CreateTextColumn(
                    string.IsNullOrWhiteSpace(field.DisplayName) ? field.Key : field.DisplayName,
                    new System.Windows.Data.Binding($"Values[{field.Key}]")
                    {
                        Mode = System.Windows.Data.BindingMode.TwoWay,
                        UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged
                    },
                    isReadOnly: false,
                    minWidth: 72,
                    maxWidth: 360));
            }

            RowsGrid.Columns.Add(CreateTextColumn(
                "包装量",
                new System.Windows.Data.Binding("包装量")
                {
                    Mode = System.Windows.Data.BindingMode.TwoWay,
                    UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged
                },
                isReadOnly: false,
                minWidth: 80));
            RowsGrid.Columns.Add(CreateTextColumn("打印张数", new System.Windows.Data.Binding("打印张数"), isReadOnly: true, minWidth: 80));
            RowsGrid.Columns.Add(CreateTextColumn("拆分数量", new System.Windows.Data.Binding("拆分数量"), isReadOnly: true, minWidth: 120));
        }

        private DataGridTextColumn CreateTextColumn(string header, System.Windows.Data.BindingBase binding, bool isReadOnly, double minWidth, double? maxWidth = null)
        {
            var column = new DataGridTextColumn
            {
                Header = header,
                Binding = binding,
                IsReadOnly = isReadOnly,
                Width = DataGridLength.Auto,
                MinWidth = minWidth,
                CanUserResize = true,
                ElementStyle = (Style)FindResource("GridCellTextBlockStyle"),
                EditingElementStyle = (Style)FindResource("GridEditingTextBoxStyle")
            };
            if (maxWidth.HasValue)
            {
                column.MaxWidth = maxWidth.Value;
            }

            return column;
        }

        private void ApplyGridTextTrimmingStyles()
        {
            ApplyGridTextTrimmingStyle(RowsGrid);
            ApplyGridTextTrimmingStyle(LabelsGrid);
            ApplyGridTextTrimmingStyle(ProfileFieldsGrid);
            ApplyGridTextTrimmingStyle(ContentPartsGrid);
        }

        private void ApplyGridTextTrimmingStyle(DataGrid grid)
        {
            if (FindResource("GridCellTextBlockStyle") is not Style style) return;
            var editingStyle = FindResource("GridEditingTextBoxStyle") as Style;
            foreach (var column in grid.Columns.OfType<DataGridTextColumn>())
            {
                column.ElementStyle = style;
                if (editingStyle != null)
                {
                    column.EditingElementStyle = editingStyle;
                }
            }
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

        private void EnsureRowsGridForCurrentProfile()
        {
            RowsGrid.ItemsSource = _currentDocument.Rows;
            RebuildRowsGridColumns();
        }

        private void RebuildRowsGridColumns()
        {
            RowsGrid.Columns.Clear();
            BuildDynamicColumns();
            ApplyGridTextTrimmingStyle(RowsGrid);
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
            if (_currentProfile != null)
            {
                foreach (var field in _currentProfile.Fields)
                {
                    row[field.Key] = "";
                }
            }

            return row;
        }

        private void CalculateButton_Click(object sender, RoutedEventArgs e)
        {
            RebuildLabels();
            SyncLabelGrid();
            StatusText.Text = "已完成包装拆分。";
        }

        private List<DynamicPrintLabel> RebuildLabels()
        {
            _labels.Clear();
            foreach (var row in _currentDocument.Rows)
            {
                foreach (var label in PackagingService.Split(row))
                {
                    _labels.Add(label);
                }
            }
            return _labels.ToList();
        }

        private void PreviewCurrentLabel()
        {
            PrintPreviewCanvas.Children.Clear();
            if (_currentTemplate == null || _currentDocument.Rows.Count == 0) return;
            PrintPreviewCanvas.Width = _currentTemplate.PaperWidth;
            PrintPreviewCanvas.Height = _currentTemplate.PaperHeight;
            var row = GetPreviewPrintRow();
            if (row == null) return;

            foreach (var element in _currentTemplate.Elements)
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

            var labels = RebuildLabels();
            if (labels.Count == 0)
            {
                MessageBox.Show("没有可打印的拆分标签。请先导入数据，并为需要打印的行填写有效包装量。", "物料标签打印");
                return;
            }

            PreviewCurrentLabel();
            new PrintService().Print(_currentTemplate, labels);
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            RootTabs.SelectedIndex = 1;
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
                RecordsNavButton.IsChecked = RootTabs.SelectedIndex == 2;
                HelpNavButton.IsChecked = RootTabs.SelectedIndex == 3;
                AboutNavButton.IsChecked = RootTabs.SelectedIndex == 4;
            }
            finally
            {
                _syncingNavigation = false;
            }
        }

        private void RowsGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (e.Row.Item is DynamicOrderRow row)
                {
                    PackagingService.Split(row);
                }
                PreviewCurrentLabel();
            }));
        }

        private void RowsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _selectedRow = RowsGrid.SelectedItem as DynamicOrderRow;
            PreviewCurrentLabel();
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
            var menu = new ContextMenu();
            var addField = new MenuItem { Header = "新增字段" };
            addField.Click += AddRowsFieldMenuItem_Click;
            menu.Items.Add(addField);
            return menu;
        }

        private ContextMenu CreateRowsBodyContextMenu()
        {
            var menu = new ContextMenu();
            var addRow = new MenuItem { Header = "新增行" };
            addRow.Click += AddRowsRowMenuItem_Click;
            menu.Items.Add(addRow);

            var deleteRow = new MenuItem { Header = "删除行" };
            deleteRow.Click += DeleteRowsRowMenuItem_Click;
            menu.Items.Add(deleteRow);
            return menu;
        }

        private void AddRowsFieldMenuItem_Click(object sender, RoutedEventArgs e)
        {
            AddFieldToCurrentProfile(focusProfileGrid: false);
        }

        private void AddRowsRowMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var row = CreateEmptyRowForCurrentProfile();
            _currentDocument.Rows.Add(row);
            RowsGrid.ItemsSource = _currentDocument.Rows;
            RowsGrid.SelectedItem = row;
            RowsGrid.ScrollIntoView(row);
            RefreshRowNumbers(RowsGrid);
            PreviewCurrentLabel();

            Dispatcher.BeginInvoke(new Action(() =>
            {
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
            SyncLabelGrid();
            RefreshProfileFieldsView();
            PreviewCurrentLabel();
        }

        private void ContentPartsGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                SaveCurrentContentParts();
                if (_selectedElement != null)
                {
                    RefreshSelectedElementVisual();
                    DrawSelectionAdorner();
                }
            }));
        }

        private void ContentPartsGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            NumberedGrid_LoadingRow(sender, e);
            var menu = new ContextMenu();
            var item = new MenuItem
            {
                Header = "删除片段",
                DataContext = e.Row.Item
            };
            item.Click += DeleteContentPartFromMenu_Click;
            menu.Items.Add(item);
            e.Row.ContextMenu = menu;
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
            var menu = new ContextMenu();

            var addField = new MenuItem { Header = "新增字段" };
            addField.Click += AddProfileFieldMenuItem_Click;
            menu.Items.Add(addField);

            if (row != null)
            {
                var deleteField = new MenuItem { Header = "删除字段" };
                deleteField.Click += DeleteProfileFieldMenuItem_Click;
                menu.Items.Add(deleteField);
            }

            ProfileFieldsGrid.ContextMenu = menu;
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
                if (e.Row.Item is FieldDefinitionConfig field)
                {
                    SyncEditedProfileField(field, _editingProfileFieldKey, _editingProfileFieldDisplayName);
                }

                RefreshFieldBindingsAfterProfileChange();
            }));
        }

        private void ContentPartsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsUpdatingUi) return;
            _selectedContentPart = ContentPartsGrid.SelectedItem as TemplateContentPart;
            SyncContentPartPropertyUi(_selectedContentPart);
            if (_selectedElement != null)
            {
                SyncFontPropertyUi(_selectedElement);
            }
        }

        private void SyncContentPartPropertyUi(TemplateContentPart? part)
        {
            BeginUiUpdate();
            try
            {
                FieldPartEditorPanel.Visibility = Visibility.Collapsed;
                FixedTextPartEditorPanel.Visibility = Visibility.Collapsed;
                if (part == null) return;

                if (part.PartType == TemplateContentPartType.Field)
                {
                    FieldPartEditorPanel.Visibility = Visibility.Visible;
                    FieldCombo.SelectedValue = part.Value;
                }
                else if (part.PartType == TemplateContentPartType.FixedText)
                {
                    FixedTextPartEditorPanel.Visibility = Visibility.Visible;
                    FixedTextBox.Text = part.Value;
                }
            }
            finally
            {
                EndUiUpdate();
            }
        }

        private void SyncFontPropertyUi(TemplateElement model)
        {
            BeginUiUpdate();
            try
            {
                GlobalFontStyleCheckBox.IsChecked = model.UseGlobalFontStyle;
                var usePartStyle = model.ElementType == TemplateElementType.Text && !model.UseGlobalFontStyle;
                var part = usePartStyle ? _selectedContentPart : null;
                var partFontFamily = part?.FontFamily;
                var partForeground = part?.Foreground;
                FontFamilyCombo.SelectedItem = !string.IsNullOrWhiteSpace(partFontFamily) ? partFontFamily : model.FontFamily;
                FontSizeBox.Text = (part != null && part.FontSize > 0 ? part.FontSize : model.FontSize).ToString(CultureInfo.InvariantCulture);
                BoldCheckBox.IsChecked = part?.IsBold ?? model.IsBold;
                ItalicCheckBox.IsChecked = part?.IsItalic ?? model.IsItalic;
                ForegroundBox.Text = !string.IsNullOrWhiteSpace(partForeground) ? partForeground : model.Foreground;
            }
            finally
            {
                EndUiUpdate();
            }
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

        private void SettingsTemplateCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingTemplateSelection) return;
            if (SettingsTemplateCombo.SelectedItem is LabelTemplate template)
            {
                SelectTemplate(template);
            }
        }

        private void PrintTemplateCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingTemplateSelection) return;
            if (PrintTemplateCombo.SelectedItem is LabelTemplate template)
            {
                SelectTemplate(template);
            }
        }

        private void NewTemplateButton_Click(object sender, RoutedEventArgs e)
        {
            var template = new LabelTemplate { Name = "新模板", PrintWidthMm = 100, PrintHeightMm = 70 };
            SyncTemplatePaperSize(template);
            _templates.Add(template);
            SettingsTemplateCombo.ItemsSource = _templates;
            PrintTemplateCombo.ItemsSource = _templates;
            SelectTemplate(template);
        }

        private void SaveTemplateButton_Click(object sender, RoutedEventArgs e)
        {
            if (_currentTemplate == null) return;
            _currentTemplate.Name = TemplateNameBox.Text.Trim();
            _currentTemplate.PrintWidthMm = Math.Max(1, ParseDouble(TemplatePrintWidthBox.Text, _currentTemplate.PrintWidthMm));
            _currentTemplate.PrintHeightMm = Math.Max(1, ParseDouble(TemplatePrintHeightBox.Text, _currentTemplate.PrintHeightMm));
            SyncTemplatePaperSize(_currentTemplate);
            ApplyTemplateCanvasSize(_currentTemplate);
            RefreshAllEditorElementLayouts();
            _currentTemplate.Elements.Clear();
            foreach (var element in EditorCanvas.Children.OfType<FrameworkElement>().Select(x => x.Tag).OfType<TemplateElement>())
            {
                _currentTemplate.Elements.Add(TemplateService.Clone(element));
            }
            _templateService.SaveTemplate(_currentTemplate);
            _templates = _templateService.LoadTemplates();
            SettingsTemplateCombo.ItemsSource = _templates;
            PrintTemplateCombo.ItemsSource = _templates;
            SelectTemplate(_templates.FirstOrDefault(x => x.Id == _currentTemplate.Id) ?? _templates.FirstOrDefault());
            StatusText.Text = "模板已保存。";
        }

        private void SaveAsTemplateButton_Click(object sender, RoutedEventArgs e)
        {
            if (_currentTemplate == null) return;
            _currentTemplate.PrintWidthMm = Math.Max(1, ParseDouble(TemplatePrintWidthBox.Text, _currentTemplate.PrintWidthMm));
            _currentTemplate.PrintHeightMm = Math.Max(1, ParseDouble(TemplatePrintHeightBox.Text, _currentTemplate.PrintHeightMm));
            SyncTemplatePaperSize(_currentTemplate);
            ApplyTemplateCanvasSize(_currentTemplate);
            RefreshAllEditorElementLayouts();
            var name = TemplateNameBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(name)) name = "副本模板";
            var id = _templateService.SaveAsTemplate(_currentTemplate, name + " 副本");
            _templates = _templateService.LoadTemplates();
            SettingsTemplateCombo.ItemsSource = _templates;
            PrintTemplateCombo.ItemsSource = _templates;
            SelectTemplate(_templates.FirstOrDefault(x => x.Id == id));
        }

        private void DeleteTemplateButton_Click(object sender, RoutedEventArgs e)
        {
            if (_currentTemplate == null) return;
            _templateService.DeleteTemplate(_currentTemplate);
            _templates = _templateService.LoadTemplates();
            SettingsTemplateCombo.ItemsSource = _templates;
            PrintTemplateCombo.ItemsSource = _templates;
            SelectTemplate(_templates.FirstOrDefault(x => x.IsDefault) ?? _templates.FirstOrDefault());
        }

        private void SetDefaultTemplateButton_Click(object sender, RoutedEventArgs e)
        {
            if (_currentTemplate == null) return;
            _currentTemplate.IsDefault = true;
            _templateService.SaveTemplate(_currentTemplate);
            _templates = _templateService.LoadTemplates();
            SettingsTemplateCombo.ItemsSource = _templates;
            PrintTemplateCombo.ItemsSource = _templates;
            SelectTemplate(_templates.FirstOrDefault(x => x.Id == _currentTemplate.Id) ?? _templates.FirstOrDefault());
        }

        private void AddTextButton_Click(object sender, RoutedEventArgs e) => AddElement(TemplateElementType.Text);
        private void AddQrButton_Click(object sender, RoutedEventArgs e) => AddElement(TemplateElementType.QrCode);
        private void AddBarcodeButton_Click(object sender, RoutedEventArgs e) => AddElement(TemplateElementType.Barcode);

        private void AddElement(TemplateElementType type)
        {
            if (_currentTemplate == null) return;
            var defaultField = GetDefaultFieldKey();
            var defaultFont = Convert.ToString(FontFamilyCombo.SelectedItem);
            var element = new TemplateElement
            {
                ElementType = type,
                X = 30 + EditorCanvas.Children.Count * 12,
                Y = 30 + EditorCanvas.Children.Count * 12,
                Width = type == TemplateElementType.Text ? 160 : 120,
                Height = type == TemplateElementType.Text ? 34 : 80,
                FixedText = "",
                BoundField = defaultField,
                FontFamily = string.IsNullOrWhiteSpace(defaultFont) ? "Microsoft YaHei UI" : defaultFont,
                FontSize = ParseDouble(FontSizeBox.Text, 14),
                IsBold = BoldCheckBox.IsChecked == true,
                IsItalic = ItalicCheckBox.IsChecked == true,
                Foreground = NormalizeColor(ForegroundBox.Text)
            };
            element.ContentPartsJson = TemplateContentRenderer.SerializeParts(GetCurrentPartsForNewElement(element));
            _currentTemplate.Elements.Add(element);
            RenderTemplateEditor();
            SelectElement(element);
        }

        private IEnumerable<TemplateContentPart> GetCurrentPartsForNewElement(TemplateElement element)
        {
            if (!string.IsNullOrWhiteSpace(element.FixedText))
            {
                yield return CreateStyledPart(element, TemplateContentPartType.FixedText, element.FixedText, 0);
            }
            if (!string.IsNullOrWhiteSpace(element.BoundField))
            {
                yield return CreateStyledPart(element, TemplateContentPartType.Field, element.BoundField, 1);
            }
        }

        private static TemplateContentPart CreateStyledPart(TemplateElement element, TemplateContentPartType type, string value, int sortOrder)
        {
            return new TemplateContentPart
            {
                PartType = type,
                Value = value,
                SortOrder = sortOrder,
                FontFamily = element.FontFamily,
                FontSize = element.FontSize,
                IsBold = element.IsBold,
                IsItalic = element.IsItalic,
                Foreground = element.Foreground
            };
        }

        private void DeleteElementButton_Click(object sender, RoutedEventArgs e)
        {
            DeleteSelectedElement();
        }

        private void DeleteSelectedElement()
        {
            if (_currentTemplate == null || _selectedElement == null) return;
            _currentTemplate.Elements.Remove(_selectedElement);
            _selectedElement = null;
            _dragElement = null;
            _resizeElement = null;
            _resizeThumb = null;
            _isDraggingElement = false;
            _isResizingElement = false;
            ClearGuides();
            RenderTemplateEditor();
            ClearElementPropertyUi();
        }

        private void ElementProperty_Changed(object sender, EventArgs e)
        {
            if (IsUpdatingUi || _selectedElement == null || _isDraggingElement || _isResizingElement) return;

            if (ReferenceEquals(sender, FieldCombo))
            {
                UpdateCurrentFieldPart(Convert.ToString(FieldCombo.SelectedValue) ?? "");
                return;
            }

            if (ReferenceEquals(sender, FixedTextBox))
            {
                UpdateCurrentTextPart(FixedTextBox.Text);
                return;
            }

            if (ReferenceEquals(sender, GlobalFontStyleCheckBox))
            {
                _selectedElement.UseGlobalFontStyle = GlobalFontStyleCheckBox.IsChecked == true;
                SyncFontPropertyUi(_selectedElement);
                RefreshSelectedElementVisual();
                DrawSelectionAdorner();
                return;
            }

            if (_selectedElement.UseGlobalFontStyle || _selectedElement.ElementType != TemplateElementType.Text)
            {
                _selectedElement.FontFamily = Convert.ToString(FontFamilyCombo.SelectedItem) ?? _selectedElement.FontFamily;
                _selectedElement.FontSize = ParseDouble(FontSizeBox.Text, _selectedElement.FontSize);
                _selectedElement.IsBold = BoldCheckBox.IsChecked == true;
                _selectedElement.IsItalic = ItalicCheckBox.IsChecked == true;
                _selectedElement.Foreground = NormalizeColor(ForegroundBox.Text);
            }
            else
            {
                UpdateSelectedPartFontStyle();
            }

            _selectedElement.X = ParseDouble(ElementXBox.Text, _selectedElement.X);
            _selectedElement.Y = ParseDouble(ElementYBox.Text, _selectedElement.Y);
            _selectedElement.Width = ParseDouble(ElementWidthBox.Text, _selectedElement.Width);
            _selectedElement.Height = ParseDouble(ElementHeightBox.Text, _selectedElement.Height);
            ClampElementBounds(_selectedElement);
            SaveCurrentContentParts();
            RefreshSelectedElementVisual();
            DrawSelectionAdorner();
        }

        private void EditorCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            EditorCanvas.Focus();
            var element = FindElementAtPoint(e.GetPosition(EditorCanvas));
            if (element != null)
            {
                SelectElement((TemplateElement)element.Tag);
                return;
            }
            _selectedElement = null;
            HighlightSelectedElement();
            ClearElementPropertyUi();
        }

        private void Element_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement element || element.Tag is not TemplateElement model) return;
            EditorCanvas.Focus();
            ClearGuides();
            SelectElement(model);
            _dragElement = element;
            _dragStart = new Rect(model.X, model.Y, model.Width, model.Height);
            _dragStartMouse = e.GetPosition(EditorCanvas);
            _isDraggingElement = true;
            element.CaptureMouse();
            e.Handled = true;
        }

        private void Element_MouseMove(object sender, MouseEventArgs e)
        {
            if (_dragElement == null || !_isDraggingElement || e.LeftButton != MouseButtonState.Pressed) return;
            if (_dragElement.Tag is not TemplateElement element) return;

            var position = e.GetPosition(EditorCanvas);
            var left = _dragStart.X + position.X - _dragStartMouse.X;
            var top = _dragStart.Y + position.Y - _dragStartMouse.Y;
            left = Math.Max(0, Math.Min(EditorCanvas.Width - element.Width, left));
            top = Math.Max(0, Math.Min(EditorCanvas.Height - element.Height, top));

            var guided = UpdateGuides(element, left, top);
            element.X = guided.X;
            element.Y = guided.Y;
            ClampElementBounds(element);
            ApplyElementLayout(_dragElement, element, refreshContent: false);
            UpdateSelectionAdornerPosition();
            e.Handled = true;
        }

        private void Element_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_dragElement == null) return;
            if (_dragElement.IsMouseCaptured)
            {
                _dragElement.ReleaseMouseCapture();
            }
            if (_dragElement.Tag is TemplateElement element)
            {
                ClampElementBounds(element);
                ApplyElementLayout(_dragElement, element, refreshContent: false);
            }
            _dragElement = null;
            _isDraggingElement = false;
            ClearGuides();
            if (_selectedElement != null)
            {
                SyncSelectedElementUi(_selectedElement);
                UpdateSelectionAdornerPosition();
            }
            e.Handled = true;
        }

        private void Element_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement element && element.Tag is TemplateElement model)
            {
                SelectElement(model);
            }
        }

        private void ResizeThumb_DragStarted(object sender, DragStartedEventArgs e)
        {
            if (_selectedElement == null || sender is not Thumb thumb) return;
            EditorCanvas.Focus();
            _resizeThumb = thumb;
            _resizeDirection = Convert.ToString(thumb.Tag) ?? "";
            _resizeStart = new Rect(_selectedElement.X, _selectedElement.Y, _selectedElement.Width, _selectedElement.Height);
            _resizeStartMouse = Mouse.GetPosition(EditorCanvas);
            _resizeElement = FindElementControl(_selectedElement);
            _isResizingElement = true;
            ClearGuides();
            e.Handled = true;
        }

        private void ResizeThumb_DragDelta(object sender, DragDeltaEventArgs e)
        {
            if (_selectedElement == null || _resizeThumb == null || !_isResizingElement) return;
            var minSize = 12.0;
            var position = Mouse.GetPosition(EditorCanvas);
            var deltaX = position.X - _resizeStartMouse.X;
            var deltaY = position.Y - _resizeStartMouse.Y;
            var x = _resizeStart.X;
            var y = _resizeStart.Y;
            var width = _resizeStart.Width;
            var height = _resizeStart.Height;

            if (_resizeDirection.Contains("W"))
            {
                var right = _resizeStart.Right;
                x = Math.Min(right - minSize, Math.Max(0, _resizeStart.X + deltaX));
                width = right - x;
            }
            if (_resizeDirection.Contains("E"))
            {
                var right = Math.Max(_resizeStart.X + minSize, Math.Min(EditorCanvas.Width, _resizeStart.Right + deltaX));
                width = right - _resizeStart.X;
            }
            if (_resizeDirection.Contains("N"))
            {
                var bottom = _resizeStart.Bottom;
                y = Math.Min(bottom - minSize, Math.Max(0, _resizeStart.Y + deltaY));
                height = bottom - y;
            }
            if (_resizeDirection.Contains("S"))
            {
                var bottom = Math.Max(_resizeStart.Y + minSize, Math.Min(EditorCanvas.Height, _resizeStart.Bottom + deltaY));
                height = bottom - _resizeStart.Y;
            }

            x = Math.Max(0, Math.Min(EditorCanvas.Width - minSize, x));
            y = Math.Max(0, Math.Min(EditorCanvas.Height - minSize, y));
            width = Math.Max(minSize, Math.Min(EditorCanvas.Width - x, width));
            height = Math.Max(minSize, Math.Min(EditorCanvas.Height - y, height));

            _selectedElement.X = x;
            _selectedElement.Y = y;
            _selectedElement.Width = width;
            _selectedElement.Height = height;
            ClampElementBounds(_selectedElement);
            if (_resizeElement != null)
            {
                ApplyElementLayout(_resizeElement, _selectedElement, refreshContent: true);
            }
            UpdateSelectionAdornerPosition();
            e.Handled = true;
        }

        private void ResizeThumb_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            var resizedElement = _resizeElement;
            _resizeThumb = null;
            _resizeElement = null;
            _resizeDirection = "";
            _isResizingElement = false;
            ClearGuides();
            if (_selectedElement != null)
            {
                ClampElementBounds(_selectedElement);
                if (resizedElement != null)
                {
                    ApplyElementLayout(resizedElement, _selectedElement, refreshContent: true);
                }
                SyncSelectedElementUi(_selectedElement);
                UpdateSelectionAdornerPosition();
            }
            e.Handled = true;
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
            _dragElement = null;
            _resizeElement = null;
            _resizeThumb = null;
            _isDraggingElement = false;
            _isResizingElement = false;
            ClearGuides();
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

        private void SelectElement(TemplateElement model)
        {
            _selectedElement = model;
            EditorCanvas.Focus();
            HighlightSelectedElement();
            SyncSelectedElementUi(model);
            DrawSelectionAdorner();
        }

        private void HighlightSelectedElement()
        {
            foreach (var child in EditorCanvas.Children.OfType<FrameworkElement>())
            {
                if (child is Border border && child.Tag is TemplateElement model)
                {
                    border.BorderBrush = ReferenceEquals(model, _selectedElement) ? Brushes.DodgerBlue : Brushes.Transparent;
                }
            }
            DrawSelectionAdorner();
        }

        private void DrawSelectionAdorner()
        {
            AdornerCanvas.Children.Clear();
            if (_selectedElement == null) return;

            var rect = new Border
            {
                Width = _selectedElement.Width,
                Height = _selectedElement.Height,
                BorderBrush = Brushes.DodgerBlue,
                BorderThickness = new Thickness(1),
                Tag = "SelectionRect",
                IsHitTestVisible = false
            };
            AdornerCanvas.Children.Add(rect);
            Canvas.SetLeft(rect, _selectedElement.X);
            Canvas.SetTop(rect, _selectedElement.Y);

            AddResizeThumb("NW", _selectedElement.X, _selectedElement.Y, Cursors.SizeNWSE);
            AddResizeThumb("N", _selectedElement.X + _selectedElement.Width / 2, _selectedElement.Y, Cursors.SizeNS);
            AddResizeThumb("NE", _selectedElement.X + _selectedElement.Width, _selectedElement.Y, Cursors.SizeNESW);
            AddResizeThumb("E", _selectedElement.X + _selectedElement.Width, _selectedElement.Y + _selectedElement.Height / 2, Cursors.SizeWE);
            AddResizeThumb("SE", _selectedElement.X + _selectedElement.Width, _selectedElement.Y + _selectedElement.Height, Cursors.SizeNWSE);
            AddResizeThumb("S", _selectedElement.X + _selectedElement.Width / 2, _selectedElement.Y + _selectedElement.Height, Cursors.SizeNS);
            AddResizeThumb("SW", _selectedElement.X, _selectedElement.Y + _selectedElement.Height, Cursors.SizeNESW);
            AddResizeThumb("W", _selectedElement.X, _selectedElement.Y + _selectedElement.Height / 2, Cursors.SizeWE);
        }

        private void AddResizeThumb(string direction, double x, double y, Cursor cursor)
        {
            var thumb = new Thumb
            {
                Width = 9,
                Height = 9,
                Background = Brushes.White,
                BorderBrush = Brushes.DodgerBlue,
                BorderThickness = new Thickness(1),
                Cursor = cursor,
                Tag = direction
            };
            thumb.IsHitTestVisible = true;
            thumb.DragStarted += ResizeThumb_DragStarted;
            thumb.DragDelta += ResizeThumb_DragDelta;
            thumb.DragCompleted += ResizeThumb_DragCompleted;
            AdornerCanvas.Children.Add(thumb);
            Canvas.SetLeft(thumb, x - thumb.Width / 2);
            Canvas.SetTop(thumb, y - thumb.Height / 2);
        }

        private void UpdateSelectionAdornerPosition()
        {
            if (_selectedElement == null)
            {
                AdornerCanvas.Children.Clear();
                return;
            }

            if (AdornerCanvas.Children.Count == 0)
            {
                DrawSelectionAdorner();
                return;
            }

            foreach (var child in AdornerCanvas.Children.OfType<FrameworkElement>())
            {
                if (child is Border rect && Convert.ToString(rect.Tag) == "SelectionRect")
                {
                    rect.Width = _selectedElement.Width;
                    rect.Height = _selectedElement.Height;
                    Canvas.SetLeft(rect, _selectedElement.X);
                    Canvas.SetTop(rect, _selectedElement.Y);
                }
                else if (child is Thumb thumb)
                {
                    var point = GetResizeThumbPoint(_selectedElement, Convert.ToString(thumb.Tag) ?? "");
                    Canvas.SetLeft(thumb, point.X - thumb.Width / 2);
                    Canvas.SetTop(thumb, point.Y - thumb.Height / 2);
                }
            }
        }

        private static Point GetResizeThumbPoint(TemplateElement element, string direction)
        {
            var x = element.X + element.Width / 2;
            var y = element.Y + element.Height / 2;
            if (direction.Contains("W"))
            {
                x = element.X;
            }
            else if (direction.Contains("E"))
            {
                x = element.X + element.Width;
            }

            if (direction.Contains("N"))
            {
                y = element.Y;
            }
            else if (direction.Contains("S"))
            {
                y = element.Y + element.Height;
            }

            return new Point(x, y);
        }

        private FrameworkElement? FindElementControl(TemplateElement model)
        {
            return EditorCanvas.Children
                .OfType<FrameworkElement>()
                .FirstOrDefault(child => ReferenceEquals(child.Tag, model));
        }

        private void ApplyElementLayout(FrameworkElement control, TemplateElement element, bool refreshContent)
        {
            control.Width = element.Width;
            control.Height = element.Height;
            Canvas.SetLeft(control, element.X);
            Canvas.SetTop(control, element.Y);
            if (refreshContent)
            {
                ApplyElementContent(control, element, GetEditorPreviewRow());
            }
        }

        private void RefreshAllEditorElementLayouts()
        {
            foreach (var control in EditorCanvas.Children.OfType<FrameworkElement>())
            {
                if (control.Tag is TemplateElement element)
                {
                    ClampElementBounds(element);
                    ApplyElementLayout(control, element, refreshContent: true);
                }
            }
            UpdateSelectionAdornerPosition();
        }

        private void RefreshSelectedElementVisual()
        {
            if (_selectedElement == null) return;
            var control = FindElementControl(_selectedElement);
            if (control == null)
            {
                RenderTemplateEditor();
                return;
            }

            control.Width = _selectedElement.Width;
            control.Height = _selectedElement.Height;
            Canvas.SetLeft(control, _selectedElement.X);
            Canvas.SetTop(control, _selectedElement.Y);
            ApplyElementContent(control, _selectedElement, GetEditorPreviewRow());
            HighlightSelectedElement();
        }

        private void ClearElementPropertyUi()
        {
            BeginUiUpdate();
            try
            {
                FieldCombo.SelectedIndex = -1;
                FixedTextBox.Text = "";
                FieldPartEditorPanel.Visibility = Visibility.Collapsed;
                FixedTextPartEditorPanel.Visibility = Visibility.Collapsed;
                _selectedContentPart = null;
                _currentContentParts.Clear();
                ContentPartsGrid.ItemsSource = _currentContentParts;
                GlobalFontStyleCheckBox.IsChecked = true;
                FontSizeBox.Text = "";
                BoldCheckBox.IsChecked = false;
                ItalicCheckBox.IsChecked = false;
                ForegroundBox.Text = "";
                ElementXBox.Text = "";
                ElementYBox.Text = "";
                ElementWidthBox.Text = "";
                ElementHeightBox.Text = "";
            }
            finally
            {
                EndUiUpdate();
            }
        }

        private void LoadContentParts(TemplateElement model)
        {
            _selectedContentPart = null;
            _currentContentParts.Clear();
            foreach (var part in GetPartsForElement(model))
            {
                _currentContentParts.Add(part);
            }

            ContentPartsGrid.ItemsSource = _currentContentParts;
            ContentPartsGrid.SelectedItem = _currentContentParts.FirstOrDefault();
            _selectedContentPart = ContentPartsGrid.SelectedItem as TemplateContentPart;
            SyncContentPartPropertyUi(_selectedContentPart);
        }

        private void EnsureContentPartsLoaded(TemplateElement model)
        {
            if (!ReferenceEquals(ContentPartsGrid.ItemsSource, _currentContentParts))
            {
                LoadContentParts(model);
            }
        }

        private void ClearGuides()
        {
            if (VerticalGuide != null) VerticalGuide.Visibility = Visibility.Collapsed;
            if (HorizontalGuide != null) HorizontalGuide.Visibility = Visibility.Collapsed;
        }

        private void ClampElementBounds(TemplateElement element)
        {
            const double minSize = 12.0;
            element.Width = Math.Max(minSize, Math.Min(EditorCanvas.Width, element.Width));
            element.Height = Math.Max(minSize, Math.Min(EditorCanvas.Height, element.Height));
            element.X = Math.Max(0, Math.Min(EditorCanvas.Width - element.Width, element.X));
            element.Y = Math.Max(0, Math.Min(EditorCanvas.Height - element.Height, element.Y));
        }

        private string GetDefaultFieldKey()
        {
            var selected = Convert.ToString(FieldCombo.SelectedValue);
            if (!string.IsNullOrWhiteSpace(selected)) return selected;
            return _currentProfile?.Fields.FirstOrDefault()?.Key ?? "";
        }

        private void UpdateCurrentFieldPart(string fieldKey)
        {
            if (_selectedElement == null || string.IsNullOrWhiteSpace(fieldKey)) return;
            EnsureContentPartsLoaded(_selectedElement);
            var fieldPart = _selectedContentPart != null && _selectedContentPart.PartType == TemplateContentPartType.Field
                ? _selectedContentPart
                : ContentPartsGrid.SelectedItem as TemplateContentPart;
            if (fieldPart == null || fieldPart.PartType != TemplateContentPartType.Field)
            {
                return;
            }

            fieldPart.Value = fieldKey;
            SaveCurrentContentParts();
            RefreshCurrentContentPartVisual();
        }

        private void UpdateCurrentTextPart(string text)
        {
            if (_selectedElement == null) return;
            EnsureContentPartsLoaded(_selectedElement);
            var textPart = _selectedContentPart != null && _selectedContentPart.PartType == TemplateContentPartType.FixedText
                ? _selectedContentPart
                : ContentPartsGrid.SelectedItem as TemplateContentPart;
            if (textPart == null || textPart.PartType != TemplateContentPartType.FixedText)
            {
                return;
            }

            textPart.Value = text ?? "";
            SaveCurrentContentParts();
            RefreshCurrentContentPartVisual();
        }

        private void RefreshCurrentContentPartVisual()
        {
            ContentPartsGrid.Items.Refresh();
            RefreshRowNumbers(ContentPartsGrid);
            RefreshSelectedElementVisual();
            DrawSelectionAdorner();
        }

        private void SyncSelectedElementUi(TemplateElement model)
        {
            BeginUiUpdate();
            try
            {
                LoadContentParts(model);
                SyncContentPartPropertyUi(_selectedContentPart);
                SyncFontPropertyUi(model);
                ElementXBox.Text = model.X.ToString("0.##", CultureInfo.InvariantCulture);
                ElementYBox.Text = model.Y.ToString("0.##", CultureInfo.InvariantCulture);
                ElementWidthBox.Text = model.Width.ToString("0.##", CultureInfo.InvariantCulture);
                ElementHeightBox.Text = model.Height.ToString("0.##", CultureInfo.InvariantCulture);
            }
            finally
            {
                EndUiUpdate();
            }
        }

        private void SyncTemplateEditor()
        {
            if (_currentTemplate == null) return;
            TemplateNameBox.Text = _currentTemplate.Name;
            TemplatePrintWidthBox.Text = _currentTemplate.PrintWidthMm.ToString("0.##", CultureInfo.InvariantCulture);
            TemplatePrintHeightBox.Text = _currentTemplate.PrintHeightMm.ToString("0.##", CultureInfo.InvariantCulture);
            ApplyTemplateCanvasSize(_currentTemplate);
            RenderTemplateEditor();
            PreviewCurrentLabel();
        }

        private static void SyncTemplatePaperSize(LabelTemplate template)
        {
            template.PaperWidth = MmToDip(template.PrintWidthMm > 0 ? template.PrintWidthMm : 100);
            template.PaperHeight = MmToDip(template.PrintHeightMm > 0 ? template.PrintHeightMm : 70);
        }

        private static double MmToDip(double mm) => mm * DipsPerMm;

        private Point UpdateGuides(TemplateElement element, double left, double top)
        {
            var others = _currentTemplate?.Elements.Where(x => !ReferenceEquals(x, element)).ToList() ?? new List<TemplateElement>();
            var verticalCandidates = new List<double> { 0, EditorCanvas.Width / 2, EditorCanvas.Width };
            var horizontalCandidates = new List<double> { 0, EditorCanvas.Height / 2, EditorCanvas.Height };
            foreach (var other in others)
            {
                verticalCandidates.Add(other.X);
                verticalCandidates.Add(other.X + other.Width / 2);
                verticalCandidates.Add(other.X + other.Width);
                horizontalCandidates.Add(other.Y);
                horizontalCandidates.Add(other.Y + other.Height / 2);
                horizontalCandidates.Add(other.Y + other.Height);
            }

            var verticalMatch = FindAxisSnap(verticalCandidates, left, element.Width);
            if (verticalMatch != null)
            {
                Canvas.SetLeft(VerticalGuide, verticalMatch.Guide);
                VerticalGuide.Visibility = Visibility.Visible;
                left = verticalMatch.NewStart;
            }
            else
            {
                VerticalGuide.Visibility = Visibility.Collapsed;
            }

            var horizontalMatch = FindAxisSnap(horizontalCandidates, top, element.Height);
            if (horizontalMatch != null)
            {
                Canvas.SetTop(HorizontalGuide, horizontalMatch.Guide);
                HorizontalGuide.Visibility = Visibility.Visible;
                top = horizontalMatch.NewStart;
            }
            else
            {
                HorizontalGuide.Visibility = Visibility.Collapsed;
            }

            return new Point(left, top);
        }

        private static AxisSnap? FindAxisSnap(IEnumerable<double> candidates, double start, double size)
        {
            var points = new[]
            {
                new { Position = start, Offset = 0.0 },
                new { Position = start + size / 2, Offset = size / 2 },
                new { Position = start + size, Offset = size }
            };
            var best = candidates.SelectMany(candidate => points.Select(point => new AxisSnap
            {
                Guide = candidate,
                NewStart = candidate - point.Offset,
                Distance = Math.Abs(candidate - point.Position)
            })).OrderBy(x => x.Distance).FirstOrDefault();
            return best != null && best.Distance <= 8 ? best : null;
        }

        private sealed class AxisSnap
        {
            public double Guide { get; set; }
            public double NewStart { get; set; }
            public double Distance { get; set; }
        }

        private static double Snap(double value) => Math.Round(value / 10.0) * 10.0;
        private static double ParseDouble(string? text, double fallback) => double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var value) ? value : fallback;

        private void RefreshDefaultRowSelection()
        {
            _selectedRow = _currentDocument.Rows.FirstOrDefault();
            if (_selectedRow != null)
            {
                PackagingService.Split(_selectedRow);
            }
        }

        private FrameworkElement? FindElementAtPoint(Point point)
        {
            foreach (var child in EditorCanvas.Children.OfType<FrameworkElement>().Reverse())
            {
                var left = Canvas.GetLeft(child);
                var top = Canvas.GetTop(child);
                if (point.X >= left && point.X <= left + child.ActualWidth && point.Y >= top && point.Y <= top + child.ActualHeight)
                {
                    return child;
                }
            }
            return null;
        }

        private void ApplyElementContent(FrameworkElement control, TemplateElement element, DynamicOrderRow? row)
        {
            var value = TemplateContentRenderer.Render(element, row);
            if (control is Border border && border.Child is TextBlock textBlock)
            {
                ApplyTextBlockContent(textBlock, element, row, 1.0);
                return;
            }

            if (control is Border imageBorder && imageBorder.Child is Image image)
            {
                var format = element.ElementType == TemplateElementType.QrCode ? BarcodeFormat.QR_CODE : BarcodeFormat.CODE_128;
                image.Source = BarcodeService.Generate(value, format, (int)element.Width, (int)element.Height);
            }
        }

        private static void ApplyTextBlockContent(TextBlock textBlock, TemplateElement element, DynamicOrderRow? row, double fontScale)
        {
            textBlock.Inlines.Clear();
            textBlock.Text = "";
            if (element.UseGlobalFontStyle)
            {
                textBlock.FontFamily = new FontFamily(element.FontFamily);
                textBlock.FontSize = element.FontSize * fontScale;
                textBlock.FontWeight = element.IsBold ? FontWeights.Bold : FontWeights.Normal;
                textBlock.FontStyle = element.IsItalic ? FontStyles.Italic : FontStyles.Normal;
                textBlock.Foreground = SafeBrush(element.Foreground);
                textBlock.Text = TemplateContentRenderer.Render(element, row);
                return;
            }

            foreach (var renderedPart in TemplateContentRenderer.RenderParts(element, row))
            {
                var part = renderedPart.Source;
                var run = new Run(renderedPart.Text ?? "")
                {
                    FontFamily = new FontFamily(!string.IsNullOrWhiteSpace(part.FontFamily) ? part.FontFamily : element.FontFamily),
                    FontSize = (part.FontSize > 0 ? part.FontSize : element.FontSize) * fontScale,
                    FontWeight = (part.IsBold ?? element.IsBold) ? FontWeights.Bold : FontWeights.Normal,
                    FontStyle = (part.IsItalic ?? element.IsItalic) ? FontStyles.Italic : FontStyles.Normal,
                    Foreground = SafeBrush(!string.IsNullOrWhiteSpace(part.Foreground) ? part.Foreground : element.Foreground)
                };
                textBlock.Inlines.Add(run);
            }
        }

        private List<TemplateContentPart> GetPartsForElement(TemplateElement element)
        {
            var parts = TemplateContentRenderer.ParseParts(element.ContentPartsJson);
            if (parts.Count == 0)
            {
                parts = TemplateContentRenderer.FromLegacy(element);
            }
            return NormalizeContentParts(parts, element);
        }

        private static List<TemplateContentPart> NormalizeContentParts(IEnumerable<TemplateContentPart> parts, TemplateElement element)
        {
            return parts.OrderBy(x => x.SortOrder).Select((part, index) => new TemplateContentPart
            {
                PartType = part.PartType == TemplateContentPartType.Separator ? TemplateContentPartType.FixedText : part.PartType,
                Value = part.Value,
                SortOrder = index,
                FontFamily = !string.IsNullOrWhiteSpace(part.FontFamily) ? part.FontFamily : element.FontFamily,
                FontSize = part.FontSize > 0 ? part.FontSize : element.FontSize,
                IsBold = part.IsBold ?? element.IsBold,
                IsItalic = part.IsItalic ?? element.IsItalic,
                Foreground = !string.IsNullOrWhiteSpace(part.Foreground) ? part.Foreground : element.Foreground
            }).ToList();
        }

        private void UpdateSelectedPartFontStyle()
        {
            if (_selectedElement == null) return;
            EnsureContentPartsLoaded(_selectedElement);
            var part = _selectedContentPart ?? ContentPartsGrid.SelectedItem as TemplateContentPart;
            if (part == null) return;

            part.FontFamily = Convert.ToString(FontFamilyCombo.SelectedItem) ?? _selectedElement.FontFamily;
            part.FontSize = ParseDouble(FontSizeBox.Text, _selectedElement.FontSize);
            part.IsBold = BoldCheckBox.IsChecked == true;
            part.IsItalic = ItalicCheckBox.IsChecked == true;
            part.Foreground = NormalizeColor(ForegroundBox.Text);
            SaveCurrentContentParts();
            ContentPartsGrid.Items.Refresh();
        }

        private void SaveCurrentContentParts()
        {
            if (_selectedElement == null) return;
            var ordered = _currentContentParts.Select((part, index) =>
            {
                part.SortOrder = index;
                return part;
            }).ToList();
            _selectedElement.ContentPartsJson = TemplateContentRenderer.SerializeParts(ordered);
            _selectedElement.FormatText = string.Concat(ordered.Select(part => part.PartType == TemplateContentPartType.Field ? "{字段}" : part.Value));
            _selectedElement.BoundField = ordered.FirstOrDefault(x => x.PartType == TemplateContentPartType.Field)?.Value ?? "";
        }

        private void AddFixedPartButton_Click(object sender, RoutedEventArgs e) => AddPart(TemplateContentPartType.FixedText, "文本");
        private void AddFieldPartButton_Click(object sender, RoutedEventArgs e)
        {
            var field = Convert.ToString(FieldCombo.SelectedValue);
            if (string.IsNullOrWhiteSpace(field))
            {
                field = GetDefaultFieldKey();
            }

            if (string.IsNullOrWhiteSpace(field))
            {
                MessageBox.Show("当前字段方案没有可绑定字段。", "物料标签打印");
                return;
            }

            AddPart(TemplateContentPartType.Field, field);
        }

        private void AddPart(TemplateContentPartType type, string value)
        {
            if (!TryGetSelectedElementForContentEdit(out var element)) return;
            EnsureContentPartsLoaded(element);
            var part = new TemplateContentPart
            {
                PartType = type,
                Value = value,
                SortOrder = _currentContentParts.Count,
                FontFamily = element.FontFamily,
                FontSize = element.FontSize,
                IsBold = element.IsBold,
                IsItalic = element.IsItalic,
                Foreground = element.Foreground
            };
            _currentContentParts.Add(part);
            SaveCurrentContentParts();
            ContentPartsGrid.SelectedItem = part;
            _selectedContentPart = part;
            SyncContentPartPropertyUi(part);
            RefreshRowNumbers(ContentPartsGrid);
            RefreshSelectedElementVisual();
            DrawSelectionAdorner();
        }

        private void DeleteContentPartFromMenu_Click(object sender, RoutedEventArgs e)
        {
            if (!TryGetSelectedElementForContentEdit(out _)) return;
            if (sender is not MenuItem menuItem || menuItem.DataContext is not TemplateContentPart part) return;
            DeleteContentPart(part);
        }

        private void DeleteContentPart(TemplateContentPart part)
        {
            if (!TryGetSelectedElementForContentEdit(out var element)) return;
            if (part == null) return;
            EnsureContentPartsLoaded(element);
            var target = _currentContentParts.FirstOrDefault(x => ReferenceEquals(x, part))
                ?? _currentContentParts.FirstOrDefault(x => x.SortOrder == part.SortOrder && x.Value == part.Value && x.PartType == part.PartType);
            if (target != null)
            {
                _currentContentParts.Remove(target);
            }
            _selectedContentPart = null;
            SaveCurrentContentParts();
            RefreshRowNumbers(ContentPartsGrid);
            RefreshSelectedElementVisual();
            DrawSelectionAdorner();
        }

        private void MovePartUpButton_Click(object sender, RoutedEventArgs e) => MoveSelectedPart(-1);
        private void MovePartDownButton_Click(object sender, RoutedEventArgs e) => MoveSelectedPart(1);

        private void MoveSelectedPart(int delta)
        {
            if (!TryGetSelectedElementForContentEdit(out var element)) return;
            if (ContentPartsGrid.SelectedItem is not TemplateContentPart selected) return;
            EnsureContentPartsLoaded(element);
            var index = _currentContentParts.IndexOf(selected);
            var next = index + delta;
            if (index < 0 || next < 0 || next >= _currentContentParts.Count) return;
            _currentContentParts.Move(index, next);
            SaveCurrentContentParts();
            ContentPartsGrid.SelectedItem = selected;
            _selectedContentPart = selected;
            RefreshRowNumbers(ContentPartsGrid);
            RefreshSelectedElementVisual();
            DrawSelectionAdorner();
        }

        private bool TryGetSelectedElementForContentEdit(out TemplateElement element)
        {
            element = _selectedElement!;
            if (_selectedElement != null) return true;
            MessageBox.Show("请先选择一个标签元素。", "物料标签打印");
            return false;
        }

        private void ElementProperty_Changed(object sender, RoutedEventArgs e) => ElementProperty_Changed(sender, (EventArgs)e);
        private void ElementProperty_Changed(object sender, TextChangedEventArgs e) => ElementProperty_Changed(sender, (EventArgs)e);
        private void ElementProperty_Changed(object sender, SelectionChangedEventArgs e) => ElementProperty_Changed(sender, (EventArgs)e);

        private static T? FindVisualParent<T>(DependencyObject? child) where T : DependencyObject
        {
            var current = child;
            while (current != null)
            {
                if (current is T match) return match;
                try
                {
                    current = VisualTreeHelper.GetParent(current);
                }
                catch (InvalidOperationException)
                {
                    return null;
                }
            }
            return null;
        }

        private DynamicOrderRow GetEditorPreviewRow()
        {
            return _currentDocument.Rows.FirstOrDefault() ?? _designPreviewRow;
        }

        private DynamicOrderRow? GetPreviewPrintRow()
        {
            if (_selectedRow == null) return _currentDocument.Rows.FirstOrDefault() ?? _designPreviewRow;
            var labels = PackagingService.Split(_selectedRow);
            if (labels.Count == 0) return _selectedRow;
            return PrintService.CreatePrintRow(labels[0]);
        }

        private static DynamicOrderRow CreateDesignPreviewRow()
        {
            var row = new DynamicOrderRow();
            row["采购订单编号"] = "CG202606034";
            row["供货单位"] = "福建恒力汽车空调配件有限公司";
            row["存货编码"] = "30501000632";
            row["存货名称"] = "进液管";
            row["规格型号"] = "WIC202-504/ø16.5*50.75*41.5";
            row["图号"] = "HL-WIC202-504";
            row["主产品图号"] = "HL-WIC202";
            row["单位"] = "个";
            row["数量"] = "1000";
            row["计划到货日期"] = "2026-06-30";
            SetPackageQuantity(row, 300);
            PackagingService.Split(row);
            return row;
        }

        private static void SetPackageQuantity(DynamicOrderRow row, int quantity)
        {
            row.包装量 = quantity;
        }

        private static string NormalizeColor(string? color)
        {
            var value = color ?? "";
            return string.IsNullOrWhiteSpace(value) ? "#111827" : value.Trim();
        }

        private static Brush SafeBrush(string? color)
        {
            try
            {
                return (SolidColorBrush)new BrushConverter().ConvertFromString(NormalizeColor(color));
            }
            catch
            {
                return Brushes.Black;
            }
        }
    }
}
