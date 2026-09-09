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
            try
            {
                if (!TrySyncCurrentTemplateFromEditor()) return;
                _templateService.SaveTemplate(_currentTemplate);
                _templates = _templateService.LoadTemplates();
                SettingsTemplateCombo.ItemsSource = _templates;
                PrintTemplateCombo.ItemsSource = _templates;
                SelectTemplate(_templates.FirstOrDefault(x => x.Id == _currentTemplate.Id) ?? _templates.FirstOrDefault());
                StatusText.Text = "模板已保存。";
            }
            catch (Exception ex)
            {
                StatusText.Text = "模板保存失败：" + ex.Message;
                MessageBox.Show(StatusText.Text, "物料标签打印", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void SaveAsTemplateButton_Click(object sender, RoutedEventArgs e)
        {
            if (_currentTemplate == null) return;
            if (!TrySyncCurrentTemplateFromEditor()) return;
            var name = TemplateNameBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(name)) name = "副本模板";
            var id = _templateService.SaveAsTemplate(_currentTemplate, name + " 副本");
            _templates = _templateService.LoadTemplates();
            SettingsTemplateCombo.ItemsSource = _templates;
            PrintTemplateCombo.ItemsSource = _templates;
            SelectTemplate(_templates.FirstOrDefault(x => x.Id == id));
        }

        private void ExportExternalConfigurationButton_Click(object sender, RoutedEventArgs e)
        {
            if (_currentProfile == null || _currentTemplate == null)
            {
                MessageBox.Show("请先选择字段方案和模板。", "物料标签打印", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                // 导出前同步编辑器中的未保存内容，但不写入完整版数据库。
                if (!TrySyncCurrentTemplateFromEditor()) return;

                var dialog = new SaveFileDialog
                {
                    Filter = "物料标签外发配置 (*.mlpconfig)|*.mlpconfig|所有文件 (*.*)|*.*",
                    FileName = "物料标签打印外发配置.mlpconfig",
                    DefaultExt = ".mlpconfig",
                    AddExtension = true,
                    Title = "导出外发配置"
                };
                if (dialog.ShowDialog() != true) return;

                PrintConfigurationPackageService.Save(dialog.FileName, _currentProfile, _currentTemplate);
                StatusText.Text = "外发配置已导出。";
                MessageBox.Show("外发配置已导出，可交付供应商使用。", "物料标签打印", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("导出外发配置失败：" + ex.Message, "物料标签打印", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private bool TrySyncCurrentTemplateFromEditor()
        {
            if (_currentTemplate == null) return false;
            CommitCurrentContentPartEdit();
            _currentTemplate.Name = TemplateNameBox.Text.Trim();
            if (!TryParsePositiveDimension(TemplatePrintWidthBox.Text, _currentTemplate.PrintWidthMm, out var width)
                || !TryParsePositiveDimension(TemplatePrintHeightBox.Text, _currentTemplate.PrintHeightMm, out var height))
            {
                MessageBox.Show("模板宽度和高度必须是有限的正数。", "物料标签打印", MessageBoxButton.OK, MessageBoxImage.Information);
                return false;
            }

            _currentTemplate.PrintWidthMm = width;
            _currentTemplate.PrintHeightMm = height;
            SyncTemplatePaperSize(_currentTemplate);
            ApplyTemplateCanvasSize(_currentTemplate);
            RefreshAllEditorElementLayouts();
            _currentTemplate.Elements.Clear();
            foreach (var element in EditorCanvas.Children
                         .OfType<FrameworkElement>()
                         .Select(child => child.Tag)
                         .OfType<TemplateElement>())
            {
                _currentTemplate.Elements.Add(TemplateCloneService.Clone(element));
            }

            return true;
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

        private static bool TryParsePositiveDimension(string text, double fallback, out double value)
        {
            value = ParseDouble(text, fallback);
            return value > 0 && !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
