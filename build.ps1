param([switch]$Check)
$ErrorActionPreference="Stop"
$framework="$env:windir/Microsoft.NET/Framework64/v4.0.30319"
$files=Get-ChildItem -LiteralPath $PSScriptRoot -Filter "*.cs" | Where-Object Name -ne "Setup.cs" | ForEach-Object FullName
$flags=@("/optimize+","/platform:x64","/nologo","/target:winexe","/win32icon:$PSScriptRoot/Bloom.ico","/resource:$PSScriptRoot/Bloom.xaml,Bloom.xaml","/r:$framework/WPF/PresentationCore.dll","/r:$framework/WPF/PresentationFramework.dll","/r:$framework/WPF/WindowsBase.dll","/r:System.Xaml.dll","/r:System.Windows.Forms.dll","/r:System.Drawing.dll","/r:System.Web.Extensions.dll","/r:System.Management.dll","/r:Microsoft.CSharp.dll","/r:$framework/Microsoft.VisualBasic.dll")
$target=Join-Path $PSScriptRoot "Bloom.exe"
if($Check){
    $flags+="/define:TEST"
    $target=Join-Path $PSScriptRoot "Checks.exe"
}
& "$framework/csc.exe" @flags "/out:$target" @files
if($LASTEXITCODE -ne 0){throw "Build failed"}
if($Check){
    New-Item -Type Directory -Force work | Out-Null
    $run=Start-Process $target -ArgumentList "--test" -WindowStyle Hidden -PassThru -Wait
    if($run.ExitCode -ne 0){Get-Content work/error.log;throw "Checks failed"}
    Get-Content work/result.txt
}
