using System;
using System.Text;
using System.Windows;
using MaterialLabelPrinter.App.Services;

namespace MaterialLabelPrinter.App
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            base.OnStartup(e);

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
    }
}
