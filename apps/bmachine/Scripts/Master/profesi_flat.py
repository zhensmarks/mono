# profesi.py — PROFESI + SPORTY + OKE BASE (.lnk)
import os
import sys
import json
import shutil
import traceback
from collections import defaultdict
import re
import base64
import time

# FORCE UNBUFFERED OUTPUT
sys.stdout.reconfigure(encoding='utf-8', line_buffering=True)
print("PYTHON_SCRIPT_STARTED: profesi_flat.py", flush=True)

# Nama subfolder tempat template edit disimpan (per grup/redaksi).
# Contoh: "...\1. FOTO 10RP OB PROFESI GRADASI\KB\#MASTER\ASTRONOT.psd"
MASTER_SUBDIR = "#MASTER"

# Aturan kode .txt -> satu sumber di master_codes.py
try:
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import master_codes as mc
except Exception:
    mc = None

# Import helper untuk copy-edit-sync workflow
try:
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    from _photoshop_utils import (open_psd_files_in_photoshop, wait_for_file_unlock,
                                  duplicate_psd, watch_documents_closed)
    HAS_PHOTOSHOP_UTILS = True
except ImportError:
    HAS_PHOTOSHOP_UTILS = False
    print("[WARNING] Tidak bisa import _photoshop_utils. Mode copy-edit tidak tersedia.", file=sys.stderr)

# Util I/O cepat (batch paralel + cache + robocopy)
try:
    from _fastio import batch_copy as _fast_batch_copy, cached_listdir as _fast_cached_listdir, fast_copy as _fast_copy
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
    def _fast_cached_listdir(p):
        return os.listdir(p)
    def _fast_copy(s, d, overwrite=True):
        if os.path.isfile(d) and not overwrite:
            return True
        try:
            os.makedirs(os.path.dirname(os.path.abspath(d)), exist_ok=True)
            shutil.copy2(s, d)
            return True
        except Exception:
            return False

ALLOWED_EXTS = (".jpg", ".jpeg")
# Regex diperluas: KELAS..., GROUP..., KELOMPOK..., atau folder berawalan angka (misal "1. FOTO")
CLASS_OR_GROUP_REGEX = re.compile(r'^(?:(?:KELAS|KLS|GROUP|KELOMPOK)|(?:\d+[\s._-]))', re.IGNORECASE)
PF_CODE_REGEX = re.compile(r'^(pf[mb])[-_\s]*([0-9]{1,3}[a-zA-Z]?)$', re.IGNORECASE)

# Path manifest copy-edit sekolah ini (diset di main() saat mode
# copy-edit; None = mode direct tanpa manifest). Dibaca
# create_shortcuts_in_output_local() untuk disisipkan ke snap.bat
# (cleanup manifest setelah pengiriman sukses, abeng 29 Nov 13:37)
# — pola sama seperti manasik/pasfoto/wisuda.
MANIFEST_PATH = None

def is_class_or_group(name: str) -> bool:
    return bool(CLASS_OR_GROUP_REGEX.match((name or "").strip()))

def contains_kw(text: str, kw: str) -> bool:
    return kw.lower() in (text or "").lower()

def _pad_digits_keep_suffix(code: str) -> str:
    m = re.match(r'^(\d+)([a-zA-Z]?)$', code)
    if not m:
        return code
    digits, suf = m.groups()
    return digits.zfill(3) + suf.lower()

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

def generate_pf_variants(label: str):
    """Hasilkan beberapa varian kunci untuk label PFM/PFB.
    Mencakup format dengan spasi, tanpa pemisah, '-' dan '_', serta zero-padding 3 digit.
    """
    s = (label or "").strip()
    m = PF_CODE_REGEX.match(s)
    if not m:
        return [s.lower()]
    pfx = m.group(1).lower()
    code_raw = m.group(2)
    code = _pad_digits_keep_suffix(code_raw)
    return [
        f"{pfx}-{code}",
        f"{pfx}_{code}",
        f"{pfx}{code}",
        f"{pfx} {code}",
    ]

def try_resolve_mapping(label: str, mapping: dict):
    for k in generate_pf_variants(label):
        if k in mapping:
            return mapping[k]
    # fallback: langsung pakai label bila tidak ada
    return None

def try_find_master_key(label: str, master_dict: dict):
    for k in generate_pf_variants(label):
        if k in master_dict:
            return k
    return None

# ---------- Project config ----------
def get_project_root():
    current_dir = os.path.dirname(os.path.abspath(__file__))
    while True:
        if any(fname.endswith('.sln') for fname in os.listdir(current_dir)):
            return current_dir
        parent_dir = os.path.dirname(current_dir)
        if parent_dir == current_dir:
            return os.path.dirname(os.path.abspath(__file__))
        current_dir = parent_dir

def load_config():
    """Muat config.json dari beberapa lokasi yang mungkin di lingkungan rilis.

    Urutan pencarian:
    - Folder yang sama dengan skrip Python ini
    - Parent folder dari skrip (root aplikasi rilis biasanya di sini)
    - Current working directory
    - Root proyek yang terdeteksi via .sln (saat pengembangan)
    """
    try:
        script_dir = os.path.dirname(os.path.abspath(__file__))
        candidates = [
            os.path.join(script_dir, 'config.json'),
            os.path.join(os.path.dirname(script_dir), 'config.json'),
            os.path.join(os.getcwd(), 'config.json'),
        ]

        # Tambahkan root proyek bila ada .sln (mode dev)
        try:
            project_root = get_project_root()
            candidates.append(os.path.join(project_root, 'config.json'))
        except Exception:
            pass

        for path in candidates:
            if os.path.exists(path):
                with open(path, 'r', encoding='utf-8') as f:
                    return json.load(f)
    except Exception:
        pass
    return {}

