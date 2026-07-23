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

        private void EditorSurface_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (IsEditorInteractiveSource(e.OriginalSource as DependencyObject)) return;

            ClearSelectedElement();
            e.Handled = true;
        }

        private static bool IsEditorInteractiveSource(DependencyObject? source)
        {
            var current = source;
            while (current != null)
            {
                if (current is Thumb)
                {
                    return true;
                }

                if (current is FrameworkElement element && element.Tag is TemplateElement)
                {
                    return true;
                }

                try
                {
                    if (current is ContentElement contentElement)
                    {
                        current = ContentOperations.GetParent(contentElement)
                            ?? (contentElement as FrameworkContentElement)?.Parent;
                    }
                    else if (current is Visual)
                    {
                        current = VisualTreeHelper.GetParent(current);
                    }
                    else
                    {
                        current = null;
                    }
                }
                catch (InvalidOperationException)
                {
                    return false;
                }
            }

            return false;
        }

        private void ClearSelectedElement()
        {
            _selectedElement = null;
            _resizeElement = null;
            _resizeThumb = null;
            _resizeDirection = "";
            _isResizingElement = false;
            CancelElementDrag();
            HighlightSelectedElement();
            ClearElementPropertyUi();
        }

        private void CancelElementDrag()
        {
            var dragElement = _dragElement;
            _dragElement = null;
            _isDraggingElement = false;
            if (dragElement?.IsMouseCaptured == true)
            {
                dragElement.ReleaseMouseCapture();
            }

            ClearGuides();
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
            var item = Ui.ContextMenuFactory.CreateMenuItem("删除片段", DeleteContentPartFromMenu_Click);
            item.DataContext = e.Row.Item;
            menu.Items.Add(item);
            e.Row.ContextMenu = menu;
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

        private void AddTextButton_Click(object sender, RoutedEventArgs e) => AddElement(TemplateElementType.Text);

        private void AddQrButton_Click(object sender, RoutedEventArgs e) => AddElement(TemplateElementType.QrCode);

        private void AddBarcodeButton_Click(object sender, RoutedEventArgs e) => AddElement(TemplateElementType.Barcode);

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
            CancelElementDrag();
            _resizeElement = null;
            _resizeThumb = null;
            _isResizingElement = false;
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

            if (ReferenceEquals(sender, HorizontalTextAlignmentCombo))
            {
                if (HorizontalTextAlignmentCombo.SelectedValue is TemplateHorizontalTextAlignment alignment)
                {
                    _selectedElement.HorizontalTextAlignment = alignment;
                    RefreshSelectedElementVisual();
                    DrawSelectionAdorner();
                }
                return;
            }

            if (ReferenceEquals(sender, VerticalTextAlignmentCombo))
            {
                if (VerticalTextAlignmentCombo.SelectedValue is TemplateVerticalTextAlignment alignment)
                {
                    _selectedElement.VerticalTextAlignment = alignment;
                    RefreshSelectedElementVisual();
                    DrawSelectionAdorner();
                }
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
            ClearSelectedElement();
        }

        private void Element_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement element || element.Tag is not TemplateElement model) return;
            EditorCanvas.Focus();
            ClearGuides();

            if (!ReferenceEquals(_selectedElement, model))
            {
                SelectElement(model);
                e.Handled = true;
                return;
            }

            SelectElement(model);
            _dragElement = element;
            _dragStart = new Rect(model.X, model.Y, model.Width, model.Height);
            _dragStartMouse = e.GetPosition(EditorCanvas);
            _isDraggingElement = false;
            element.CaptureMouse();
            e.Handled = true;
        }

        private void Element_MouseMove(object sender, MouseEventArgs e)
        {
            if (_dragElement == null || e.LeftButton != MouseButtonState.Pressed) return;
            if (_dragElement.Tag is not TemplateElement element) return;

            var position = e.GetPosition(EditorCanvas);
            if (!_isDraggingElement)
            {
                var pendingDeltaX = position.X - _dragStartMouse.X;
                var pendingDeltaY = position.Y - _dragStartMouse.Y;
                if (Math.Max(Math.Abs(pendingDeltaX), Math.Abs(pendingDeltaY)) < DragStartThreshold)
                {
                    return;
                }

                _isDraggingElement = true;
            }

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
            var dragElement = _dragElement;
            var wasDragging = _isDraggingElement;
            if (dragElement.IsMouseCaptured)
            {
                dragElement.ReleaseMouseCapture();
            }
            if (wasDragging && dragElement.Tag is TemplateElement element)
            {
                ClampElementBounds(element);
                ApplyElementLayout(dragElement, element, refreshContent: false);
            }
            _dragElement = null;
            _isDraggingElement = false;
            ClearGuides();
            if (wasDragging && _selectedElement != null)
            {
                RefreshAllEditorElementLayouts();
                SyncSelectedElementUi(_selectedElement);
                UpdateSelectionAdornerPosition();
            }
            e.Handled = true;
        }

        private void Element_LostMouseCapture(object sender, MouseEventArgs e)
        {
            if (!ReferenceEquals(_dragElement, sender)) return;
            _dragElement = null;
            _isDraggingElement = false;
            ClearGuides();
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
                RefreshAllEditorElementLayouts();
                SyncSelectedElementUi(_selectedElement);
                UpdateSelectionAdornerPosition();
            }
            e.Handled = true;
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

            RefreshAllEditorElementLayouts();
            SyncSelectedElementGeometryUi(_selectedElement);
            HighlightSelectedElement();
        }

        private void SyncSelectedElementGeometryUi(TemplateElement model)
        {
            BeginUiUpdate();
            try
            {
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
                TextAlignmentPanel.Visibility = Visibility.Collapsed;
                HorizontalTextAlignmentCombo.SelectedIndex = -1;
                VerticalTextAlignmentCombo.SelectedIndex = -1;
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
            _activeVerticalSnap = null;
            _activeHorizontalSnap = null;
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
                TextAlignmentPanel.Visibility = model.ElementType == TemplateElementType.Text ? Visibility.Visible : Visibility.Collapsed;
                HorizontalTextAlignmentCombo.SelectedValue = model.HorizontalTextAlignment;
                VerticalTextAlignmentCombo.SelectedValue = model.VerticalTextAlignment;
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

        private static List<double> NormalizeGuideCandidates(IEnumerable<double> candidates)
        {
            var normalized = new List<double>();
            foreach (var candidate in candidates
                .Where(value => !double.IsNaN(value) && !double.IsInfinity(value))
                .OrderBy(value => value))
            {
                if (normalized.Count == 0 || Math.Abs(candidate - normalized[normalized.Count - 1]) > 0.01)
                {
                    normalized.Add(candidate);
                }
            }

            return normalized;
        }

        private static AxisSnap? FindAxisSnap(IEnumerable<double> candidates, double start, double size, double? activeGuide)
        {
            var points = new[]
            {
                new { Position = start, Offset = 0.0 },
                new { Position = start + size / 2, Offset = size / 2 },
                new { Position = start + size, Offset = size }
            };
            var matches = candidates.SelectMany(candidate => points.Select(point => new AxisSnap
            {
                Guide = candidate,
                NewStart = candidate - point.Offset,
                Distance = Math.Abs(candidate - point.Position)
            })).ToList();

            if (activeGuide.HasValue)
            {
                var active = matches
                    .Where(match => Math.Abs(match.Guide - activeGuide.Value) <= 0.01)
                    .OrderBy(match => match.Distance)
                    .FirstOrDefault();
                if (active != null && active.Distance <= GuideSnapReleaseTolerance)
                {
                    return active;
                }
            }

            return matches
                .OrderBy(match => match.Distance)
                .ThenBy(match => match.Guide)
                .FirstOrDefault(match => match.Distance <= GuideSnapEnterTolerance);
        }

        private sealed class AxisSnap
        {
            public double Guide { get; set; }
            public double NewStart { get; set; }
            public double Distance { get; set; }
        }

        private static double Snap(double value) => Math.Round(value / 10.0) * 10.0;

        private static double ParseDouble(string? text, double fallback) => double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var value) ? value : fallback;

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
                TemplateLayoutService.ApplyTextBlockContent(textBlock, element, row, 1.0);
                return;
            }

            if (control is Border imageBorder && imageBorder.Child is Image image)
            {
                var format = element.ElementType == TemplateElementType.QrCode ? BarcodeFormat.QR_CODE : BarcodeFormat.CODE_128;
                image.Source = BarcodeService.Generate(value, format, (int)element.Width, (int)element.Height);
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

        private void CommitCurrentContentPartEdit()
        {
            if (ContentPartsGrid == null) return;
            ContentPartsGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            ContentPartsGrid.CommitEdit(DataGridEditingUnit.Row, true);
            SaveCurrentContentParts();
        }

        private void AddFixedPartButton_Click(object sender, RoutedEventArgs e) => AddPart(TemplateContentPartType.FixedText, "文本");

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
