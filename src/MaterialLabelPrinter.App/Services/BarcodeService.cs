using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ZXing;
using ZXing.Common;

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

        /// <summary>
        /// 为打印路径生成矢量条码，避免热敏打印机再次缩放 PNG 后出现边缘发虚。
        /// </summary>
        public static DrawingImage GenerateVector(string text, BarcodeFormat format, double width, double height)
        {
            var safeWidth = Math.Max(1, width);
            var safeHeight = Math.Max(1, height);
            var writer = new BarcodeWriterGeneric
            {
                Format = format,
                Options = new EncodingOptions { Margin = 1 }
            };
            var matrix = writer.Encode(string.IsNullOrWhiteSpace(text) ? " " : text);
            var sourceWidth = Math.Max(1, matrix.Width);
            var sourceHeight = Math.Max(1, matrix.Height);
            var isQrCode = format == BarcodeFormat.QR_CODE;
            var scaleX = isQrCode
                ? Math.Min(safeWidth / sourceWidth, safeHeight / sourceHeight)
                : safeWidth / sourceWidth;
            var scaleY = isQrCode ? scaleX : safeHeight / sourceHeight;
            var drawWidth = sourceWidth * scaleX;
            var drawHeight = sourceHeight * scaleY;
            var offsetX = (safeWidth - drawWidth) / 2d;
            var offsetY = (safeHeight - drawHeight) / 2d;
            var group = new DrawingGroup();

            using (var context = group.Open())
            {
                // 固定绘制边界，禁止 Image.Stretch 对二维码进行二次非等比缩放。
                context.DrawRectangle(System.Windows.Media.Brushes.Transparent, null, new Rect(0, 0, safeWidth, safeHeight));
                for (var row = 0; row < sourceHeight; row++)
                {
                    var column = 0;
                    while (column < sourceWidth)
                    {
                        while (column < sourceWidth && !matrix[column, row]) column++;
                        var start = column;
                        while (column < sourceWidth && matrix[column, row]) column++;
                        if (start < column)
                        {
                            context.DrawRectangle(System.Windows.Media.Brushes.Black, null, new Rect(
                                offsetX + start * scaleX,
                                offsetY + row * scaleY,
                                (column - start) * scaleX,
                                scaleY));
                        }
                    }
                }
            }

            group.Freeze();
            var image = new DrawingImage(group);
            image.Freeze();
            return image;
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
