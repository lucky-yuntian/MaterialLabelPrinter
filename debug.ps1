$ErrorActionPreference = 'Stop'
chcp 65001 | Out-Null
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new()

$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$solutionPath = Join-Path $projectRoot 'MaterialLabelPrinter.sln'
$debugRoot = Join-Path $projectRoot 'src\MaterialLabelPrinter.App\bin\Debug'
$outputDirectory = Join-Path $debugRoot 'net48'
$intermediateDirectory = Join-Path $projectRoot 'src\MaterialLabelPrinter.App\obj\Debug'
$resolvedProjectRoot = (Resolve-Path -LiteralPath $projectRoot).Path

foreach ($path in @($debugRoot, $outputDirectory, $intermediateDirectory)) {
    if (-not [System.IO.Path]::GetFullPath($path).StartsWith($resolvedProjectRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "拒绝清理项目目录外的路径：$path"
    }
}

# ponytail: data 保存字段方案和标签模板，清理编译产物时保留。
if (Test-Path -LiteralPath $debugRoot) {
    Get-ChildItem -LiteralPath $debugRoot -Force | Where-Object { $_.Name -ne 'net48' } | Remove-Item -Recurse -Force
}

if (Test-Path -LiteralPath $outputDirectory) {
    Get-ChildItem -LiteralPath $outputDirectory -Force | Where-Object { $_.Name -ne 'data' } | Remove-Item -Recurse -Force
}

if (Test-Path -LiteralPath $intermediateDirectory) {
    Remove-Item -LiteralPath $intermediateDirectory -Recurse -Force
}

dotnet build $solutionPath --configuration Debug
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

if (-not (Test-Path -LiteralPath (Join-Path $outputDirectory 'MaterialLabelPrinter.App.exe'))) {
    throw "未找到 Debug 产物：$outputDirectory"
}

Write-Host "Debug 产物已生成：$outputDirectory"
