namespace MaterialLabelPrinter.Core.Models
{
    // 主程序与独立更新器之间传递的安装包更新任务。
    public sealed class UpdateTask
    {
        public string DownloadUrl { get; set; } = "";
        public string SigningKeyUrl { get; set; } = "";
        public string PackageFileName { get; set; } = "setup.exe";
        public long FileSize { get; set; }
        public string Sha256 { get; set; } = "";
        public string Signature { get; set; } = "";
        public int ParentProcessId { get; set; }
        public string CurrentVersion { get; set; } = "";
    }
}
