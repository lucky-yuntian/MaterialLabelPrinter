using System.Windows;
using System.Windows.Controls;

namespace MaterialLabelPrinter.App.Ui
{
    internal static class ContextMenuFactory
    {
        public static ContextMenu CreateRowsHeaderMenu(RoutedEventHandler addField)
        {
            var menu = new ContextMenu();
            menu.Items.Add(CreateMenuItem("新增字段", addField));
            return menu;
        }

        public static ContextMenu CreateRowsBodyMenu(RoutedEventHandler addRow, RoutedEventHandler deleteRow)
        {
            var menu = new ContextMenu();
            menu.Items.Add(CreateMenuItem("新增行", addRow));
            menu.Items.Add(CreateMenuItem("删除行", deleteRow));
            return menu;
        }

        public static ContextMenu CreateProfileFieldsMenu(RoutedEventHandler addField, RoutedEventHandler deleteField, bool canDelete)
        {
            var menu = new ContextMenu();
            menu.Items.Add(CreateMenuItem("新增字段", addField));
            if (canDelete)
            {
                menu.Items.Add(CreateMenuItem("删除字段", deleteField));
            }
            return menu;
        }

        public static MenuItem CreateMenuItem(string header, RoutedEventHandler clickHandler)
        {
            var item = new MenuItem { Header = header };
            item.Click += clickHandler;
            return item;
        }
    }
}
