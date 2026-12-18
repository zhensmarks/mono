#!/usr/bin/env pwsh
# build-release.ps1 - Bangun rilis BMachine (port Rust) di Windows (PC abeng
# atau runner GitHub Actions). Dijalankan dari root repo mono.
#
# Langkah:
#   1. Baca versi dari apps/bmachine-rs/Cargo.toml (sumber kebenaran).
#      Bila -Version diisi dan tidak cocok -> gagal (jangan rilis versi salah).
#   2. cargo build --release (target windows-gnu sesuai rust-toolchain.toml).
#   3. Stage payload ke apps/bmachine-rs/installer/staging/:
#        BMachine.exe                  <- target/release/bmachine.exe
#        Scripts/batch_wrapper.py
#        Scripts/Master/*.py           <- kecuali _test_* dan __pycache__
#        installed-files.txt           <- daftar file terpasang (uninstaller)
#   4. Tulis dist/lan/manifest.json + dist/lan/changelog.json + salin
#      staging -> dist/lan/payload/ (siap disalin ke folder update LAN/NAS).
#   5. makensis -> dist/BMachine-Setup-<ver>.exe (NSIS, butuh NSIS terpasang).
#   6. Salin exe portable -> dist/BMachine-Portable-<ver>.exe.
#   7. Tulis dist/SHA256SUMS.txt (hash setup + portable).
#   8. Dorong dist/lan/ ke folder update NAS (port Rust) — best-effort,
#      tidak pernah menggagalkan build (NAS tidak ada = peringatan saja).
#      Folder NAS BARU, terpisah dari folder C#:
#      C# = \\delapanmataair\Editor\#MASTER DESIGN\SOFTWARE\#PROJECT ROBOT\BMachine
#      Rust = ...\BMachine-Rust (isinya payload Rust, manifest versi Cargo.toml).
#      Default bisa ditimpa env BMACHINE_NAS_UPDATE_DIR atau -NasUpdateDir.
#
# Aturan isi (abeng, 29 Nov 10:00): HANYA exe + skrip Python inti proses.
# Action JSX / radial menu, scripts.json, dan database user TIDAK PERNAH
# ikut - installer/updater hanya menulis file staging di atas.
#
# Pemakaian:
#   .\apps\bmachine-rs\installer\build-release.ps1            # versi dari Cargo.toml
#   .\apps\bmachine-rs\installer\build-release.ps1 -Version 0.2.0
#   .\apps\bmachine-rs\installer\build-release.ps1 -SkipBuild # staging + installer saja

param(
    [string]$Version = "",
    [switch]$SkipBuild,
    [switch]$SkipInstaller,
    [string]$NasUpdateDir = "",
    [switch]$SkipNasPush,
    [switch]$SkipPrune
)

$ErrorActionPreference = "Stop"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..\..")).Path
$AppDir = Join-Path $RepoRoot "apps\bmachine-rs"
$ScriptsDir = Join-Path $RepoRoot "apps\bmachine\Scripts"
$InstallerDir = Join-Path $AppDir "installer"
$StagingDir = Join-Path $InstallerDir "staging"
$DistDir = Join-Path $RepoRoot "dist"
$LanDir = Join-Path $DistDir "lan"

# Folder update NAS (port Rust) — BARU, terpisah dari folder C# (alasan:
# folder C# berisi payload C# + manifest 8.x; port Rust tidak boleh membacanya).
if ($NasUpdateDir -eq "") {
    if ($env:BMACHINE_NAS_UPDATE_DIR) { $NasUpdateDir = $env:BMACHINE_NAS_UPDATE_DIR }
    else { $NasUpdateDir = "\\delapanmataair\Editor\#MASTER DESIGN\SOFTWARE\#PROJECT ROBOT\BMachine-Rust" }
}

# Tulis teks UTF-8 TANPA BOM. Set-Content -Encoding UTF8 di Windows PowerShell
# 5.1 menulis BOM, dan serde_json di app MENOLAK BOM ("Format json salah di
# \\delapanmataair\..."). Gejala asli: user tidak pernah ditawari update.
function Write-TextNoBom([string]$Path, [string]$Text) {
    [System.IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($false)))
}

# --- 1. Versi dari Cargo.toml ---------------------------------------------
$cargoText = Get-Content (Join-Path $AppDir "Cargo.toml") -Raw
if ($cargoText -notmatch '(?m)^version\s*=\s*"([^"]+)"') {
    Write-Error "Versi tidak ketemu di apps/bmachine-rs/Cargo.toml"
    exit 1
}
$cargoVersion = $Matches[1]
if ($Version -eq "") {
    $Version = $cargoVersion
} elseif ($Version -ne $cargoVersion) {
    Write-Error "Versi -Version $Version tidak cocok dengan Cargo.toml v$cargoVersion - samakan dulu, jangan rilis versi yang salah."
    exit 1
}
Write-Host "== BMachine v$Version - build release ==" -ForegroundColor Cyan

