using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MaterialLabelPrinter.App.Models;
using MaterialLabelPrinter.App.Services;
using MaterialLabelPrinter.App.Ui;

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
        private bool _isClosing;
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

        private static double ParseDouble(string? text, double fallback)
        {
            return double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var value) ? value : fallback;
        }

    }
}
