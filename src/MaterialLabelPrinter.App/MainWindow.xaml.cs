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
using MaterialLabelPrinter.App.Ui;
using ZXing;

namespace MaterialLabelPrinter.App
{
    public partial class MainWindow : Window
    {
        private const double DipsPerMm = 96.0 / 25.4;
        private const double DragStartThreshold = 5.0;
        private const double GuideSnapEnterTolerance = 4.0;
        private const double GuideSnapReleaseTolerance = 7.0;

        private readonly FieldProfileService _fieldProfileService = new FieldProfileService();
        private readonly TemplateService _templateService = new TemplateService();
        private readonly AppSettingsService _settingsService = new AppSettingsService();
        private readonly UpdateService _updateService = new UpdateService();
        private readonly GenericExcelParser _excelParser = new GenericExcelParser();
        private readonly ObservableCollection<DynamicPrintLabel> _labels = new ObservableCollection<DynamicPrintLabel>();
        private readonly ObservableCollection<FrameworkElement> _canvasElements = new ObservableCollection<FrameworkElement>();
        private readonly ObservableCollection<TemplateContentPart> _currentContentParts = new ObservableCollection<TemplateContentPart>();
        private readonly ObservableCollection<FieldDefinitionConfig> _visibleProfileFields = new ObservableCollection<FieldDefinitionConfig>();
        private readonly HashSet<string> _forceVisibleFieldKeys = new HashSet<string>(StringComparer.Ordinal);
        private DynamicGridColumnBuilder? _gridColumnBuilder;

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
        private bool _restoringRowsColumnOrder;
        private AxisSnap? _activeVerticalSnap;
        private AxisSnap? _activeHorizontalSnap;
        private bool _profileCardCollapsed;
        private bool _templateCardCollapsed;
        private bool _elementCardCollapsed;
        private FieldDefinitionConfig? _profileFieldContextTarget;
        private string _editingProfileFieldKey = "";
        private string _editingProfileFieldDisplayName = "";
        private TemplateContentPart? _selectedContentPart;
        private readonly DynamicOrderRow _designPreviewRow = CreateDesignPreviewRow();
        private UpdateManifest? _availableUpdateManifest;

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
            RestoreWindowSize();
            UpdateSettingsUi();
            FieldDataTypeColumn.ItemsSource = new[]
            {
                new SelectOption("文本", "Text"),
                new SelectOption("数值", "Number"),
                new SelectOption("日期", "Date")
            };
            FieldScopeColumn.ItemsSource = new[]
            {
                new SelectOption("订单头", "Header"),
                new SelectOption("明细", "Detail")
            };
            HorizontalTextAlignmentCombo.ItemsSource = new[]
            {
                new SelectOption("默认/左对齐", TemplateHorizontalTextAlignment.Left),
                new SelectOption("居中", TemplateHorizontalTextAlignment.Center),
                new SelectOption("右对齐", TemplateHorizontalTextAlignment.Right)
            };
            VerticalTextAlignmentCombo.ItemsSource = new[]
            {
                new SelectOption("默认/顶端", TemplateVerticalTextAlignment.Top),
                new SelectOption("居中", TemplateVerticalTextAlignment.Center),
                new SelectOption("底端", TemplateVerticalTextAlignment.Bottom)
            };
            Title = $"物料标签打印 - Debug {File.GetLastWriteTime(System.Reflection.Assembly.GetExecutingAssembly().Location):yyyy-MM-dd HH:mm}";
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            _gridColumnBuilder = new DynamicGridColumnBuilder(
                (Style)FindResource("GridCellTextBlockStyle"),
                (Style)FindResource("GridEditingTextBoxStyle"));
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

        private void RestoreWindowSize()
        {
            Width = _settingsService.WindowWidth;
            Height = _settingsService.WindowHeight;
        }

        private sealed class SelectOption
        {
            public SelectOption(string display, object value)
            {
                Display = display;
                Value = value;
            }

            public string Display { get; }
            public object Value { get; }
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

        private Point UpdateGuides(TemplateElement element, double left, double top)
        {
            var others = _currentTemplate?.Elements.Where(x => !ReferenceEquals(x, element)).ToList() ?? new List<TemplateElement>();
            var verticalCandidates = NormalizeGuideCandidates(new[]
            {
                0.0,
                EditorCanvas.Width / 2,
                EditorCanvas.Width
            }.Concat(others.SelectMany(other => new[]
            {
                other.X,
                other.X + other.Width / 2,
                other.X + other.Width
            })));
            var horizontalCandidates = NormalizeGuideCandidates(new[]
            {
                0.0,
                EditorCanvas.Height / 2,
                EditorCanvas.Height
            }.Concat(others.SelectMany(other => new[]
            {
                other.Y,
                other.Y + other.Height / 2,
                other.Y + other.Height
            })));

            var verticalMatch = FindAxisSnap(verticalCandidates, left, element.Width, _activeVerticalSnap?.Guide);
            if (verticalMatch != null)
            {
                _activeVerticalSnap = verticalMatch;
                Canvas.SetLeft(VerticalGuide, verticalMatch.Guide);
                VerticalGuide.Visibility = Visibility.Visible;
                left = verticalMatch.NewStart;
            }
            else
            {
                _activeVerticalSnap = null;
                VerticalGuide.Visibility = Visibility.Collapsed;
            }

            var horizontalMatch = FindAxisSnap(horizontalCandidates, top, element.Height, _activeHorizontalSnap?.Guide);
            if (horizontalMatch != null)
            {
                _activeHorizontalSnap = horizontalMatch;
                Canvas.SetTop(HorizontalGuide, horizontalMatch.Guide);
                HorizontalGuide.Visibility = Visibility.Visible;
                top = horizontalMatch.NewStart;
            }
            else
            {
                _activeHorizontalSnap = null;
                HorizontalGuide.Visibility = Visibility.Collapsed;
            }

            return new Point(left, top);
        }

        private void RefreshDefaultRowSelection()
        {
            _selectedRow = _currentDocument.Rows.FirstOrDefault();
            if (_selectedRow != null)
            {
                PackagingService.Split(_selectedRow);
            }
        }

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

        private void MoveSelectedPart(int delta)
        {
            if (!TryGetSelectedElementForContentEdit(out var element)) return;
            if (ContentPartsGrid.SelectedItem is not TemplateContentPart selected) return;
            EnsureContentPartsLoaded(element);
            CommitCurrentContentPartEdit();
            var index = _currentContentParts.IndexOf(selected);
            var next = index + delta;
            if (index < 0 || next < 0 || next >= _currentContentParts.Count) return;
            _currentContentParts.Move(index, next);
            SaveCurrentContentParts();
            ContentPartsGrid.Items.Refresh();
            ContentPartsGrid.SelectedItem = selected;
            _selectedContentPart = selected;
            RefreshRowNumbers(ContentPartsGrid);
            RefreshSelectedElementVisual();
            DrawSelectionAdorner();
        }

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

    }
}
