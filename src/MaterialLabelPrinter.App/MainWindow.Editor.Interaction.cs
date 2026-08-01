using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using MaterialLabelPrinter.App.Models;

namespace MaterialLabelPrinter.App
{
    public partial class MainWindow
    {
        private void EditorSurface_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (IsEditorInteractiveSource(e.OriginalSource as DependencyObject)) return;

            // 点击纸张或辅助层空白区域时，统一清理选中、拖动、缩放和属性面板状态。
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
                // 先选中、再拖动；小幅抖动只保持选中，不修改模板坐标。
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

        private void SyncSelectedElementGeometryUi(TemplateElement model)
        {
            BeginUiUpdate();
            try
            {
                ElementXBox.Text = model.X.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                ElementYBox.Text = model.Y.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                ElementWidthBox.Text = model.Width.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                ElementHeightBox.Text = model.Height.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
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
                // 已吸附的线使用更大的释放阈值，避免在相邻候选线之间闪烁。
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
    }
}
