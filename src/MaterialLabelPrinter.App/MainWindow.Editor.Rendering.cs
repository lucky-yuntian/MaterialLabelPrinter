using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MaterialLabelPrinter.App.Models;
using MaterialLabelPrinter.App.Services;
using ZXing;

namespace MaterialLabelPrinter.App
{
    public partial class MainWindow
    {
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
                    Child = new TextBlock
                    {
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        VerticalAlignment = TemplateTextAlignment.ToVerticalAlignment(element.VerticalTextAlignment),
                        TextAlignment = TemplateTextAlignment.ToTextAlignment(element.HorizontalTextAlignment),
                        TextWrapping = TextWrapping.Wrap
                    }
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
            control.LostMouseCapture += Element_LostMouseCapture;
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
                    Child = new TextBlock
                    {
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        VerticalAlignment = TemplateTextAlignment.ToVerticalAlignment(copy.VerticalTextAlignment),
                        TextAlignment = TemplateTextAlignment.ToTextAlignment(copy.HorizontalTextAlignment),
                        TextWrapping = TextWrapping.Wrap
                    }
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

            RefreshAllEditorElementLayouts();
            SyncSelectedElementGeometryUi(_selectedElement);
            HighlightSelectedElement();
        }

        private FrameworkElement? FindElementControl(TemplateElement model)
        {
            return EditorCanvas.Children
                .OfType<FrameworkElement>()
                .FirstOrDefault(child => ReferenceEquals(child.Tag, model));
        }

        private void ApplyElementContent(FrameworkElement control, TemplateElement element, DynamicOrderRow? row)
        {
            var value = TemplateContentRenderer.Render(element, row);
            if (control is Border border && border.Child is TextBlock textBlock)
            {
                TemplateLayoutService.ApplyTextBlockContent(textBlock, element, row, 1.0);
                return;
            }

            if (control is Border imageBorder && imageBorder.Child is Image image)
            {
                var format = element.ElementType == TemplateElementType.QrCode ? BarcodeFormat.QR_CODE : BarcodeFormat.CODE_128;
                image.Source = BarcodeService.Generate(value, format, (int)element.Width, (int)element.Height);
            }
        }

        private DynamicOrderRow GetEditorPreviewRow()
        {
            return CreateEditorPreviewRow();
        }

        private DynamicOrderRow CreateEditorPreviewRow()
        {
            var row = new DynamicOrderRow();
            if (_currentProfile == null)
            {
                CopyPreviewValues(_designPreviewRow, row);
                return row;
            }

            foreach (var field in _currentProfile.Fields.OrderBy(x => x.SortOrder))
            {
                row[field.Key] = field.Example;
            }

            foreach (var fallback in _designPreviewRow.Values)
            {
                if (!row.Values.ContainsKey(fallback.Key))
                {
                    row[fallback.Key] = fallback.Value;
                }
            }

            row.包装量 = _designPreviewRow.包装量;
            PackagingService.Split(row);
            return row;
        }

        private static void CopyPreviewValues(DynamicOrderRow source, DynamicOrderRow target)
        {
            foreach (var value in source.Values)
            {
                target[value.Key] = value.Value;
            }

            target.包装量 = source.包装量;
            target.打印张数 = source.打印张数;
            target.拆分数量 = source.拆分数量;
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

        private static string NormalizeColor(string? color)
        {
            var value = color ?? "";
            return string.IsNullOrWhiteSpace(value) ? "#111827" : value.Trim();
        }
    }
}
