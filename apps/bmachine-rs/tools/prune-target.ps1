# prune-target.ps1 — jaga folder target/ bmachine-rs supaya tidak menelan storage.
#
# Kenapa ada script ini (16 Des 2026, keluhan abeng "storage penuh"):
#   target/ pernah 177 GB:
#     target/debug/incremental ... 100 GB  (snapshot inkremental tiap build/test)
#     target/release/build     ...  30 GB  (output build script tiap versi crate)
#     target/release/deps      ...  16 GB  (sisa exe 120 MB x 182 rebuild LTO)
#   Incremental + debuginfo sudah dimatikan di Cargo.toml ([profile.dev]).
#   Script ini membersihkan artefak yang tetap bisa menumpuk:
#     1. target/debug, target/incremental, target/release/incremental  -> hapus total
#     2. bmachine-*.exe/.pdb/.d lama di target/release/deps            -> sisakan N terbaru
#     3. target/release/build/<crate> yang lebih tua dari N hari       -> hapus
#   Cache crate tetap dipertahankan, jadi build berikutnya TIDAK full rebuild.
#
# Pemakaian:
#   powershell -ExecutionPolicy Bypass -File tools\prune-target.ps1
#   ... -DryRun                 # lihat yang akan dihapus, tanpa menghapus
#   ... -Aggressive             # hapus seluruh target\release juga (storage paling kecil, build berikutnya lambat)
#   ... -KeepExe 2 -BuildDirDays 14
#
# build-release.ps1 memanggil script ini otomatis setelah tiap rilis
# (lewati dengan -SkipPrune).

