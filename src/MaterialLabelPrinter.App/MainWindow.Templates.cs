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
            CommitCurrentContentPartEdit();
            _currentTemplate.Name = TemplateNameBox.Text.Trim();
            _currentTemplate.PrintWidthMm = Math.Max(1, ParseDouble(TemplatePrintWidthBox.Text, _currentTemplate.PrintWidthMm));
            _currentTemplate.PrintHeightMm = Math.Max(1, ParseDouble(TemplatePrintHeightBox.Text, _currentTemplate.PrintHeightMm));
            SyncTemplatePaperSize(_currentTemplate);
            ApplyTemplateCanvasSize(_currentTemplate);
            ReflowCurrentTemplate();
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
            CommitCurrentContentPartEdit();
            _currentTemplate.PrintWidthMm = Math.Max(1, ParseDouble(TemplatePrintWidthBox.Text, _currentTemplate.PrintWidthMm));
            _currentTemplate.PrintHeightMm = Math.Max(1, ParseDouble(TemplatePrintHeightBox.Text, _currentTemplate.PrintHeightMm));
            SyncTemplatePaperSize(_currentTemplate);
            ApplyTemplateCanvasSize(_currentTemplate);
            ReflowCurrentTemplate();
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
    }
}
