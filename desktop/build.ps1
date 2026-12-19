$ErrorActionPreference = "Stop"

$root = Split-Path $PSScriptRoot -Parent
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$fw = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$ico = Join-Path $root "EWUVault.ico"
$src = Join-Path $PSScriptRoot "EWUVault.cs"
$out = Join-Path $root "EWUVault.exe"

if (-not (Test-Path $ico)) {
  powershell -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "make-icon.ps1")
}

& $csc `
  /nologo `
  /target:winexe `
  /optimize+ `
  /out:"$out" `
  /win32icon:"$ico" `
  /reference:"$fw\WPF\PresentationFramework.dll" `
  /reference:"$fw\WPF\PresentationCore.dll" `
  /reference:"$fw\WPF\WindowsBase.dll" `
  /reference:"$fw\System.Xaml.dll" `
  /reference:"$fw\System.Web.dll" `
  /reference:"$fw\System.Web.Extensions.dll" `
  /reference:"$fw\System.Drawing.dll" `
  /reference:"$fw\System.IO.Compression.dll" `
  /reference:"$fw\System.IO.Compression.FileSystem.dll" `
  "$src"

if ($LASTEXITCODE -ne 0) {
  throw "Compilation failed with exit code $LASTEXITCODE"
}

Write-Host "Successfully built: $out ($((Get-Item $out).Length) bytes)"
