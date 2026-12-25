import os
import re
import sys
import json
import shutil
from pathlib import Path
from typing import Optional, Tuple, Any, Dict, List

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

# ============================================
# Konfigurasi & Util
# ============================================

ALLOWED_EXTS = (".jpg", ".jpeg")
# Copy-Edit-Sync: mode fase (di-set dari flag CLI --mode=copy-edit).
# Saat aktif, duplikasi TIDAK langsung: 1 template disalin untuk diedit,
# daftar tujuan (jobs) dicatat ke manifest, dibuka di Photoshop di fase 2.
COPY_EDIT = False
MASTER_SUBDIR = "#MASTER"   # template edit per folder gambar (copy-edit fase 1)
MANIFEST_PATH = None

def natural_sort_key(s: str):
    """Urutan natural: 1, 2, 10 (bukan 1, 10, 2)."""
    return [int(text) if text.isdigit() else text.lower() for text in re.split(r'([0-9]+)', s)]

def get_project_root() -> str:
    """
    Cari root proyek: naik ke atas sampai ketemu file .sln.
    Jika tidak ketemu, fallback ke folder skrip.
    """
    current_dir = os.path.dirname(os.path.abspath(__file__))
    while True:
        try:
            if any(fname.endswith('.sln') for fname in os.listdir(current_dir)):
                return current_dir
        except Exception:
            pass
        parent_dir = os.path.dirname(current_dir)
        if parent_dir == current_dir:
            return os.path.dirname(os.path.abspath(__file__))
        current_dir = parent_dir

def load_config():
    """Membaca file konfigurasi utama (config.json) dari root proyek."""
    project_root = get_project_root()
    config_path = os.path.join(project_root, 'config.json')
    if not os.path.exists(config_path):
        print(f"[ERROR] File konfigurasi utama 'config.json' tidak ditemukan di '{project_root}'.", file=sys.stderr)
        return {}
    try:
        with open(config_path, 'r', encoding='utf-8') as f:
            return json.load(f)
    except Exception as e:
        print(f"[ERROR] Terjadi kesalahan saat memuat 'config.json': {e}", file=sys.stderr)
        return {}

# ============================================
# Loader config.json (struktur PathConfigs)
# ============================================

def load_paths_from_config():
    """
    Baca config.json (struktur PathConfigs: [ {Name, Paths[]} ]).
    Ambil:
      - master_pasfoto_path dari Name:
            prioritas: "MD PAS FOTO" | "MD PASFOTO" | "MD_PASFOTO" | "MD-PASFOTO"
            fallback : "PAS FOTO" | "PAS_FOTO" | "PAS-FOTO"
      - output_base_path dari Name:
            prioritas: "#PANCEN" | "PANCEN" | "OUTPUT_PANCEN"
    Hormati env:
      MASTER_PASFOTO_PATH, PANCEN_OUTPUT_BASE
    """
    # Env override
    env_master = os.environ.get("MASTER_PASFOTO_PATH")
    env_output = os.environ.get("PANCEN_OUTPUT_BASE")
    env_master = env_master if (env_master and os.path.isdir(env_master)) else None
    env_output = env_output if (env_output and os.path.isdir(env_output)) else None

    # Baca config.json
    cfg_path = os.path.join(get_project_root(), "config.json")
    cfg = None
    if os.path.isfile(cfg_path):
        try:
            with open(cfg_path, "r", encoding="utf-8") as f:
                cfg = json.load(f)
        except Exception:
            cfg = None

    if cfg is None and not (env_master or env_output):
        return None, None

    def _first_existing(paths):
        for p in paths or []:
            if isinstance(p, str) and os.path.isdir(p):
                return p
        return None

    found_master = None
    found_output = None

    if cfg is not None:
        path_configs = cfg.get("PathConfigs") or []
        # Normalisasi: Name lower -> list Paths
        name_to_paths: Dict[str, List[str]] = {}
        for entry in path_configs:
            name = (entry.get("Name") or "").strip().lower()
            paths = entry.get("Paths") or []
            name_to_paths.setdefault(name, []).extend(paths)

        # Kandidat master
        master_names_primary = {"md pas foto", "md pasfoto", "md_pasfoto", "md-pasfoto"}
        master_names_fallback = {"pas foto", "pas_foto", "pas-foto"}

        # Kandidat output
        output_names = {"#pancen", "pancen", "output_pancen"}

        # Master: prioritas primary → fallback
        for nm in master_names_primary:
            if nm in name_to_paths and not found_master:
                found_master = _first_existing(name_to_paths[nm])
        if not found_master:
            for nm in master_names_fallback:
                if nm in name_to_paths:
                    found_master = _first_existing(name_to_paths[nm])
                    if found_master:
                        break

        # Output
        for nm in output_names:
            if nm in name_to_paths and not found_output:
                found_output = _first_existing(name_to_paths[nm])

    # Env override terakhir
    if env_master:
        found_master = env_master
    if env_output:
        found_output = env_output

    return found_master, found_output

