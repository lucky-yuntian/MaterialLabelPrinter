$ErrorActionPreference = 'Stop'
chcp 65001 | Out-Null
$OutputEncoding = [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)

$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $projectRoot 'src\MaterialLabelPrinter.External\MaterialLabelPrinter.External.csproj'
$outputDirectory = Join-Path $projectRoot 'src\MaterialLabelPrinter.External\bin\Debug\net48'
$resolvedRoot = (Resolve-Path -LiteralPath $projectRoot).Path
$resolvedOutput = [System.IO.Path]::GetFullPath($outputDirectory)
if (-not $resolvedOutput.StartsWith($resolvedRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "Refusing to write outside the project directory: $outputDirectory"
}

dotnet build $project --configuration Debug
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
if (-not (Test-Path -LiteralPath (Join-Path $outputDirectory 'MaterialLabelPrinter.External.exe'))) {
    throw "External Debug artifact was not generated: $outputDirectory"
}

Write-Host "External Debug artifact generated: $outputDirectory"