# ---------- Parse filename ----------
def get_profession_from_filename(filename):
    """
    Return (label, base) from filename.
    e.g. 'pilot 2(1).jpg' -> ('pilot','2'); 'tni 12 single.jpeg' -> ('tni','12SINGLE'); '15.jpg' -> (None,'15')
    """
    base_noext = os.path.splitext(filename)[0].strip()

    m = re.match(r'^(.*?)(\d+)\s*\(\d+\)\s*(.*?)$', base_noext, flags=re.IGNORECASE)
    if m:
        left, base, right = m.groups()
        label = (left.strip() or right.strip()) or None
        return (label, base)

    m = re.match(r'^(.*?)(\d+)\s*single\s*(.*?)$', base_noext, flags=re.IGNORECASE)
    if m:
        left, base, right = m.groups()
        label = (left.strip() or right.strip()) or None
        return (label, f"{base}SINGLE")

    m = re.match(r'^(.*?)(\d+)\s*(.*?)$', base_noext, flags=re.IGNORECASE)
    if m:
        left, base, right = m.groups()
        label = (left.strip() or right.strip()) or None
        return (label, base)

    return (None, None)

# ---------- Collect sources ----------
def get_files_to_process(pilihan_path, files_to_reprocess=None):
    if files_to_reprocess:
        return [f for f in files_to_reprocess if os.path.exists(f)]
    all_files = []
    for root, _, filenames in os.walk(pilihan_path):
        for filename in filenames:
            if filename.lower().endswith(ALLOWED_EXTS):
                all_files.append(os.path.join(root, filename))
    return all_files

# ---------- Category detect ----------
def detect_category_from_parts(parts_dir):
    idx_sporty = [i for i, c in enumerate(parts_dir) if 'sporty' in c.lower()]
    idx_profesi = [i for i, c in enumerate(parts_dir) if 'profesi' in c.lower()]
    last_sporty = idx_sporty[-1] if idx_sporty else None
    last_profesi = idx_profesi[-1] if idx_profesi else None
    if last_sporty is not None and last_profesi is not None:
        return 'sporty' if last_sporty > last_profesi else 'profesi'
    if last_sporty is not None:
        return 'sporty'
    if last_profesi is not None:
        return 'profesi'
    return None

# ---------- OKE BASE helpers ----------
def create_shortcut(link_path, target_path):
    """Buat file shortcut .lnk (Windows)."""
    import subprocess
    import tempfile

    vbs_script = f"""
    Set oWS = WScript.CreateObject("WScript.Shell")
    sLinkFile = "{link_path}"
    Set oLink = oWS.CreateShortcut(sLinkFile)
    oLink.TargetPath = "{target_path}"
    oLink.Save
    """
    try:
        with tempfile.NamedTemporaryFile(mode='w', delete=False, suffix='.vbs') as f:
            f.write(vbs_script)
            temp_vbs_path = f.name
        subprocess.run(["cscript", "//Nologo", temp_vbs_path], check=True)
        os.remove(temp_vbs_path)
        return True
    except Exception:
        return False

def create_shortcuts_in_output_local(final_event_folder, pilihan_path, oke_base_path, user_name, output_path):
    """Membuat shortcut di output lokal ke folder input dan ke OKE BASE jika ada."""
    print("\n--- Membuat Shortcut di Output Lokal ---")
    try:
        pilihan_path_norm = os.path.normpath(pilihan_path)
        sumber_parent = os.path.dirname(pilihan_path_norm)

        # Shortcut ke folder event di root output base
        event_folder_name = os.path.basename(final_event_folder)
        event_shortcut_path = os.path.join(output_path, f"{event_folder_name}.lnk")
        if not os.path.exists(event_shortcut_path):
            print(f"  - Mencoba membuat shortcut ke event folder: {event_folder_name}...")
            ok = create_shortcut(event_shortcut_path, final_event_folder)
            print(f"    -> {'OK' if ok else 'GAGAL'}")
        else:
            print(f"  - Shortcut ke event folder '{event_folder_name}.lnk' sudah ada, dilewati.")

        # Shortcut ke folder di input
        for item in os.listdir(sumber_parent):
            src_item = os.path.join(sumber_parent, item)
            if os.path.isdir(src_item):
                link_item = os.path.join(final_event_folder, f"{item}.lnk")
                if not os.path.exists(link_item):
                    ok = create_shortcut(link_item, src_item)
                    print(f"  - Shortcut ke input {item}: {'OK' if ok else 'GAGAL'}")
                else:
                    print(f"  - Shortcut ke input {item}: sudah ada")

        # Shortcut ke OKE BASE jika ada
        if oke_base_path and os.path.exists(oke_base_path):
            parts = sumber_parent.split(os.sep)
            month_idx = -1
            for i, part in enumerate(parts):
                if re.match(r'^\d{2}\s+\w+\s+\d{4}$', part, re.IGNORECASE):
                    month_idx = i
                    break
            if month_idx != -1:
                relative_structure = os.path.join(*parts[month_idx:])
                oke_dest = os.path.join(oke_base_path, relative_structure)
                oke_folder_name = f"#OKE {user_name.upper()}"
                oke_user_folder = os.path.join(oke_dest, oke_folder_name)
                balik = os.path.join(final_event_folder, f"{oke_folder_name}.lnk")
                if not os.path.exists(balik):
                    ok = create_shortcut(balik, oke_user_folder)
                    print(f"  - Shortcut ke OKE BASE: {'OK' if ok else 'GAGAL'}")
                else:
                    print("  - Shortcut ke OKE BASE sudah ada.")

                # Cleanup manifest (abeng 29 Nov 13:37): path manifest
                # sekolah ini disisipkan ke snap.bat; snap.bat
                # menghapusnya SETELAH semua pengiriman sukses
                # (dengan guard di batch). Mode direct = tanpa
                # manifest -> snap.bat tidak hapus apa pun.
                _manifest = globals().get("MANIFEST_PATH") or ""
                bat_file_path = os.path.join(final_event_folder, "snap.bat")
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
    if not "!NAMA_FOLDER:BAH=!"=="!NAMA_FOLDER!" set "DEST_DIR={oke_dest}"
    if not "!NAMA_FOLDER:BHAN=!"=="!NAMA_FOLDER!" set "DEST_DIR={oke_dest}"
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
        print(f"[ERROR] Shortcut di output lokal: {e}", file=sys.stderr)