# ============================================
# PSD Template Finder
# ============================================

def _find_universal_master(master_pasfoto_path: str, files: Optional[List[str]] = None) -> Optional[str]:
    """
    Cari file PSD universal "#master pas foto.psd" di folder master.
    Dipakai sebagai fallback kalau user pakai 1 file PSD saja (tanpa PFM/PFB
    terstruktur). Nama file fleksibel: case-insensitive + boleh ada spasi
    ekstra.
    """
    if files is None:
        try:
            files = os.listdir(master_pasfoto_path)
        except Exception:
            return None

    # Nama target: "#master pas foto.psd" — fleksibel spasi/karakter khusus
    target_normalized = "#MASTER PAS FOTO.PSD".replace(" ", "")
    for f in files:
        if not f.lower().endswith(".psd"):
            continue
        fname_normalized = f.upper().replace(" ", "")
        # Cocok kalau: persis "#MASTER PAS FOTO" atau mulai dengan "#MASTER PAS FOTO"
        if fname_normalized == target_normalized or fname_normalized.startswith(target_normalized):
            return os.path.join(master_pasfoto_path, f)

    # Fallback terakhir: kalau ada "master pas foto" tanpa tanda #
    target_fallback = "MASTER PAS FOTO.PSD"
    for f in files:
        if not f.lower().endswith(".psd"):
            continue
        if f.upper().replace(" ", "") == target_fallback:
            return os.path.join(master_pasfoto_path, f)

    return None


def find_psd_for_code(master_pasfoto_path: str, layer_code: str, universal_fallback: bool = True):
    """
    Cari PSD sesuai kode (mis. PFM-06, PFB-07) di folder master_pasfoto_path.
    Normalisasi angka: 06 = 006 = 6 (integer comparison).
    File PSD: PFM-001.psd, PFM-002.psd, ...

    Kalau tidak ketemu DAN universal_fallback=True, cari file universal
    "#master pas foto.psd" di folder yang sama (fallback untuk user yang
    pakai 1 file PSD saja).
    """
    if not os.path.isdir(master_pasfoto_path):
        return None

    try:
        files = os.listdir(master_pasfoto_path)
    except Exception:
        return None

    # Ekstrak prefix dan angka dari kode: "PFM 06" / "PFM_06" → prefix="PFM", num_int=6
    code_clean = re.sub(r'[\s\-_]+', '', layer_code).upper()
    code_match = re.match(r'(PF[MB])_?(\d+)', code_clean, re.IGNORECASE)
    if not code_match:
        if universal_fallback:
            return _find_universal_master(master_pasfoto_path, files)
        return None
    
    target_prefix = code_match.group(1).upper()  # "PFM" atau "PFB"
    target_num = int(code_match.group(2))        # 6 (dari "06")

    candidates = []
    
    for f in files:
        if not f.lower().endswith(".psd"):
            continue
        
        fname_no_ext = os.path.splitext(f)[0]
        
        # Ekstrak prefix dan angka dari nama file: "PFM-006" / "PFM_006" → prefix="PFM", num=6
        fname_match = re.search(r'(PF[MB])[\s\-_]*(\d+)', fname_no_ext, re.IGNORECASE)
        if not fname_match:
            continue
        
        file_prefix = fname_match.group(1).upper()
        file_num = int(fname_match.group(2))
        
        # Match: prefix sama DAN angka sama (integer comparison)
        if file_prefix == target_prefix and file_num == target_num:
            candidates.append(f)

    if candidates:
        # Jika ada multiple match, ambil yang nama terpendek (paling bersih)
        candidates.sort(key=len)
        return os.path.join(master_pasfoto_path, candidates[0])

    if universal_fallback:
        return _find_universal_master(master_pasfoto_path, files)

    return None

