[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $BuildExe,
    [Parameter(Mandatory)][string] $InstallDirectory
)
$ErrorActionPreference = 'Stop'
$source = (Get-Item -LiteralPath $BuildExe).FullName
$install = (Get-Item -LiteralPath $InstallDirectory).FullName
$target = Join-Path $install 'BMachine.App.exe'
if (!(Test-Path -LiteralPath $target -PathType Leaf)) { throw "Installation not found: $target" }
if ($source -eq $target) { throw 'Build and installed executable must be different files.' }
$expected = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -eq $expected) {
    Write-Output 'Already staged for the next launch.'
    return
}
$id = [guid]::NewGuid().ToString('N')
$stage = Join-Path $install "BMachine.App.stage-$id.tmp"
$backup = "$target.bak-$(Get-Date -Format 'yyyyMMdd-HHmmss')-$($id.Substring(0,8))"
try {
    [IO.File]::Copy($source, $stage)
    if ((Get-FileHash -LiteralPath $stage -Algorithm SHA256).Hash -ne $expected) {
        throw 'Staged executable checksum does not match the build.'
    }
    # Replace the directory entry, not the mapped executable bytes. The old file
    # stays available under the backup name, including to a process using it.
    [IO.File]::Replace($stage, $target, $backup)
    $actual = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
    if ($actual -ne $expected) { throw "Installed checksum mismatch. Backup: $backup" }
    Write-Output "Ready on next launch. SHA256=$actual"
    Write-Output "Backup: $backup"
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Force }
}
