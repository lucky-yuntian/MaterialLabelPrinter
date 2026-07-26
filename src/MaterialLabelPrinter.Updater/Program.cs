using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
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
                var options = UpdaterOptions.Parse(args);
                if (!options.IsWorker)
                {
                    StartWorker(options, args);
                    return 0;
                }

                WaitForParent(options.ParentPid);
                ApplyUpdate(options);
                return 0;
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                MessageBox.Show("需要管理员权限才能更新安装目录。", "物料标签打印", MessageBoxButton.OK, MessageBoxImage.Warning);
                return 1;
            }
            catch (UnauthorizedAccessException)
            {
                MessageBox.Show("更新失败：需要管理员权限才能替换安装目录文件。", "物料标签打印", MessageBoxButton.OK, MessageBoxImage.Warning);
                return 1;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                MessageBox.Show("自动更新失败：" + ex.Message, "物料标签打印", MessageBoxButton.OK, MessageBoxImage.Warning);
                return 1;
            }
        }

        private static void StartWorker(UpdaterOptions options, string[] args)
        {
            var workerDirectory = Path.Combine(Path.GetTempPath(), "MaterialLabelPrinter", "Updater", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workerDirectory);
            var workerPath = Path.Combine(workerDirectory, "MaterialLabelPrinter.Updater.exe");
            File.Copy(Process.GetCurrentProcess().MainModule?.FileName ?? throw new InvalidOperationException("找不到更新器路径。"), workerPath, true);

            var forwardedArguments = new List<string>(args) { "--worker" };
            Process.Start(new ProcessStartInfo
            {
                FileName = workerPath,
                Arguments = string.Join(" ", forwardedArguments.Select(QuoteArgument)),
                WorkingDirectory = workerDirectory,
                UseShellExecute = true,
                Verb = "runas"
            });
        }

        private static void WaitForParent(int parentPid)
        {
            if (parentPid <= 0) return;

            try
            {
                using (var parent = Process.GetProcessById(parentPid))
                {
                    if (!parent.WaitForExit(60 * 1000))
                    {
                        throw new InvalidOperationException("主程序未能在规定时间内退出。");
                    }
                }
            }
            catch (ArgumentException)
            {
                // 主程序已经退出。
            }
        }

        private static void ApplyUpdate(UpdaterOptions options)
        {
            if (!File.Exists(options.PackagePath)) throw new FileNotFoundException("更新包不存在。", options.PackagePath);
            if (!Directory.Exists(options.TargetDirectory)) throw new DirectoryNotFoundException("程序目录不存在：" + options.TargetDirectory);
            if (!File.Exists(options.MainExe)) throw new FileNotFoundException("主程序不存在。", options.MainExe);

            var workDirectory = Path.Combine(Path.GetTempPath(), "MaterialLabelPrinter", "UpdateWork", Guid.NewGuid().ToString("N"));
            var stageDirectory = Path.Combine(workDirectory, "stage");
            var backupDirectory = Path.Combine(workDirectory, "backup");
            Directory.CreateDirectory(stageDirectory);
            Directory.CreateDirectory(backupDirectory);

            try
            {
                ExtractPackage(options.PackagePath, stageDirectory);
                var payloadRoot = FindPayloadRoot(stageDirectory, Path.GetFileName(options.MainExe));
                var sourceFiles = Directory.GetFiles(payloadRoot, "*", SearchOption.AllDirectories)
                    .Where(path => !IsDataPath(GetRelativePath(payloadRoot, path)))
                    .ToList();
                if (sourceFiles.Count == 0) throw new InvalidOperationException("更新包中没有可替换的程序文件。");

                var backedUpTargets = new List<string>();
                var createdTargets = new List<string>();
                try
                {
                    foreach (var source in sourceFiles)
                    {
                        var relative = GetRelativePath(payloadRoot, source);
                        var target = Path.Combine(options.TargetDirectory, relative);
                        var backup = Path.Combine(backupDirectory, relative);
                        var targetDirectory = Path.GetDirectoryName(target);
                        if (!string.IsNullOrWhiteSpace(targetDirectory)) Directory.CreateDirectory(targetDirectory);

                        if (File.Exists(target))
                        {
                            var backupParent = Path.GetDirectoryName(backup);
                            if (!string.IsNullOrWhiteSpace(backupParent)) Directory.CreateDirectory(backupParent);
                            File.Copy(target, backup, true);
                            backedUpTargets.Add(target);
                            File.SetAttributes(target, FileAttributes.Normal);
                        }
                        else
                        {
                            createdTargets.Add(target);
                        }

                        File.Copy(source, target, true);
                    }

                    try
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = options.MainExe,
                            WorkingDirectory = options.TargetDirectory,
                            UseShellExecute = true
                        });
                    }
                    catch
                    {
                        RestoreFiles(backupDirectory, options.TargetDirectory, backedUpTargets, createdTargets);
                        throw;
                    }
                }
                catch
                {
                    RestoreFiles(backupDirectory, options.TargetDirectory, backedUpTargets, createdTargets);
                    throw;
                }
            }
            finally
            {
                TryDeleteDirectory(workDirectory);
            }
        }

        private static void ExtractPackage(string packagePath, string stageDirectory)
        {
            using (var archive = ZipFile.OpenRead(packagePath))
            {
                foreach (var entry in archive.Entries)
                {
                    if (!IsSafeArchiveEntry(entry.FullName)) throw new InvalidOperationException("更新包包含不安全的路径。");

                    var relative = entry.FullName.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                    var destination = Path.GetFullPath(Path.Combine(stageDirectory, relative));
                    var stageRoot = EnsureTrailingSeparator(Path.GetFullPath(stageDirectory));
                    if (!destination.StartsWith(stageRoot, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("更新包路径越界。");

                    if (entry.FullName.EndsWith("/", StringComparison.Ordinal) || entry.FullName.EndsWith("\\", StringComparison.Ordinal))
                    {
                        Directory.CreateDirectory(destination);
                        continue;
                    }

                    var directory = Path.GetDirectoryName(destination);
                    if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
                    using (var input = entry.Open())
                    using (var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        input.CopyTo(output);
                    }
                }
            }

            foreach (var directory in Directory.GetDirectories(stageDirectory, "*", SearchOption.AllDirectories))
            {
                if (File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint))
                    throw new InvalidOperationException("更新包解压后包含不支持的符号链接目录。");
            }

            foreach (var file in Directory.GetFiles(stageDirectory, "*", SearchOption.AllDirectories))
            {
                if (File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint))
                    throw new InvalidOperationException("更新包解压后包含不支持的符号链接文件。");
            }
        }

        private static string FindPayloadRoot(string stageDirectory, string mainFileName)
        {
            var matches = Directory.GetFiles(stageDirectory, mainFileName, SearchOption.AllDirectories);
            if (matches.Length != 1) throw new InvalidOperationException("更新包中的主程序数量不正确。");
            return Path.GetDirectoryName(matches[0]) ?? stageDirectory;
        }

        private static void RestoreFiles(string backupDirectory, string targetDirectory, IEnumerable<string> backedUpTargets, IEnumerable<string> createdTargets)
        {
            foreach (var target in createdTargets)
            {
                try
                {
                    if (File.Exists(target)) File.Delete(target);
                }
                catch
                {
                }
            }

            foreach (var target in backedUpTargets)
            {
                try
                {
                    var relative = GetRelativePath(targetDirectory, target);
                    var backup = Path.Combine(backupDirectory, relative);
                    if (!File.Exists(backup)) continue;
                    File.SetAttributes(target, FileAttributes.Normal);
                    File.Copy(backup, target, true);
                }
                catch
                {
                }
            }
        }

        private static bool IsSafeArchiveEntry(string entryName)
        {
            if (string.IsNullOrWhiteSpace(entryName)) return false;
            var normalized = entryName.Replace('\\', '/');
            if (normalized.StartsWith("/", StringComparison.Ordinal)
                || Path.IsPathRooted(normalized)
                || normalized.Split('/').Any(part => part == "..")) return false;
            return normalized.Split('/')[0].IndexOf(':') < 0;
        }

        private static bool IsDataPath(string relative)
        {
            var normalized = relative.Replace('\\', '/');
            return normalized.Equals("data", StringComparison.OrdinalIgnoreCase)
                || normalized.StartsWith("data/", StringComparison.OrdinalIgnoreCase);
        }

        private static string GetRelativePath(string root, string path)
        {
            var normalizedRoot = EnsureTrailingSeparator(Path.GetFullPath(root));
            var normalizedPath = Path.GetFullPath(path);
            if (!normalizedPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("路径不在目标目录内。");
            return normalizedPath.Substring(normalizedRoot.Length);
        }

        private static string EnsureTrailingSeparator(string path)
        {
            return path.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                ? path
                : path + Path.DirectorySeparatorChar;
        }

        private static string QuoteArgument(string value)
        {
            var builder = new StringBuilder("\"");
            var backslashes = 0;
            foreach (var character in value)
            {
                if (character == '\\')
                {
                    backslashes++;
                    continue;
                }

                if (character == '"')
                {
                    builder.Append('\\', backslashes * 2 + 1);
                    builder.Append('"');
                    backslashes = 0;
                    continue;
                }

                builder.Append('\\', backslashes);
                builder.Append(character);
                backslashes = 0;
            }

            builder.Append('\\', backslashes * 2);
            builder.Append('"');
            return builder.ToString();
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
            catch
            {
                // 更新完成后清理失败不影响已启动的新版本。
            }
        }
    }

    internal sealed class UpdaterOptions
    {
        public string PackagePath { get; private set; } = "";
        public string TargetDirectory { get; private set; } = "";
        public string MainExe { get; private set; } = "";
        public int ParentPid { get; private set; }
        public bool IsWorker { get; private set; }

        public static UpdaterOptions Parse(string[] args)
        {
            var options = new UpdaterOptions();
            for (var index = 0; index < args.Length; index++)
            {
                var key = args[index];
                if (key == "--worker")
                {
                    options.IsWorker = true;
                    continue;
                }
                if (index + 1 >= args.Length) throw new ArgumentException("更新器参数不完整：" + key);
                var value = args[++index];
                switch (key)
                {
                    case "--package": options.PackagePath = value; break;
                    case "--target": options.TargetDirectory = value; break;
                    case "--main": options.MainExe = value; break;
                    case "--pid":
                        if (!int.TryParse(value, out var pid)) throw new ArgumentException("主程序进程号无效。");
                        options.ParentPid = pid;
                        break;
                }
            }

            if (string.IsNullOrWhiteSpace(options.PackagePath)
                || string.IsNullOrWhiteSpace(options.TargetDirectory)
                || string.IsNullOrWhiteSpace(options.MainExe))
            {
                throw new ArgumentException("更新器缺少必要参数。");
            }

            return options;
        }
    }
}