def create_oke_base_links(pilihan_path, oke_base_path, user_name):
    """Buat struktur OKE BASE + shortcut .lnk dari folder induk PILIHAN."""
    print("\n--- Membuat OKE BASE & Shortcut ---")
    if not oke_base_path or not os.path.exists(oke_base_path):
        print("[INFO] OKE BASE dilewati (path kosong / tidak ada).")
        return

    try:
        pilihan_path_norm = os.path.normpath(pilihan_path)
        sumber_parent = os.path.dirname(pilihan_path_norm)

        # Cari path mulai dari folder bulan (misal "02 AGUSTUS 2025")
        parts = sumber_parent.split(os.sep)
        month_idx = -1
        for i, part in enumerate(parts):
            if re.match(r'^\d{2}\s+\w+\s+\d{4}$', part, re.IGNORECASE):
                month_idx = i
                break
        if month_idx == -1:
            print("[WARNING] Folder bulan tidak ditemukan. OKE BASE dilewati.")
            return

        relative_structure = os.path.join(*parts[month_idx:])
        oke_dest = os.path.join(oke_base_path, relative_structure)
        os.makedirs(oke_dest, exist_ok=True)
        print(f"OKE BASE target: {oke_dest}")

        # Gunakan format: #OKE NAMA_USER (huruf besar)
        oke_folder_name = f"#OKE {user_name.upper()}"
        oke_user_folder = os.path.join(oke_dest, oke_folder_name)
        os.makedirs(oke_user_folder, exist_ok=True)

        # Shortcut setiap folder di parent
        for item in os.listdir(sumber_parent):
            src_item = os.path.join(sumber_parent, item)
            if os.path.isdir(src_item):
                link_item = os.path.join(oke_dest, f"{item}.lnk")
                if not os.path.exists(link_item):
                    ok = create_shortcut(link_item, src_item)
                    print(f"  - Shortcut {item}: {'OK' if ok else 'GAGAL'}")
                else:
                    print(f"  - Shortcut {item}: sudah ada")

        # Shortcut balik dari sumber ke #OKE
        balik = os.path.join(sumber_parent, f"{oke_folder_name}.lnk")
        if not os.path.exists(balik):
            ok = create_shortcut(balik, oke_user_folder)
            print(f"  - Shortcut balik: {'OK' if ok else 'GAGAL'}")
        else:
            print("  - Shortcut balik sudah ada.")

    except Exception as e:
        print(f"[ERROR] OKE BASE: {e}", file=sys.stderr)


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
                    print(f"    [COPY-TXT] {os.path.relpath(dest_path, output_folder)}")
                except Exception as e:
                    print(f"    [ERROR-TXT] Gagal salin '{file}': {e}", file=sys.stderr)





def is_8r_path(pilihan_path, rel_dir):
    parts = rel_dir.split(os.sep) if rel_dir not in ('.', '') else []
    # Cek dari folder terdalam ke atas (prioritas folder terdekat)
    for p in reversed(parts):
        p_clean = re.sub(r'[\s_\-]+', '', p.upper())
        if '10RP' in p_clean: return False
        if '8R' in p_clean: return True
    base_clean = re.sub(r'[\s_\-]+', '', os.path.basename(pilihan_path).upper())
    return '8R' in base_clean

