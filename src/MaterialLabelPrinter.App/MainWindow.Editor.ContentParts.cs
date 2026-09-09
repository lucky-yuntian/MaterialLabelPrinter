using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MaterialLabelPrinter.App.Models;
using MaterialLabelPrinter.App.Services;

namespace MaterialLabelPrinter.App
{
    public partial class MainWindow
    {
        private void ContentPartsGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_isClosing) return;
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

            // 保存前按当前集合顺序重新编号，保证列表、预览和重新加载后的顺序一致。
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
    }
}
