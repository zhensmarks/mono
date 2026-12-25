#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
wisuda.py
- Based on manasik.py
- Replaces MSK codes with WSD codes.
"""

import os
import re
import shutil
import sys
import json

# Nama subfolder tempat template edit disimpan (per grup).
# Contoh: "...\1. FOTO 10RP_WISUDA_GRADASI\NONREG\#MASTER\WSD-002.psd"
MASTER_SUBDIR = "#MASTER"

# Aturan baca kode .txt -> satu sumber di master_codes.py (dipakai bareng
# buat_master.py / manasik.py / tambahan_flat.py).
try:
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import master_codes as mc
except Exception:
    mc = None

# Util I/O cepat (batch paralel + cache + robocopy)
try:
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    from _fastio import batch_copy as _fast_batch_copy, fast_copy as _fast_copy
    HAS_FASTIO = True
except ImportError:
    HAS_FASTIO = False
    def _fast_batch_copy(jobs, workers=4, overwrite=True, on_done=None, on_error=None):
        done = skipped = failed = 0
        for s, d in jobs:
            if os.path.isfile(d) and not overwrite:
                skipped += 1
                continue
            try:
                os.makedirs(os.path.dirname(os.path.abspath(d)), exist_ok=True)
                shutil.copy2(s, d)
                done += 1
                if on_done:
                    try: on_done(d)
                    except Exception: pass
            except Exception as e:
                failed += 1
                if on_error:
                    try: on_error(d, str(e))
                    except Exception: pass
        return done, skipped, failed
    def _fast_copy(s, d, overwrite=True):
        if os.path.isfile(d) and not overwrite:
            return True
        try:
            os.makedirs(os.path.dirname(os.path.abspath(d)), exist_ok=True)
            shutil.copy2(s, d)
            return True
        except Exception:
            return False

# Copy-Edit-Sync: mode fase (flag CLI --mode=copy-edit).
# Aktif = 1 template disalin untuk diedit, tujuan duplikat dicatat ke manifest.
COPY_EDIT = False
MANIFEST_PATH = None


def get_project_root():
    current_dir = os.path.dirname(os.path.abspath(__file__))
    while True:
        try:
            if any(fname.endswith('.sln') for fname in os.listdir(current_dir)):
                return current_dir
        except Exception:
            pass
        parent_dir = os.path.dirname(current_dir)
        if parent_dir == current_dir:
            print("[INFO] Tidak menemukan .sln; pakai direktori skrip sebagai basis.", file=sys.stderr)
            return os.path.dirname(os.path.abspath(__file__))
        current_dir = parent_dir


def load_config():
    project_root = get_project_root()
    for cfg_dir in [project_root, os.path.dirname(project_root), os.path.dirname(os.path.dirname(project_root))]:
        cfg = os.path.join(cfg_dir, 'config.json')
        if os.path.exists(cfg):
            try:
                with open(cfg, 'r', encoding='utf-8') as f:
                    return json.load(f)
            except Exception as e:
                print(f"[WARNING] Gagal memuat '{cfg}': {e}", file=sys.stderr)
                return {}
    print("[INFO] 'config.json' tidak ditemukan; lanjut default.", file=sys.stderr)
    return {}


def create_shortcuts_in_output_local(final_output_folder, pilihan_path, oke_base_path, user_name, output_base_path):
    """Membuat shortcut di output lokal ke folder input dan ke OKE BASE jika ada."""
    print("\n--- Membuat Shortcut di Output Lokal ---")
    try:
        pilihan_path_norm = os.path.normpath(pilihan_path)
        sumber_parent_folder = os.path.dirname(pilihan_path_norm)

        # Shortcut ke folder event di root output base
        event_folder_name = os.path.basename(final_output_folder)
        event_shortcut_path = os.path.join(output_base_path, f"{event_folder_name}.lnk")
        if not os.path.exists(event_shortcut_path):
            print(f"  - Mencoba membuat shortcut ke event folder: {event_folder_name}...")
            try:
                import subprocess, tempfile
                vbs_script = f"""
Set oWS = WScript.CreateObject("WScript.Shell")
sLinkFile = "{event_shortcut_path}"
Set oLink = oWS.CreateShortcut(sLinkFile)
oLink.TargetPath = "{final_output_folder}"
oLink.Save
"""
                with tempfile.NamedTemporaryFile(mode='w', delete=False, suffix='.vbs') as f:
                    f.write(vbs_script)
                    temp_vbs_path = f.name
                subprocess.run(["cscript", "//Nologo", temp_vbs_path], check=True)
                os.remove(temp_vbs_path)
                print(f"    -> Berhasil dibuat: {event_shortcut_path}")
            except Exception:
                print(f"    -> [ERROR] Gagal membuat shortcut ke event folder.")
        else:
            print(f"  - Shortcut ke event folder '{event_folder_name}.lnk' sudah ada, dilewati.")

        # Shortcut ke folder di input
        for item in os.listdir(sumber_parent_folder):
            source_item_path = os.path.join(sumber_parent_folder, item)
            link_item_path = os.path.join(final_output_folder, f"{item}.lnk")
            if os.path.isdir(source_item_path):
                if not os.path.exists(link_item_path):
                    print(f"  - Mencoba membuat shortcut ke input: {item}...")
                    try:
                        import subprocess, tempfile
                        vbs_script = f"""
