param(
    [string]$OutputDir = "dist"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$sln = Get-ChildItem -LiteralPath $root -Filter "*.sln" | Select-Object -First 1 -ExpandProperty FullName
$outRoot = Join-Path $root $OutputDir
$pkg = Join-Path $outRoot "批量解压缩与压缩"

Write-Host "== 1/3 Build Release =="
dotnet build $sln -c Release
if ($LASTEXITCODE -ne 0) { throw "Build failed" }

$gui = Join-Path $root "src\ArchiveTool.GUI\bin\Release\net48"
$cli = Join-Path $root "src\ArchiveTool.CLI\bin\Release\net48"

Write-Host "== 2/3 Collect files to $pkg =="
if (Test-Path $pkg) { Remove-Item -Recurse -Force $pkg }
New-Item -ItemType Directory -Force -Path $pkg | Out-Null

# 单文件版：GUI 一个 exe，CLI 一个 exe，其余依赖（Core/7z）均内嵌
$guiExe = Get-ChildItem (Join-Path $root "src\ArchiveTool.GUI\bin\Release\net48") -Filter "*.exe" | Where-Object { $_.Name -ne "7z.exe" -and $_.Name -notmatch "副本" } | Select-Object -First 1
$cliExe = Get-ChildItem (Join-Path $root "src\ArchiveTool.CLI\bin\Release\net48") -Filter "*.exe" | Where-Object { $_.Name -ne "7z.exe" -and $_.Name -notmatch "副本" } | Select-Object -First 1

Copy-Item $guiExe.FullName $pkg
Write-Host ("  + " + $guiExe.Name + " (GUI 单文件)")
Copy-Item $cliExe.FullName $pkg
Write-Host ("  + " + $cliExe.Name + " (CLI 单文件)")
Copy-Item (Join-Path $root "tools\License-7zip.txt") (Join-Path $pkg "License-7zip.txt")
Write-Host "  + License-7zip.txt"

$docsDir = Join-Path $root "docs"
Copy-Item (Join-Path $docsDir "USAGE_CN.txt") (Join-Path $pkg "使用说明_中文.txt")
Copy-Item (Join-Path $docsDir "USAGE_EN.txt") (Join-Path $pkg "USAGE_EN.txt")
Write-Host "  + 使用说明_中文.txt"
Write-Host "  + USAGE_EN.txt"

Write-Host "== 3/3 Pack zip =="
$zip = Join-Path $outRoot "BatchExtractCompress_Green.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($pkg, $zip)

$size = [math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Host ("Done: " + $zip + " (" + $size + " MB)")
