<#
    HITAPEX custom setup wizard release pipeline.
    Usage:
      powershell -ExecutionPolicy Bypass -File installer\build-setup.ps1
      # Skip main-app publish / skip payload zip (faster iteration):
      powershell -ExecutionPolicy Bypass -File installer\build-setup.ps1 -SkipMainPublish
#>
param(
    [string]$Configuration = "Release",
    [switch]$SkipMainPublish,
    [switch]$SkipPayloadZip
)

$ErrorActionPreference = "Stop"

$root       = Split-Path -Parent $PSScriptRoot
$mainProj   = Join-Path $root "HITAPEX.csproj"
$setupProj  = Join-Path $PSScriptRoot "HITAPEX.Setup\HITAPEX.Setup.csproj"
$uninstProj = Join-Path $PSScriptRoot "HITAPEX.Uninstaller\HITAPEX.Uninstaller.csproj"
$publishDir = Join-Path $PSScriptRoot "payload_stage"
$payloadDir = Join-Path $PSScriptRoot "HITAPEX.Setup\Payload"
$outputDir  = Join-Path $PSScriptRoot "output"
$zipPath    = Join-Path $payloadDir "payload.zip"
$hashPath   = Join-Path $payloadDir "payload.sha256"

# -- 1/4 publish main app (win-x64, self-contained) --
if (-not $SkipMainPublish) {
    Write-Host "==> [1/4] dotnet publish HITAPEX (win-x64, self-contained)"
    $publishArgs = @($mainProj, "-c", $Configuration, "-r", "win-x64", "--self-contained", "true", "-o", $publishDir)
    if ($NoPresetEncrypt) { $publishArgs += "-p:NoPresetEncrypt=true" }
    dotnet publish @publishArgs
    if ($LASTEXITCODE -ne 0) { throw "Main app publish failed." }
}
else {
    Write-Host "==> [1/4] Skip main app publish (-SkipMainPublish)"
}

# -- 2/4 build payload.zip (exclude *.pdb) --
if (-not $SkipPayloadZip) {
    Write-Host "==> [2/4] Build payload.zip -> $zipPath"
    if (-not (Test-Path $publishDir)) { throw "Publish dir not found: $publishDir" }

    New-Item -ItemType Directory -Force $payloadDir | Out-Null
    $tmp = Join-Path ([System.IO.Path]::GetTempPath()) ("hxp_payload_" + [guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Force $tmp | Out-Null
    try {
        Copy-Item "$publishDir\*" $tmp -Recurse -Force
        Get-ChildItem $tmp -Filter "*.pdb" -Recurse | Remove-Item -Force

        # 发布独立卸载器（NativeAOT 原生单文件），改为 uninstall.exe 打入 payload
        Write-Host "    -> publish HITAPEX.Uninstaller (NativeAOT) as uninstall.exe"
        $uninstPublish = Join-Path $tmp "__uninstaller"
        dotnet publish $uninstProj -c $Configuration -r win-x64 --self-contained true -o $uninstPublish
        if ($LASTEXITCODE -ne 0) { throw "Uninstaller publish failed." }
        Move-Item (Join-Path $uninstPublish "HITAPEX_Uninstaller.exe") (Join-Path $tmp "uninstall.exe") -Force
        Remove-Item $uninstPublish -Recurse -Force
        Get-ChildItem $tmp -Filter "*.pdb" -Recurse | Remove-Item -Force

        Compress-Archive -Path "$tmp\*" -DestinationPath $zipPath -Force -CompressionLevel Optimal
        (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash |
            Set-Content -LiteralPath $hashPath -Encoding ASCII
        $sizeMB = [math]::Round((Get-Item $zipPath).Length / 1MB, 1)
        Write-Host ("    payload.zip size: {0} MB" -f $sizeMB)
    }
    finally {
        Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
    }
}
else {
    Write-Host "==> [2/4] Skip payload zip (-SkipPayloadZip)"
}

# -- 3/4 publish setup wizard (single file, embedded payload) --
Write-Host "==> [3/4] dotnet publish HITAPEX.Setup (single-file + embedded payload)"
dotnet publish $setupProj -c $Configuration -r win-x64 --self-contained true -p:PublishSingleFile=true -o $outputDir
if ($LASTEXITCODE -ne 0) { throw "Setup wizard publish failed." }

# -- 4/4 summary --
Write-Host "==> [4/4] Done. Artifacts:"
Get-ChildItem $outputDir -File | Select-Object Name, @{N="SizeMB";E={[math]::Round($_.Length/1MB,1)}}