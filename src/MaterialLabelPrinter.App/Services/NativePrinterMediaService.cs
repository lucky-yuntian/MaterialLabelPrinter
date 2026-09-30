using System;
using System.Collections.Generic;
using System.Drawing.Printing;
using System.Linq;
using System.Printing;
using System.Printing.Interop;
using System.Runtime.InteropServices;
using System.Text;

namespace MaterialLabelPrinter.App.Services
{
    internal sealed class PrinterQueueHandle : IDisposable
    {
        private readonly PrintServer _server;
        public PrintQueue Queue { get; }

        public PrinterQueueHandle(PrintServer server, PrintQueue queue)
        {
            _server = server;
            Queue = queue;
        }

        public void Dispose()
        {
            Queue.Dispose();
            _server.Dispose();
        }
    }

    internal sealed class DriverPaperForm
    {
        public short? PaperCode { get; }
        public string Name { get; }
        public double WidthMm { get; }
        public double HeightMm { get; }

        public DriverPaperForm(short? paperCode, string name, double widthMm, double heightMm)
        {
            PaperCode = paperCode;
            Name = name;
            WidthMm = widthMm;
            HeightMm = heightMm;
        }
    }

    internal static class DriverPaperFormSelector
    {
        private const double ToleranceMm = 0.25;

        public static DriverPaperForm? FindMatch(IEnumerable<DriverPaperForm> forms, double widthMm, double heightMm)
        {
            var list = forms.Where(x => x.WidthMm > 0 && x.HeightMm > 0).ToList();
            return list.Where(x => Matches(x.WidthMm, x.HeightMm, widthMm, heightMm))
                .OrderByDescending(x => x.PaperCode.HasValue)
                .FirstOrDefault()
                ?? list.Where(x => Matches(x.WidthMm, x.HeightMm, heightMm, widthMm))
                    .OrderByDescending(x => x.PaperCode.HasValue)
                    .FirstOrDefault();
        }

        private static bool Matches(double actualWidth, double actualHeight, double expectedWidth, double expectedHeight) =>
            Math.Abs(actualWidth - expectedWidth) <= ToleranceMm && Math.Abs(actualHeight - expectedHeight) <= ToleranceMm;
    }

    internal static class NativePrinterMediaService
    {
        private const short DcPapers = 2;
        private const short DcPaperSize = 3;
        private const short DcPaperNames = 16;
        private const int PaperNameLength = 64;
        private const int DmOutBuffer = 0x00000002;
        private const int DmInBuffer = 0x00000008;
        private const int DmOrientation = 0x00000001;
        private const int DmPaperSize = 0x00000002;
        private const int DmFormName = 0x00010000;
        private const int DmInPrompt = 0x00000004;
        private const short DmPortrait = 1;
        private const short DmLandscape = 2;

