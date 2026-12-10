# Builds out\PileViewer.apk with the plain Android build tools (no Gradle): javac -> d8 -> aapt2 link -> zipalign -> apksigner.
# Same toolchain as D:\CLAUDE\UniversalMobile (D:\CLAUDE\_sdk). The GitHub token comes from ..\dotnet\usage.key (asset "k", never in git);
# the signing key is made once in keys\ (never in git). Keep the same key: a phone only installs an update signed with it.
param([string]$Version = '0.1.0', [int]$Code = 1)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot; $sdk = 'D:\CLAUDE\_sdk'
$env:JAVA_HOME = (Get-ChildItem "$sdk\jdk" -Directory | Select-Object -First 1).FullName
$env:PATH = "$env:JAVA_HOME\bin;$env:PATH"; $env:TMP = $env:TEMP = 'D:\CLAUDE\_tmp\android'
$bt = "$sdk\android\build-tools\android-14"; $jar = "$sdk\android\platforms\android-34\android.jar"
$obj = "$root\obj"; $out = "$root\out"
Remove-Item -Recurse -Force $obj -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force "$obj\classes", "$obj\dex", "$obj\assets", $out, "$root\keys", $env:TMP | Out-Null
function Run($exe) { & $exe @args; if ($LASTEXITCODE) { throw "$(Split-Path $exe -Leaf) failed ($LASTEXITCODE)" } }

$key = "$root\..\dotnet\usage.key"
if (-not (Test-Path $key)) { throw "dotnet\usage.key is missing: the viewer could not read the data" }
Copy-Item -Recurse "$root\app\assets\*" "$obj\assets"
Copy-Item $key "$obj\assets\k"

$ks = "$root\keys\release.jks"; $kp = "$root\keys\keystore.txt"
if (-not (Test-Path $ks)) {
    $pw = -join ((48..57) + (65..90) + (97..122) | Get-Random -Count 24 | ForEach-Object { [char]$_ })
    Set-Content -Path $kp -Value $pw -NoNewline -Encoding ascii
    Run keytool -genkeypair -keystore $ks -alias pile -keyalg RSA -keysize 3072 -validity 10000 -storepass $pw -keypass $pw -dname "CN=Pile Compile Viewer" | Out-Null
}
$pw = Get-Content $kp -Raw

$src = Get-ChildItem "$root\app\java" -Recurse -Filter *.java | ForEach-Object FullName
Run javac -nowarn '-Xlint:-options' --release 8 -encoding UTF-8 -cp $jar -d "$obj\classes" @src
$classes = Get-ChildItem "$obj\classes" -Recurse -Filter *.class | ForEach-Object FullName
Run "$bt\d8.bat" --release --min-api 26 --lib $jar --output "$obj\dex" @classes
Run "$bt\aapt2.exe" link -o "$obj\base.apk" -I $jar --manifest "$root\app\AndroidManifest.xml" -A "$obj\assets" `
    --min-sdk-version 26 --target-sdk-version 34 --version-code $Code --version-name $Version

Add-Type -AssemblyName System.IO.Compression.FileSystem
$z = [IO.Compression.ZipFile]::Open("$obj\base.apk", 'Update')
[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, "$obj\dex\classes.dex", 'classes.dex') | Out-Null
$z.Dispose()
Run "$bt\zipalign.exe" -f -p 4 "$obj\base.apk" "$obj\aligned.apk"
Run "$bt\apksigner.bat" sign --ks $ks --ks-pass "pass:$pw" --ks-key-alias pile --out "$out\PileViewer.apk" "$obj\aligned.apk"
Run "$bt\apksigner.bat" verify "$out\PileViewer.apk"
Remove-Item -Recurse -Force $obj
"built $out\PileViewer.apk $Version ($([math]::Round((Get-Item "$out\PileViewer.apk").Length / 1KB)) KB)"
