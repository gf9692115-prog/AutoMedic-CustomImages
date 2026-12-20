$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = 'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe'

& $csc /nologo /target:winexe /optimize+ /platform:anycpu `
    "/out:$root\AutoMedic_CustomImages.exe" `
    "/win32icon:$root\app.ico" `
    "/win32manifest:$root\app.manifest" `
    "/resource:$root\01_HandshakeIcon.png,AutoMedic.Targets.01_HandshakeIcon.png" `
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xml.dll `
    "$root\Program.cs"

if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

Write-Output "Built: $root\AutoMedic_CustomImages.exe"
Get-Item "$root\AutoMedic_CustomImages.exe" | Format-List Name, Length, LastWriteTime
