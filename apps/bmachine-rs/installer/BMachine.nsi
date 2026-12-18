; BMachine — Installer NSIS (29 Nov 2026)
;
; Dipakai workflow release GitHub (.github/workflows/release-bmachine.yml)
; dan skrip apps/bmachine-rs/installer/build-release.ps1 (PC).
; Dibangun dengan makensis (NSIS 3.x). Dijalankan dari folder installer/
; ini — path staging/ dan ../assets/ relatif terhadap file ini.
;
; ATURAN ISI (abeng, 29 Nov 10:00) — yang ikut HANYA:
;   - BMachine.exe (binary release, dinamai ulang dari bmachine.exe)
;   - Scripts/batch_wrapper.py
;   - Scripts/Master/*.py (skrip inti proses; kecuali _test_* dan __pycache__)
;   - installed-files.txt (daftar file terpasang, dipakai uninstaller)
; Yang TIDAK PERNAH ikut / di-overwrite:
;   - Scripts/Action/** (Action JSX / radial menu — kustomisasi user)
;   - scripts.json (nama/urutan skrip — diatur Script Manager)
;   - Database + settings user di %APPDATA%\BMachine (Radial.Slots, avatar)
;   - File buatan user di luar daftar (installer hanya menulis file staging)
;
; Instalasi ke $LOCALAPPDATA\BMachine (tanpa admin) — alasannya: auto-update
; di dalam app harus bisa menimpa exe tanpa prompt UAC. Data user tetap di
; %APPDATA%\BMachine dan TIDAK dihapus uninstaller.

!define PRODUCT_NAME "BmaSlint"
!ifndef VERSION
  !define VERSION "0.2.0"
!endif
!define PRODUCT_VERSION "${VERSION}"
!define INSTALL_DIR "$LOCALAPPDATA\BMachine"

!include "MUI2.nsh"
!include "FileFunc.nsh"

Name "${PRODUCT_NAME} v${PRODUCT_VERSION}"
OutFile "..\..\..\dist\BMachine-Setup-${PRODUCT_VERSION}.exe"
InstallDir "${INSTALL_DIR}"
InstallDirRegKey HKCU "Software\BMachine" "InstallDir"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText "BmaSlint v${PRODUCT_VERSION}"
Icon "..\assets\icon\chameleon.ico"
UninstallIcon "..\assets\icon\chameleon.ico"

VIProductVersion "${PRODUCT_VERSION}.0"
VIAddVersionKey "ProductName" "${PRODUCT_NAME}"
VIAddVersionKey "FileVersion" "${PRODUCT_VERSION}"
VIAddVersionKey "ProductVersion" "${PRODUCT_VERSION}"
VIAddVersionKey "FileDescription" "BMachine — aplikasi bantu foto & master design"
VIAddVersionKey "LegalCopyright" "BMachine"

!define MUI_ABORTWARNING
!define MUI_ICON "..\assets\icon\chameleon.ico"
!define MUI_UNICON "..\assets\icon\chameleon.ico"
!define MUI_FINISHPAGE_RUN "$INSTDIR\BMachine.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Jalankan BMachine"
!define MUI_FINISHPAGE_SHOWREADME ""
!define MUI_WELCOMEPAGE_TITLE "Selamat datang di ${PRODUCT_NAME} v${PRODUCT_VERSION}"
!define MUI_WELCOMEPAGE_TEXT "Installer ini memasang BMachine (port Rust) beserta skrip Master yang dibutuhkan proses.$\r$\n$\r$\nKustomisasi Anda (menu radial, Action JSX, database, dan file buatan sendiri) TIDAK akan dihapus atau ditimpa."

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Indonesian"
!insertmacro MUI_LANGUAGE "English"

Section "BMachine" SecMain
  SetOutPath "$INSTDIR"
  ; Seluruh isi staging/ = persis file yang boleh dipasang (lihat header).
  File /r "staging\*.*"

  ; Shortcut Desktop + Start Menu.
  CreateDirectory "$SMPROGRAMS\BMachine"
  CreateShortcut "$SMPROGRAMS\BmaSlint\BmaSlint.lnk" "$INSTDIR\BMachine.exe" "" "$INSTDIR\BMachine.exe" 0
  CreateShortcut "$SMPROGRAMS\BMachine\Uninstall BMachine.lnk" "$INSTDIR\uninstall.exe"
  CreateShortcut "$DESKTOP\BmaSlint.lnk" "$INSTDIR\BMachine.exe" "" "$INSTDIR\BMachine.exe" 0

  ; Uninstaller + registry (HKCU — tanpa admin).
  WriteUninstaller "$INSTDIR\uninstall.exe"
  WriteRegStr HKCU "Software\BMachine" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "Software\BMachine" "Version" "${PRODUCT_VERSION}"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\BMachine" "DisplayName" "${PRODUCT_NAME} v${PRODUCT_VERSION}"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\BMachine" "DisplayVersion" "${PRODUCT_VERSION}"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\BMachine" "UninstallString" "$INSTDIR\uninstall.exe"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\BMachine" "DisplayIcon" "$INSTDIR\BMachine.exe"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\BMachine" "Publisher" "BMachine"
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\BMachine" "NoModify" 1
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\BMachine" "NoRepair" 1
SectionEnd

; Uninstall: HANYA menghapus file yang ada di installed-files.txt (yang
; dipasang installer ini). File user (Action JSX, scripts.json, file
; buatan sendiri) dan data %APPDATA%\BMachine TIDAK dihapus.
Section "Uninstall"
  ; Tutup aplikasi bila masih jalan (tanpa plugin tambahan: minta user
  ; menutup manual bila proses masih ada — hapus file akan gagal diam-diam
  ; dan dicatat; uninstaller tetap melanjutkan).
  ReadEnvStr $0 "TEMP"
  StrCpy $1 "$INSTDIR\installed-files.txt"
  IfFileExists "$1" readlist
  Goto nolist
readlist:
  FileOpen $2 "$1" "r"
  IfErrors nolist
readloop:
  FileRead $2 $3
  IfErrors readend
  Push $3
  Call un.TrimNewline
  Pop $3
  StrCmp $3 "" readloop
  Delete "$INSTDIR\$3"
  Goto readloop
readend:
  FileClose $2
nolist:
  Delete "$INSTDIR\installed-files.txt"
  Delete "$INSTDIR\uninstall.exe"
  Delete "$DESKTOP\BMachine.lnk"
  Delete "$SMPROGRAMS\BMachine\BMachine.lnk"
  Delete "$SMPROGRAMS\BMachine\Uninstall BMachine.lnk"
  RMDir "$SMPROGRAMS\BMachine"
  ; RMDir tanpa /r: hanya hapus folder yang sudah kosong (aman bila user
  ; menyimpan file sendiri di dalam folder instalasi).
  RMDir "$INSTDIR\Scripts\Master"
  RMDir "$INSTDIR\Scripts"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\BMachine"
  DeleteRegKey HKCU "Software\BMachine"
SectionEnd

; Hapus karakter \r / \n di ujung string (input $0 di stack, hasil di $0).
; Versi uninstall — NSIS mewajibkan fungsi yang dipanggil dari
; Section "Uninstall" bernama un.* (dipakai loop hapus installed-files).
Function un.TrimNewline
  Exch $0
  Push $1
  Push $2
  StrCpy $1 $0
un_trimloop:
  StrCpy $2 $1 1 -1
  StrCmp $2 "$\r" un_trim_cr
  StrCmp $2 "$\n" un_trim_lf
  Goto un_trimdone
un_trim_cr:
  StrCpy $1 $1 -1
  Goto un_trimloop
un_trim_lf:
  StrCpy $1 $1 -1
  Goto un_trimloop
un_trimdone:
  StrCpy $0 $1
  Pop $2
  Pop $1
  Exch $0
FunctionEnd
