using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace MaterialLabelPrinter.App.Services
{
    public sealed class UpdateService
    {
        private static readonly HttpClient Client = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(10)
        };

        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        // 该公钥对应 UpdateServer 当前持久化的签名私钥，只信任固定公钥，不信任网络返回的公钥。
        private const string SigningModulus = "tPsJQYdg0wMGZbRtdfr8D2fw2ZBp6w7uwCaBDpd2RJsta+dF9QtnKDF2QZ3B1NjMnulWqHHZRBHx5/yawaF/vC4vyv4OlCZKm8oZFoyPFKfNaKXQaBP9KEPUEos6R+mXj3H8DGkgNpCE2IR26WF3Jh3GRkC4sqaSaJH6MsXum3TvTD2LuIJ4U6Xy/eHXL19I8LTMjP4bKdrrRf/fwmKr4HNNOj8kXvka5qY6xYG9C9FqfJ53XmNXR64Iw+zy7BEoforTB3dshGUfT4sig+BRGysdI4NvqXtjnWjR1JHi/zuxtg47q1MCxtyHU1pAkh3evh/pOO8rUS0hDS4MumpLGQ==";
        private const string SigningExponent = "AQAB";

        public static Uri BuildCheckUri(string serverUrl, string appId, string platform, string architecture, string currentVersion, string channel)
        {
            if (!Uri.TryCreate(serverUrl?.Trim(), UriKind.Absolute, out var baseUri)
                || (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
            {
                throw new ArgumentException("更新服务地址必须是 http 或 https 地址。", nameof(serverUrl));
            }

            if (string.IsNullOrWhiteSpace(appId)) throw new ArgumentException("应用标识不能为空。", nameof(appId));
            if (string.IsNullOrWhiteSpace(currentVersion)) throw new ArgumentException("当前版本不能为空。", nameof(currentVersion));

            var path = baseUri.AbsoluteUri.TrimEnd('/') + "/api/v1/updates/check";
            var query = "?appId=" + Uri.EscapeDataString(appId.Trim())
                + "&platform=" + Uri.EscapeDataString(platform ?? "Windows")
                + "&architecture=" + Uri.EscapeDataString(architecture ?? "X64")
                + "&currentVersion=" + Uri.EscapeDataString(currentVersion.Trim())
                + "&channel=" + Uri.EscapeDataString(string.IsNullOrWhiteSpace(channel) ? "stable" : channel.Trim());
            return new Uri(path + query, UriKind.Absolute);
        }

        public static Uri BuildDownloadUri(string serverUrl, string downloadUrl)
        {
            if (!Uri.TryCreate(serverUrl?.Trim(), UriKind.Absolute, out var baseUri)
                || (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
            {
                throw new ArgumentException("更新服务地址必须是 http 或 https 地址。", nameof(serverUrl));
            }

            if (!Uri.TryCreate(downloadUrl?.Trim(), UriKind.RelativeOrAbsolute, out var parsed))
            {
                throw new ArgumentException("更新下载地址无效。", nameof(downloadUrl));
            }

            var uri = parsed.IsAbsoluteUri ? parsed : new Uri(baseUri, parsed);
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            {
                throw new ArgumentException("更新下载地址必须是 http 或 https 地址。", nameof(downloadUrl));
            }

            return uri;
        }

        public async Task<UpdateManifest?> CheckAsync(string serverUrl, string appId, string currentVersion, string channel)
        {
            var uri = BuildCheckUri(serverUrl, appId, "Windows", Environment.Is64BitProcess ? "X64" : "X86", currentVersion, channel);
            using (var request = new HttpRequestMessage(HttpMethod.Get, uri))
            {
                using (var response = await Client.SendAsync(request).ConfigureAwait(false))
                {
                    if (response.StatusCode == HttpStatusCode.NoContent) return null;
                    response.EnsureSuccessStatusCode();
                    var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return Serializer.Deserialize<UpdateManifest>(json);
                }
            }
        }

        public async Task<string> DownloadAndValidateAsync(string serverUrl, UpdateManifest manifest)
        {
            if (manifest == null) throw new ArgumentNullException(nameof(manifest));
            if (!string.Equals(manifest.PackageType, "windows-directory-zip", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("当前更新不是 Windows 目录更新包。");
            }
            if (manifest.FileSize <= 0) throw new InvalidOperationException("更新包大小无效。");
            if (string.IsNullOrWhiteSpace(manifest.Sha256)) throw new InvalidOperationException("更新包缺少 SHA-256。");
            if (string.IsNullOrWhiteSpace(manifest.Signature)) throw new InvalidOperationException("更新包缺少发布签名。");

            var directory = Path.Combine(Path.GetTempPath(), "MaterialLabelPrinter", "Updates");
            Directory.CreateDirectory(directory);
            var packagePath = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                var uri = BuildDownloadUri(serverUrl, manifest.DownloadUrl);
                using (var request = new HttpRequestMessage(HttpMethod.Get, uri))
                {
                    using (var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
                    {
                        response.EnsureSuccessStatusCode();
                        using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        using (var output = new FileStream(packagePath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, true))
                        {
                            await input.CopyToAsync(output).ConfigureAwait(false);
                        }
                    }
                }

                VerifyPackage(packagePath, manifest);
                return packagePath;
            }
            catch
            {
                TryDelete(packagePath);
                throw;
            }
        }

        public static void VerifyPackage(string packagePath, UpdateManifest manifest)
        {
            if (!File.Exists(packagePath)) throw new FileNotFoundException("更新包不存在。", packagePath);
            var info = new FileInfo(packagePath);
            if (info.Length != manifest.FileSize)
            {
                throw new InvalidOperationException("更新包大小校验失败。");
            }

            byte[] hash;
            using (var input = File.OpenRead(packagePath))
            using (var sha256 = SHA256.Create())
            {
                hash = sha256.ComputeHash(input);
            }

            var actualHash = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            if (!string.Equals(actualHash, manifest.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("更新包 SHA-256 校验失败。");
            }

            byte[] signature;
            try
            {
                signature = Convert.FromBase64String(manifest.Signature);
            }
            catch (FormatException ex)
            {
                throw new InvalidOperationException("更新包签名格式无效。", ex);
            }

            using (var rsa = RSA.Create())
            using (var input = File.OpenRead(packagePath))
            {
                rsa.ImportParameters(new RSAParameters
                {
                    Modulus = Convert.FromBase64String(SigningModulus),
                    Exponent = Convert.FromBase64String(SigningExponent)
                });
                if (!rsa.VerifyData(input, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                {
                    throw new InvalidOperationException("更新包发布签名校验失败。");
                }
            }

            ValidateZip(packagePath);
        }

        public static void ValidateZip(string packagePath)
        {
            using (var archive = ZipFile.OpenRead(packagePath))
            {
                foreach (var entry in archive.Entries)
                {
                    if (!IsSafeArchiveEntry(entry.FullName))
                    {
                        throw new InvalidOperationException("更新 ZIP 包含不安全的路径。");
                    }
                }
            }
        }

        public static bool IsSafeArchiveEntry(string entryName)
        {
            if (string.IsNullOrWhiteSpace(entryName)) return false;
            var normalized = entryName.Replace('\\', '/');
            if (normalized.StartsWith("/", StringComparison.Ordinal)
                || Path.IsPathRooted(normalized)
                || normalized.Split('/').Any(part => part == ".."))
            {
                return false;
            }

            var firstPart = normalized.Split('/')[0];
            return firstPart.IndexOf(':') < 0;
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
                // 清理失败不覆盖原始下载异常。
            }
        }
    }

    public sealed class UpdateManifest
    {
        public string ReleaseId { get; set; } = "";
        public string Version { get; set; } = "";
        public int? VersionCode { get; set; }
        public string PackageType { get; set; } = "";
        public string FileName { get; set; } = "";
        public bool Mandatory { get; set; }
        public string MinimumSupportedVersion { get; set; } = "";
        public long FileSize { get; set; }
        public string Sha256 { get; set; } = "";
        public string Signature { get; set; } = "";
        public string DownloadUrl { get; set; } = "";
        public string PublishedAt { get; set; } = "";
        public string ReleaseNotes { get; set; } = "";
    }
}