param(
    [string]$TargetDir = "",
    [int]$KeepExe = 1,
    [int]$BuildDirDays = 7,
    [switch]$Aggressive,
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"

if ($TargetDir -eq "") {
    $TargetDir = Join-Path (Resolve-Path (Join-Path $PSScriptRoot "..")).Path "target"
}
if (-not (Test-Path $TargetDir)) {
    Write-Host "Tidak ada folder target: $TargetDir (sudah bersih)" -ForegroundColor Green
    exit 0
}

function Get-DirSizeGB([string]$Path) {
    if (-not (Test-Path $Path)) { return 0 }
    $sum = (Get-ChildItem -LiteralPath $Path -Recurse -File -Force -ErrorAction SilentlyContinue |
        Measure-Object Length -Sum).Sum
    if (-not $sum) { return 0 }
    return [math]::Round($sum / 1GB, 2)
}

# robocopy /MIR dari folder kosong = cara tercepat menghapus pohon besar di
# Windows (Remove-Item -Recurse tersendat di ribuan file kecil).
function Remove-Tree([string]$Path) {
    if (-not (Test-Path $Path)) { return }
    if ($DryRun) {
        Write-Host ("  [dry] hapus {0} ({1} GB)" -f $Path, (Get-DirSizeGB $Path)) -ForegroundColor DarkGray
        return
    }
    $sweep = Join-Path $env:TEMP ("_prune_empty_" + [guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Path $sweep -Force | Out-Null
    try {
        & robocopy $sweep $Path /MIR /MT:16 /NFL /NDL /NJH /NJS /R:0 /W:0 | Out-Null
    } finally {
        Remove-Item -LiteralPath $sweep -Recurse -Force -ErrorAction SilentlyContinue
    }
    Remove-Item -LiteralPath $Path -Recurse -Force -ErrorAction SilentlyContinue
    if (Test-Path $Path) {
        Write-Host "  [!] gagal hapus penuh: $Path (sisa file terkunci)" -ForegroundColor Yellow
    }
}

$before = Get-DirSizeGB $TargetDir
Write-Host "== prune target: $TargetDir ==" -ForegroundColor Cyan
Write-Host ("   sebelum: {0} GB" -f $before)

# 1. Direktori inkremental + dev build: tidak dipakai lagi, hapus total.
foreach ($rel in @("debug", "incremental", "release/incremental", "quick/incremental")) {
    Remove-Tree (Join-Path $TargetDir $rel)
}

# 2. Exe/objek lama milik crate bmachine di target/release/deps.
$depsDirs = @((Join-Path $TargetDir "release/deps"), (Join-Path $TargetDir "quick/deps"))
foreach ($deps in $depsDirs) {
    if (-not (Test-Path $deps)) { continue }
    $stale = Get-ChildItem -LiteralPath $deps -File -Force -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -like "bmachine-*" -and $_.Extension -in @(".exe", ".pdb", ".d", ".dll") } |
        Sort-Object LastWriteTime -Descending |
        Select-Object -Skip $KeepExe
    foreach ($f in $stale) {
        if ($DryRun) {
            Write-Host ("  [dry] hapus {0} ({1:N0} MB)" -f $f.Name, ($f.Length / 1MB)) -ForegroundColor DarkGray
        } else {
            Remove-Item -LiteralPath $f.FullName -Force -ErrorAction SilentlyContinue
        }
    }
    if ($stale.Count -gt 0) {
        Write-Host ("  {0}: {1} artefak lama dibuang" -f (Split-Path $deps -Leaf), $stale.Count) -ForegroundColor DarkGray
    }
}

# 3. Output build script (slint-build, sqlite3, dll) yang menua.
$limit = (Get-Date).AddDays(-$BuildDirDays)
foreach ($bdir in @((Join-Path $TargetDir "release/build"), (Join-Path $TargetDir "quick/build"))) {
    if (-not (Test-Path $bdir)) { continue }

    # 3a. Output build script milik crate bmachine sendiri: satu direktori
    # per kombinasi profil/toolchain. Pernah 851 direktori @0,14 GB = 19 GB
    # hanya dari build.rs (icon windres + kompilasi Slint). Sisakan yang
    # terbaru saja — build berikutnya hanya mengulang build.rs crate ini.
    $ownBuild = Get-ChildItem -LiteralPath $bdir -Directory -Force -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -like "bmachine-*" } |
        Sort-Object LastWriteTime -Descending |
        Select-Object -Skip 1
    foreach ($d in $ownBuild) {
        if ($DryRun) {
            Write-Host ("  [dry] hapus build/{0} ({1} GB)" -f $d.Name, (Get-DirSizeGB $d.FullName)) -ForegroundColor DarkGray
        } else {
            Remove-Tree $d.FullName
        }
    }
    if ($ownBuild.Count -gt 0) {
        Write-Host ("  build/bmachine-*: {0} direktori profil lama dibuang" -f $ownBuild.Count) -ForegroundColor DarkGray
    }

    $old = Get-ChildItem -LiteralPath $bdir -Directory -Force -ErrorAction SilentlyContinue |
        Where-Object { $_.LastWriteTime -lt $limit }
    foreach ($d in $old) {
        if ($DryRun) {
            Write-Host ("  [dry] hapus build/{0} ({1} GB)" -f $d.Name, (Get-DirSizeGB $d.FullName)) -ForegroundColor DarkGray
        } else {
            Remove-Tree $d.FullName
        }
    }
    if ($old.Count -gt 0) {
        Write-Host ("  build/: {0} direktori crate tua dibuang (> {1} hari)" -f $old.Count, $BuildDirDays) -ForegroundColor DarkGray
    }
}

# 4. Profil quick (iterasi UI) — dibuang bila minta agresif.
if ($Aggressive) {
    Remove-Tree (Join-Path $TargetDir "quick")
    Remove-Tree (Join-Path $TargetDir "release")
}

$after = Get-DirSizeGB $TargetDir
Write-Host ("   sesudah: {0} GB (bebas {1} GB)" -f $after, [math]::Round($before - $after, 2)) -ForegroundColor Green
if ($DryRun) { Write-Host "   mode -DryRun: tidak ada file yang dihapus." -ForegroundColor Yellow }