        /// <summary>枚举本机已安装打印机和 Windows 连接的共享打印机。</summary>
        public static IReadOnlyList<string> GetInstalledPrinterNames()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string name in PrinterSettings.InstalledPrinters)
                {
                    if (!string.IsNullOrWhiteSpace(name)) names.Add(name.Trim());
                }
            }
            catch { }

            try
            {
                using var server = new LocalPrintServer();
                foreach (var queue in server.GetPrintQueues(new[] { EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections }))
                {
                    using (queue)
                    {
                        if (!string.IsNullOrWhiteSpace(queue.FullName)) names.Add(queue.FullName.Trim());
                    }
                }
            }
            catch when (names.Count > 0) { }

            return names.OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>解析共享打印机路径，支持 \服务器\共享名。</summary>
        public static bool TryParseSharedPrinterPath(string? value, out string serverName, out string queueName)
        {
            serverName = string.Empty;
            queueName = string.Empty;
            var path = value?.Trim() ?? string.Empty;
            if (!path.StartsWith(@"\\", StringComparison.Ordinal)) return false;
            var parts = path.Substring(2).Split('\\');
            if (parts.Length != 2 || parts.Any(string.IsNullOrWhiteSpace)) return false;
            serverName = @"\\" + parts[0].Trim();
            queueName = parts[1].Trim();
            return true;
        }

        public static PrinterQueueHandle OpenPrintQueue(string printerName)
        {
            PrintServer server;
            string queueName;
            if (TryParseSharedPrinterPath(printerName, out var serverName, out var sharedQueueName))
            {
                server = new PrintServer(serverName);
                queueName = sharedQueueName;
            }
            else
            {
                server = new LocalPrintServer();
                queueName = printerName;
            }

            try
            {
                return new PrinterQueueHandle(server, new PrintQueue(server, queueName));
            }
            catch
            {
                server.Dispose();
                throw new InvalidOperationException("无法打开所选打印机，请确认打印机驱动和打印后台服务正常。");
            }
        }

        public static PrintTicket CreateDriverTicket(PrintQueue queue, double widthMm, double heightMm, string? savedDevModeBase64 = null)
        {
            if (!string.IsNullOrWhiteSpace(savedDevModeBase64))
            {
                try
                {
                    var saved = Convert.FromBase64String(savedDevModeBase64);
                    if (ValidateSavedProfile(queue.FullName, saved, out var ticket)) return ticket!;
                    // 保存的配置属于其他驱动、长度已变化或被驱动拒绝时，必须让调用方明确处理失效状态。
                    throw new InvalidOperationException("保存的打印机驱动配置已失效。");
                }
                catch (FormatException) { throw new InvalidOperationException("保存的打印机驱动配置格式无效。"); }
                catch (ArgumentException) { throw new InvalidOperationException("保存的打印机驱动配置格式无效。"); }
            }
            var devMode = CreateDefaultDevMode(queue.FullName, out var printer);
            try
            {
            var forms = ReadForms(queue.FullName, devMode, printer);
            // 驱动能力列表与 Windows 表单列表可能来自不同来源，重复项按尺寸去重但保留驱动编号。
            forms = forms
                .GroupBy(x => $"{x.Name}|{x.WidthMm:0.###}|{x.HeightMm:0.###}", StringComparer.OrdinalIgnoreCase)
                .Select(group => group.OrderByDescending(x => x.PaperCode.HasValue).First())
                .ToList();
                var match = DriverPaperFormSelector.FindMatch(forms, widthMm, heightMm);
                if (match == null)
                {
                    var names = string.Join("；", forms.Take(12).Select(x => $"{x.Name} ({x.WidthMm:0.##}×{x.HeightMm:0.##} mm)"));
                    throw new InvalidOperationException($"打印机“{queue.FullName}”未找到 {widthMm:0.##}×{heightMm:0.##} mm 的驱动卷。已读取：{(string.IsNullOrWhiteSpace(names) ? "未读取到驱动卷" : names)}。");
                }

                var configured = ConfigureDevMode(devMode, match);
                try
                {
                    if (DocumentProperties(IntPtr.Zero, printer, queue.FullName, configured, configured, DmInBuffer | DmOutBuffer) <= 0)
                    {
                        throw new InvalidOperationException("打印机驱动拒绝了匹配的纸型。");
                    }

                    var converter = new PrintTicketConverter(queue.FullName, PrintTicketConverter.MaxPrintSchemaVersion);
                    return converter.ConvertDevModeToPrintTicket(ReadBytes(configured), PrintTicketScope.JobScope);
                }
                finally
                {
                    Marshal.FreeHGlobal(configured);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(devMode);
                ClosePrinter(printer);
            }
        }

        /// <summary>显示真实打印机驱动对话框并返回用户保存的完整 DEVMODE。</summary>
        public static byte[] ShowDriverSettings(IntPtr ownerHandle, string printerName)
        {
            var initial = CreateDefaultDevMode(printerName, out var printer);
            try
            {
                var result = DocumentProperties(ownerHandle, printer, printerName, initial, initial,
                    DmInPrompt | DmInBuffer | DmOutBuffer);
                if (result != 1) throw new InvalidOperationException("无法打开打印机驱动设置，或用户取消了设置。");
                return ReadBytes(initial);
            }
            finally
            {
                Marshal.FreeHGlobal(initial);
                ClosePrinter(printer);
            }
        }

        /// <summary>检查保存的 DEVMODE 是否仍属于当前驱动，并转换为打印票据。</summary>
        public static bool ValidateSavedProfile(string printerName, byte[] bytes, out PrintTicket? ticket)
        {
            ticket = null;
            if (bytes == null || bytes.Length < Marshal.SizeOf<DevModeHeader>()) return false;
            IntPtr printer = IntPtr.Zero;
            IntPtr mode = IntPtr.Zero;
            try
            {
                printer = OpenPrinterOrThrow(printerName);
                var header = ReadHeader(bytes); // 先验证头部长度，避免读取驱动私有区越界。
                var length = header.DmSize + header.DmDriverExtra;
                if (header.DmSize < Marshal.SizeOf<DevModeHeader>() || length <= 0 || length != bytes.Length) return false;
                var currentSize = DocumentProperties(IntPtr.Zero, printer, printerName, IntPtr.Zero, IntPtr.Zero, 0);
                if (currentSize <= 0 || currentSize != bytes.Length) return false;
                mode = Marshal.AllocHGlobal(length);
                Marshal.Copy(bytes, 0, mode, length);
                if (DocumentProperties(IntPtr.Zero, printer, printerName, mode, mode, DmInBuffer | DmOutBuffer) <= 0) return false;
                var converter = new PrintTicketConverter(printerName, PrintTicketConverter.MaxPrintSchemaVersion);
                ticket = converter.ConvertDevModeToPrintTicket(ReadBytes(mode), PrintTicketScope.JobScope);
                return ticket != null;
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is COMException || ex is ArgumentException)
            {
                return false;
            }
            finally
            {
                if (mode != IntPtr.Zero) Marshal.FreeHGlobal(mode);
                if (printer != IntPtr.Zero) ClosePrinter(printer);
            }
        }

        /// <summary>按标签尺寸修正保存配置中的方向字段。</summary>
        public static byte[] ApplyOrientationToProfile(byte[] bytes, double widthMm, double heightMm)
        {
            if (bytes == null || bytes.Length < Marshal.SizeOf<DevModeHeader>()) throw new InvalidOperationException("已保存驱动配置无效。");
            var header = ReadHeader(bytes);
            var length = header.DmSize + header.DmDriverExtra;
            if (length != bytes.Length) throw new InvalidOperationException("已保存驱动配置长度已变化。");
            header.DmFields |= DmOrientation;
            header.DmOrientation = widthMm > heightMm ? DmLandscape : DmPortrait;
            var result = (byte[])bytes.Clone();
            var ptr = Marshal.AllocHGlobal(length);
            try { Marshal.Copy(result, 0, ptr, length); Marshal.StructureToPtr(header, ptr, false); Marshal.Copy(ptr, result, 0, length); return result; }
            finally { Marshal.FreeHGlobal(ptr); }
        }

        private static IntPtr CreateDefaultDevMode(string printerName, out IntPtr printer)
        {
            printer = OpenPrinterOrThrow(printerName);
            var size = DocumentProperties(IntPtr.Zero, printer, printerName, IntPtr.Zero, IntPtr.Zero, 0);
            if (size <= 0)
            {
                ClosePrinter(printer);
                throw new InvalidOperationException("无法读取打印机驱动设置。");
            }

            var mode = Marshal.AllocHGlobal(size);
            if (DocumentProperties(IntPtr.Zero, printer, printerName, mode, IntPtr.Zero, DmOutBuffer) <= 0)
            {
                Marshal.FreeHGlobal(mode);
                ClosePrinter(printer);
                throw new InvalidOperationException("无法初始化打印机驱动设置。");
            }

            return mode;
        }

        private static List<DriverPaperForm> ReadForms(string printerName, IntPtr devMode, IntPtr printer)
        {
            var driverForms = ReadDriverPaperForms(printerName, devMode);
            var spoolerForms = ReadSpoolerForms(printerName);
            var result = driverForms.ToList();
            foreach (var form in spoolerForms)
            {
                var index = result.FindIndex(x => string.Equals(x.Name, form.Name, StringComparison.OrdinalIgnoreCase));
                if (index >= 0 && (result[index].WidthMm <= 0 || result[index].HeightMm <= 0))
                {
                    result[index] = new DriverPaperForm(result[index].PaperCode, form.Name, form.WidthMm, form.HeightMm);
                }
                else if (index < 0)
                {
                    result.Add(form);
                }
            }
            return result;
        }

        private static List<DriverPaperForm> ReadDriverPaperForms(string printerName, IntPtr devMode)
        {
            var count = DeviceCapabilities(printerName, null, DcPapers, IntPtr.Zero, devMode);
            if (count <= 0) return new List<DriverPaperForm>();
            var codes = Marshal.AllocHGlobal(sizeof(short) * count);
            var sizes = Marshal.AllocHGlobal(sizeof(int) * 2 * count);
            var names = Marshal.AllocHGlobal(sizeof(char) * PaperNameLength * count);
            try
            {
                if (DeviceCapabilities(printerName, null, DcPapers, codes, devMode) != count
                    || DeviceCapabilities(printerName, null, DcPaperSize, sizes, devMode) != count
                    || DeviceCapabilities(printerName, null, DcPaperNames, names, devMode) != count)
                {
                    return new List<DriverPaperForm>();
                }
                var result = new List<DriverPaperForm>(count);
                for (var i = 0; i < count; i++)
                {
                    var code = Marshal.ReadInt16(codes, i * sizeof(short));
                    var width = Marshal.ReadInt32(sizes, i * sizeof(int) * 2) / 10d;
                    var height = Marshal.ReadInt32(sizes, i * sizeof(int) * 2 + sizeof(int)) / 10d;
                    var name = Marshal.PtrToStringUni(IntPtr.Add(names, i * PaperNameLength * sizeof(char)), PaperNameLength)?.TrimEnd('\0', ' ') ?? "";
                    result.Add(new DriverPaperForm(code, name, width, height));
                }
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(codes);
                Marshal.FreeHGlobal(sizes);
                Marshal.FreeHGlobal(names);
            }
        }

        private static List<DriverPaperForm> ReadSpoolerForms(string printerName)
        {
            if (!OpenPrinter(printerName, out var spoolerPrinter, IntPtr.Zero)) return new List<DriverPaperForm>();
            try
            {
                EnumForms(spoolerPrinter, 1, IntPtr.Zero, 0, out var requiredBytes, out _);
                if (requiredBytes <= 0) return new List<DriverPaperForm>();
                var buffer = Marshal.AllocHGlobal(requiredBytes);
                try
                {
                    if (!EnumForms(spoolerPrinter, 1, buffer, requiredBytes, out _, out var returned)) return new List<DriverPaperForm>();
                    var formSize = Marshal.SizeOf<FormInfo1>();
                    var result = new List<DriverPaperForm>(returned);
                    for (var i = 0; i < returned; i++)
                    {
                        var info = Marshal.PtrToStructure<FormInfo1>(IntPtr.Add(buffer, i * formSize));
                        var name = Marshal.PtrToStringUni(info.Name)?.Trim();
                        if (string.IsNullOrWhiteSpace(name) || info.Size.Width <= 0 || info.Size.Height <= 0) continue;
                        result.Add(new DriverPaperForm(null, name ?? string.Empty, info.Size.Width / 1000d, info.Size.Height / 1000d));
                    }
                    return result;
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
            finally { ClosePrinter(spoolerPrinter); }
        }
        private static IntPtr ConfigureDevMode(IntPtr source, DriverPaperForm form)
        {
            var header = Marshal.PtrToStructure<DevModeHeader>(source);
            var bytes = header.DmSize + header.DmDriverExtra;
            var result = Marshal.AllocHGlobal(bytes);
            var buffer = new byte[bytes];
            Marshal.Copy(source, buffer, 0, bytes);
            Marshal.Copy(buffer, 0, result, bytes);
            header.DmFields |= DmFormName | DmOrientation;
            if (form.PaperCode.HasValue)
            {
                header.DmFields |= DmPaperSize;
                header.DmPaperSize = form.PaperCode.Value;
            }
            else
            {
                header.DmFields &= ~DmPaperSize;
            }
            header.DmFormName = form.Name;
            header.DmOrientation = form.WidthMm > form.HeightMm ? DmLandscape : DmPortrait;
            Marshal.StructureToPtr(header, result, false);
            return result;
        }

        private static byte[] ReadBytes(IntPtr devMode)
        {
            var header = Marshal.PtrToStructure<DevModeHeader>(devMode);
            var result = new byte[header.DmSize + header.DmDriverExtra];
            Marshal.Copy(devMode, result, 0, result.Length);
            return result;
        }

        private static DevModeHeader ReadHeader(byte[] bytes)
        {
            var ptr = Marshal.AllocHGlobal(bytes.Length);
            try { Marshal.Copy(bytes, 0, ptr, bytes.Length); return Marshal.PtrToStructure<DevModeHeader>(ptr); }
            finally { Marshal.FreeHGlobal(ptr); }
        }

        private static IntPtr OpenPrinterOrThrow(string name)
        {
            if (OpenPrinter(name, out var printer, IntPtr.Zero)) return printer;
            throw new InvalidOperationException("无法打开打印机驱动。");
        }

        [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool OpenPrinter(string printerName, out IntPtr printer, IntPtr defaults);
        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool ClosePrinter(IntPtr printer);
        [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int DeviceCapabilities(string device, string? port, short capability, IntPtr output, IntPtr devMode);
        [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool EnumForms(IntPtr printer, int level, IntPtr buffer, int bufferSize, out int requiredBytes, out int returned);
        [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int DocumentProperties(IntPtr hwnd, IntPtr printer, string deviceName, IntPtr output, IntPtr input, int mode);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DevModeHeader
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DmDeviceName;
            public short DmSpecVersion, DmDriverVersion, DmSize, DmDriverExtra;
            public int DmFields;
            public short DmOrientation, DmPaperSize, DmPaperLength, DmPaperWidth, DmScale, DmCopies, DmDefaultSource, DmPrintQuality, DmColor, DmDuplex, DmYResolution, DmTtOption, DmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DmFormName;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FormInfo1
        {
            public int Flags;
            public IntPtr Name;
            public SizeL Size;
            public RectL ImageableArea;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SizeL { public int Width; public int Height; }

        [StructLayout(LayoutKind.Sequential)]
        private struct RectL { public int Left; public int Top; public int Right; public int Bottom; }
    }
}