# ---------- Core ----------
def process_images(master_path_profesi, master_path_sporty, pilihan_path, output_path, config_data,
                   files_to_reprocess=None, mappings_b64=None, oke_base_path=None, master_path_profesi_8r=None,
                   copy_edit=False, manifest_path=None):
    print("--- Memulai Jurus: PROFESI | SPORTY ---")
    if master_path_profesi_8r:
        print(f"[INFO] Master 8R: {master_path_profesi_8r} "
              f"({'ada' if os.path.exists(master_path_profesi_8r) else 'TIDAK ADA'})")

    if not all([master_path_profesi, pilihan_path, output_path]):
        print("[ERROR] Argumen tidak lengkap (butuh master_profesi, pilihan, output).", file=sys.stderr)
        return
    if not os.path.exists(master_path_profesi):
        print(f"[ERROR] Master PROFESI tidak ditemukan: {master_path_profesi}", file=sys.stderr); return
    if not os.path.exists(pilihan_path):
        print(f"[ERROR] PILIHAN tidak ditemukan: {pilihan_path}", file=sys.stderr); return
    if not os.path.exists(output_path):
        print(f"[ERROR] OUTPUT tidak ditemukan: {output_path}", file=sys.stderr); return
    master_sporty_exists = bool(master_path_sporty and os.path.exists(master_path_sporty))
    if not master_sporty_exists:
        print("[WARN] Master SPORTY tidak diberikan/ada. File 'sporty' akan di-skip bila perlu.", file=sys.stderr)

    # Mapping dari config (dua kunci) + override Base64
    profession_mappings = {}
    for key in ("ProfessionMappings", "professionMappings"):
        src_map = config_data.get(key) or {}
        if isinstance(src_map, dict):
            profession_mappings.update({k.lower(): v for k, v in src_map.items()})
    if mappings_b64:
        try:
            decoded = base64.b64decode(mappings_b64).decode('utf-8')
            src = json.loads(decoded)
            if isinstance(src, dict):
                profession_mappings.update({k.lower(): v for k, v in src.items()})
            print("[INFO] Mapping ditimpa dari argumen Base64.")
        except Exception as e:
            print(f"[WARNING] Gagal membaca mapping Base64: {e}", file=sys.stderr)

    # Event folder
    relative_structure = get_relative_path_from_month(pilihan_path)
    final_event_folder = os.path.join(output_path, relative_structure)
    os.makedirs(final_event_folder, exist_ok=True)

    # Trigger Copy TXT (Mirip Manasik)
    # Gate copy_edit: fase 1 copy-edit SKIP salin .txt (pindah ke tombol DUPLIKAT PSD).
    if not copy_edit:
        print("\n[INFO] Menyalin file .txt dari subfolder...")
        try:
            for name in os.listdir(pilihan_path):
                p = os.path.join(pilihan_path, name)
                if os.path.isdir(p):
                    out_p = os.path.join(final_event_folder, name)
                    copy_txt_files_recursive(p, out_p)
        except Exception as e:
            print(f"[WARNING] Gagal salin .txt loop utama: {e}", file=sys.stderr)





    # Pre-create kelas/grup/kelompok di dalam folder yang mengandung 'profesi' atau 'sporty'
    def precreate_tag(tag: str):
        try:
            for name in os.listdir(pilihan_path):
                src_lvl1 = os.path.join(pilihan_path, name)
                if not (os.path.isdir(src_lvl1) and contains_kw(name, tag)):
                    continue
                out_lvl1 = os.path.join(final_event_folder, name)
                os.makedirs(out_lvl1, exist_ok=True)
                for child in os.scandir(src_lvl1):
                    if child.is_dir() and is_class_or_group(child.name):
                        os.makedirs(os.path.join(out_lvl1, child.name), exist_ok=True)
        except Exception as e:
            print(f"[WARNING] Precreate {tag} gagal: {e}", file=sys.stderr)
    precreate_tag('profesi')
    precreate_tag('sporty')

    # Index master
    master_files_profesi = {}
    for f in os.listdir(master_path_profesi):
        stem, ext = os.path.splitext(f)
        if ext:
            master_files_profesi[stem.lower()] = f

    master_files_profesi_8r = {}
    if master_path_profesi_8r and os.path.exists(master_path_profesi_8r):
        for f in os.listdir(master_path_profesi_8r):
            stem, ext = os.path.splitext(f)
            if ext:
                master_files_profesi_8r[stem.lower()] = f

    master_files_sporty = {}
    if master_sporty_exists:
        for f in os.listdir(master_path_sporty):
            stem, ext = os.path.splitext(f)
            if ext:
                master_files_sporty[stem.lower()] = f

    files = get_files_to_process(pilihan_path, files_to_reprocess)
    if not files:
        print("[INFO] Tidak ada file JPG/JPEG ditemukan.")
        print(f"SUMMARY_JSON:{json.dumps({})}")
        # Tetap jalankan OKE BASE jika diminta
        if oke_base_path:
            user_name = os.environ.get('BMACHINE_USER_NAME', config_data.get('UserName', 'USER'))
            create_oke_base_links(pilihan_path, oke_base_path, user_name)
        return

    processed_bases = set()
    summary_counts = defaultdict(int)
    unmatched, errors = [], []
    ce_jobs = {}  # copy_edit: {master_path: [tujuan, ...]}
    _pending_direct_jobs = []  # direct mode: kumpulkan dulu, salin paralel di akhir

    # ------------------------------------------------------------------
    # GERBANG JENIS PEKERJAAN
    # profesi_flat.py hanya menangani folder PROFESI / SPORTY. Folder milik
    # script lain (manasik, wisuda, pas foto, free sekolah, souvenir/kalender,
    # hanging, ...) dilewati diam-diam - dulu tiap JPG-nya dicetak [SKIP]
    # sehingga log penuh sampah.
    # ------------------------------------------------------------------
    _PROFESI_NAMES = ("PROFESI", "SPORTY")
    _OTHER_NAMES = ("MANASIK", "WISUDA", "FREE SEKOLAH", "PAS FOTO", "PAS PHOTO",
                    "PASFOTO", "SOUVENIR", "KALENDER", "HANGING", "MEDALI",
                    "ANGKATAN", "BERSAMA", "ID CARD", "PLAKAT")

    def _event_name(rel_dir_):
        if rel_dir_ in (".", ""):
            return os.path.basename(os.path.normpath(pilihan_path)).upper()
        return rel_dir_.split(os.sep)[0].upper()

    def _other_job_reason(root_, rel_dir_):
        up = _event_name(rel_dir_)
        if any(k in up for k in _PROFESI_NAMES):
            return None
        if any(k in up for k in _OTHER_NAMES):
            return "folder jenis lain"
        if mc is not None:
            try:
                for c in mc.find_candidate_codes(root_):
                    pref = mc.code_prefix(c)
                    if pref and pref not in ("PROFESI", "SPORTY"):
                        return f"kode {c}"
            except Exception:
                pass
        return None

    # --- NEW LOGIC: Deep Walk with Smart Folder Detection ---
    total_folders_scanned = 0
    total_files_scanned = 0
    skipped_other_folders = 0
    print("[INFO] Memindai folder PILIHAN...")
    for root, dirs, files in os.walk(pilihan_path):
        total_folders_scanned += 1
        jpg_files = [f for f in files if f.lower().endswith(ALLOWED_EXTS)]
        if not jpg_files:
            continue
        total_files_scanned += len(jpg_files)

        # 1. Tentukan konteks folder
        rel_dir = os.path.relpath(root, pilihan_path)
        parts_dir = [] if rel_dir in (".", "") else rel_dir.split(os.sep)

        # Lewati folder yang bukan pekerjaan profesi (tanpa mencetak [SKIP])
        _reason = _other_job_reason(root, rel_dir)
        if _reason:
            skipped_other_folders += 1
            continue
        
        current_folder_name = os.path.basename(root)

        # 2. Tentukan Struktur Output (SMART FLATTEN)
        #    Strategi Baru:
        #    Iterasi setiap bagian path. Jika bagian tersebut cocok dengan MASTER KEY (Profesi/Sporty),
        #    maka anggap itu adalah folder kategori.
        #    - Path SEBELUM folder kategori => Dipertahankan (misal "KELAS B2")
        #    - Folder kategori itu sendiri => Di-flatten (kontennya naik ke parent 'KELAS B2')
        
        target_parts = []
        folder_master_key = None # (key, category)

        for part in parts_dir:
            # Cek apakah part ini adalah Master Key?
            found_key = None
            
            # Cek Profesi
            is_8r_context = is_8r_path(pilihan_path, rel_dir)
            if is_8r_context and master_path_profesi_8r:
                k_prof = try_find_master_key(part, master_files_profesi_8r)
                if k_prof:
                    found_key = (k_prof, 'profesi')
            else:
                k_prof = try_find_master_key(part, master_files_profesi)
                if k_prof:
                    found_key = (k_prof, 'profesi')
            
            # Cek Sporty (jika belum ketemu di Profesi)
            if not found_key and master_sporty_exists:
                k_sport = try_find_master_key(part, master_files_sporty)
                if k_sport:
                    found_key = (k_sport, 'sporty')
            
            if found_key:
                # KETEMU! Ini adalah folder profesi (misal "ASTRONOT").
                # Kita stop penambahan path target di sini.
                # Artinya ASTRONOT dan anak-anaknya akan masuk ke folder akumulasi sebelumnya.
                folder_master_key = found_key
                break 
            else:
                # Bukan folder master, anggap ini bagian struktur (misal "KELAS B2")
                target_parts.append(part)
        
        # Susun Output Directory
        if target_parts:
            target_rel_dir = os.path.join(*target_parts)
            current_output_dir = os.path.join(final_event_folder, target_rel_dir)
        else:
            # Jika target_parts kosong, berarti langsung ketemu Master di root, atau memang root
            target_rel_dir = "."
            current_output_dir = final_event_folder
            
        os.makedirs(current_output_dir, exist_ok=True)
        print(f"\n[FOLDER] {rel_dir} -> [OUTPUT] {target_rel_dir if target_rel_dir != '.' else '[ROOT]'} (MasterFolder: {folder_master_key[0] if folder_master_key else 'None'})")

        # 4. Proses File
        _no_master = 0
        _no_master_example = None
        _no_master_8r = 0
        for filename in jpg_files:
            full_path = os.path.join(root, filename)
            try:
                # Ambil base name (nomor) & label dari filename (untuk fallback)
                label_from_name, base_name = get_profession_from_filename(filename)
                
                # Logic Penentuan Master:
                # Prioritas 1: Label dari Folder
                # Prioritas 2: Label dari Filename
                # Prioritas 3: Label dari Path Parent (legacy, e.g. parent folder name)
                
                final_master_key = None
                category_mode = 'profesi' # default
                
                # A. Cek Master dari Folder
                if folder_master_key:
                    final_master_key = folder_master_key[0]
                    category_mode = folder_master_key[1]
                
                # B. Cek Master dari Filename (Override/Fallback)
                #    Jika folder master TIDAK ketemu, KITA WAJIB cari di filename.
                #    TAPI, jika folder master KETEMU, apakah filename boleh override?
                #    Idealnya: Folder menang. Kecuali user taruh "dokter.jpg" di folder "PILOT"? 
                #    Assumption: Folder = Strongest Signal for bulk organization.
                
                if not final_master_key and label_from_name:
                    # Coba cari master dari nama file
                    is_8r_context = is_8r_path(pilihan_path, rel_dir)
                    if is_8r_context and master_path_profesi_8r:
                        mk = try_find_master_key(label_from_name, master_files_profesi_8r)
                        if mk:
                            final_master_key = mk
                            category_mode = 'profesi'
                    else:
                        mk = try_find_master_key(label_from_name, master_files_profesi)
                        if mk: 
                            final_master_key = mk
                            category_mode = 'profesi'
                            
                    if not final_master_key and master_sporty_exists:
                        mk_sport = try_find_master_key(label_from_name, master_files_sporty)
                        if mk_sport:
                            final_master_key = mk_sport
                            category_mode = 'sporty'

                # C. Fallback Terakhir: Cek mapping / parent path (Existing Logic parts)
                if not final_master_key:
                     # Coba logika lama parsing path
                     # ... (Sederhanakan: kita anggap kalau sudah gagal A dan B, ya gagal)
                     pass

                if not final_master_key:
                     # Jangan cetak per file (bikin log berisik) - dihitung,
                     # lalu diringkas 1 baris per folder setelah loop.
                     _no_master += 1
                     if _no_master_example is None:
                         _no_master_example = label_from_name or current_folder_name
                     unmatched.append(f"'{filename}' di '{rel_dir}'")
                     continue

                # Dapatkan file master
                is_8r = is_8r_path(pilihan_path, rel_dir)
                if category_mode == 'profesi':
                    if is_8r and master_path_profesi_8r:
                        if final_master_key in master_files_profesi_8r:
                            master_dict = master_files_profesi_8r
                            master_root = master_path_profesi_8r
                        else:
                            # Jika tidak ada, jangan fallback ke 10RP. Abaikan saja (continue)
                            _no_master_8r += 1
                            continue
                    else:
                        if final_master_key in master_files_profesi:
                            master_dict = master_files_profesi
                            master_root = master_path_profesi
                        else:
                            _no_master_8r += 1
                            continue
                else:
                    master_dict = master_files_sporty
                    master_root = master_path_sporty
                
                file_master_name = master_dict[final_master_key]
                file_master_path = os.path.join(master_root, file_master_name)
                master_ext = os.path.splitext(file_master_name)[1]

                # Tentukan Nama Output
                # Gunakan base_name original (1.jpg -> 1.psd, pilot 1.jpg -> 1.psd)
                # Jika base_name kosong (misal "pilot.jpg"), pakai nama file asli tanpa ext
                tgt_name = base_name if base_name else os.path.splitext(filename)[0]
                
                tujuan_path = os.path.join(current_output_dir, f"{tgt_name}{master_ext}")
                
                if os.path.exists(tujuan_path):
                     print(f"  [SKIP] '{tgt_name}' sudah ada.")
                     continue
                
                if copy_edit:
                    # Key = (master, folder tujuan) supaya tiap grup/redaksi
                    # (mis. KB vs RA) punya template edit SENDIRI di #MASTER-nya.
                    ce_jobs.setdefault((file_master_path, current_output_dir), []).append(tujuan_path)
                    summary_counts[os.path.splitext(file_master_name)[0]] += 1
                    print(f"  [ANTRI] '{filename}' -> '{tgt_name}{master_ext}' ({category_mode.upper()}: {file_master_name})")
                else:
                    # Kumpulkan untuk batch paralel
                    _master_name = os.path.splitext(file_master_name)[0]
                    _pending_direct_jobs.append((file_master_path, tujuan_path, _master_name, filename, category_mode, _master_name))

            except Exception as e:
                errors.append(f"{full_path}: {e}")
                print(f"  [ERROR] {filename}: {e}", file=sys.stderr)

        # Ringkas 1 baris per folder (bukan per file)
        if _no_master or _no_master_8r:
            _parts = []
            if _no_master:
                _parts.append(f"{_no_master} file tanpa master profesi (contoh label: {_no_master_example})")
            if _no_master_8r:
                _parts.append(f"{_no_master_8r} file: master 8R/10RP tidak tersedia")
            print(f"  [SKIP] {rel_dir}: " + "; ".join(_parts))

    if not copy_edit and _pending_direct_jobs:
        # Direct mode: salin semua PSD yang sudah dihitung, secara paralel.
        # Logika [OK] di-setelah scan supaya output terlihat setelah selesai.
        _direct_items = list(_pending_direct_jobs)
        _direct_tuples = [(j[0], j[1]) for j in _direct_items]
        print(f"\n--- MENYALIN {len(_direct_items)} FILE (paralel) ---")
        _done, _skipped, _failed = _fast_batch_copy(
            _direct_tuples, workers=4, overwrite=True,
            on_done=lambda d: print(f"  [OK] {os.path.basename(d)}"),
            on_error=lambda d, e: print(f"  [ERROR] Gagal salin {os.path.basename(d)}: {e}", file=sys.stderr),
        )
        for (_m_path, _tujuan, _master_name, _filename, _cat_mode, _mname) in _direct_items:
            summary_counts[_master_name] += 1
        print(f"--- SELESAI SALIN: {_done} ok, {_skipped} skip, {_failed} gagal ---")

    if copy_edit and ce_jobs:
        # Fase 1 copy-edit: salin 1 template per (master, folder tujuan) untuk
        # DIEDIT user, seluruh tujuan duplikat tercatat di manifest (fase 2).
        # Template disimpan di <folder tujuan>\#MASTER\<PROFESI>.psd supaya grup
        # berbeda (mis. KB vs RA) punya redaksi/template masing-masing.
        # Saat DUPLIKAT PSD, hasil gandaan tetap keluar DI LUAR folder #MASTER.
        from _photoshop_utils import manifest_add
        for (_m_path, _out_dir), _jobs in ce_jobs.items():
            is_from_8r = False
            if master_path_profesi_8r and os.path.exists(master_path_profesi_8r):
                try:
                    norm_m = os.path.normcase(os.path.abspath(_m_path))
                    norm_8r = os.path.normcase(os.path.abspath(master_path_profesi_8r))
                    if norm_m.startswith(norm_8r):
                        is_from_8r = True
                except Exception:
                    pass

            stem, ext = os.path.splitext(os.path.basename(_m_path))
            if is_from_8r and not stem.upper().endswith("8R"):
                edit_filename = f"{stem} 8R{ext}"
                label_name = f"{stem} 8R"
            else:
                edit_filename = f"{stem}{ext}"
                label_name = stem

            _master_dir = os.path.join(_out_dir, MASTER_SUBDIR)
            try:
                os.makedirs(_master_dir, exist_ok=True)
            except Exception as e:
                print(f"  [ERROR] Gagal buat folder {MASTER_SUBDIR}: {e}", file=sys.stderr)
                continue

            _edit_psd = os.path.join(_master_dir, edit_filename)
            if not os.path.isfile(_edit_psd):
                shutil.copy2(_m_path, _edit_psd)
                print(f"[EDIT] {MASTER_SUBDIR}\\{edit_filename} dibuka untuk diedit.")
            else:
                print(f"[EDIT] {MASTER_SUBDIR}\\{edit_filename} sudah ada, dipakai ulang.")
            manifest_add(manifest_path, _edit_psd, label_name, _jobs)
            print(f"[MANIFEST] {label_name}: {len(_jobs)} tujuan duplikat tercatat.")

    print("\n--- RINGKASAN ---")
    if not summary_counts:
        print("Tidak ada file yang berhasil diproses.")
    for label, count in summary_counts.items():
        print(f"  - {label}: {count} file")
    if unmatched:
        # Dibatasi supaya log tidak kebanjiran; detail lengkap tetap dihitung.
        print(f"\n--- MASTER TIDAK DITEMUKAN ({len(set(unmatched))} file) ---")
        for item in sorted(set(unmatched))[:10]:
            print(f"  - {item}")
        if len(set(unmatched)) > 10:
            print(f"  ... dan {len(set(unmatched)) - 10} file lain (dipotong)")
    if errors:
        print("\n--- ERROR ---")
        for err in errors:
            print(err)
    print(f"SUMMARY_JSON:{json.dumps(summary_counts)}")

    # Shortcut OKE BASE: SELALU jalan (fase 1 copy-edit tetap buat).
    if oke_base_path:
        user_name = os.environ.get('BMACHINE_USER_NAME', config_data.get('UserName', 'USER'))
        create_oke_base_links(pilihan_path, oke_base_path, user_name)
        # Shortcut output lokal: SELALU dibuat (termasuk fase 1) agar user
        # bisa langsung lihat/cari folder output di Windows Explorer.
        create_shortcuts_in_output_local(final_event_folder, pilihan_path, oke_base_path, user_name, output_path)

