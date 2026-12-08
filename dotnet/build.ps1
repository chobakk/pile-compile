# Builds dist\PileCompile.exe: one file. Web page, fonts and the WebView2 DLLs are embedded resources.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$src = Join-Path $root 'src'
$res = @("-resource:$src\icon.ico,icon.ico", "-resource:$src\icon.ico,web/icon.ico")
Get-ChildItem "$src\web" -Recurse -File | ForEach-Object {
    $rel = $_.FullName.Substring($src.Length + 1).Replace('\', '/')
    $res += "-resource:$($_.FullName),$rel"
}
Get-ChildItem "$root\lib\*.dll" | ForEach-Object { $res += "-resource:$($_.FullName),lib/$($_.Name)" }
New-Item -ItemType Directory -Force "$root\dist" | Out-Null
& $csc -nologo -optimize -target:winexe -platform:x64 -out:"$root\dist\PileCompile.exe" -win32icon:"$src\icon.ico" `
    -r:System.dll -r:System.Core.dll -r:System.Drawing.dll -r:System.Windows.Forms.dll -r:System.Web.Extensions.dll -r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll -r:System.Xml.dll -r:System.Security.dll `
    -r:"$root\lib\Microsoft.Web.WebView2.Core.dll" -r:"$root\lib\Microsoft.Web.WebView2.WinForms.dll" `
    @res (Get-ChildItem "$src\*.cs").FullName
if ($LASTEXITCODE) { throw "build failed" }
Get-Item "$root\dist\PileCompile.exe" | Select-Object Name, Length, LastWriteTime
