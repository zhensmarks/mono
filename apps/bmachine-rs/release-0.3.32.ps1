$ErrorActionPreference = 'Stop'
$env:PATH = 'C:\Program Files (x86)\NSIS;' + $env:PATH
# Hindari OOM rustc saat codegen crate besar (lihat reference 3h).
$env:CARGO_PROFILE_RELEASE_CODEGEN_UNITS = '2'
& 'D:\#DATA ABENG\#PROJECT\mono\apps\bmachine-rs\installer\build-release.ps1' -Version 0.3.32
exit $LASTEXITCODE