# ============================================
# TXT Parser
# ============================================

def read_txt_get_code_and_flag(txt_path: str):
    """
    Baca file .txt (utf-8 fallback utf-16) → ambil:
      - layer_code (regex PFM-\\d+)
      - flag 'pakai nama sekolah' (boolean)
    """
    content = ""
    try:
        with open(txt_path, "r", encoding="utf-8", errors="ignore") as f:
            content = f.read()
    except UnicodeDecodeError:
        with open(txt_path, "r", encoding="utf-16", errors="ignore") as f:
            content = f.read()
    except Exception:
        content = ""

    # Underscore '_' juga diterima sebagai pemisah (mis. PFM_005 / PFB_005).
    match = re.search(r"PF[MB][\s\-_]*\d+", content, re.IGNORECASE) or re.search(
        r"PF[MB][\s\-_]*\d+", os.path.basename(txt_path), re.IGNORECASE
    )
    # Normalisasi: "PFM 06" / "PFM-06" / "PFM_06" → "PFM06"
    layer_code = re.sub(r'[\s\-_]+', '', match.group(0)).upper() if match else None

    combined_text_source = (content + " " + os.path.basename(txt_path)).lower()
    show_ribbon = "pakai nama sekolah" in combined_text_source

    return layer_code, show_ribbon

# ============================================
# Penamaan File Output
# ============================================

def make_safe_name(name: str) -> str:
    # ganti karakter terlarang di Windows
    name = re.sub(r'[<>:"/\\|?*\r\n\t]', "_", name)
    # rapikan spasi
    name = re.sub(r"\s+", " ", name).strip()
    return name or "unnamed"

def compute_dest_filename(base_name: str, idx: int) -> str:
    # Bersihkan spasi, kurung, dan karakter tak perlu di awal/akhir
    clean_name = base_name.strip("()[]{} _-")
    
    # Jika setelah dibersihkan sisa angka atau tanda hubung saja (misal "3" atau "1-23")
    if re.match(r'^[\d\-]+$', clean_name):
        return f"{clean_name}.psd"
        
    # Jika string kosong setelah dibersihkan, gunakan idx
    if not clean_name:
        return f"{idx}.psd"
        
    return f"{make_safe_name(base_name)}.psd"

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

# ============================================
# LOGIKA UTAMA
# ============================================