Set oWS = WScript.CreateObject("WScript.Shell")
sLinkFile = "{link_item_path}"
Set oLink = oWS.CreateShortcut(sLinkFile)
oLink.TargetPath = "{source_item_path}"
oLink.Save
"""
                        with tempfile.NamedTemporaryFile(mode='w', delete=False, suffix='.vbs') as f:
                            f.write(vbs_script)
                            temp_vbs_path = f.name
                        subprocess.run(["cscript", "//Nologo", temp_vbs_path], check=True)
                        os.remove(temp_vbs_path)
                        print(f"    -> Berhasil dibuat: {link_item_path}")
                    except Exception:
                        print(f"    -> [ERROR] Gagal membuat shortcut ke '{item}'.")
                else:
                    print(f"  - Shortcut '{item}.lnk' sudah ada, dilewati.")

        # Shortcut ke OKE BASE jika ada
        if oke_base_path and os.path.exists(oke_base_path):
            path_parts = sumber_parent_folder.split(os.sep)
            month_folder_index = -1
            for i, part in enumerate(path_parts):
                if re.match(r'^\d{2}\s+\w+\s+\d{4}$', part, re.IGNORECASE):
                    month_folder_index = i
                    break
            if month_folder_index != -1:
                relative_structure = os.path.join(*path_parts[month_folder_index:])
                oke_dest_path = os.path.join(oke_base_path, relative_structure)
                oke_user_folder = os.path.join(oke_dest_path, f"#OKE {user_name.upper()}")
                oke_shortcut_path = os.path.join(final_output_folder, f"#OKE {user_name.upper()}.lnk")
                if not os.path.exists(oke_shortcut_path):
                    print(f"  - Mencoba membuat shortcut ke OKE BASE...")
                    try:
                        import subprocess, tempfile
                        vbs_script = f"""
Set oWS = WScript.CreateObject("WScript.Shell")
sLinkFile = "{oke_shortcut_path}"
Set oLink = oWS.CreateShortcut(sLinkFile)
oLink.TargetPath = "{oke_user_folder}"
oLink.Save
"""
                        with tempfile.NamedTemporaryFile(mode='w', delete=False, suffix='.vbs') as f:
                            f.write(vbs_script)
                            temp_vbs_path = f.name
                        subprocess.run(["cscript", "//Nologo", temp_vbs_path], check=True)
                        os.remove(temp_vbs_path)
                        print(f"    -> Berhasil dibuat: {oke_shortcut_path}")
                    except Exception:
                        print(f"    -> [ERROR] Gagal membuat shortcut ke OKE BASE.")
                else:
                    print(f"  - Shortcut ke OKE BASE sudah ada, dilewati.")

                # Cleanup manifest (abeng 29 Nov 13:37): path manifest
                # sekolah ini disisipkan ke snap.bat; snap.bat
                # menghapusnya SETELAH semua pengiriman sukses
                # (dengan guard di batch). Mode direct = tanpa
                # manifest -> snap.bat tidak hapus apa pun.
                _manifest = globals().get("MANIFEST_PATH") or ""
                bat_file_path = os.path.join(final_output_folder, "snap.bat")
                # snap.bat lama (sebelum dukungan folder BAHAN) harus digenerate ulang:
                # cek penanda versi di isi file, bukan cuma keberadaan file.
                _bat_lama = ""
                if os.path.exists(bat_file_path):
                    try:
                        with open(bat_file_path, "r", encoding="utf-8", errors="ignore") as _bf:
                            _bat_lama = _bf.read()
                    except Exception:
                        _bat_lama = ""
                if ":: SNAP-BAT-V2" not in _bat_lama:
                    bat_content = f"""@echo off
