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

        private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            if (WindowState == WindowState.Maximized) return;
            if (Width >= MinWidth && Height >= MinHeight)
            {
                _settingsService.WindowWidth = Width;
                _settingsService.WindowHeight = Height;
            }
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
    }
}
