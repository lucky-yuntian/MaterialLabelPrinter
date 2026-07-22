using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using MaterialLabelPrinter.App.Models;

namespace MaterialLabelPrinter.App.Ui
{
    internal sealed class DynamicGridColumnBuilder
    {
        private readonly Style _cellStyle;
        private readonly Style _editingStyle;

        public DynamicGridColumnBuilder(Style cellStyle, Style editingStyle)
        {
            _cellStyle = cellStyle;
            _editingStyle = editingStyle;
        }

        public void BuildRowsColumns(DataGrid grid, FieldProfile profile, Func<FieldDefinitionConfig, bool> shouldHideField)
        {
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

            grid.Columns.Add(CreateTextColumn(
                "包装量",
                new Binding("包装量")
                {
                    Mode = BindingMode.TwoWay,
                    UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                },
                isReadOnly: false,
                minWidth: 80,
                key: "包装量"));

            foreach (var field in profile.Fields.OrderBy(x => x.SortOrder))
            {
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

            grid.Columns.Add(CreateTextColumn(
                "打印张数", new Binding("打印张数"), isReadOnly: true, minWidth: 80, key: "打印张数"));
            grid.Columns.Add(CreateTextColumn("拆分数量", new Binding("拆分数量"), isReadOnly: true, minWidth: 120, key: "拆分数量"));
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
                column.ElementStyle = _cellStyle;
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