setlocal EnableDelayedExpansion
:: SNAP-BAT-V2 (folder BAHAN -> root event, hasil -> #OKE USER)
for /F %%a in ('echo prompt $E ^| cmd') do set "ESC=%%a"
chcp 65001 >nul
title SNAP PORTAL
color 0F

:: Manifest sekolah ini (disisipkan Python saat generate; kosong =
:: mode direct tanpa manifest). Dihapus SETELAH semua pengiriman
:: sukses, dengan guard (blok cleanup di akhir file).
set "MANIFEST_PATH={_manifest}"

echo.
for %%I in ("%~dp0.") do set "PARENT_DIR_NAME=%%~nxI"
echo !ESC![96m  === SNAP PORTAL - MENGIRIM: !PARENT_DIR_NAME! ===!ESC![0m
echo.

if not exist "{oke_user_folder}\\" (
    echo !ESC![91m  [!] KONEKSI GAGAL: Jaringan/Server OKE BASE tidak ditemukan.!ESC![0m
    echo       Tujuan: "{oke_user_folder}"
    pause
    exit /b
)

set /a count=0
for /d %%D in (*) do ( set /a count+=1 )

if !count! EQU 0 (
    echo !ESC![93m  [!] INFO: Tidak ada folder yang perlu dikirim.!ESC![0m
    pause
    del "%~f0"
    exit /b
)

:: Buat script spinner
set "SPINNER=%TEMP%\\snap_spinner.bat"
setlocal DisableDelayedExpansion
(
echo @echo off
echo setlocal EnableDelayedExpansion
echo set "ESC=%%ESC%%"
echo set "s1=.   "
echo set "s2=..  "
echo set "s3=... "
echo set "s4=...."
echo set /a i=0
echo :loop
echo set /a i=^(i+1^)%%%%4
echo if !i! EQU 0 set "c=%%s1%%"
echo if !i! EQU 1 set "c=%%s2%%"
echo if !i! EQU 2 set "c=%%s3%%"
echo if !i! EQU 3 set "c=%%s4%%"
echo ^<nul set /p "=%%ESC%%[2K%%ESC%%[3GStatus : Sedang memindahkan !c!"
echo ping 127.0.0.1 -n 2 ^>nul
echo if exist "%%TEMP%%\\stop_spin" exit
echo goto loop
) > "%SPINNER%"
endlocal

set /a current=0
set "error_found=0"

for /d %%D in (*) do (
    set /a current+=1
    echo !ESC![93m  [ PENGIRIMAN !current! / !count! ]!ESC![0m
    echo   Folder : "%%~nxD"

    rem Folder BAHAN (nama mengandung "BAHAN", huruf besar/kecil) TIDAK
    rem ikut masuk ke #OKE <USER>. Bahan dipindah ke ROOT event, yaitu
    rem folder induk dari #OKE, contoh:
    rem   \\delapanmataair\Editor 2\#BACKUP EDITING 2026-2027\04 OKTOBER 2026\CIANJUR (SURYA)\20. RA KHODIJAH AMMA WAAS
    rem sedangkan hasil OKE tetap ke ...\#OKE <USER>\<folder>.
    set "NAMA_FOLDER=%%~nxD"
    set "DEST_DIR={oke_user_folder}"
    rem Deteksi kata "BAHAN" beserta typo yang sering muncul: cocok kalau
    rem nama folder memuat BAH / BHAN (BAHAN, BAHN, BHAN, BAHAM, BAHAN2, ...).
    if not "!NAMA_FOLDER:BAH=!"=="!NAMA_FOLDER!" set "DEST_DIR={oke_dest_path}"
    if not "!NAMA_FOLDER:BHAN=!"=="!NAMA_FOLDER!" set "DEST_DIR={oke_dest_path}"
    echo   Tujuan : "!DEST_DIR!"

    <nul set /p "=!ESC![3GStatus : Sedang memindahkan "
    
    if exist "%TEMP%\\stop_spin" del "%TEMP%\\stop_spin"
    start /b cmd /c "%SPINNER%"
    
    pushd "%%D"
    if !ERRORLEVEL! EQU 0 (
        robocopy . "!DEST_DIR!\\%%~nxD" /E /MOVE /IS /R:3 /W:2 /NJH /NJS /NDL /NFL /NC /NS /NP >nul
        set ROBO_ERR=!ERRORLEVEL!
        popd
        
        echo. > "%TEMP%\\stop_spin"
        ping 127.0.0.1 -n 2 >nul
        
        if !ROBO_ERR! GEQ 8 (
            set "error_found=1"
            echo.
            echo !ESC![2K!ESC![3G!ESC![91m[!] GAGAL MEMINDAHKAN FOLDER!ESC![0m
            echo       Pastikan server tidak penuh dan koneksi lancar.
            echo.
            pause
            exit /b
        )
        
        rmdir "%%D" 2>nul
    ) else (
        echo. > "%TEMP%\\stop_spin"
        ping 127.0.0.1 -n 2 >nul
        echo !ESC![2K!ESC![3G!ESC![91m[!] ERROR: Tidak dapat mengakses folder "%%D"!ESC![0m
    )
    
    echo !ESC![2K!ESC![3G!ESC![92mStatus : Selesai 100%%!ESC![0m
    echo.
)

if exist "%SPINNER%" del "%SPINNER%"
if exist "%TEMP%\\stop_spin" del "%TEMP%\\stop_spin"

echo !ESC![96m  === SEMUA PENGIRIMAN SUKSES ===!ESC![0m

:: --- Cleanup manifest (29 Nov 2026, abeng) ---
:: Hapus manifest sekolah ini SETELAH semua pengiriman sukses.
:: Guard (jangan hapus path sembarangan):
::  (a) file harus ADA; (b) nama harus manifest_<12-hex>.json
::      (dicek: awalan "manifest_", akhiran ".json", panjang 26);
::      (c) folder induk harus "_bm_copy_edit"; (d) kalau path
::      kosong / tidak cocok: LAPORKAN (echo), jangan hapus.
:: Kalau hapus gagal: laporkan, jangan gagalkan snap.bat.
if not defined MANIFEST_PATH (
    echo !ESC![93m  [i] Cleanup manifest dilewati: tidak ada manifest tercatat (mode direct).!ESC![0m
) else if not exist "%MANIFEST_PATH%" (
    echo !ESC![93m  [!] PERINGATAN: Manifest tidak ditemukan, tidak dihapus: "%MANIFEST_PATH%"!ESC![0m
) else (
    for %%F in ("%MANIFEST_PATH%") do set "MF_NAME=%%~nxF" & set "MF_DIR=%%~dpF"
    set "MF_PARENT=!MF_DIR:~0,-1!"
    for %%P in ("!MF_PARENT!") do set "MF_PARENTNAME=%%~nxP"
    if /i not "!MF_PARENTNAME!"=="_bm_copy_edit" (
        echo !ESC![91m  [!] PERINGATAN: Manifest TIDAK dihapus - folder induk bukan _bm_copy_edit: "%MANIFEST_PATH%"!ESC![0m
    ) else if /i not "!MF_NAME:~0,9!"=="manifest_" (
        echo !ESC![91m  [!] PERINGATAN: Manifest TIDAK dihapus - nama tidak diawali manifest_: "!MF_NAME!"!ESC![0m
    ) else if /i not "!MF_NAME:~-5!"==".json" (
        echo !ESC![91m  [!] PERINGATAN: Manifest TIDAK dihapus - bukan file .json: "!MF_NAME!"!ESC![0m
    ) else if "!MF_NAME:~25,1!"=="" (
        echo !ESC![91m  [!] PERINGATAN: Manifest TIDAK dihapus - nama terlalu pendek: "!MF_NAME!"!ESC![0m
    ) else if not "!MF_NAME:~26,1!"=="" (
        echo !ESC![91m  [!] PERINGATAN: Manifest TIDAK dihapus - nama terlalu panjang: "!MF_NAME!"!ESC![0m
    ) else (
        del "%MANIFEST_PATH%" 2>nul
        if exist "%MANIFEST_PATH%" (
            echo !ESC![91m  [!] PERINGATAN: Gagal menghapus manifest (mungkin terkunci): "%MANIFEST_PATH%"!ESC![0m
        ) else (
            echo !ESC![92m  [OK] Manifest dihapus: "%MANIFEST_PATH%"!ESC![0m
        )
    )
)

timeout /t 2 >nul
del "%~f0"
"""
                    try:
                        with open(bat_file_path, 'w', encoding='utf-8') as f:
                            f.write(bat_content)
                        print(f"  - Berhasil membuat file batch: {os.path.basename(bat_file_path)}")
                    except Exception as e:
                        print(f"  - [ERROR] Gagal membuat file batch: {e}")
                else:
                    print(f"  - File batch '{os.path.basename(bat_file_path)}' sudah versi terbaru, dilewati.")

    except Exception as e:
        print(f"[ERROR] Terjadi kesalahan saat membuat shortcut di output lokal: {e}", file=sys.stderr)


def create_oke_base_links(pilihan_path, oke_base_path, user_name):
    """Membuat struktur folder dan shortcut .lnk di OKE BASE dengan format #OKE NAMA_USER (huruf besar)."""
    print("\n--- Memulai Proses OKE BASE ---")
    if not oke_base_path or not os.path.exists(oke_base_path):
        print("[ERROR] Path OKE BASE tidak valid atau tidak ditemukan.", file=sys.stderr)
        return

    try:
        pilihan_path_norm = os.path.normpath(pilihan_path)
        sumber_parent_folder = os.path.dirname(pilihan_path_norm)

        path_parts = sumber_parent_folder.split(os.sep)
        month_folder_index = -1
        for i, part in enumerate(path_parts):
            if re.match(r'^\d{2}\s+\w+\s+\d{4}$', part, re.IGNORECASE):
                month_folder_index = i
                break
        if month_folder_index == -1:
            print("[ERROR] Tidak dapat menemukan folder bulan (contoh: '02 AGUSTUS 2025') di path sumber.", file=sys.stderr)
            return
        relative_structure = os.path.join(*path_parts[month_folder_index:])
        oke_dest_path = os.path.join(oke_base_path, relative_structure)
        os.makedirs(oke_dest_path, exist_ok=True)
        print(f"Folder tujuan OKE BASE: {oke_dest_path}")

        oke_user_folder = os.path.join(oke_dest_path, f"#OKE {user_name.upper()}")
        os.makedirs(oke_user_folder, exist_ok=True)

        for item in os.listdir(sumber_parent_folder):
            source_item_path = os.path.join(sumber_parent_folder, item)
            link_item_path = os.path.join(oke_dest_path, f"{item}.lnk")
            if os.path.isdir(source_item_path):
                if not os.path.exists(link_item_path):
                    print(f"  - Mencoba membuat shortcut untuk: {item}...")
                    # Shortcut hanya untuk Windows
                    try:
                        import subprocess, tempfile
                        vbs_script = f"""
Set oWS = WScript.CreateObject("WScript.Shell")
sLinkFile = "{link_item_path}"
Set oLink = oWS.CreateShortcut(sLinkFile)
oLink.TargetPath = "{source_item_path}"
oLink.Save
"""
                        with tempfile.NamedTemporaryFile(mode='w', delete=False, suffix='.vbs') as f:
                            f.write(vbs_script)
                            temp_vbs_path = f.name
                        subprocess.run(["cscript", "//Nologo", temp_vbs_path], check=True)
                        os.remove(temp_vbs_path)
                        print(f"    -> Berhasil dibuat: {link_item_path}")
                    except Exception:
                        print(f"    -> [ERROR] Gagal membuat shortcut untuk '{item}'.")
                else:
                    print(f"  - Shortcut '{item}.lnk' sudah ada, dilewati.")

        oke_shortcut_path = os.path.join(sumber_parent_folder, f"#OKE {user_name.upper()}.lnk")
        if not os.path.exists(oke_shortcut_path):
            print(f"  - Mencoba membuat shortcut kembali ke OKE BASE...")
            try:
                import subprocess, tempfile
                vbs_script = f"""
Set oWS = WScript.CreateObject("WScript.Shell")
sLinkFile = "{oke_shortcut_path}"
Set oLink = oWS.CreateShortcut(sLinkFile)
oLink.TargetPath = "{oke_user_folder}"
oLink.Save
"""
                with tempfile.NamedTemporaryFile(mode='w', delete=False, suffix='.vbs') as f:
                    f.write(vbs_script)
                    temp_vbs_path = f.name
                subprocess.run(["cscript", "//Nologo", temp_vbs_path], check=True)
                os.remove(temp_vbs_path)
                print(f"    -> Berhasil dibuat: {oke_shortcut_path}")
            except Exception:
                print(f"    -> [ERROR] Gagal membuat shortcut kembali.")
        else:
            print(f"  - Shortcut kembali '#OKE...' sudah ada, dilewati.")

    except Exception as e:
        print(f"[ERROR] Terjadi kesalahan saat membuat shortcut di OKE BASE: {e}", file=sys.stderr)


def _extract_numbers_list(text):
    return re.findall(r'(?<!\d)(\d{1,3})(?!\d)', text)


def _split_csv_numbers(group_text):
    return re.findall(r'\d{1,3}', group_text)


def parse_code_parts(text):
    """
    Mengurai teks menjadi (angka, suffix).
    Contoh: "006" -> (6, "")
            "006 B" -> (6, "B")
            "WSD-006B" -> (6, "B")
    """
    match = re.search(r'(\d+)\s*([A-Za-z]?)', text)
    if match:
        return int(match.group(1)), match.group(2).upper()
    return None, None


def find_candidate_codes(folder_path, prefer_tag=None):
    prefer_tag = (prefer_tag or "").upper()
    # Map code -> is_high_priority (True/False)
    candidates_map = {}

    def register(val, high_priority=False):
        if val is None: return
        val = val.strip().upper()
        if val not in candidates_map:
            candidates_map[val] = high_priority
        else:
            # Upgrade priority if found in high-prio context later
            if high_priority:
                candidates_map[val] = True

    try:
        for filename in os.listdir(folder_path):
            if not filename.lower().endswith('.txt'):
                continue
            file_path = os.path.join(folder_path, filename)
            try:
                with open(file_path, 'r', encoding='utf-8', errors='ignore') as f:
                    content = f.read()
            except Exception:
                continue

            search_text = f"{filename}\n{content}"
            
            # 1. Capture WSD pattern with optional suffix: WSD-006, WSD 006 B, WSD-006B
            for m in re.finditer(r'WSD[\s-]*(\d{1,3}(?:\s*[A-Za-z])?)\b', search_text, re.IGNORECASE):
                register(m.group(1), high_priority=True)

            # 2. Capture Type pattern: 10RP 006, 8R 006 B
            for m in re.finditer(r'(?:10RP|8R)[\s-]*(\d{1,3}(?:\s*[A-Za-z])?)\b', search_text, re.IGNORECASE):
                register(m.group(1), high_priority=True)

            # 2.5 Capture Prefix pattern: KRA_001, ABC-001 B
            # MODIFIED: Allow underscore, dash, or space separator to catch cases like KRA-002 B
            for m in re.finditer(r'\b[A-Za-z]+[\s_-]+(\d{1,3}(?:\s*[A-Za-z])?)\b', search_text, re.IGNORECASE):
                register(m.group(1), high_priority=True)

            # 3. Fallback: Capture generic 3-digit numbers with optional suffix (e.g. 013, 013 B)
            # Filter out things that look like years (202x) or labels (10RP, 8R if not caught above)
            matches = re.finditer(r'\b(\d{1,3}(?:\s*[A-Za-z])?)\b', search_text)
            for m in matches:
                val = m.group(1)
                clean_num_str = re.match(r'\d+', val).group(0)
                num_val = int(clean_num_str)
                
                # Filter noise
                if num_val == 10 and '10RP' in search_text.upper(): continue 
                if num_val == 8 and '8R' in search_text.upper(): continue
                # if num_val > 500? No, maybe they have code 999.
                
                # Logic Tambahan: Jika punya suffix (misal "02 B"), anggap High Priority
                # Jika cuma angka polos (misal "1" dari "1 ANAK..."), anggap Low Priority
                _, suffix = parse_code_parts(val)
                is_with_suffix = bool(suffix)
                
                register(val, high_priority=is_with_suffix)

    except Exception as e:
        print(f"[ERROR] Gagal scan .txt di {folder_path}: {e}", file=sys.stderr)

    # Return High Priority first, then Low Priority
    # Sorting keys produces deterministic order (e.g. '002 B' vs '1')
    high_prio = sorted([k for k, v in candidates_map.items() if v])
    low_prio = sorted([k for k, v in candidates_map.items() if not v])
    
    return high_prio + low_prio


def find_master_file(master_folder, code):
    """
    Mencari file master yang cocok dengan code (angka + suffix opsional).
    Code: "006" -> Matches "WSD 006.psd", "006.psd" (but NOT "006 B.psd")
    Code: "006 B" -> Matches "006 B.psd", "WSD 006B.psd"
    """
    try:
        target_num, target_suffix = parse_code_parts(code)
        if target_num is None:
            return None

        candidates = []
        
        # Priority 1: Exact Match (Number + Suffix)
        # Priority 2: Fallback? No, strict match requested.
        
        for fname in os.listdir(master_folder):
            if not fname.lower().endswith('.psd'):
                continue
            
            fname_no_ext = os.path.splitext(fname)[0]
            
            # Kita perlu mencari apakah nama file MENGANDUNG pola (Angka + Suffix) yang sesuai.
            # Namun parsing nama file bisa tricky karena bisa saja "WSD-006 New Version.psd"
            # Strategi: Cari angka di filename yang 'berdiri sendiri' atau bagian dari ID.
            
            # Coba regex findall yang menangkap (angka, suffix)
            # Ini akan menangkap "006" dari "WSD-006", "006" & "B" dari "006 B"
            
            matches = re.finditer(r'(\d+)\s*([A-Za-z]?)', fname_no_ext)
            for m in matches:
                f_num = int(m.group(1))
                f_suffix = m.group(2).upper()
                
                # Check Match
                # Jika target punya suffix (misal B), file harus punya suffix B TEMPEL di angka tsb.
                if target_num == f_num:
                    if target_suffix:
                        if f_suffix == target_suffix:
                            candidates.append(fname)
                            break
                    else:
                        # Target tidak punya suffix (006)
                        # File tidak boleh punya suffix (006)
                        # Tapi hati-hati: "006 B" diparsing jadi (6, 'B').
                        # Jika kita cari "006", (6,'B') tidak match kondisi ini (f_suffix != "").
                        if not f_suffix:
                            candidates.append(fname)
                            break
        
        if not candidates:
            return None
            
        # Ambil yang terpendek (asumsi paling bersih) atau yang pertama
        candidates.sort(key=len)
        return os.path.join(master_folder, candidates[0])

    except Exception as e:
        print(f"[ERROR] Gagal mencari master '{code}': {e}", file=sys.stderr)
    return None


ONLY_PAREN = re.compile(r"^\s*\(\s*(\d{1,3})\s*\)\s*$")


def get_leading_number(name_without_ext):
    m = re.match(r'\s*(\d+)', name_without_ext)
    if m:
        return m.group(1)
    return None


def normalize_non_numeric(name_without_ext):
    s = name_without_ext.strip()
    s = re.sub(r'\(\d+\)$', '', s).strip()
    return s


def discover_jpg_recursive(folder):
    out = []
    for root, _, files in os.walk(folder):
        for fn in files:
            if fn.lower().endswith(('.jpg', '.jpeg')):
                out.append(os.path.join(root, fn))
    return out


def copy_txt_files_recursive(source_folder, output_folder):
    """Salin semua file .txt dari subfolder ke output folder, mempertahankan struktur folder."""
    for root, dirs, files in os.walk(source_folder):
        for file in files:
            if file.lower().endswith('.txt'):
                src_path = os.path.join(root, file)
                rel_path = os.path.relpath(root, source_folder)
                dest_dir = os.path.join(output_folder, rel_path) if rel_path != '.' else output_folder
                os.makedirs(dest_dir, exist_ok=True)
                dest_path = os.path.join(dest_dir, file)
                try:
                    shutil.copy2(src_path, dest_path)
                    print(f"    - Salin .txt: {os.path.relpath(dest_path, output_folder)}")
                except Exception as e:
                    print(f"    - [ERROR] Gagal salin .txt '{file}': {e}", file=sys.stderr)


def get_relative_path_from_month(pilihan_path):
    """Dapatkan path relatif mulai dari folder bulan hingga parent pilihan."""
    pilihan_path_norm = os.path.normpath(pilihan_path)
    sumber_parent = os.path.dirname(pilihan_path_norm)
    parts = sumber_parent.split(os.sep)
    month_idx = -1
    for i, part in enumerate(parts):
        if re.match(r'^\d{2}\s+\w+\s+\d{4}$', part, re.IGNORECASE):
            month_idx = i
            break
    if month_idx == -1:
        return os.path.basename(sumber_parent)  # fallback
    relative_structure = os.path.join(*parts[month_idx:])
    return relative_structure



def main(master_path_primary, pilihan_path, output_base_path, master_path_secondary=None):
    _ = load_config()
    relative_path = get_relative_path_from_month(pilihan_path)
    final_output_folder = os.path.join(output_base_path, relative_path)
    os.makedirs(final_output_folder, exist_ok=True)

    # Mirror level-1 folders dari pilihan_path ke output
    try:
        for name in os.listdir(pilihan_path):
            p = os.path.join(pilihan_path, name)
            if os.path.isdir(p):
                os.makedirs(os.path.join(final_output_folder, name), exist_ok=True)
    except Exception as e:
        print(f"[WARNING] Gagal mirror folder level-1: {e}", file=sys.stderr)

    # Gate COPY_EDIT: fase 1 copy-edit SKIP salin .txt + OKE BASE + shortcut lokal
    # (pindah ke fase 2 / tombol DUPLIKAT PSD). Hanya siapkan template edit + manifest.
    if not COPY_EDIT:
        # Salin .txt dari semua subfolder
        try:
            for name in os.listdir(pilihan_path):
                p = os.path.join(pilihan_path, name)
                if os.path.isdir(p):
                    out_p = os.path.join(final_output_folder, name)
                    copy_txt_files_recursive(p, out_p)
        except Exception as e:
            print(f"[WARNING] Gagal salin .txt dari subfolder: {e}", file=sys.stderr)

    print(f"--- Memulai Proses Wisuda ---")
    print(f"Master 1 (10RP): {master_path_primary}")
    print(f"Master 2 (8R): {master_path_secondary}")
    print(f"Pilihan: {pilihan_path}")
    print(f"Output akan disimpan di: {final_output_folder}")

    # PENTING: Gunakan path eksplisit dari argumen
    md_10rp_path = master_path_primary
    md_8r_path = master_path_secondary
    
    # Validasi path dasar
    if not md_10rp_path or not os.path.exists(md_10rp_path):
         print(f"[ERROR] Master Path 10RP tidak valid: {md_10rp_path}", file=sys.stderr)
         # Fallback logic jika master2 kosong? Untuk saat ini strict saja.
    
    if not md_8r_path or not os.path.exists(md_8r_path):
         print(f"[ERROR] Master Path 8R tidak valid: {md_8r_path}", file=sys.stderr)

    # ------------------------------------------------------------------
    # Helper: kode .txt terdekat untuk sebuah folder.
    # Folder seperti NONREG / KOLASE yang punya .txt sendiri otomatis jadi
    # "grup" tersendiri dan memakai master sendiri, bukan menumpang induk.
    # ------------------------------------------------------------------
    def _codes_for_dir(dir_path):
        cur = os.path.abspath(dir_path)
        root = os.path.abspath(subfolder_path)
        while True:
            codes = find_candidate_codes(cur, prefer_tag=prefer_tag)
            if codes:
                return codes, cur
            if os.path.normcase(cur) == os.path.normcase(root):
                return [], None
            parent = os.path.dirname(cur)
            if os.path.normcase(parent) == os.path.normcase(cur):
                return [], None
            if not os.path.normcase(parent).startswith(os.path.normcase(root)):
                return [], None
            cur = parent

    def _pick_master(codes):
        for code in codes:
            found = find_master_file(master_folder_to_use, code)
            if found:
                return found, code
        return None, None

    def _out_dir_for(dir_path):
        rel = os.path.relpath(dir_path, subfolder_path)
        if rel in (".", ""):
            return os.path.join(final_output_folder, subfolder_name)
        return os.path.join(final_output_folder, subfolder_name, rel)

    for subfolder_name in os.listdir(pilihan_path):
        subfolder_path = os.path.join(pilihan_path, subfolder_name)
        if not os.path.isdir(subfolder_path):
            continue
        subfolder_lower = subfolder_name.lower()

        # --- MODIFIED: pekerjaan WISUDA dikenali dari KODE di .txt (WSD/KRA),
        #     bukan hanya dari nama folder. Jadi folder "1. FOTO 10RP GRADASI"
        #     yang txt-nya berisi WSD-003 tetap diproses. ---
        _codes_pref = mc.find_candidate_codes(subfolder_path) if mc else []
        if mc and not any(str(c).upper().startswith(('WSD', 'KRA')) for c in _codes_pref):
            # .txt bisa berada di subfolder (mis. NONREG\WISUDA\WSD-002.txt)
            _deep = mc.find_candidate_codes_deep(subfolder_path)
            if _deep:
                _codes_pref = _deep
                print(f"[INFO] '{subfolder_name}': kode {', '.join(_deep)} "
                      f"ditemukan di subfolder.")
        _txt_upper = mc.folder_text(subfolder_path).upper() if mc else ""
        is_wisuda_job = (
            'wisuda' in subfolder_lower
            or 'wsd' in subfolder_lower
            or any(str(c).upper().startswith(('WSD', 'KRA')) for c in _codes_pref)
            or 'WISUDA' in _txt_upper
        )
        if not is_wisuda_job:
            print(f"[INFO] Lewati '{subfolder_name}': bukan pekerjaan wisuda "
                  f"(kode: {_codes_pref or '∅'}).")
            continue

        master_folder_to_use = None
        prefer_tag = None
        size_tag = None
        if mc:
            size_tag = mc.detect_size_tag(subfolder_name)
            if not size_tag:
                for _fn, stem, content in mc.read_txt_files(subfolder_path):
                    size_tag = mc.detect_size_tag(f"{stem} {content}")
                    if size_tag:
                        break
        else:
            if '8r' in subfolder_lower or '8 r' in subfolder_lower:
                size_tag = '8R'
            elif '10rp' in subfolder_lower or '10 rp' in subfolder_lower:
                size_tag = '10RP'

        if size_tag == '8R':
            master_folder_to_use = md_8r_path
            prefer_tag = '8R'
        else:
            master_folder_to_use = md_10rp_path
            prefer_tag = size_tag or '10RP'

        if not master_folder_to_use or not os.path.exists(master_folder_to_use):
            alt_path = md_8r_path if master_folder_to_use == md_10rp_path else md_10rp_path
            alt_tag = '8R' if master_folder_to_use == md_10rp_path else '10RP'
            if alt_path and os.path.exists(alt_path):
                print(f"[WARNING] Master {prefer_tag} tidak ada/valid; pakai master {alt_tag}.")
                master_folder_to_use, prefer_tag = alt_path, alt_tag
            else:
                print(f"[ERROR] Folder Master untuk {prefer_tag} tidak ditemukan/valid!", file=sys.stderr)
                continue

        print(f"\n--- Memproses: {subfolder_name} (master {prefer_tag}) ---")

        ce_jobs = {}          # (master_path, grup_output_dir) -> [tujuan]

        for root, dirs, files in os.walk(subfolder_path):
            jpg_files = [f for f in files if f.lower().endswith(('.jpg', '.jpeg'))]
            if not jpg_files:
                continue

            rel_dir = os.path.relpath(root, subfolder_path)
            current_output_dir = _out_dir_for(root)
            os.makedirs(current_output_dir, exist_ok=True)

            codes, group_dir = _codes_for_dir(root)
            if not codes:
                print(f"  [SKIP] '{rel_dir}' - tidak ada .txt kode di folder ini/induknya.")
                continue

            master_file_path, chosen_code = _pick_master(codes)
            if not master_file_path:
                print(f"  [SKIP] '{rel_dir}' - master tidak cocok untuk kode {codes}.")
                continue

            group_out_dir = _out_dir_for(group_dir) if group_dir else current_output_dir
            print(f"  [GRUP] '{rel_dir}' -> kode {chosen_code} ({os.path.basename(master_file_path)})")

            group_ids, seen = [], set()
            for fn in jpg_files:
                name_no_ext = os.path.splitext(fn)[0]
                num = get_leading_number(name_no_ext)
                if num is not None:
                    gid = num
                else:
                    m = ONLY_PAREN.match(name_no_ext)
                    if m:
                        gid = m.group(1)
                    else:
                        gid = normalize_non_numeric(name_no_ext)

                if gid and gid not in seen:
                    seen.add(gid)
                    group_ids.append(gid)

            print(f"    - Folder '{rel_dir if rel_dir != '.' else '[Root]'}': {len(group_ids)} grup.")

            _dest_jobs = []
            _new_jobs = []
            for gid in group_ids:
                out_name = f"{gid}.psd"
                destination_path = os.path.join(current_output_dir, out_name)
                if os.path.exists(destination_path):
                    continue
                if COPY_EDIT:
                    _new_jobs.append(destination_path)
                else:
                    _dest_jobs.append((master_file_path, destination_path))

            if COPY_EDIT:
                if _new_jobs:
                    ce_jobs.setdefault((master_file_path, current_output_dir), []).extend(_new_jobs)
                    print(f"      -> {len(_new_jobs)} tujuan dicatat.")
            else:
                copied, _sk, _fl = _fast_batch_copy(_dest_jobs, workers=4, overwrite=True,
                                                     on_done=lambda d: print(f"      - [OK] {os.path.basename(d)}"),
                                                     on_error=lambda d, e: print(f"      [ERROR] Gagal salin '{os.path.basename(d)}': {e}", file=sys.stderr))
                if copied > 0:
                    print(f"      -> {copied} file disalin.")

        if COPY_EDIT and ce_jobs:
            # Template edit disimpan di <folder gambar>/#MASTER supaya SETIAP folder
            # punya template sendiri: redaksi/nama sekolah berbeda per subfolder
            # (mis. PAUD ARIFKI vs PAUD ARROHMAN vs RA. ARROHMAN).
            from _photoshop_utils import manifest_add
            for (m_path, group_out_dir), jobs in ce_jobs.items():
                master_dir = os.path.join(group_out_dir, MASTER_SUBDIR)
                try:
                    os.makedirs(master_dir, exist_ok=True)
                except Exception as e:
                    print(f"    [ERROR] Gagal buat folder {MASTER_SUBDIR}: {e}", file=sys.stderr)
                    continue
                edit_psd = os.path.join(master_dir, os.path.basename(m_path))
                if not os.path.isfile(edit_psd):
                    shutil.copy2(m_path, edit_psd)
                    print(f"    [EDIT] {os.path.relpath(edit_psd, final_output_folder)} dibuka untuk diedit.")
                else:
                    print(f"    [EDIT] {os.path.relpath(edit_psd, final_output_folder)} sudah ada, dipakai ulang.")
                label = os.path.splitext(os.path.basename(m_path))[0]
                manifest_add(MANIFEST_PATH, edit_psd, label, jobs)
                print(f"    [MANIFEST] {label}: {len(jobs)} tujuan duplikat tercatat.")

    print("\n--- Proses Selesai ---")


if __name__ == "__main__":
    # Flag copy-edit dipisah dari argumen posisional (supaya argv[4]/argv[5] aman)
    # --phase=1 = fase 1 saja | --phase=2 = fase 2 saja (duplikasi) |
    # tanpa --phase = fase 1 saja lalu cetak instruksi MANUAL |
    # --auto = fase 1 + fase 2 otomatis | --no-open = jangan auto-buka template.
    _opts = {"mode": "direct", "phase": None, "manifest": None,
             "auto": False, "no_open": False}
    for _a in sys.argv:
        if _a.startswith("--mode="): _opts["mode"] = _a.split("=", 1)[1].lower()
        elif _a.startswith("--phase="): _opts["phase"] = _a.split("=", 1)[1].strip()
        elif _a.startswith("--manifest="): _opts["manifest"] = _a.split("=", 1)[1]
        elif _a.lower() == "--auto": _opts["auto"] = True
        elif _a.lower() == "--no-open": _opts["no_open"] = True
    if any(a.startswith("--") for a in sys.argv):
        sys.argv = [a for a in sys.argv if not a.startswith("--")]
    _ce = _opts["mode"] == "copy-edit"

    if len(sys.argv) < 3:
        print("[ERROR] Argumen tidak lengkap. Diperlukan: master_path, pilihan_path, output_path, [master_path2], [oke_base_path]", file=sys.stderr)
        sys.exit(1)

    # args: script.py master1 pilihan output [master2] [oke]
    master_path = sys.argv[1].strip().strip('"')
    pilihan_path = sys.argv[2].strip().strip('"')
    output_base_path = sys.argv[3].strip().strip('"') if len(sys.argv) > 3 else ""
    master_path_2 = sys.argv[4].strip().strip('"') if len(sys.argv) > 4 else None
    oke_base_path = sys.argv[5].strip().strip('"') if len(sys.argv) > 5 else None

    if _ce:
        sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
        from _photoshop_utils import (manifest_path_for, load_manifest,
                                      open_edit_psds, run_duplicate_only)
        # Manifest STABIL per folder PILIHAN — path yang SAMA dengan buat_master.py,
        # supaya tombol DUPLIKAT PSD / BUKA EDIT PSD menemukannya lagi setelah
        # proses fase 1 selesai (dulu file temp ber-pid, jadi tidak bisa ditemukan).
        _pilihan_dir = os.path.dirname(pilihan_path) if os.path.isfile(pilihan_path) else pilihan_path
        COPY_EDIT = True
        MANIFEST_PATH = _opts["manifest"] or manifest_path_for(_pilihan_dir, output_base_path)

        # FASE 2 SAJA (--phase=2): gandakan dari manifest yang sudah ada, TANPA fase 1.
        if _opts["phase"] == "2":
            print(f"[MODE] copy-edit fase 2 SAJA (manifest: {MANIFEST_PATH})")
            if not load_manifest(MANIFEST_PATH):
                print(f"[ERROR] Manifest kosong/tidak ada: {MANIFEST_PATH}", file=sys.stderr)
                print("[ERROR] Jalankan dulu fase 1 (--mode=copy-edit) untuk PILIHAN ini.", file=sys.stderr)
                sys.exit(1)
            sys.exit(0 if run_duplicate_only(MANIFEST_PATH) else 1)

        print(f"[MODE] copy-edit fase 1 (manifest: {MANIFEST_PATH})")

    # BUG FIX: main() dulu dipanggil 2x di sini -> semua langkah (salin .txt, scan,
    # manifest) diulang 2x = proses copy-edit tampak lama. Sekali panggil cukup.
    pilihan_container = main(master_path, pilihan_path, output_base_path, master_path_secondary=master_path_2)

    # Shortcut OKE BASE: SELALU jalan (fase 1 copy-edit tetap buat).
    if oke_base_path and oke_base_path.upper() != "NONE":
        user_name = os.environ.get('BMACHINE_USER_NAME', 'USER')
        container = pilihan_container or pilihan_path
        create_oke_base_links(container, oke_base_path, user_name)
        # Shortcut output lokal: SELALU dibuat (termasuk fase 1).
        final_output_folder = os.path.join(output_base_path, get_relative_path_from_month(container))
        create_shortcuts_in_output_local(final_output_folder, container, oke_base_path, user_name, output_base_path)

    # Copy-Edit: DEFAULT fase 1 saja (user edit PS, lalu tekan tombol DUPLIKAT PSD).
    if _ce:
        if _opts["auto"]:
            from _photoshop_utils import run_copy_edit_phase2
            sys.exit(0 if run_copy_edit_phase2(MANIFEST_PATH) else 1)
        if _opts["phase"] != "1":
            _entries = load_manifest(MANIFEST_PATH)
            _jobs = sum(len(e.get("jobs") or []) for e in _entries)
            if _entries and not _opts["no_open"]:
                open_edit_psds(MANIFEST_PATH)
            print("=" * 60)
            print(f"[MANUAL] {len(_entries)} template edit siap, {_jobs} file tujuan menunggu.")
            print("[MANUAL] 1) Edit + SAVE PSD-nya di Photoshop (sesuka hati, tanpa timer).")
            print("[MANUAL] 2) Setelah selesai: klik tombol 'DUPLIKAT PSD'.")
            print(f"[MANUAL] Manifest: {MANIFEST_PATH}")
            print("=" * 60)
