using System.Windows;
using System.Windows.Controls;
using MaterialLabelPrinter.App.Models;

namespace MaterialLabelPrinter.App.Services
{
    public static class TemplateTextAlignment
    {
        public static TextAlignment ToTextAlignment(TemplateHorizontalTextAlignment alignment)
        {
            switch (alignment)
            {
                case TemplateHorizontalTextAlignment.Center:
                    return TextAlignment.Center;
                case TemplateHorizontalTextAlignment.Right:
                    return TextAlignment.Right;
                default:
                    return TextAlignment.Left;
            }
        }

        public static VerticalAlignment ToVerticalAlignment(TemplateVerticalTextAlignment alignment)
        {
            switch (alignment)
            {
                case TemplateVerticalTextAlignment.Center:
                    return VerticalAlignment.Center;
                case TemplateVerticalTextAlignment.Bottom:
                    return VerticalAlignment.Bottom;
                default:
                    return VerticalAlignment.Top;
            }
        }
    }
}
