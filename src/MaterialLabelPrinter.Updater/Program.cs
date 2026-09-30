using System;
using System.Windows;

namespace MaterialLabelPrinter.Updater
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                var taskPath = ReadTaskPath(args);
                var app = new App();
                app.Run(new UpdaterWindow(taskPath));
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show("自动更新失败：" + ex.Message, "物料标签打印", MessageBoxButton.OK, MessageBoxImage.Warning);
                return 1;
            }
        }

        private static string ReadTaskPath(string[] args)
        {
            for (var i = 0; i + 1 < args.Length; i++)
                if (string.Equals(args[i], "--task", StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            throw new ArgumentException("更新器缺少 --task 参数。");
        }
    }
}