def main(master_pasfoto_path: str, pilihan_path: str, output_base_path: str):
    output_folder = None
    print("--- Memulai Proses Pas Foto (MODE TANPA PHOTOSHOP) ---")
    print(f"[RESOLVE] MASTER : {master_pasfoto_path}")
    print(f"[RESOLVE] PILIHAN: {pilihan_path}")
    print(f"[RESOLVE] OUTPUT : {output_base_path}")

    # Validasi input path
    if not os.path.isdir(master_pasfoto_path):
        print(f"[ERROR] Folder master '{master_pasfoto_path}' tidak ditemukan atau bukan direktori.", file=sys.stderr)
        return
    if not os.path.isdir(pilihan_path):
        print(f"[ERROR] Folder pilihan '{pilihan_path}' tidak ditemukan atau bukan direktori.", file=sys.stderr)
        return
    if not os.path.isdir(output_base_path):
        print(f"[ERROR] Folder output base '{output_base_path}' tidak ditemukan atau bukan direktori.", file=sys.stderr)
        return

    output_folder = None
    # Output global: <output_base>/<relative_structure_from_month>
    try:
        relative_structure = get_relative_path_from_month(pilihan_path)
        output_folder = os.path.join(output_base_path, relative_structure)
        os.makedirs(output_folder, exist_ok=True)

        # Mirror level-1 folders dari pilihan_path ke output_folder
        try:
            for name in os.listdir(pilihan_path):
                p = os.path.join(pilihan_path, name)
                if os.path.isdir(p):
                    os.makedirs(os.path.join(output_folder, name), exist_ok=True)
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
                        out_p = os.path.join(output_folder, name)
                        copy_txt_files_recursive(p, out_p)
            except Exception as e:
                print(f"[WARNING] Gagal salin .txt dari subfolder: {e}", file=sys.stderr)

        print(f"Output akan disimpan di: {output_folder}")
    except Exception as e:
        print(f"[ERROR] Gagal membuat folder output: {e}", file=sys.stderr)
        return None

    # --- LOGIKA BARU: Proses semua subfolder jika tidak ada yang spesifik ---
    try:
        all_subfolders = [d for d in os.listdir(pilihan_path) if os.path.isdir(os.path.join(pilihan_path, d))]
    except Exception as e:
        print(f"[ERROR] Terjadi kesalahan saat membaca folder pilihan '{pilihan_path}': {e}", file=sys.stderr)
        return

    # 1. Cari subfolder yang mengandung 'pas foto'
    pasfoto_folders = [d for d in all_subfolders if re.search(r"pas\s*(foto|photo)", d.lower())]

    # 2. Jika tidak ada, proses semua subfolder yang ada
    folders_to_process = pasfoto_folders
    if not pasfoto_folders:
        print("[INFO] Tidak ada folder spesifik 'pas foto' ditemukan. Memproses semua subfolder yang ada.")
        folders_to_process = all_subfolders

    if not folders_to_process:
        print("[INFO] Tidak ada subfolder yang ditemukan untuk diproses.")
        print("\n--- Proses Selesai ---")
        return

    processed_count = 0
    for item in sorted(folders_to_process, key=natural_sort_key):
        item_path = os.path.join(pilihan_path, item)

        print(f"\n--- Memproses: {item} ---")
        processed_count += 1

        # Folder output untuk item ini
        item_output_folder = os.path.join(output_folder, item)
        os.makedirs(item_output_folder, exist_ok=True)

        txt_files = [f for f in os.listdir(item_path) if f.lower().endswith(".txt")]
        if not txt_files:
            print(f"[WARNING] Tidak ada file .txt ditemukan di dalam '{item}'. Dilewati.")
            continue

        layer_code = None
        show_ribbon = False
        for txt_file in sorted(txt_files, key=natural_sort_key):
            code, ribbon = read_txt_get_code_and_flag(os.path.join(item_path, txt_file))
            if code:
                layer_code = code
                show_ribbon = ribbon
                print(f"  - Kode ditemukan: {layer_code} (dari file '{txt_file}')")
                break

        if not layer_code:
            print(f"[WARNING] Tidak ada kode format 'PFM-XXX' ditemukan pada .txt di '{item}'. Dilewati.")
            continue

        # Temukan PSD template
        psd_template_path = find_psd_for_code(master_pasfoto_path, layer_code, universal_fallback=True)
        if not psd_template_path:
            print(f"[ERROR] PSD untuk kode '{layer_code}' tidak ditemukan di '{master_pasfoto_path}' (termasuk universal '#master pas foto.psd'). Dilewati.", file=sys.stderr)
            continue

        print(f"  - Template PSD: {os.path.basename(psd_template_path)}")

        item_jobs = []
        _pending_direct_jobs = []
        _ce_jobs = {}   # target_folder -> [tujuan duplikat]
        # Kumpulkan JPG/JPEG sumber: telusuri SEMUA subfolder (mis. per KELAS),
        # lalu duplikasi PSD per folder sambil mempertahankan struktur folder
        # (pola sama seperti manasik.py: os.walk + rel_dir).
        any_images = False
        for root_dir, sub_dirs, files in os.walk(item_path):
            sub_dirs[:] = [d for d in sub_dirs if not d.startswith(".")]
            source_images = sorted(
                [
                    f for f in files
                    if f.lower().endswith(ALLOWED_EXTS)
                    and not f.startswith(".")
                    and not f.startswith("._")
                ],
                key=natural_sort_key,
            )
            if not source_images:
                continue

            any_images = True
            rel_dir = os.path.relpath(root_dir, item_path)
            target_folder = item_output_folder if rel_dir == "." else os.path.join(item_output_folder, rel_dir)
            try:
                os.makedirs(target_folder, exist_ok=True)
            except Exception as e:
                print(f"    - [ERROR] Gagal membuat folder '{target_folder}': {e}", file=sys.stderr)
                continue

            label = item if rel_dir == "." else rel_dir
            print(f"  - [{label}] {len(source_images)} gambar. Duplikasi & rename.")
            for idx, img_file in enumerate(source_images, start=1):
                base_name, _ = os.path.splitext(img_file)
                dest_filename = compute_dest_filename(base_name, idx)
                dest_path = os.path.join(target_folder, dest_filename)
                if os.path.exists(dest_path):
                    print(f"    - SKIP_EXISTING: '{dest_filename}' sudah ada.")
                    continue

                if COPY_EDIT:
                    item_jobs.append(dest_path)
                    _ce_jobs.setdefault(target_folder, []).append(dest_path)
                    print(f"    - [ANTRI] {idx}/{len(source_images)} {dest_filename}")
                else:
                    _pending_direct_jobs.append((psd_template_path, dest_path))

        if not any_images:
            print("  - [INFO] Tidak ada file JPG/JPEG sumber. Akan tetap menyalin satu PSD sebagai '1.psd'.")
            dest_path = os.path.join(item_output_folder, "1.psd")
            if COPY_EDIT:
                item_jobs.append(dest_path)
                _ce_jobs.setdefault(item_output_folder, []).append(dest_path)
                print("    - [ANTRI] 1.psd")
            else:
                _pending_direct_jobs.append((psd_template_path, dest_path))
                print("    - [ANTRI] 1.psd")

        if not COPY_EDIT and _pending_direct_jobs:
            # Salin PSD besar secara paralel (default 4 thread).
            _done, _skipped, _failed = _fast_batch_copy(
                _pending_direct_jobs, workers=4, overwrite=True,
                on_done=lambda d: print(f"    - [OK] {os.path.basename(d)}"),
                on_error=lambda d, e: print(f"    - [ERROR] Gagal salin {os.path.basename(d)}: {e}", file=sys.stderr),
            )
            print(f"      -> {_done} file disalin, {_skipped} skip, {_failed} gagal.")

        if COPY_EDIT and _ce_jobs:
            # Template edit per FOLDER GAMBAR: <folder>/#MASTER/<MASTER>.psd
            # supaya tiap subfolder (mis. PAUD ARIFKI vs RA. ARROHMAN) bisa punya
            # redaksi/nama sekolah sendiri.
            from _photoshop_utils import manifest_add
            for _target_folder, _jobs in _ce_jobs.items():
                master_dir = os.path.join(_target_folder, MASTER_SUBDIR)
                try:
                    os.makedirs(master_dir, exist_ok=True)
                except Exception as e:
                    print(f"  - [ERROR] Gagal buat folder {MASTER_SUBDIR}: {e}", file=sys.stderr)
                    continue
                edit_psd = os.path.join(master_dir, os.path.basename(psd_template_path))
                if not os.path.isfile(edit_psd):
                    shutil.copy2(psd_template_path, edit_psd)
                    print(f"  - [EDIT] {os.path.relpath(edit_psd, output_folder)} dibuka untuk diedit.")
                else:
                    print(f"  - [EDIT] {os.path.relpath(edit_psd, output_folder)} sudah ada, dipakai ulang (jangan ditimpa).")
                _label = os.path.splitext(os.path.basename(psd_template_path))[0]
                manifest_add(MANIFEST_PATH, edit_psd, _label, _jobs)
                print(f"  - [MANIFEST] {_label}: {len(_jobs)} tujuan duplikat tercatat.")

    if processed_count == 0:
        print("[INFO] Tidak ada folder yang cocok dengan kriteria yang ditemukan untuk diproses.")

    print("\n--- Proses Selesai ---")
    return output_folder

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
Set oWS = WScript.CreateObject(\"WScript.Shell\")
sLinkFile = \"{event_shortcut_path}\"
Set oLink = oWS.CreateShortcut(sLinkFile)
oLink.TargetPath = \"{final_output_folder}\"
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
Set oWS = WScript.CreateObject(\"WScript.Shell\")
sLinkFile = \"{link_item_path}\"
Set oLink = oWS.CreateShortcut(sLinkFile)
oLink.TargetPath = \"{source_item_path}\"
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
Set oWS = WScript.CreateObject(\"WScript.Shell\")
sLinkFile = \"{oke_shortcut_path}\"
Set oLink = oWS.CreateShortcut(sLinkFile)
oLink.TargetPath = \"{oke_user_folder}\"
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
Set oWS = WScript.CreateObject(\"WScript.Shell\")
sLinkFile = \"{link_item_path}\"
Set oLink = oWS.CreateShortcut(sLinkFile)
oLink.TargetPath = \"{source_item_path}\"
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
Set oWS = WScript.CreateObject(\"WScript.Shell\")
sLinkFile = \"{oke_shortcut_path}\"
Set oLink = oWS.CreateShortcut(sLinkFile)
oLink.TargetPath = \"{oke_user_folder}\"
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

# ============================================
# CLI
# ============================================

def resolve_paths_from_cli(argv: List[str]) -> Tuple[Optional[str], Optional[str], Optional[str], Optional[str]]:
    """
    Mode argumen:
      1) Empat argumen: pasfoto.py "<MASTER>" "<PILIHAN>" "<OUTPUT>" "<OKE_BASE>"
    """
    if len(argv) >= 5:
        master, pilihan, output, oke_base = argv[1], argv[2], argv[3], argv[4]
        return master, pilihan, output, oke_base

    return None, None, None, None

if __name__ == "__main__":
    # Hindari error unicode panah di Windows console lama
    if os.name == "nt":
        try:
            sys.stdout.reconfigure(encoding="utf-8")
            sys.stderr.reconfigure(encoding="utf-8")
        except Exception:
            pass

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

    master_pasfoto_path, pilihan_path, output_base_path, oke_base_path = resolve_paths_from_cli(sys.argv)

    if not all([master_pasfoto_path, pilihan_path, output_base_path, oke_base_path]):
        print("[ERROR] Argumen tidak lengkap. Diperlukan: master_path, pilihan_path, output_path, oke_base_path", file=sys.stderr)
        sys.exit(1)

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

    output_folder = main(master_pasfoto_path, pilihan_path, output_base_path)

    # Shortcut OKE BASE: SELALU jalan (fase 1 copy-edit tetap buat — OKE BASE
    # langsung lengkap setelah BUAT MASTER).
    config_data = load_config()
    if not config_data: config_data = {}
    user_name = os.environ.get('BMACHINE_USER_NAME', config_data.get('UserName', 'USER'))
    create_oke_base_links(pilihan_path, oke_base_path, user_name)
    # Shortcut output lokal: SELALU dibuat (termasuk fase 1).
    if output_folder is not None:
        create_shortcuts_in_output_local(output_folder, pilihan_path, oke_base_path, user_name, output_base_path)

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
