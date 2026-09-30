using System;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using MaterialLabelPrinter.App.Services;

namespace MaterialLabelPrinter.App
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            base.OnStartup(e);
            DispatcherUnhandledException += App_DispatcherUnhandledException;

            var mainWindow = new MainWindow();
            MainWindow = mainWindow;
            mainWindow.Show();

            try
            {
                DatabaseService.Initialize();
            }
            catch (Exception ex)
            {
                MessageBox.Show("初始化本地数据库失败：" + ex.Message, "物料标签打印",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            // 防止窗口关闭或延迟 UI 回调中的异常直接终止整个 WPF 进程。
            System.Diagnostics.Debug.WriteLine("未处理的界面异常：" + e.Exception);
            e.Handled = true;
        }
    }
}