# --- 2. cargo build --release ----------------------------------------------
$exeName = "bmachine.exe"
$releaseExe = Join-Path $AppDir "target/release/$exeName"
if (-not $SkipBuild) {
    Write-Host "[1/6] cargo build --release ..." -ForegroundColor Yellow
    # Jaring storage (16 Des 2026): tanpa ini cargo menulis snapshot
    # inkremental + debuginfo, dan target/debug/incremental sempat 100 GB.
    # Keduanya sudah dimatikan di Cargo.toml, env ini mengunci walau ada
    # config/env luar yang menyalakannya lagi.
    $env:CARGO_INCREMENTAL = "0"
    $env:CARGO_PROFILE_DEV_DEBUG = "0"
    $buildStart = Get-Date
    Push-Location $AppDir
    try {
        cargo build --release
        if ($LASTEXITCODE -ne 0) { Write-Error "cargo build --release gagal"; exit 1 }
    } finally {
        Pop-Location
    }
    $buildSec = [int]((Get-Date) - $buildStart).TotalSeconds
    Write-Host "    selesai dalam $buildSec detik" -ForegroundColor DarkGray
}
if (-not (Test-Path $releaseExe)) {
    Write-Error "Exe release tidak ada: $releaseExe (jalankan tanpa -SkipBuild dulu)"
    exit 1
}

# --- 3. Stage payload -------------------------------------------------------
Write-Host "[2/6] Menyiapkan staging payload ..." -ForegroundColor Yellow
if (Test-Path $StagingDir) { Remove-Item $StagingDir -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $StagingDir "Scripts\Master") -Force | Out-Null

Copy-Item -LiteralPath $releaseExe -Destination (Join-Path $StagingDir "BMachine.exe") -Force
Copy-Item -LiteralPath (Join-Path $ScriptsDir "batch_wrapper.py") -Destination (Join-Path $StagingDir "Scripts\batch_wrapper.py") -Force
$masterFiles = Get-ChildItem -LiteralPath (Join-Path $ScriptsDir "Master") -Filter "*.py" -File |
    Where-Object { $_.Name -notlike "_test_*" }
foreach ($f in $masterFiles) {
    Copy-Item -LiteralPath $f.FullName -Destination (Join-Path $StagingDir "Scripts\Master\$($f.Name)") -Force
}
Write-Host "    Master scripts ikut: $($masterFiles.Count) file" -ForegroundColor DarkGray

