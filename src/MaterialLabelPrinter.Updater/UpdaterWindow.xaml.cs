using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Runtime.Serialization.Json;
using System.Threading.Tasks;
using System.Windows;
using MaterialLabelPrinter.Core.Models;

namespace MaterialLabelPrinter.Updater
{
    public partial class UpdaterWindow : Window
    {
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        private readonly string _taskPath;
        private bool _running;
        private bool _allowClose;

        public UpdaterWindow(string taskPath)
        {
            InitializeComponent();
            _taskPath = taskPath;
            Closing += OnClosing;
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e) { if (_running && !_allowClose) e.Cancel = true; }
        private async void Window_Loaded(object sender, RoutedEventArgs e) { await RunAsync(); }
        private async void RetryButton_Click(object sender, RoutedEventArgs e) { await RunAsync(); }
        private void CloseButton_Click(object sender, RoutedEventArgs e) { _allowClose = true; Close(); }
        private void CopyErrorButton_Click(object sender, RoutedEventArgs e) { try { Clipboard.SetText(StatusText.Text); } catch { } }

        private async Task RunAsync()
        {
            if (_running) return;
            _running = true;
            RetryButton.Visibility = Visibility.Collapsed;
            CopyErrorButton.Visibility = Visibility.Collapsed;
            CloseButton.Visibility = Visibility.Collapsed;
            var currentVersion = "未知版本";
            try
            {
                var task = LoadTask();
                currentVersion = string.IsNullOrWhiteSpace(task.CurrentVersion) ? currentVersion : task.CurrentVersion;
                var packageName = Path.GetFileName(task.PackageFileName);
                if (string.IsNullOrWhiteSpace(packageName) || !packageName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("更新包必须是 setup.exe 安装程序：" + task.PackageFileName);
                if (task.ParentProcessId <= 0 || task.FileSize <= 0 || string.IsNullOrWhiteSpace(task.DownloadUrl)
                    || string.IsNullOrWhiteSpace(task.SigningKeyUrl) || string.IsNullOrWhiteSpace(task.Sha256)
                    || string.IsNullOrWhiteSpace(task.Signature)) throw new InvalidDataException("更新任务缺少安装包校验信息。");

                var root = Path.Combine(Path.GetTempPath(), "MaterialLabelPrinter", "setup", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(root);
                var packagePath = Path.Combine(root, packageName);
                SetStatus("正在下载 setup.exe...");
                await DownloadAsync(task.DownloadUrl, packagePath, task.FileSize);
                SetStatus("正在校验安装包...");
                await VerifyAsync(task, packagePath);
                SetStatus("正在等待原程序退出...");
                await WaitForParentAsync(task.ParentProcessId);
                SetStatus("正在启动安装程序...");
                var process = Process.Start(new ProcessStartInfo { FileName = packagePath, WorkingDirectory = root, UseShellExecute = true });
                if (process == null) throw new InvalidOperationException("无法启动 setup.exe 安装程序。");
                _allowClose = true;
                await Task.Delay(300);
                Application.Current.Shutdown(0);
            }
            catch (Exception ex)
            {
                SetStatus("更新失败：" + ex.Message + "\n当前程序版本：" + currentVersion + "\n任务文件：" + _taskPath);
                RetryButton.Visibility = Visibility.Visible;
                CopyErrorButton.Visibility = Visibility.Visible;
                CloseButton.Visibility = Visibility.Visible;
            }
            finally { _running = false; }
        }

        private UpdateTask LoadTask()
        {
            if (!File.Exists(_taskPath)) throw new FileNotFoundException("更新任务不存在。", _taskPath);
            using (var stream = File.OpenRead(_taskPath))
            {
                var task = new DataContractJsonSerializer(typeof(UpdateTask)).ReadObject(stream) as UpdateTask;
                if (task == null) throw new InvalidDataException("更新任务无效。");
                return task;
            }
        }

        private async Task DownloadAsync(string url, string path, long expectedSize)
        {
            using (var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                using (var input = await response.Content.ReadAsStreamAsync())
                using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var buffer = new byte[128 * 1024]; long total = 0; int read;
                    while ((read = await input.ReadAsync(buffer, 0, buffer.Length)) > 0)
                    {
                        await output.WriteAsync(buffer, 0, read); total += read;
                        Progress.Value = Math.Min(100, total * 100d / expectedSize);
                    }
                    if (total != expectedSize) throw new InvalidDataException("下载文件大小与发布清单不一致。");
                }
            }
        }

        private static async Task VerifyAsync(UpdateTask task, string packagePath)
        {
            byte[] hash;
            using (var input = File.OpenRead(packagePath)) using (var sha = SHA256.Create()) hash = sha.ComputeHash(input);
            var actualHash = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            if (!string.Equals(actualHash, task.Sha256.Trim(), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("安装包 SHA-256 校验失败。");
            var pem = await Http.GetStringAsync(task.SigningKeyUrl);
            using (var rsa = RsaFromPem(pem)) using (var input = File.OpenRead(packagePath))
            {
                byte[] signature;
                try { signature = Convert.FromBase64String(task.Signature); } catch (FormatException ex) { throw new InvalidDataException("安装包签名格式无效。", ex); }
                if (!rsa.VerifyData(input, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)) throw new CryptographicException("安装包签名校验失败。");
            }
        }

        // net48 没有 RSA.ImportFromPem，这里解析服务器返回的 SubjectPublicKeyInfo 或 RSA PUBLIC KEY。
        private static RSA RsaFromPem(string pem)
        {
            var begin = pem.IndexOf("-----BEGIN", StringComparison.Ordinal); var end = pem.IndexOf("-----END", StringComparison.Ordinal);
            if (begin < 0 || end <= begin) throw new InvalidDataException("更新服务返回的 RSA 公钥格式无效。");
            var headerEnd = pem.IndexOf("-----", begin + 10, StringComparison.Ordinal); var bodyStart = pem.IndexOf('\n', headerEnd);
            if (headerEnd < 0 || bodyStart < 0) throw new InvalidDataException("更新服务返回的 RSA 公钥格式无效。");
            var body = pem.Substring(bodyStart + 1, end - bodyStart - 1).Replace("\r", "").Replace("\n", "").Trim();
            var der = Convert.FromBase64String(body); var reader = new DerReader(der); var outer = reader.ReadSequence(); var first = outer.ReadElement();
            if (first.Tag == 0x30) { var keyBits = outer.ReadElement(); return RsaFromPkcs1(new DerReader(keyBits.Value).ReadBitString()); }
            return RsaFromPkcs1(der);
        }

        private static RSA RsaFromPkcs1(byte[] der)
        {
            var sequence = new DerReader(der).ReadSequence(); var modulus = sequence.ReadInteger(); var exponent = sequence.ReadInteger();
            var rsa = RSA.Create(); rsa.ImportParameters(new RSAParameters { Modulus = modulus, Exponent = exponent }); return rsa;
        }

        private async Task WaitForParentAsync(int processId)
        {
            try
            {
                using (var process = Process.GetProcessById(processId))
                {
                    for (var i = 0; i < 600 && !process.HasExited; i++) await Task.Delay(100);
                    if (!process.HasExited) throw new TimeoutException("原程序未能及时退出。");
                }
            }
            catch (ArgumentException) { }
        }

        private void SetStatus(string text) { StatusText.Text = text; if (text.Contains("启动", StringComparison.Ordinal)) Progress.Value = 100; }

        private sealed class DerReader
        {
            private readonly byte[] _data; private int _offset;
            public DerReader(byte[] data) { _data = data; }
            public DerReader ReadSequence() { return new DerReader(ReadElement(0x30).Value); }
            public DerElement ReadElement() { return ReadElement(null); }
            private DerElement ReadElement(byte? expectedTag)
            {
                if (_offset >= _data.Length) throw new InvalidDataException("RSA 公钥 DER 数据不完整。");
                var tag = _data[_offset++]; if (expectedTag.HasValue && tag != expectedTag.Value) throw new InvalidDataException("RSA 公钥 DER 标签无效。");
                if (_offset >= _data.Length) throw new InvalidDataException("RSA 公钥 DER 长度无效。");
                var lengthByte = _data[_offset++]; var length = lengthByte & 0x7F;
                if ((lengthByte & 0x80) != 0) { var count = lengthByte & 0x7F; if (count == 0 || count > 4 || _offset + count > _data.Length) throw new InvalidDataException("RSA 公钥 DER 长度无效。"); length = 0; for (var i = 0; i < count; i++) length = (length << 8) | _data[_offset++]; }
                if (_offset + length > _data.Length) throw new InvalidDataException("RSA 公钥 DER 数据不完整。");
                var value = new byte[length]; Buffer.BlockCopy(_data, _offset, value, 0, length); _offset += length; return new DerElement(tag, value);
            }
            public byte[] ReadInteger() { var value = ReadElement(0x02).Value; var start = value.Length > 1 && value[0] == 0 ? 1 : 0; var result = new byte[value.Length - start]; Buffer.BlockCopy(value, start, result, 0, result.Length); return result; }
            public byte[] ReadBitString() { var value = ReadElement(0x03).Value; if (value.Length == 0 || value[0] != 0) throw new InvalidDataException("RSA 公钥 BIT STRING 无效。"); var result = new byte[value.Length - 1]; Buffer.BlockCopy(value, 1, result, 0, result.Length); return result; }
        }

        private sealed class DerElement
        {
            public byte Tag { get; private set; } public byte[] Value { get; private set; }
            public DerElement(byte tag, byte[] value) { Tag = tag; Value = value; }
        }
    }
}
