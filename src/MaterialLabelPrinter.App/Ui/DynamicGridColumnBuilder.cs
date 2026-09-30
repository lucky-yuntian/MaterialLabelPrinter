using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using MaterialLabelPrinter.App.Models;

namespace MaterialLabelPrinter.App.Ui
{
    internal sealed class DynamicGridColumnBuilder
    {
        private readonly Style _cellStyle;
        private readonly Style _editingStyle;
        private readonly Style _packageCellStyle;
        private readonly Style _selectionCheckBoxStyle;

        public DynamicGridColumnBuilder(Style cellStyle, Style editingStyle)
        {
            _cellStyle = cellStyle;
            _editingStyle = editingStyle;
            _packageCellStyle = new Style(typeof(TextBlock)) { BasedOn = _cellStyle };
            _packageCellStyle.Setters.Add(new Setter(TextBlock.ForegroundProperty, new SolidColorBrush(Color.FromRgb(37, 99, 235))));
            _packageCellStyle.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.Bold));

            // 选择列使用 WPF 标准复选框外观，避免继承页面上的装饰性复选框模板。
            _selectionCheckBoxStyle = new Style(typeof(CheckBox));
            _selectionCheckBoxStyle.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center));
            _selectionCheckBoxStyle.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
        }

        public void BuildRowsColumns(DataGrid grid, FieldProfile profile, Func<FieldDefinitionConfig, bool> shouldHideField)
        {
            var selectionColumn = new DataGridCheckBoxColumn
            {
                Header = "选择",
                Binding = new Binding("IsSelected") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
                IsReadOnly = false,
                Width = 54,
                CanUserReorder = false,
                SortMemberPath = "__selected",
                ElementStyle = _selectionCheckBoxStyle,
                EditingElementStyle = _selectionCheckBoxStyle
            };
            grid.Columns.Add(selectionColumn);

            grid.Columns.Add(CreateTextColumn(
                "序号",
                new Binding
                {
                    RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(DataGridRow), 1),
                    Path = new PropertyPath("Header")
                },
                isReadOnly: true,
                minWidth: 44,
                key: "__row_number"));

            // 业务高频字段固定紧跟选择和序号，确保列表默认顺序为：选择、序号、包装量、装箱量、业务字段。
            var packageColumn = CreateTextColumn(
                "包装量",
                new Binding("包装量")
                {
                    Mode = BindingMode.TwoWay,
                    UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                },
                isReadOnly: false,
                minWidth: 80,
                key: "包装量");
            packageColumn.ElementStyle = _packageCellStyle;
            grid.Columns.Add(packageColumn);

            var boxColumn = CreateTextColumn(
                "装箱量",
                new Binding("装箱量") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
                isReadOnly: false,
                minWidth: 80,
                key: "装箱量");
            boxColumn.ElementStyle = _packageCellStyle;
            grid.Columns.Add(boxColumn);

            foreach (var field in profile.Fields.OrderBy(x => x.SortOrder))
            {
                if (field.Key == "包装量" || field.Key == "装箱量"
                    || field.Key == "日期" || field.Key == "流水号" || field.Key == "流转张数" || field.Key == "装箱流转张数")
                {
                    continue;
                }

                if (shouldHideField(field))
                {
                    continue;
                }

                grid.Columns.Add(CreateTextColumn(
                    string.IsNullOrWhiteSpace(field.DisplayName) ? field.Key : field.DisplayName,
                    new Binding($"Values[{field.Key}]")
                    {
                        Mode = BindingMode.TwoWay,
                        UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                    },
                    isReadOnly: false,
                    minWidth: 72,
                    maxWidth: 360,
                    key: field.Key));
            }

            grid.Columns.Add(CreateTextColumn("日期", new Binding("日期"), isReadOnly: false, minWidth: 72, key: "日期"));
            grid.Columns.Add(CreateTextColumn("流水号", new Binding("流水号"), isReadOnly: false, minWidth: 72, key: "流水号"));
            grid.Columns.Add(CreateTextColumn("流转张数", new Binding("流转张数"), isReadOnly: true, minWidth: 88, key: "流转张数"));

            grid.Columns.Add(CreateTextColumn(
                "打印张数", new Binding("打印张数"), isReadOnly: true, minWidth: 80, key: "打印张数"));
            grid.Columns.Add(CreateTextColumn("拆分数量", new Binding("拆分数量"), isReadOnly: true, minWidth: 120, key: "拆分数量"));
            grid.Columns.Add(CreateTextColumn("装箱打印张数", new Binding("装箱打印张数"), isReadOnly: true, minWidth: 92, key: "装箱打印张数"));
            grid.Columns.Add(CreateTextColumn("装箱拆分数量", new Binding("装箱拆分数量"), isReadOnly: true, minWidth: 120, key: "装箱拆分数量"));
        }

        public void ApplyTextStyles(IEnumerable<DataGrid> grids)
        {
            foreach (var grid in grids)
            {
                ApplyTextStyle(grid);
            }
        }

        public void ApplyTextStyle(DataGrid grid)
        {
            foreach (var column in grid.Columns.OfType<DataGridTextColumn>())
            {
                column.ElementStyle = column.SortMemberPath == "包装量" || column.SortMemberPath == "装箱量" ? _packageCellStyle : _cellStyle;
                column.EditingElementStyle = _editingStyle;
            }
        }

        private DataGridTextColumn CreateTextColumn(string header, BindingBase binding, bool isReadOnly, double minWidth, double? maxWidth = null, string? key = null)
        {
            var column = new DataGridTextColumn
            {
                Header = header,
                Binding = binding,
                IsReadOnly = isReadOnly,
                Width = DataGridLength.Auto,
                MinWidth = minWidth,
                CanUserResize = true,
                CanUserReorder = key != "__row_number",
                SortMemberPath = key ?? header,
                ElementStyle = _cellStyle,
                EditingElementStyle = _editingStyle
            };
            if (maxWidth.HasValue)
            {
                column.MaxWidth = maxWidth.Value;
            }

            return column;
        }
    }
}
