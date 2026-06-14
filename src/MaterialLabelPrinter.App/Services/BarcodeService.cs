using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Media.Imaging;
using ZXing;

namespace MaterialLabelPrinter.App.Services
{
    public static class BarcodeService
    {
        public static BitmapImage Generate(string text, BarcodeFormat format, int width, int height)
        {
            var writer = new BarcodeWriter
            {
                Format = format,
                Options = { Width = width, Height = height, Margin = 1 }
            };

            using var bitmap = writer.Write(string.IsNullOrEmpty(text) ? " " : text);
            return ToBitmapImage(bitmap);
        }

        private static BitmapImage ToBitmapImage(Bitmap bitmap)
        {
            using var stream = new MemoryStream();
            bitmap.Save(stream, ImageFormat.Png);
            stream.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
    }
}