# ---------- Main ----------
def main():
    try:
        # Argumen:
        # 1: master_profesi (wajib)
        # 2: master_sporty  (boleh kosong "")
        # 3: pilihan        (wajib)
        # 4: output         (wajib)
        # 5: oke_base_path  (opsional)
        # 6: mappings_base64 (opsional)
        # 7: files_to_reprocess (opsional, pisah koma)
        # 8: master_profesi_8r (opsional)
        # 9: mode (opsional, default "direct"; atau "copy-edit")
        
        if len(sys.argv) < 5:
            print("[USAGE] python profesi.py <master_profesi> <master_sporty_or_empty> <pilihan> <output> [oke_base] [mappings_base64] [files_to_reprocess] [master_profesi_8r] [--mode=direct|copy-edit]", file=sys.stderr)
            sys.exit(1)

        master_profesi = sys.argv[1]
        master_sporty  = sys.argv[2]
        pilihan        = sys.argv[3]
        output         = sys.argv[4]
        oke_base_path  = sys.argv[5] if len(sys.argv) > 5 and sys.argv[5] else None
        mappings_b64   = sys.argv[6] if len(sys.argv) > 6 and sys.argv[6] else None
        files_reproc   = sys.argv[7].split(',') if len(sys.argv) > 7 and sys.argv[7] else []
        master_profesi_8r = sys.argv[8] if len(sys.argv) > 8 and sys.argv[8] else None
        
        # Flag copy-edit: --mode=copy-edit [--phase=1|2] [--manifest=<path>]
        # [--auto] [--no-open] — dipisah dari argumen posisional supaya argv[5..8] aman.
        # --phase=1 = fase 1 saja | --phase=2 = fase 2 saja (duplikasi) |
        # tanpa --phase = fase 1 saja lalu cetak instruksi MANUAL | --auto = fase 1+2.
        mode, phase, manifest_path = "direct", None, None
        auto_phase2, no_open, _explicit_manifest = False, False, None
        for arg in sys.argv:
            if arg.startswith("--mode="): mode = arg.split("=", 1)[1].lower()
            elif arg.startswith("--phase="): phase = arg.split("=", 1)[1].strip()
            elif arg.startswith("--manifest="):
                manifest_path = arg.split("=", 1)[1]
                _explicit_manifest = manifest_path
            elif arg.lower() == "--auto": auto_phase2 = True
            elif arg.lower() == "--no-open": no_open = True
        if any(a.startswith("--") for a in sys.argv):
            sys.argv = [a for a in sys.argv if not a.startswith("--")]

        if mode not in ("direct", "copy-edit"):
            print(f"[WARNING] Mode tidak dikenal: {mode}. Menggunakan 'direct'.", file=sys.stderr)
            mode = "direct"
        if mode == "copy-edit" and not manifest_path:
            # Manifest STABIL per folder PILIHAN (path sama dengan buat_master.py),
            # supaya tombol DUPLIKAT PSD / BUKA EDIT PSD menemukannya lagi.
            try:
                from _photoshop_utils import manifest_path_for
                _pdir = os.path.dirname(pilihan) if os.path.isfile(pilihan) else pilihan
                manifest_path = manifest_path_for(_pdir, output)
            except Exception:
                import tempfile as _tf
                manifest_path = os.path.join(_tf.gettempdir(), f"bm_copy_edit_{os.getpid()}.json")
        # Simpan ke global supaya create_shortcuts_in_output_local()
        # bisa menyisipkannya ke snap.bat (pola manasik/pasfoto/
        # wisuda); mode direct -> None -> snap.bat tidak hapus apa pun.
        global MANIFEST_PATH
        MANIFEST_PATH = manifest_path
        if mode == "copy-edit" and phase != "2":
            # Path manifest dicetak supaya sama jelasnya dengan manasik/wisuda/pasfoto.
            print(f"[MODE] copy-edit fase 1 (manifest: {manifest_path})", flush=True)
        print(f"[INFO] Mode: {mode}" + (f" (fase {phase})" if phase else ""), flush=True)

        cfg = load_config()
        if mode == "copy-edit":
            if phase == "2":
                # FASE 2 SAJA: gandakan dari manifest yang sudah ada, TANPA fase 1.
                from _photoshop_utils import load_manifest, run_duplicate_only
                print(f"[MODE] copy-edit fase 2 SAJA (manifest: {manifest_path})", flush=True)
                if not load_manifest(manifest_path):
                    print(f"[ERROR] Manifest kosong/tidak ada: {manifest_path}", file=sys.stderr)
                    print("[ERROR] Jalankan dulu fase 1 (--mode=copy-edit) untuk PILIHAN ini.", file=sys.stderr)
                    sys.exit(1)
                sys.exit(0 if run_duplicate_only(manifest_path) else 1)

            process_images(master_profesi, master_sporty, pilihan, output, cfg,
                           files_to_reprocess=files_reproc, mappings_b64=mappings_b64,
                           oke_base_path=oke_base_path, master_path_profesi_8r=master_profesi_8r,
                           copy_edit=True, manifest_path=manifest_path)

            # DEFAULT fase 1 saja (user edit PS, lalu tekan DUPLIKAT PSD).
            if auto_phase2:
                from _photoshop_utils import run_copy_edit_phase2
                ok = run_copy_edit_phase2(manifest_path)
                sys.exit(0 if ok else 1)
            if phase != "1":
                from _photoshop_utils import load_manifest, open_edit_psds
                _entries = load_manifest(manifest_path)
                _jobs = sum(len(e.get("jobs") or []) for e in _entries)
                if _entries and not no_open:
                    open_edit_psds(manifest_path)
                print("=" * 60)
                print(f"[MANUAL] {len(_entries)} template edit siap, {_jobs} file tujuan menunggu.")
                print("[MANUAL] 1) Edit + SAVE PSD-nya di Photoshop (sesuka hati, tanpa timer).")
                print("[MANUAL] 2) Setelah selesai: klik tombol 'DUPLIKAT PSD'.")
                print(f"[MANUAL] Manifest: {manifest_path}")
                print("=" * 60)
        else:
            process_images(master_profesi, master_sporty, pilihan, output, cfg,
                           files_to_reprocess=files_reproc, mappings_b64=mappings_b64, oke_base_path=oke_base_path, master_path_profesi_8r=master_profesi_8r)
    except Exception as e:
        print(f"[FATAL] Terjadi error yang menyebabkan force-close: {e}", file=sys.stderr)
        traceback.print_exc()
        print(f"FORCECLOSE:{str(e)}", file=sys.stderr)
        sys.exit(2)

if __name__ == "__main__":
    main()