# installed-files.txt - daftar file terpasang (dipakai uninstaller; ditulis
# dengan backslash Windows, diurutkan; dirinya sendiri ikut terdaftar).
$staged = Get-ChildItem -LiteralPath $StagingDir -Recurse -File |
    ForEach-Object { $_.FullName.Substring($StagingDir.Length).TrimStart('\') } |
    Sort-Object
$staged += "installed-files.txt"
Write-TextNoBom (Join-Path $StagingDir "installed-files.txt") (($staged -join "`r`n") + "`r`n")

# --- Hash SHA-256 (dipakai manifest + SHA256SUMS.txt) -----------------------
function Get-Sha256Hex([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLower()
}

$exeHash = Get-Sha256Hex (Join-Path $StagingDir "BMachine.exe")
$exeSize = (Get-Item (Join-Path $StagingDir "BMachine.exe")).Length

$components = @(
    @{ name = "Aplikasi"; changed = $true; included = $true; paths = @(); atomic = $false;
       files = @{ "BMachine.exe" = $exeHash } }
)
$masterMap = @{}
foreach ($f in $masterFiles) {
    $rel = "Scripts/Master/$($f.Name)"
    $masterMap[$rel] = Get-Sha256Hex (Join-Path $StagingDir "Scripts\Master\$($f.Name)")
}
$components += @{ name = "Master"; changed = $true; included = $true; paths = @("Scripts/Master"); atomic = $true; files = $masterMap }

# Catatan rilis: commit sejak tag bmachine-v* terakhir (bila git tersedia).
$notes = @("Rilis BMachine v$Version")
try {
    $lastTag = git -C $RepoRoot describe --tags --abbrev=0 --match "bmachine-v*" 2>$null
    if ($lastTag) {
        $log = git -C $RepoRoot log "$lastTag..HEAD" --pretty=format:"%s" -- apps/bmachine-rs 2>$null
        if ($log) { $notes = @($log) | Select-Object -First 20 }
    }
} catch { }

# --- 4. Payload LAN ---------------------------------------------------------
Write-Host "[3/6] Menulis payload LAN (dist/lan) ..." -ForegroundColor Yellow
if (Test-Path $LanDir) { Remove-Item $LanDir -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $LanDir "payload") -Force | Out-Null
Copy-Item -Path (Join-Path $StagingDir "*") -Destination (Join-Path $LanDir "payload") -Recurse -Force
$manifest = @{
    version = $Version
    releasedAt = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
    notes = $notes
    payload = "payload"
    sha256 = $exeHash
    sizeBytes = $exeSize
    components = $components
}
$manifest | ConvertTo-Json -Depth 6 | ForEach-Object { Write-TextNoBom (Join-Path $LanDir "manifest.json") $_ }
Write-TextNoBom (Join-Path $LanDir "changelog.json") ((@(@{ version = $Version; notes = $notes }) | ConvertTo-Json -Depth 4))

# --- 5. Installer NSIS ------------------------------------------------------
if (-not $SkipInstaller) {
    Write-Host "[4/6] makensis -> installer ..." -ForegroundColor Yellow
    $makensis = Get-Command makensis -ErrorAction SilentlyContinue
    if (-not $makensis) {
        Write-Error "makensis tidak ketemu di PATH - install NSIS dulu (https://nsis.sourceforge.io atau: choco install nsis -y)"
        exit 1
    }
    if (-not (Test-Path $DistDir)) { New-Item -ItemType Directory -Path $DistDir -Force | Out-Null }
    Push-Location $InstallerDir
    try {
        & makensis "/DVERSION=$Version" "BMachine.nsi"
        if ($LASTEXITCODE -ne 0) { Write-Error "makensis gagal"; exit 1 }
    } finally {
        Pop-Location
    }
    $setupExe = Join-Path $DistDir "BMachine-Setup-$Version.exe"
    if (-not (Test-Path $setupExe)) {
        Write-Error "Installer tidak terbentuk: $setupExe"
        exit 1
    }
}

# --- 6. Exe portable + 7. SHA256SUMS ---------------------------------------
Write-Host "[5/6] Exe portable + SHA256SUMS ..." -ForegroundColor Yellow
$portableExe = Join-Path $DistDir "BMachine-Portable-$Version.exe"
Copy-Item -LiteralPath (Join-Path $StagingDir "BMachine.exe") -Destination $portableExe -Force
$sums = @()
foreach ($pair in @(
    @("BMachine-Setup-$Version.exe", (Join-Path $DistDir "BMachine-Setup-$Version.exe")),
    @("BMachine-Portable-$Version.exe", $portableExe)
)) {
    if (Test-Path $pair[1]) {
        $sums += "$(Get-Sha256Hex $pair[1])  $($pair[0])"
    }
}
Write-TextNoBom (Join-Path $DistDir "SHA256SUMS.txt") (($sums -join "`r`n") + "`r`n")

# --- 8. Dorong payload LAN ke NAS (best-effort) ---------------------------
# Abeng, 3 Des 2026: begitu build beres, payload otomatis ke NAS supaya
# app bisa update lokal tanpa GitHub. JANGAN PERNAH menggagalkan build:
# NAS tidak ada (GitHub Actions / PC tanpa akses NAS) = peringatan saja.
if (-not $SkipNasPush) {
    Write-Host "[6/6] Dorong payload LAN ke NAS ..." -ForegroundColor Yellow
    try {
        if (-not (Test-Path $NasUpdateDir)) {
            New-Item -ItemType Directory -Path $NasUpdateDir -Force | Out-Null
        }
        Copy-Item -Path (Join-Path $LanDir "*") -Destination $NasUpdateDir -Recurse -Force
        Write-Host "  NAS       : $NasUpdateDir (manifest.json + payload\)" -ForegroundColor Green
    } catch {
        Write-Host "  PERINGATAN: payload LAN TIDAK terkirim ke NAS ($NasUpdateDir): $($_.Exception.Message)" -ForegroundColor Yellow
        Write-Host "  Build tetap berhasil - salin manual: dist\lan\ -> $NasUpdateDir"
    }
}

# --- 9. Prune artefak cargo (storage guard) -------------------------------
# Setelah exe + payload aman di dist/, artefak menua dibuang supaya target/
# tidak lagi menumpuk puluhan GB (lihat tools/prune-target.ps1).
if (-not $SkipPrune) {
    $pruneScript = Join-Path $AppDir "tools/prune-target.ps1"
    if (Test-Path $pruneScript) {
        Write-Host "[prune] Bersihkan artefak cargo menua ..." -ForegroundColor Yellow
        try {
            & powershell -ExecutionPolicy Bypass -File $pruneScript -TargetDir (Join-Path $AppDir "target")
        } catch {
            Write-Host "  PERINGATAN: prune gagal ($($_.Exception.Message)) - build tetap sukses." -ForegroundColor Yellow
        }
    }
}

Write-Host ""
Write-Host "== SELESAI - BMachine v$Version ==" -ForegroundColor Green
Write-Host "  Installer : dist\BMachine-Setup-$Version.exe"
Write-Host "  Portable  : dist\BMachine-Portable-$Version.exe"
Write-Host "  Sums      : dist\SHA256SUMS.txt"
Write-Host "  LAN       : dist\lan\ (manifest.json + payload\) - otomatis didorong ke NAS (lihat di atas)"
Write-Host ""
Write-Host "Langkah rilis (bila tidak lewat GitHub Actions):"
Write-Host "  1. git tag bmachine-v$Version; git push origin bmachine-v$Version"
Write-Host "     (workflow release otomatis jalan dan membuat GitHub Release)"
Write-Host "  2. Atau buat Release manual di GitHub dan lampirkan file dist\ di atas."
