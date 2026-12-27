#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""DuxRender -- render DUX-style JPG + layered PSD cards straight from a master PSD.

Adapted (pragmatic subset) from DUX's preview + beta writer pipeline:

    psd-tools composite  ->  optional photo replacement in the FOTO region  ->
    optional text redraw in the editable text layers  ->  layered PSD +
    JPG q95 per artboard

The master PSD is never modified in place. The output PSD keeps every original
layer; redrawn text is added as hidden-original + visible raster pixel layer
("DUX - <layer>") and the photo as "DUX - render" so the PSD composite matches
the JPG. Editable type data is not rewritten (unlike DUX's beta text patcher).

CLI
---
    py -3 dux_render.py --request req.json --result res.json
    py -3 dux_render.py --self-test [--self-test-dir DIR] [--self-test-master PSD] [--self-test-photo IMG]

Request (req.json)
------------------
    {
      "master":      "D:/.../MASTER.psd",        # required
      "photo":       "D:/.../FOTO.jpg",          # optional, JPG/PNG/...
      "columns":     {"NAMA": "Adinda", "Kelas": "X AKL 1", "TTL": "2007-05-14"},
      "column_order": ["NAMA", "Kelas", "TTL"],  # optional, orders DATA1.. mapping
      "output_dir":  "D:/.../hasil",             # required (created when missing)
      "base_name":   "45. ADINDA NURLENI",       # optional, default "<master stem>-render"
      "options": {
        "overwrite": false,                      # default false: existing target -> error
        "save_psd": true,                        # default true: also write <base>.psd
        "photo_adjust": {"fit": "cover|whole", "zoom": 1.0, "pan_x": 0.0, "pan_y": 0.0, "rotation": 0.0},
        "text_adjust":  {"NAMA": {"size": 100, "dx": 0, "dy": 0}},   # size in percent (20..300)
        "font_overrides": {"Adumu": "D:/fonts/Other.ttf"},
        "quality": 95
      }
    }

Result (res.json)
-----------------
    {"ok": true, "status": "OK" | "Perlu QC", "files": ["D:/.../base-front.jpg", ...],
     "psd": {"path": "D:/.../base.psd", "bytes": ..., "verified": true, ...},
     "reason": "", "master": {"width": 1299, "height": 1772, "text_layers": [...], "artboards": 0},
     "sides": {"front": "...", "back": "..."}, "outputs": [{...}], "warnings": [...],
     "notes": [...], "photo": {"source": ..., "applied": true, "region": [x0,y0,x1,y1]},
     "duration_ms": 1234}

Exit codes: 0 = OK, 3 = Perlu QC (outputs exist, read warnings/reason), 2 = error.
"""

from __future__ import annotations

import argparse
import copy
import json
import os
import re
import struct
import sys
import tempfile
import time
import uuid
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any, Iterable, Mapping, Sequence

_IMPORT_ERROR: Exception | None = None
try:
    from PIL import Image, ImageChops, ImageDraw, ImageFont, ImageOps, ImageStat
    from psd_tools import PSDImage
    from psd_tools.api.layers import PixelLayer
    from psd_tools.constants import ColorMode
except Exception as _exc:  # pragma: no cover - only hit on a broken install
    _IMPORT_ERROR = _exc

VERSION = "1.2.0"

EXIT_OK = 0
EXIT_ERROR = 2
EXIT_QC = 3

STATUS_OK = "OK"
STATUS_QC = "Perlu QC"
STATUS_ERROR = "Error"

JPEG_QUALITY = 95
JPEG_DPI = (300, 300)

# A FOTO region covering this much of the canvas (or more) is not a usable photo
# slot -- e.g. a placeholder smart object whose layer record has zero bounds and
# only a full-canvas transform box.  Such masters fall back to the plain composite.
MAX_PHOTO_REGION_FRACTION = 0.90
MIN_REGION_PX = 8

MIN_FONT_PX = 6
FIT_WIDTH_TOLERANCE = 1.03
FIT_HEIGHT_TOLERANCE = 1.15

DATA_NAME_RE = re.compile(r"^DATA\s*\d+$", re.IGNORECASE)
FOTO_GROUP_RE = re.compile(r"^foto\d*$")
NAME_HINT_RE = re.compile(r"nama|name", re.IGNORECASE)
SUBSET_PREFIX_RE = re.compile(r"^[A-Z]{6}\+")

# Sans-serif fallbacks (looked up in the installed-font catalog, exact or normalized).
FONT_FALLBACKS = (
    "arial bold", "arialbd", "arial", "segoeui", "segoeuib", "calibri", "calibrib",
    "tahoma", "verdana", "dejavusans", "dejavusans-bold",
)

DEFAULT_SELFTEST_MASTER = "D:/#DATA ABENG/MASTER/PLAKAT/WISUDA/PLW-001.psd"
DEFAULT_SELFTEST_PHOTO = "D:/#DATA ABENG/DUX/_internal/assets/front.png"
DEFAULT_SELFTEST_ADJUSTMENTS = "D:/#DATA ABENG/MASTER/default_adjustments.psd"


@dataclass
class RenderContext:
    """Reusable state for --batch: parsed master PSDs (cloned per card) + font catalog."""
    masters: dict[str, tuple[tuple[int, int], Any]] = field(default_factory=dict)
    font_catalog: Any = None
    cache_hits: int = 0
    cache_misses: int = 0

    def get_font_catalog(self) -> Any:
        if self.font_catalog is None:
            self.font_catalog = FontCatalog()
        return self.font_catalog


def _open_master_for_render(master: Path, context: RenderContext | None) -> Any:
    """Open a master PSD; in batch mode clone a cached parsed tree when file is unchanged."""
    if context is None:
        return PSDImage.open(str(master))
    key = str(master.resolve()).casefold()
    try:
        st = master.stat()
        sig = (int(st.st_size), int(st.st_mtime_ns))
    except OSError:
        sig = (0, 0)
    entry = context.masters.get(key)
    if entry is not None and entry[0] == sig:
        try:
            clone = copy.deepcopy(entry[1])
            context.cache_hits += 1
            return clone
        except Exception:
            context.masters.pop(key, None)
    psd = PSDImage.open(str(master))
    try:
        context.masters[key] = (sig, psd)
        context.cache_misses += 1
        return copy.deepcopy(psd)
    except Exception:
        context.cache_misses += 1
        return psd


def load_photo(path: str, target_size: tuple[int, int] | None = None, zoom: float = 1.0) -> Any:
    p = Path(path)
    if not p.is_file():
        raise FileNotFoundError("foto tidak ditemukan: %s" % p)
    with Image.open(p) as im:
        # JPEG-only draft decode: keep a 2x margin for crop/zoom/rotation instead of
        # decoding the full 12+ MP camera image just to fill a ~300x400 slot.
        if target_size and im.format == "JPEG":
            try:
                scale = max(1.0, min(8.0, float(zoom or 1.0))) * 2.0
                tw = max(64, int(int(target_size[0]) * scale))
                th = max(64, int(int(target_size[1]) * scale))
                im.draft("RGB", (tw, th))
            except Exception:
                pass
        im.load()
        work = ImageOps.exif_transpose(im)
        return work.convert("RGBA")


# --------------------------------------------------------------------------- #
# geometry helpers
# --------------------------------------------------------------------------- #

def _box_area(box: Sequence[float]) -> float:
    return max(0.0, float(box[2]) - float(box[0])) * max(0.0, float(box[3]) - float(box[1]))


def _intersect(a: Sequence[float], b: Sequence[float]) -> tuple[int, int, int, int] | None:
    box = (
        int(max(a[0], b[0])), int(max(a[1], b[1])),
        int(min(a[2], b[2])), int(min(a[3], b[3])),
    )
    if box[2] <= box[0] or box[3] <= box[1]:
        return None
    return box


def _clip_box(box: Sequence[float], size: Sequence[int]) -> tuple[int, int, int, int] | None:
    if box is None:
        return None
    return _intersect(box, (0, 0, int(size[0]), int(size[1])))


def _int_box(box: Sequence[float]) -> tuple[int, int, int, int]:
    return (int(round(box[0])), int(round(box[1])), int(round(box[2])), int(round(box[3])))


# --------------------------------------------------------------------------- #
# font catalog (installed Windows fonts, PostScript / full / family names)
# --------------------------------------------------------------------------- #

def _norm_font_key(name: str) -> str:
    return re.sub(r"[^a-z0-9]", "", (name or "").lower())


def _names_from_sfnt(data: bytes, base: int = 0) -> dict[int, str]:
    """nameID -> best string from one sfnt (TTF/OTF) table directory at `base`."""
    if data[base:base + 4] not in (b"\x00\x01\x00\x00", b"OTTO", b"true", b"typ1"):
        return {}
    if len(data) < base + 12:
        return {}
    num_tables = struct.unpack_from(">H", data, base + 4)[0]
    rec = base + 12
    name_off = name_len = None
    for i in range(num_tables):
        if rec + (i + 1) * 16 > len(data):
            break
        tag, _cs, off, length = struct.unpack_from(">4sIII", data, rec + i * 16)
        if tag == b"name":
            name_off, name_len = off, length
            break
    if name_off is None or name_len is None:
        return {}
    table = data[name_off:name_off + name_len]
    if len(table) < 6:
        return {}
    _fmt, count, string_off = struct.unpack_from(">HHH", table, 0)
    out: dict[int, str] = {}
    rank: dict[int, int] = {}
    for i in range(count):
        if 6 + (i + 1) * 12 > len(table):
            break
        pid, eid, lid, nid, length, off = struct.unpack_from(">HHHHHH", table, 6 + i * 12)
        raw = table[string_off + off:string_off + off + length]
        text = None
        if pid in (0, 3):
            try:
                text = raw.decode("utf-16-be")
            except Exception:
                text = None
            r = 3 if lid == 0x409 else 2
        elif pid == 1 and eid == 0:
            text = raw.decode("mac_roman", "replace")
            r = 1
        else:
            continue
        if not text:
            continue
        if r >= rank.get(nid, 0):
            rank[nid] = r
            out[nid] = text
    return out


def _font_file_names(path: str) -> list[dict[int, str]]:
    try:
        with open(path, "rb") as fh:
            data = fh.read()
    except OSError:
        return []
    if len(data) < 12:
        return []
    if data[:4] == b"ttcf":
        try:
            n = struct.unpack_from(">I", data, 8)[0]
            offsets = struct.unpack_from(">" + "I" * n, data, 12)
        except Exception:
            return []
        found = []
        for off in offsets:
            nm = _names_from_sfnt(data, off)
            if nm:
                found.append(nm)
        return found
    nm = _names_from_sfnt(data, 0)
    return [nm] if nm else []


class FontCatalog:
    """Lazy index of installed fonts: lowercase name -> file path."""

    def __init__(self) -> None:
        self._exact: dict[str, str] = {}
        self._norm: dict[str, str] = {}
        self._loaded = False

    # -- directories -------------------------------------------------------- #
    @staticmethod
    def _dirs() -> list[str]:
        candidates = [
            os.path.join(os.environ.get("WINDIR", r"C:\Windows"), "Fonts"),
            os.path.join(os.environ.get("LOCALAPPDATA", ""), "Microsoft", "Windows", "Fonts"),
        ]
        return [d for d in candidates if d and os.path.isdir(d)]

    @staticmethod
    def _cache_path() -> Path:
        return Path(tempfile.gettempdir()) / "dux_render_fontcache_v1.json"

    @staticmethod
    def _signature(dirs: Iterable[str]) -> list[list[Any]]:
        sig: list[list[Any]] = []
        for d in dirs:
            try:
                sig.append([d, int(os.stat(d).st_mtime_ns)])
            except OSError:
                continue
        return sig

    # -- load --------------------------------------------------------------- #
    def _load(self) -> None:
        if self._loaded:
            return
        dirs = self._dirs()
        sig = self._signature(dirs)
        cache = self._cache_path()
        try:
            if cache.is_file():
                blob = json.loads(cache.read_text(encoding="utf-8"))
                if blob.get("sig") == sig and blob.get("exact"):
                    self._exact = dict(blob["exact"])
                    self._norm = dict(blob["norm"])
                    self._loaded = True
                    return
        except Exception:
            pass

        exact: dict[str, str] = {}
        norm: dict[str, str] = {}
        for d in dirs:
            try:
                entries = os.listdir(d)
            except OSError:
                continue
            for fn in entries:
                if not fn.lower().endswith((".ttf", ".otf", ".ttc")):
                    continue
                path = os.path.join(d, fn)
                for nm in _font_file_names(path):
                    for value in (nm.get(6), nm.get(4), nm.get(1), os.path.splitext(fn)[0]):
                        if not value:
                            continue
                        key = value.strip().lower()
                        if key and key not in exact:
                            exact[key] = path
                        nk = _norm_font_key(value)
                        if nk and nk not in norm:
                            norm[nk] = path
        self._exact, self._norm = exact, norm
        self._loaded = True
        try:
            cache.write_text(json.dumps({"sig": sig, "exact": exact, "norm": norm}), encoding="utf-8")
        except Exception:
            pass

    def lookup(self, name: str | None) -> str | None:
        if not name:
            return None
        self._load()
        key = name.strip().lower()
        if not key:
            return None
        hit = self._exact.get(key)
        if hit:
            return hit
        return self._norm.get(_norm_font_key(key))


class FontResolver:
    """Resolve a PSD PostScript font name to an installed font file, with fallback."""

    def __init__(self, catalog: FontCatalog, overrides: Mapping[str, str] | None = None) -> None:
        self.catalog = catalog
        self.overrides = {str(k): str(v) for k, v in (overrides or {}).items()}
        self._fonts: dict[tuple[str, int], Any] = {}
        self._warned: set[tuple[str, str]] = set()

    def _override_for(self, font_ps: str) -> str | None:
        if not font_ps:
            return None
        if font_ps in self.overrides:
            return self.overrides[font_ps]
        low = font_ps.lower()
        for key, value in self.overrides.items():
            if key.lower() == low:
                return value
        return None

    def _resolve_path(self, font_ps: str, key: str, warnings: list[str]) -> str:
        ov = self._override_for(font_ps)
        if ov and Path(ov).is_file():
            return ov
        path = self.catalog.lookup(font_ps)
        if path:
            return path
        for cand in FONT_FALLBACKS:
            path = self.catalog.lookup(cand)
            if path:
                marker = (font_ps, key)
                if marker not in self._warned:
                    self._warned.add(marker)
                    warnings.append(
                        "font '%s' tidak terpasang untuk layer '%s'; memakai %s"
                        % (font_ps or "?", key, os.path.basename(path))
                    )
                return path
        raise RuntimeError("tidak ada font terpasang yang bisa dipakai (katalog font kosong)")

    def get(self, font_ps: str, size: int, key: str, warnings: list[str]) -> Any:
        path = self._resolve_path(font_ps, key, warnings)
        cache_key = (path, int(size))
        font = self._fonts.get(cache_key)
        if font is None:
            font = ImageFont.truetype(path, int(size))
            self._fonts[cache_key] = font
        return font


# --------------------------------------------------------------------------- #
# text spec discovery
# --------------------------------------------------------------------------- #

@dataclass
class TextSpec:
    key: str
    layer_name: str
    layer: Any = field(repr=False)
    bbox: tuple[int, int, int, int]
    font_names: list[str]
    font_ps: str
    font_size: int
    color: tuple[int, int, int, int]
    align: str
    tracking: int
    leading: int
    all_caps: bool
    point_text: bool
    source_text: str


def _is_editable_key(key: str, column_keys: set[str]) -> bool:
    return key in ("JUDUL", "NAMA") or bool(DATA_NAME_RE.match(key)) or key in column_keys


def _strip_subset(name: str) -> str:
    return SUBSET_PREFIX_RE.sub("", (name or "").strip())


def _fill_color(values: Any, default: tuple[int, int, int, int] = (20, 20, 20, 255)) -> tuple[int, int, int, int]:
    """Photoshop SolidColor descriptor -> RGBA.  Values = [alpha, r, g, b] (0..1)."""
    try:
        nums = [float(v) for v in values]
    except Exception:
        return default
    if len(nums) == 4:
        a, r, g, b = nums
    elif len(nums) == 3:
        r, g, b = nums
        a = 1.0
    else:
        return default
    clamp = lambda v: max(0, min(255, int(round(v * 255))))
    return (clamp(r), clamp(g), clamp(b), clamp(a))


def _style_sheets(engine: Mapping[str, Any]) -> list[Mapping[str, Any]]:
    try:
        runs = engine["StyleRun"]["RunArray"]
        return [r["StyleSheet"]["StyleSheetData"] for r in runs if "StyleSheet" in r]
    except Exception:
        return []


def _mixed_style(engine: Mapping[str, Any]) -> bool:
    """True when the layer carries several genuinely different text styles."""
    try:
        style_run = engine["StyleRun"]
        lengths = [int(v) for v in style_run.get("RunLengthArray", [])]
        styles = _style_sheets(engine)
    except Exception:
        return False
    if len(styles) <= 1:
        return False
    base = {k: v for k, v in styles[0].items() if k != "AutoKerning"}
    for other in styles[1:]:
        diff = {k: v for k, v in other.items() if k != "AutoKerning"}
        if diff != base:
            # DUX allows the common Photoshop pattern: first run of one char,
            # differing only by AutoKerning.
            if not (len(lengths) == 2 and lengths[0] == 1):
                return True
    return False


def _justification(engine: Mapping[str, Any]) -> int | None:
    try:
        para = engine["ParagraphRun"]["RunArray"][0]["ParagraphSheet"]["Properties"]
        return int(para.get("Justification", 0))
    except Exception:
        return None


def _read_text_spec(layer: Any, key: str, warnings: list[str]) -> TextSpec:
    raw_name = (layer.name or "").strip()
    left, top, right, bottom = (int(v) for v in layer.bbox)
    box = (left, top, right, bottom)

    font_names = [str(n) for n in (layer.font_names or []) if n]
    font_ps = _strip_subset(font_names[0]) if font_names else ""
    if not font_ps:
        warnings.append("layer '%s': nama font tidak diketahui; memakai font fallback" % raw_name)

    engine: Mapping[str, Any] = {}
    try:
        engine = layer.engine_dict or {}
    except Exception:
        engine = {}
    styles = _style_sheets(engine)
    style: Mapping[str, Any] = styles[0] if styles else {}

    # transform: (a, b, c, d, tx, ty) -- a/d carry the pixel scale of the point size
    scale_x = scale_y = 1.0
    skew = False
    try:
        tr = layer.transform
        if tr and len(tr) == 6:
            a, b, c, d = (float(v) for v in tr[:4])
            scale_x, scale_y = abs(a) or 1.0, abs(d) or 1.0
            skew = abs(b) > 1e-3 or abs(c) > 1e-3
    except Exception:
        pass

    try:
        font_size_pt = float(style.get("FontSize", 0) or 0)
    except Exception:
        font_size_pt = 0.0
    if font_size_pt <= 0:
        font_size_pt = 24.0
    font_size = max(8, int(round(font_size_pt * scale_y)))

    try:
        leading_raw = float(style.get("Leading", 0) or 0)
    except Exception:
        leading_raw = 0.0
    leading = max(font_size, int(round((leading_raw or font_size_pt * 1.2) * 1.3 * scale_y)))

    try:
        tracking = int(round(float(style.get("Tracking", 0) or 0)))
    except Exception:
        tracking = 0

    color = _fill_color((style.get("FillColor") or {}).get("Values"))
    try:
        opacity = int(layer.opacity)
    except Exception:
        opacity = 255
    if opacity < 255:
        color = (color[0], color[1], color[2], int(round(color[3] * max(0, opacity) / 255.0)))

    just = _justification(engine)
    align = {0: "left", 1: "right", 2: "center", 4: "center", 5: "center"}.get(just if just is not None else 0, "left")
    if just == 3:
        warnings.append("layer '%s': perataan justify diperlakukan sebagai rata kiri" % raw_name)

    all_caps = False
    try:
        all_caps = int(style.get("FontCaps", 0) or 0) == 2
    except Exception:
        pass

    point_text = True
    try:
        point_text = int(layer.text_type) == 0
    except Exception:
        pass

    try:
        source_text = (layer.text or "").rstrip("\x00")
    except Exception:
        source_text = ""

    # ---- caveats that make the redraw approximate -> Perlu QC -------------- #
    if scale_x and abs(scale_x - scale_y) > 0.01:
        warnings.append(
            "layer '%s': skala horizontal/vertikal berbeda (%.3f vs %.3f) tidak dirender" % (raw_name, scale_x, scale_y)
        )
    try:
        hscale = float(style.get("HorizontalScale", 1.0) or 1.0)
        if abs(hscale - 1.0) > 0.01:
            warnings.append("layer '%s': HorizontalScale %.2f tidak dirender" % (raw_name, hscale))
    except Exception:
        pass
    if skew:
        warnings.append("layer '%s': teks miring/berputar (transform skew) tidak didukung; digambar lurus" % raw_name)
    if _mixed_style(engine):
        warnings.append("layer '%s': beberapa gaya teks dalam satu layer; digambar seragam" % raw_name)
    if style.get("FauxBold") or style.get("FauxItalic"):
        warnings.append("layer '%s': faux bold/italic tidak dirender" % raw_name)

    return TextSpec(
        key=key,
        layer_name=raw_name,
        layer=layer,
        bbox=box,
        font_names=font_names,
        font_ps=font_ps,
        font_size=font_size,
        color=color,
        align=align,
        tracking=tracking,
        leading=leading,
        all_caps=all_caps,
        point_text=point_text,
        source_text=source_text,
    )


def discover_text_layers(
    psd: Any, column_keys: set[str], warnings: list[str]
) -> tuple[dict[str, TextSpec], set[str]]:
    """Find editable type layers (JUDUL, NAMA, DATA1.., or names matching columns)."""
    specs: dict[str, TextSpec] = {}
    hidden: set[str] = set()
    for layer in psd.descendants():
        if getattr(layer, "kind", None) != "type":
            continue
        raw = (layer.name or "").strip()
        if not raw:
            continue
        key = raw.upper()
        if not _is_editable_key(key, column_keys):
            continue
        if not layer.is_visible():
            hidden.add(raw)
            continue
        if key in specs:
            warnings.append("layer teks ganda '%s'; hanya layer pertama yang dipakai" % raw)
            continue
        try:
            specs[key] = _read_text_spec(layer, key, warnings)
        except Exception as exc:
            warnings.append("layer teks '%s' tidak bisa dibaca (%s: %s); dibiarkan apa adanya" % (raw, type(exc).__name__, exc))
    return specs, hidden


def _clamp255(value: float) -> int:
    return max(0, min(255, int(round(value))))


def _stroke_from_effect(effect: Any) -> dict[str, Any] | None:
    """Read size/colour off a psd-tools Stroke effect -> {"width": px, "color": RGBA}."""
    try:
        size = float(effect.size or 0.0)
    except Exception:
        size = 0.0
    if size <= 0:
        return None
    rgb: dict[str, float] = {}
    try:
        raw = effect.color
        if hasattr(raw, "items"):  # dict or psd_tools Descriptor
            for key, value in raw.items():
                name = key.decode("ascii", "ignore") if isinstance(key, bytes) else str(key)
                name = name.strip().lower()
                if name.startswith("rd"):
                    rgb["r"] = float(value)
                elif name.startswith("gr"):
                    rgb["g"] = float(value)
                elif name.startswith("bl"):
                    rgb["b"] = float(value)
    except Exception:
        rgb = {}
    if len(rgb) != 3:
        return None
    try:
        opacity = float(effect.opacity if effect.opacity is not None else 100.0)
    except Exception:
        opacity = 100.0
    opacity = min(100.0, max(0.0, opacity))
    color = (_clamp255(rgb["r"]), _clamp255(rgb["g"]), _clamp255(rgb["b"]), int(round(255 * opacity / 100.0)))
    return {"width": max(1, int(round(size))), "color": color}


def collect_text_effects(layer: Any, psd: Any) -> tuple[dict[str, Any] | None, list[str]]:
    """Effects on the text layer and its ancestor groups.

    Returns (stroke, unsupported).  The first enabled Stroke is emulated with a
    Pillow text outline; every other effect is reported as unsupported because it
    is lost when the text layer is redrawn.
    """
    stroke: dict[str, Any] | None = None
    unsupported: list[str] = []
    owners: list[tuple[str, Any]] = [("layer", layer)]
    node = getattr(layer, "parent", None)
    guard = 0
    while node is not None and node is not psd and guard < 100:
        owners.append((str(getattr(node, "name", "?")), node))
        node = getattr(node, "parent", None)
        guard += 1
    for owner, obj in owners:
        try:
            if not obj.has_effects():
                continue
            effects = list(obj.effects)
        except Exception:
            continue
        for effect in effects:
            if not getattr(effect, "enabled", True):
                continue
            name = type(effect).__name__
            if name == "Stroke" and stroke is None:
                parsed = _stroke_from_effect(effect)
                if parsed is not None:
                    stroke = parsed
                    continue
            unsupported.append("%s:%s" % (owner, name))
    return stroke, unsupported


# --------------------------------------------------------------------------- #
# column -> layer value mapping
# --------------------------------------------------------------------------- #

def _norm_columns(columns: Any, column_order: Any) -> tuple[dict[str, str], list[str]]:
    cols: dict[str, str] = {}
    if isinstance(columns, Mapping):
        for k, v in columns.items():
            cols[str(k)] = "" if v is None else str(v)
    elif isinstance(columns, Sequence) and not isinstance(columns, (str, bytes)):
        for item in columns:
            if isinstance(item, Mapping):
                key = item.get("name", item.get("column", item.get("key")))
                if key is None:
                    raise ValueError("elemen columns harus punya 'name' (atau 'column'/'key')")
                value = item.get("value")
                cols[str(key)] = "" if value is None else str(value)
            elif isinstance(item, (list, tuple)) and len(item) == 2:
                cols[str(item[0])] = "" if item[1] is None else str(item[1])
            else:
                raise ValueError("elemen columns tidak dikenali: %r" % (item,))
    elif columns is not None:
        raise ValueError("request.columns harus objek {nama: nilai} atau daftar {name, value}")

    order: list[str] = []
    if isinstance(column_order, Sequence) and not isinstance(column_order, (str, bytes)):
        for c in column_order:
            c = str(c)
            if c in cols and c not in order:
                order.append(c)
    order.extend(k for k in cols if k not in order)
    return cols, order


def map_values(
    specs: Mapping[str, TextSpec], cols: Mapping[str, str], order: Sequence[str]
) -> tuple[dict[str, tuple[str, str]], dict[str, str]]:
    """Map columns to layer keys.  Returns (edits, mapping).

    edits   : key -> (column, value) for non-empty values (redrawn layers)
    mapping : key -> column for every mapped key (also empty values)
    """
    keys = set(specs)
    mapping: dict[str, str] = {}
    used: set[str] = set()

    # 1. exact name match (case-insensitive)
    for col in order:
        key = col.strip().upper()
        if key in keys and key not in mapping:
            mapping[key] = col
            used.add(col)

    # 2. NAMA fallback: a column containing "nama"/"name"
    if "NAMA" in keys and "NAMA" not in mapping:
        cands = [c for c in order if c not in used and NAME_HINT_RE.search(c)]
        pick = next((c for c in cands if c.strip().casefold() in ("nama", "name")), cands[0] if cands else None)
        if pick is not None:
            mapping["NAMA"] = pick
            used.add(pick)

    # 3. DATA1.. in sequence from the remaining non-name columns
    data_keys = sorted(
        (k for k in keys if DATA_NAME_RE.match(k)),
        key=lambda k: int(re.sub(r"\D", "", k) or 0),
    )
    cands = [c for c in order if c not in used and not NAME_HINT_RE.search(c)]
    for key, col in zip(data_keys, cands):
        mapping[key] = col
        used.add(col)

    edits: dict[str, tuple[str, str]] = {}
    for key, col in mapping.items():
        value = (cols.get(col) or "").replace("\r\n", "\n").replace("\r", "\n")
        if value.strip() == "":
            continue
        edits[key] = (col, value)
    return edits, mapping


# --------------------------------------------------------------------------- #
# artboards / photo target
# --------------------------------------------------------------------------- #

def _artboard_box(artboard: Any) -> tuple[int, int, int, int] | None:
    try:
        b = artboard.bbox
    except Exception:
        return None
    try:
        box = _int_box(b)
    except Exception:
        return None
    if box[2] <= box[0] or box[3] <= box[1]:
        return None
    return box


def discover_artboards(psd: Any, notes: list[str]) -> list[tuple[Any, tuple[int, int, int, int]]]:
    """Top-level artboard layers only (kind == 'artboard')."""
    boards: list[tuple[Any, tuple[int, int, int, int]]] = []
    for layer in psd:
        if getattr(layer, "kind", None) != "artboard":
            continue
        box = _artboard_box(layer)
        if box is None:
            notes.append("artboard '%s' tidak punya data artboard yang bisa dibaca; dilewati" % getattr(layer, "name", "?"))
            continue
        boards.append((layer, box))
    return boards


def _find_artboard_for(psd: Any, layer: Any) -> Any:
    node = getattr(layer, "parent", None)
    guard = 0
    while node is not None and node is not psd and guard < 100:
        if getattr(node, "kind", None) == "artboard":
            return node
        node = getattr(node, "parent", None)
        guard += 1
    return None


@dataclass
class PhotoTarget:
    container: Any = None          # FOTO group (or None)
    smart: Any = None              # smart object layer (or None)
    region: tuple[int, int, int, int] | None = None
    reason: str | None = None      # why no region could be used


def _transform_bbox(smart: Any) -> tuple[float, float, float, float] | None:
    try:
        tb = smart.smart_object.transform_box
    except Exception:
        return None
    if not tb or len(tb) != 8:
        return None
    xs, ys = [float(v) for v in tb[0::2]], [float(v) for v in tb[1::2]]
    return (min(xs), min(ys), max(xs), max(ys))


def resolve_photo_target(psd: Any) -> PhotoTarget | None:
    """Locate the FOTO group (or the first smart object) and its usable region."""
    W, H = int(psd.size[0]), int(psd.size[1])
    canvas_area = float(W * H)
    canvas_box = (0, 0, W, H)

    groups = []
    for layer in psd.descendants():
        if getattr(layer, "kind", None) != "group":
            continue
        nm = re.sub(r"\s+", "", layer.name or "").casefold()
        if FOTO_GROUP_RE.match(nm):
            groups.append(layer)

    container = smart = None
    if groups:
        for g in groups:
            so = next((c for c in g.descendants() if getattr(c, "kind", None) == "smartobject"), None)
            if so is not None:
                container, smart = g, so
                break
        if container is None:
            container = groups[0]
    else:
        # no FOTO group: first smart object whose bbox is a sane sub-region
        for layer in psd.descendants():
            if getattr(layer, "kind", None) != "smartobject":
                continue
            box = _clip_box(layer.bbox, psd.size)
            if box is None:
                continue
            if _box_area(box) < MAX_PHOTO_REGION_FRACTION * canvas_area:
                smart = layer
                break
        if smart is None:
            return None

    # clip to the artboard holding the target (if any)
    clip = canvas_box
    holder = container if container is not None else smart
    artboard = _find_artboard_for(psd, holder)
    if artboard is not None:
        ab_box = _artboard_box(artboard)
        if ab_box is not None:
            inter = _intersect(canvas_box, ab_box)
            if inter is not None:
                clip = inter

    candidates: list[tuple[str, Any]] = []
    if container is not None:
        candidates.append(("bbox grup FOTO", container.bbox))
        if smart is not None:
            candidates.append(("bbox smart object", smart.bbox))
            candidates.append(("transform box smart object", _transform_bbox(smart)))
    else:
        candidates.append(("bbox smart object", smart.bbox))
        candidates.append(("transform box smart object", _transform_bbox(smart)))

    too_large = False
    for _label, raw_box in candidates:
        if raw_box is None:
            continue
        box = _clip_box(raw_box, psd.size)
        if box is None:
            continue
        box = _intersect(box, clip)
        if box is None:
            continue
        if (box[2] - box[0]) < MIN_REGION_PX or (box[3] - box[1]) < MIN_REGION_PX:
            continue
        if _box_area(box) >= MAX_PHOTO_REGION_FRACTION * canvas_area:
            too_large = True
            continue
        return PhotoTarget(container=container, smart=smart, region=box)

    reason = (
        "region FOTO tidak bisa dipakai (bbox grup FOTO/smart object kosong atau menutupi >= %d%% kanvas); "
        "foto tidak diterapkan dan JPG memakai komposit master" % int(MAX_PHOTO_REGION_FRACTION * 100)
    )
    if not too_large:
        reason = (
            "region FOTO tidak ditemukan (bbox grup FOTO/smart object kosong); "
            "foto tidak diterapkan dan JPG memakai komposit master"
        )
    return PhotoTarget(container=container, smart=smart, region=None, reason=reason)


def order_artboards(
    boards: list[tuple[Any, tuple[int, int, int, int]]],
    photo_region: tuple[int, int, int, int] | None,
) -> list[tuple[str, Any, tuple[int, int, int, int]]]:
    """front first, back second, rest by position.  Returns [(side, layer, box)]."""
    if not boards:
        return []
    key = lambda item: (item[1][1], item[1][0])

    def front_hint(item: tuple[Any, tuple]) -> bool:
        nm = (item[0].name or "").casefold()
        return "depan" in nm or "front" in nm

    def back_hint(item: tuple[Any, tuple]) -> bool:
        nm = (item[0].name or "").casefold()
        return "belakang" in nm or "back" in nm

    explicit_front = [b for b in boards if front_hint(b)]
    explicit_back = [b for b in boards if back_hint(b) and b not in explicit_front]
    if explicit_front or explicit_back:
        rest = [b for b in boards if b not in explicit_front and b not in explicit_back]
        ordered = sorted(explicit_front, key=key) + sorted(explicit_back, key=key) + sorted(rest, key=key)
    else:
        if photo_region is not None:
            def overlap(item: tuple[Any, tuple]) -> float:
                inter = _intersect(item[1], photo_region)
                return _box_area(inter) if inter else 0.0
            best = max(boards, key=lambda item: (overlap(item), -item[1][1], -item[1][0]))
            rest = sorted([b for b in boards if b is not best], key=key)
            ordered = [best] + rest
        else:
            ordered = sorted(boards, key=key)

    sides: list[tuple[str, Any, tuple[int, int, int, int]]] = []
    for i, (layer, box) in enumerate(ordered):
        side = "front" if i == 0 else "back" if i == 1 else "extra_%d" % (i + 1)
        sides.append((side, layer, box))
    return sides


# --------------------------------------------------------------------------- #
# photo fitting
# --------------------------------------------------------------------------- #

def fit_photo(image: Any, size: tuple[int, int], adjust: Mapping[str, Any] | None = None) -> Any:
    """Fit/crop `image` into an RGBA frame of `size` (cover or whole, zoom, pan, rotation)."""
    adjust = adjust or {}
    tw, th = int(size[0]), int(size[1])
    if tw <= 0 or th <= 0:
        raise ValueError("ukuran region FOTO tidak valid: %s" % (size,))
    work = image.convert("RGBA")

    rotation = float(adjust.get("rotation", 0.0) or 0.0)
    if abs(rotation) > 1e-6:
        work = work.rotate(-rotation, resample=Image.BICUBIC, expand=True)

    sw, sh = work.size
    if sw <= 0 or sh <= 0:
        raise ValueError("foto kosong: %s" % (sw, sh))

    mode = str(adjust.get("fit", "cover") or "cover").strip().lower()
    scale = min(tw / sw, th / sh) if mode == "whole" else max(tw / sw, th / sh)
    zoom = float(adjust.get("zoom", 1.0) or 1.0)
    zoom = min(5.0, max(0.2, zoom))
    scale *= zoom

    nw = max(1, int(round(sw * scale)))
    nh = max(1, int(round(sh * scale)))
    resized = work.resize((nw, nh), Image.LANCZOS)

    pan_x = min(0.5, max(-0.5, float(adjust.get("pan_x", 0.0) or 0.0)))
    pan_y = min(0.5, max(-0.5, float(adjust.get("pan_y", 0.0) or 0.0)))
    dx = int(round((tw - nw) / 2.0 + pan_x * tw))
    dy = int(round((th - nh) / 2.0 + pan_y * th))

    canvas = Image.new("RGBA", (tw, th), (0, 0, 0, 0))
    canvas.paste(resized, (dx, dy))
    return canvas


def _move_layer_above(parent: Any, layer: Any, anchor: Any) -> None:
    lst = getattr(parent, "_layers", None)
    if lst is None:
        return
    try:
        lst.remove(layer)
    except ValueError:
        return
    try:
        idx = lst.index(anchor)
    except ValueError:
        lst.append(layer)
        return
    lst.insert(idx + 1, layer)


# --------------------------------------------------------------------------- #
# text drawing
# --------------------------------------------------------------------------- #

_MEASURE_DRAW = None


def _measure_draw() -> Any:
    global _MEASURE_DRAW
    if _MEASURE_DRAW is None:
        _MEASURE_DRAW = ImageDraw.Draw(Image.new("L", (1, 1)))
    return _MEASURE_DRAW


def measure_line(text: str, font: Any, tracking_px: float) -> tuple[float, float, float, float]:
    """Ink box (left, top, width, height) of `text` drawn with anchor 'lt' at (0, 0)."""
    if not text:
        return (0.0, 0.0, 0.0, 0.0)
    draw = _measure_draw()
    if abs(tracking_px) < 1e-6:
        bb = draw.textbbox((0.0, 0.0), text, font=font, anchor="lt")
        return (float(bb[0]), float(bb[1]), float(bb[2] - bb[0]), float(bb[3] - bb[1]))
    cursor = 0.0
    left = top = right = bottom = None
    for ch in text:
        if not ch.isspace():
            bb = draw.textbbox((cursor, 0.0), ch, font=font, anchor="lt")
            if left is None:
                left, top, right, bottom = float(bb[0]), float(bb[1]), float(bb[2]), float(bb[3])
            else:
                left = min(left, float(bb[0])); top = min(top, float(bb[1]))
                right = max(right, float(bb[2])); bottom = max(bottom, float(bb[3]))
        cursor += float(font.getlength(ch)) + tracking_px
    if left is None:
        return (0.0, 0.0, 0.0, 0.0)
    return (left, top, right - left, bottom - top)


def _wrap_paragraph(para: str, font: Any, tracking_px: float, max_width: float) -> list[str]:
    words = para.split(" ")
    lines: list[str] = []
    current = ""
    for word in words:
        trial = word if not current else current + " " + word
        if not current or measure_line(trial, font, tracking_px)[2] <= max_width:
            current = trial
        else:
            lines.append(current)
            current = word
    if current or not lines:
        lines.append(current)
    return lines


def _draw_line(dst: Any, xy: tuple[float, float], text: str, font: Any, tracking_px: float,
               fill: tuple[int, int, int, int], stroke: Mapping[str, Any] | None = None) -> None:
    if not text:
        return
    draw = ImageDraw.Draw(dst)
    stroke_width = int(stroke["width"]) if stroke else 0
    stroke_fill = tuple(stroke["color"]) if stroke else None
    if abs(tracking_px) < 1e-6:
        draw.text(xy, text, font=font, fill=fill, anchor="lt",
                  stroke_width=stroke_width, stroke_fill=stroke_fill)
        return
    cx, cy = float(xy[0]), float(xy[1])
    for ch in text:
        if not ch.isspace():
            draw.text((cx, cy), ch, font=font, fill=fill, anchor="lt",
                      stroke_width=stroke_width, stroke_fill=stroke_fill)
        cx += float(font.getlength(ch)) + tracking_px


def draw_text_layer(
    dst: Any,
    spec: TextSpec,
    value: str,
    fonts: FontResolver,
    adjust: Mapping[str, Any] | None,
    warnings: list[str],
    stroke: Mapping[str, Any] | None = None,
) -> tuple[int, int]:
    """Redraw `value` inside `spec.bbox` on the transparent RGBA layer `dst`.

    Best-effort: PSD font (or installed fallback), PSD point size scaled by the
    layer transform, PSD fill colour, paragraph alignment, tracking; shrinks the
    font only when the new value does not fit the PSD text box.
    Returns the (size, lines) used.
    """
    adjust = adjust or {}
    text = value
    if spec.all_caps:
        text = text.upper()
    paragraphs = text.split("\n")

    try:
        size_pct = float(adjust.get("size", 100) or 100)
    except Exception:
        size_pct = 100.0
    size_pct = min(300.0, max(20.0, size_pct))
    dx = int(adjust.get("dx", 0) or 0)
    dy = int(adjust.get("dy", 0) or 0)

    box_l = spec.bbox[0] + dx
    box_t = spec.bbox[1] + dy
    box_r = spec.bbox[2] + dx
    box_b = spec.bbox[3] + dy
    box_w = max(1, box_r - box_l)
    box_h = max(1, box_b - box_t)

    natural = max(MIN_FONT_PX, int(round(spec.font_size * size_pct / 100.0)))
    base_leading = float(spec.leading) * (size_pct / 100.0)
    # an explicit size adjustment is honoured even when the text no longer fits
    allow_shrink = True
    if "size" in adjust:
        try:
            allow_shrink = abs(float(adjust["size"]) - 100.0) < 1e-6
        except Exception:
            allow_shrink = True

    def layout(size: int):
        font = fonts.get(spec.font_ps, size, spec.key, warnings)
        tracking_px = spec.tracking * size / 1000.0
        lines: list[str] = []
        for para in paragraphs:
            if spec.point_text or not para.strip():
                lines.append(para)
            else:
                lines.extend(_wrap_paragraph(para, font, tracking_px, float(box_w)))
        metrics = [measure_line(line, font, tracking_px) for line in lines]
        leading_px = max(1.0, base_leading * (size / float(natural)))
        block_w = max((m[2] for m in metrics), default=0.0)
        block_h = 0.0
        for i, m in enumerate(metrics):
            block_h = max(block_h, i * leading_px + m[3])
        return font, tracking_px, lines, metrics, leading_px, block_w, block_h

    size = natural
    font, tracking_px, lines, metrics, leading_px, block_w, block_h = layout(size)
    shrunk_from: int | None = None
    while (
        allow_shrink
        and (block_w > box_w * FIT_WIDTH_TOLERANCE or block_h > box_h * FIT_HEIGHT_TOLERANCE)
        and size > MIN_FONT_PX
    ):
        if shrunk_from is None:
            shrunk_from = size
        size = max(MIN_FONT_PX, int(size * 0.94))
        font, tracking_px, lines, metrics, leading_px, block_w, block_h = layout(size)

    fits = block_w <= box_w * FIT_WIDTH_TOLERANCE and block_h <= box_h * FIT_HEIGHT_TOLERANCE
    if not fits:
        warnings.append(
            "layer '%s': teks butuh %dx%d px, melebihi kotak PSD %dx%d px (ukuran %d px)"
            % (spec.key, int(round(block_w)), int(round(block_h)), box_w, box_h, size)
        )
    elif shrunk_from is not None:
        warnings.append(
            "layer '%s': teks diperkecil %d->%d px agar masuk kotak PSD (%dx%d px)"
            % (spec.key, shrunk_from, size, box_w, box_h)
        )

    if stroke and size < natural:
        # keep the outline proportionate when the font had to shrink
        stroke = {"width": max(1, int(round(stroke["width"] * size / float(natural)))), "color": stroke["color"]}

    for i, (line, m) in enumerate(zip(lines, metrics)):
        if not line:
            continue
        ink_left, ink_top, ink_w, _ink_h = m
        target_top = box_t + i * leading_px
        y = target_top - ink_top
        if spec.align == "center":
            x = (box_l + box_r) / 2.0 - ink_w / 2.0 - ink_left
        elif spec.align == "right":
            x = box_r - ink_w - ink_left
        else:
            x = box_l - ink_left
        _draw_line(dst, (x, y), line, font, tracking_px, spec.color, stroke)

    return size, len([ln for ln in lines if ln])


# --------------------------------------------------------------------------- #
# export helpers
# --------------------------------------------------------------------------- #

def flatten_rgb(image: Any) -> Any:
    if image.mode == "RGB":
        return image
    if image.mode == "RGBA":
        backdrop = Image.new("RGBA", image.size, (255, 255, 255, 255))
        return Image.alpha_composite(backdrop, image).convert("RGB")
    return image.convert("RGB")


def export_jpg(image: Any, target: Path, quality: int) -> dict:
    """Write `image` as JPG q=`quality` via a temp file + os.replace, then verify."""
    rgb = flatten_rgb(image)
    target.parent.mkdir(parents=True, exist_ok=True)
    tmp = target.parent / (".%s.%s.tmp" % (target.name, uuid.uuid4().hex[:10]))
    try:
        rgb.save(tmp, format="JPEG", quality=int(quality), subsampling=0, dpi=JPEG_DPI)
        os.replace(tmp, target)
    finally:
        if tmp.exists():
            try:
                tmp.unlink()
            except OSError:
                pass
    with Image.open(target) as check:
        check.load()
        if check.format != "JPEG":
            raise RuntimeError("hasil bukan JPEG: %s" % target)
        if tuple(check.size) != tuple(rgb.size):
            raise RuntimeError("ukuran JPG %s != %s (%s)" % (tuple(check.size), tuple(rgb.size), target))
    return {
        "path": str(target),
        "width": int(rgb.size[0]),
        "height": int(rgb.size[1]),
        "bytes": int(target.stat().st_size),
    }


def export_psd(psd: Any, target: Path, preview_canvas: Any = None) -> tuple[dict[str, Any], Any]:
    """Save the modified psd-tools tree atomically as a layered PSD and verify it reopens.

    When `preview_canvas` is given for an 8-bit RGB PSD, its pixels are encoded as the
    merged preview so psd.save() does not run an extra full composite just to refresh
    the preview (the biggest single cost on large masters). Returns (info, reopened
    composite). The reopened composite is used as the source for JPG export so PSD
    and JPG show the same pixels.
    """
    target.parent.mkdir(parents=True, exist_ok=True)
    tmp = target.parent / (".%s.%s.tmp" % (target.name, uuid.uuid4().hex[:10]))
    reopened = None
    fast_preview = False
    try:
        if preview_canvas is not None:
            try:
                import numpy as np
                from psd_tools.api import numpy_io

                if int(psd._record.header.depth) == 8 and int(psd.color_mode) == int(ColorMode.RGB):
                    rgba = np.asarray(preview_canvas.convert("RGBA"), dtype=np.float32) / 255.0
                    planes = numpy_io.encode_image_data(psd, rgba[:, :, :3], rgba[:, :, 3:4])
                    psd._record.image_data.set_data(planes, psd._record.header)
                    # Preview is now current: skip psd.save()'s expensive _update_preview().
                    psd._updated = False
                    fast_preview = True
            except Exception:
                psd.mark_updated()
        psd.save(str(tmp))
        if not tmp.is_file() or tmp.stat().st_size < 1024:
            raise RuntimeError("PSD tersimpan kosong/terlalu kecil: %s" % target)
        reopened = PSDImage.open(str(tmp))
        if tuple(reopened.size) != tuple(psd.size):
            raise RuntimeError("ukuran PSD reopen %s != %s" % (tuple(reopened.size), tuple(psd.size)))
        comp = reopened.composite()
        if comp is None:
            raise RuntimeError("PSD reopen tidak menghasilkan komposit: %s" % target)
        os.replace(tmp, target)
    finally:
        if tmp.exists():
            try:
                tmp.unlink()
            except OSError:
                pass
    dux_layers = [layer.name for layer in reopened.descendants()
                  if (layer.name or "").strip().startswith("DUX - ")]
    info = {
        "path": str(target),
        "bytes": int(target.stat().st_size),
        "width": int(psd.size[0]),
        "height": int(psd.size[1]),
        "layers": sum(1 for _ in reopened.descendants()),
        "dux_layers": dux_layers,
        "verified": True,
        "fast_preview": bool(fast_preview),
    }
    return info, comp


def _mean_diff(a: Any, b: Any) -> float:
    try:
        if tuple(a.size) != tuple(b.size):
            return 255.0
        diff = ImageChops.difference(a.convert("RGB"), b.convert("RGB"))
        r, g, bl = ImageStat.Stat(diff).mean
        return float((r + g + bl) / 3.0)
    except Exception:
        return 255.0


def _write_json_atomic(path: Path, payload: Any) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.parent / (".%s.%s.tmp" % (path.name, uuid.uuid4().hex[:10]))
    data = json.dumps(payload, ensure_ascii=False, indent=2)
    try:
        tmp.write_text(data, encoding="utf-8")
        os.replace(tmp, path)
    finally:
        if tmp.exists():
            try:
                tmp.unlink()
            except OSError:
                pass


def _write_text_atomic(path: Path, text: str) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.parent / (".%s.%s.tmp" % (path.name, uuid.uuid4().hex[:10]))
    try:
        tmp.write_text(text, encoding="utf-8")
        os.replace(tmp, path)
    finally:
        if tmp.exists():
            try:
                tmp.unlink()
            except OSError:
                pass


def _batch_error_result(exc: Exception) -> dict[str, Any]:
    return {
        "ok": False,
        "status": STATUS_ERROR,
        "files": [],
        "reason": "%s: %s" % (type(exc).__name__, exc),
        "master": _empty_master_info(),
        "error": {"type": type(exc).__name__, "message": str(exc)},
    }


def run_batch_file(batch_path: Path, result_path: Path) -> int:
    """Render a JSONL batch in one process: one RenderContext (master cache + font catalog)."""
    try:
        text = Path(batch_path).read_text(encoding="utf-8-sig")
    except Exception as exc:
        try:
            _write_json_atomic(result_path, _batch_error_result(exc))
        except Exception:
            pass
        print("dux_render: gagal membaca batch: %s" % exc, file=sys.stderr)
        return EXIT_ERROR

    context = RenderContext()
    results: list[dict[str, Any]] = []
    lines = [line for line in text.splitlines() if line.strip()]
    for index, line in enumerate(lines):
        rid = str(index)
        try:
            obj = json.loads(line)
            if isinstance(obj, Mapping) and isinstance(obj.get("request"), Mapping):
                rid = str(obj.get("id", index))
                req = obj["request"]
            elif isinstance(obj, Mapping):
                rid = str(obj.get("id", index))
                req = obj
            else:
                raise ValueError("baris batch harus objek JSON")
            res, code = run_request(req, context=context)
        except Exception as exc:
            res, code = _batch_error_result(exc), EXIT_ERROR
        results.append({"id": rid, "exit_code": int(code), "result": res})

    payload = "".join(json.dumps(item, ensure_ascii=False, separators=(",", ":")) + "\n" for item in results)
    try:
        _write_text_atomic(result_path, payload)
    except Exception as exc:
        print("dux_render: gagal menulis hasil batch: %s" % exc, file=sys.stderr)
        return EXIT_ERROR
    return EXIT_OK


def _safe_base_name(base_name: Any, master: Path) -> str:
    name = str(base_name or "").strip() or (master.stem + "-render")
    name = re.sub(r'[<>:"/\\|?*\x00-\x1f]', "_", name).strip(" .")
    return name or "render"


def _require_text(req: Mapping[str, Any], key: str) -> str:
    value = req.get(key)
    if value is None or str(value).strip() == "":
        raise ValueError("request.%s wajib diisi" % key)
    return str(value).strip()


def build_targets(sides: Sequence[str], output_dir: Path, base_name: str) -> list[tuple[str, Path]]:
    if not sides:
        return []
    if len(sides) == 1 and sides[0] == "card":
        return [("card", output_dir / ("%s.jpg" % base_name))]
    out: list[tuple[str, Path]] = []
    for side in sides:
        suffix = "-front" if side == "front" else "-back" if side == "back" else "-%s" % side
        out.append((side, output_dir / ("%s%s.jpg" % (base_name, suffix))))
    return out


# --------------------------------------------------------------------------- #
# main pipeline
# --------------------------------------------------------------------------- #

def run_request(req: Mapping[str, Any], context: RenderContext | None = None) -> tuple[dict[str, Any], int]:
    t0 = time.time()
    warnings: list[str] = []
    notes: list[str] = []
    master_info: dict[str, Any] = {
        "width": None, "height": None, "text_layers": [], "artboards": 0,
    }
    photo_info: dict[str, Any] = {"source": None, "applied": False, "region": None}
    try:
        if _IMPORT_ERROR is not None:
            raise RuntimeError("dependensi Python tidak lengkap: %r" % (_IMPORT_ERROR,))
        if not isinstance(req, Mapping):
            raise ValueError("request harus objek JSON")

        master = Path(_require_text(req, "master"))
        if not master.is_file():
            raise FileNotFoundError("master PSD tidak ditemukan: %s" % master)
        out_raw = _require_text(req, "output_dir")
        output_dir = Path(out_raw).expanduser()
        if not output_dir.is_absolute():
            output_dir = Path.cwd() / output_dir
        output_dir = output_dir.resolve()
        if output_dir.exists() and not output_dir.is_dir():
            raise ValueError("output_dir bukan folder: %s" % output_dir)
        output_dir.mkdir(parents=True, exist_ok=True)
        base_name = _safe_base_name(req.get("base_name"), master)

        options = req.get("options") or {}
        if not isinstance(options, Mapping):
            raise ValueError("request.options harus objek JSON")
        overwrite = bool(options.get("overwrite", False))
        save_psd = bool(options.get("save_psd", True))
        try:
            quality = int(options.get("quality", JPEG_QUALITY) or JPEG_QUALITY)
        except Exception:
            quality = JPEG_QUALITY
        quality = min(100, max(60, quality))
        photo_adjust = options.get("photo_adjust") or {}
        text_adjust = options.get("text_adjust") or {}
        font_overrides = options.get("font_overrides") or {}
        if not isinstance(photo_adjust, Mapping) or not isinstance(text_adjust, Mapping) or not isinstance(font_overrides, Mapping):
            raise ValueError("options.photo_adjust / text_adjust / font_overrides harus objek JSON")

        cols, order = _norm_columns(req.get("columns"), req.get("column_order"))

        psd = _open_master_for_render(master, context)
        W, H = int(psd.size[0]), int(psd.size[1])
        master_info["width"], master_info["height"] = W, H
        if int(psd.color_mode) != int(ColorMode.RGB):
            warnings.append("mode warna PSD %s bukan RGB; konversi warna best-effort" % psd.color_mode)

        specs, hidden_editables = discover_text_layers(psd, {c.strip().upper() for c in cols}, warnings)
        master_info["text_layers"] = [s.layer_name for s in specs.values()]
        edits, mapping = map_values(specs, cols, order)
        master_info["mapping"] = {specs[k].layer_name: c for k, c in mapping.items()}
        unmapped = [specs[k].layer_name for k in specs if k not in mapping]
        if unmapped:
            notes.append("layer teks tanpa nilai (teks asli master dipertahankan): %s" % ", ".join(unmapped))
        for raw in sorted(hidden_editables):
            notes.append("layer teks '%s' ada di master tetapi tersembunyi; dilewati" % raw)

        boards = discover_artboards(psd, notes)
        target = resolve_photo_target(psd)
        ordered = order_artboards(boards, target.region if target is not None else None)
        master_info["artboards"] = len(ordered)
        if ordered:
            master_info["artboard_names"] = [layer.name for _s, layer, _b in ordered]

        # --- draw each edited text on its own transparent canvas, then bake it into
        # the PSD tree as a raster pixel layer above the original (which is hidden) ---
        text_renders: list[tuple[str, TextSpec, Any, Any]] = []
        drawn_keys: list[str] = []
        if edits:
            fonts = FontResolver(
                context.get_font_catalog() if context is not None else FontCatalog(),
                font_overrides,
            )
            for key, (col, value) in edits.items():
                spec = specs[key]
                adj = text_adjust.get(spec.key)
                if not isinstance(adj, Mapping):
                    adj = text_adjust.get(spec.layer_name)
                if not isinstance(adj, Mapping):
                    adj = {}
                single = Image.new("RGBA", (W, H), (0, 0, 0, 0))
                try:
                    stroke, unsupported_effects = collect_text_effects(spec.layer, psd)
                    draw_text_layer(single, spec, value, fonts, adj, warnings, stroke=stroke)
                    text_renders.append((key, spec, single, stroke))
                    drawn_keys.append(key)
                    notes.append("teks '%s' <- kolom '%s' (%r)" % (spec.layer_name, col, value))
                    if stroke:
                        notes.append(
                            "layer '%s': outline %d px warna %s ditiru dari efek Stroke"
                            % (spec.layer_name, stroke["width"], tuple(stroke["color"][:3]))
                        )
                    if unsupported_effects:
                        warnings.append(
                            "layer '%s': efek %s tidak dirender pada teks yang digambar ulang"
                            % (spec.layer_name, ", ".join(unsupported_effects))
                        )
                except Exception as exc:
                    # keep the original PSD layer for this layer
                    warnings.append(
                        "layer '%s' gagal digambar (%s: %s); teks lama master dipakai"
                        % (spec.layer_name, type(exc).__name__, exc)
                    )

        # --- insert redrawn text as visible pixel layers above hidden originals ---
        inserted_text_keys: list[str] = []
        for key, spec, single, _stroke in text_renders:
            try:
                ink = single.getbbox()
                if ink is None:
                    warnings.append("layer '%s': hasil teks kosong; teks lama master dipakai" % spec.layer_name)
                    continue
                pad = 2
                left = max(0, int(ink[0]) - pad)
                top = max(0, int(ink[1]) - pad)
                right = min(W, int(ink[2]) + pad)
                bottom = min(H, int(ink[3]) + pad)
                if right <= left or bottom <= top:
                    warnings.append("layer '%s': kotak teks kosong; teks lama master dipakai" % spec.layer_name)
                    continue
                crop = single.crop((left, top, right, bottom))
                parent = getattr(spec.layer, "parent", None) or psd
                new_text = PixelLayer.frompil(
                    crop, parent, name="DUX - %s" % spec.layer_name, top=top, left=left
                )
                _move_layer_above(parent, new_text, spec.layer)
                spec.layer.visible = False
                inserted_text_keys.append(key)
            except Exception as exc:
                warnings.append(
                    "layer '%s' gagal ditulis ke PSD (%s: %s); teks lama master dipakai"
                    % (spec.layer_name, type(exc).__name__, exc)
                )
        drawn_keys = inserted_text_keys

        photo_path = str(req.get("photo") or "").strip()
        if photo_path:
            photo_info["source"] = photo_path
            if target is not None and target.region is not None:
                _reg = target.region
                photo_im = load_photo(
                    photo_path,
                    (_reg[2] - _reg[0], _reg[3] - _reg[1]),
                    photo_adjust.get("zoom", 1.0),
                )
            else:
                photo_im = load_photo(photo_path)
            if target is None:
                warnings.append(
                    "master tidak punya grup FOTO atau smart object; foto diabaikan dan komposit master dipakai"
                )
            elif target.region is None:
                warnings.append(target.reason or "region FOTO tidak bisa dipakai; foto diabaikan")
            else:
                region = target.region
                fitted = fit_photo(photo_im, (region[2] - region[0], region[3] - region[1]), photo_adjust)
                container, smart = target.container, target.smart
                parent = container if container is not None else (getattr(smart, "parent", None) or psd)

                # hide the original placeholder smart object(s) inside the FOTO group
                if container is not None:
                    for layer in container.descendants():
                        if layer is container:
                            continue
                        if getattr(layer, "kind", None) == "smartobject":
                            layer.visible = False
                        elif (layer.name or "").strip().casefold().startswith("dux - "):
                            layer.visible = False
                elif smart is not None:
                    smart.visible = False

                new_layer = PixelLayer.frompil(
                    fitted, parent, name="DUX - render", top=int(region[1]), left=int(region[0])
                )
                if smart is not None and container is not None:
                    _move_layer_above(parent, new_layer, smart)
                photo_info.update({"applied": True, "region": [int(v) for v in region]})

        # --- composite -------------------------------------------------------
        canvas = psd.composite()
        if canvas is None:
            raise RuntimeError("psd.composite() tidak menghasilkan gambar")
        if tuple(canvas.size) != (W, H):
            raise RuntimeError("ukuran komposit %s != ukuran master %s" % (tuple(canvas.size), (W, H)))
        canvas = canvas.convert("RGBA") if canvas.mode != "RGBA" else canvas

        # --- outputs: validate targets first, then write PSD + JPGs ----------
        jpg_targets: list[tuple[str, Path, tuple[int, int, int, int] | None]] = []
        if ordered:
            sides_paths = build_targets([side for side, _l, _b in ordered], output_dir, base_name)
            for (side, _layer, box), (_side, path) in zip(ordered, sides_paths):
                jpg_targets.append((side, path, box))
        else:
            path = build_targets(["card"], output_dir, base_name)[0][1]
            jpg_targets.append(("card", path, None))

        psd_path = (output_dir / (base_name + ".psd")) if save_psd else None
        existing = [path for _side, path, _box in jpg_targets if path.exists()]
        if psd_path is not None and psd_path.exists():
            existing.append(psd_path)
        if existing and not overwrite:
            raise FileExistsError(
                "hasil sudah ada: %s (set options.overwrite=true untuk menimpa)" % ", ".join(str(p) for p in existing)
            )

        psd_info: dict[str, Any] | None = None
        source_canvas = canvas
        if save_psd and psd_path is not None:
            psd_info, reopened_canvas = export_psd(psd, psd_path, preview_canvas=canvas)
            diff = _mean_diff(canvas, reopened_canvas)
            psd_info["composite_diff"] = round(float(diff), 4)
            if diff > 2.0:
                warnings.append(
                    "PSD tersimpan tetapi komposit reopen berbeda dari komposit kerja (mean|diff|=%.2f)" % diff
                )
            elif reopened_canvas is not None:
                source_canvas = (
                    reopened_canvas.convert("RGBA") if reopened_canvas.mode != "RGBA" else reopened_canvas
                )

        jobs: list[tuple[str, Path, Any]] = []
        for side, path, box in jpg_targets:
            jobs.append((side, path, source_canvas.crop(box) if box is not None else source_canvas))

        outputs: list[dict[str, Any]] = []
        for side, path, img in jobs:
            info = export_jpg(img, path, quality)
            info["side"] = side
            outputs.append(info)

        all_files = [o["path"] for o in outputs]
        if psd_info is not None:
            all_files.append(psd_info["path"])

        status = STATUS_QC if warnings else STATUS_OK
        result = {
            "ok": True,
            "status": status,
            "files": [o["path"] for o in outputs],
            "all_files": all_files,
            "psd": psd_info,
            "reason": "; ".join(warnings),
            "master": master_info,
            "sides": {o["side"]: o["path"] for o in outputs},
            "outputs": outputs,
            "warnings": list(warnings),
            "notes": notes,
            "photo": photo_info,
            "duration_ms": int(round((time.time() - t0) * 1000)),
        }
        return result, (EXIT_QC if warnings else EXIT_OK)

    except Exception as exc:
        result = {
            "ok": False,
            "status": STATUS_ERROR,
            "files": [],
            "reason": "%s: %s" % (type(exc).__name__, exc),
            "master": master_info,
            "warnings": list(warnings),
            "notes": notes,
            "photo": photo_info,
            "error": {"type": type(exc).__name__, "message": str(exc)},
            "duration_ms": int(round((time.time() - t0) * 1000)),
        }
        return result, EXIT_ERROR


# --------------------------------------------------------------------------- #
# CLI
# --------------------------------------------------------------------------- #

def _empty_master_info() -> dict[str, Any]:
    return {"width": None, "height": None, "text_layers": [], "artboards": 0}


def main(argv: Sequence[str] | None = None) -> int:
    parser = argparse.ArgumentParser(
        prog="dux_render.py",
        description="Direct DUX-style JPG renderer (psd-tools + Pillow, no Photoshop).",
    )
    parser.add_argument("--request", help="path to request JSON")
    parser.add_argument("--result", help="path to result JSON (or JSONL when --batch is used)")
    parser.add_argument("--batch", help="path to JSONL batch: one request per line; renders all in one process")
    parser.add_argument("--self-test", action="store_true", help="run the built-in self-test harness")
    parser.add_argument("--self-test-dir", default=None, help="working directory for --self-test")
    parser.add_argument("--self-test-master", default=None, help="real master PSD for --self-test")
    parser.add_argument("--self-test-photo", default=None, help="sample photo for --self-test")
    parser.add_argument("--version", action="version", version="dux_render %s" % VERSION)
    args = parser.parse_args(list(argv) if argv is not None else None)

    if args.self_test:
        return run_self_test(args)

    if args.batch:
        if not args.result:
            parser.print_usage(sys.stderr)
            print("dux_render: --result wajib diisi saat memakai --batch", file=sys.stderr)
            return EXIT_ERROR
        return run_batch_file(Path(args.batch), Path(args.result))

    if not args.request or not args.result:
        parser.print_usage(sys.stderr)
        print("dux_render: --request dan --result wajib diisi (atau pakai --self-test)", file=sys.stderr)
        return EXIT_ERROR

    result_path = Path(args.result)
    try:
        raw = Path(args.request).read_text(encoding="utf-8-sig")
        req = json.loads(raw)
        if not isinstance(req, dict):
            raise ValueError("request JSON harus berupa objek")
    except Exception as exc:
        result = {
            "ok": False,
            "status": STATUS_ERROR,
            "files": [],
            "reason": "%s: %s" % (type(exc).__name__, exc),
            "master": _empty_master_info(),
            "error": {"type": type(exc).__name__, "message": str(exc)},
        }
        try:
            _write_json_atomic(result_path, result)
        except Exception as werr:
            print("dux_render: gagal menulis result: %s" % werr, file=sys.stderr)
        print("dux_render: %s" % result["reason"], file=sys.stderr)
        return EXIT_ERROR

    result, code = run_request(req)
    try:
        _write_json_atomic(result_path, result)
    except Exception as exc:
        print("dux_render: gagal menulis result %s: %s" % (result_path, exc), file=sys.stderr)
        return EXIT_ERROR
    if code == EXIT_ERROR:
        print("dux_render: %s" % result.get("reason", "error"), file=sys.stderr)
    return code


# --------------------------------------------------------------------------- #
# self-test harness
# --------------------------------------------------------------------------- #

def _open_jpg(path: Path) -> Any:
    im = Image.open(path)
    im.load()
    return im


def _mean_abs_diff(a: Any, b: Any, box: tuple[int, int, int, int] | None = None) -> float:
    import numpy as np

    ca = a.convert("RGB")
    cb = b.convert("RGB")
    if box is not None:
        ca = ca.crop(box)
        cb = cb.crop(box)
    if ca.size != cb.size:
        cb = cb.resize(ca.size)
    diff = np.abs(np.asarray(ca, dtype=np.int16) - np.asarray(cb, dtype=np.int16))
    return float(diff.mean())


def _build_synthetic_master(path: Path, *, with_foto: bool, with_artboards: bool) -> dict[str, Any]:
    """Build a small PSD with psd-tools: flat canvas, optional artboards, FOTO group."""
    if with_artboards:
        size = (900, 500)
    else:
        size = (800, 600)
    W, H = size
    base = Image.new("RGBA", (W, H), (238, 236, 230, 255))
    psd = PSDImage.frompil(base.convert("RGB"))
    bg = PixelLayer.frompil(base, psd, name="Background", top=0, left=0)

    info: dict[str, Any] = {"size": [W, H], "foto_region": None}

    if with_artboards:
        from psd_tools.api.layers import Artboard
        from psd_tools.constants import Tag
        from psd_tools.psd.descriptor import Descriptor, Integer

        def make_board(name: str, rect: tuple[int, int, int, int]) -> Any:
            board = Artboard.new(psd, name)
            desc = Descriptor()
            desc[b"artboardRect"] = Descriptor({
                b"Left": Integer(rect[0]), b"Top ": Integer(rect[1]),
                b"Rght": Integer(rect[2]), b"Btom": Integer(rect[3]),
            })
            desc[b"artboardBackgroundType"] = Integer(2)  # white
            board.tagged_blocks.set_data(Tag.ARTBOARD_DATA1, desc)
            return board

        front = make_board("depan", (0, 0, W // 2, H))
        back = make_board("belakang", (W // 2, 0, W, H))
        PixelLayer.frompil(Image.new("RGBA", (200, 120), (40, 90, 150, 255)), front, name="header", top=20, left=20)
        PixelLayer.frompil(Image.new("RGBA", (200, 120), (150, 60, 40, 255)), back, name="footer", top=20, left=W // 2 + 20)
        foto = _new_group(front, "FOTO")
        region = (40, 180, 300, 470)
    else:
        PixelLayer.frompil(Image.new("RGBA", (300, 60), (60, 60, 60, 255)), psd, name="header", top=30, left=30)
        foto = _new_group(psd, "FOTO")
        region = (450, 60, 760, 540)

    if with_foto:
        placeholder = Image.new("RGBA", (region[2] - region[0], region[3] - region[1]), (200, 200, 200, 255))
        # make the placeholder slightly transparent so replacement is visible
        PixelLayer.frompil(placeholder, foto, name="XL", top=region[1], left=region[0])
        info["foto_region"] = list(region)

    path.parent.mkdir(parents=True, exist_ok=True)
    psd.save(str(path))
    info["groups"] = [l.name for l in psd]
    return info


def _new_group(parent: Any, name: str) -> Any:
    from psd_tools.api.layers import Group

    return Group.new(parent, name)


def run_self_test(args: argparse.Namespace) -> int:
    """End-to-end harness on a real PSD and synthetic masters.  Prints a JSON report."""
    import numpy as np

    base = Path(args.self_test_dir or os.environ.get("DUX_SELFTEST_DIR")
                or os.path.join(tempfile.gettempdir(), "dux_render_selftest"))
    master = Path(args.self_test_master or os.environ.get("DUX_SELFTEST_MASTER") or DEFAULT_SELFTEST_MASTER)
    photo = Path(args.self_test_photo or os.environ.get("DUX_SELFTEST_PHOTO") or DEFAULT_SELFTEST_PHOTO)
    adjust_master = Path(os.environ.get("DUX_SELFTEST_ADJUSTMENTS") or DEFAULT_SELFTEST_ADJUSTMENTS)
    base.mkdir(parents=True, exist_ok=True)

    report: dict[str, Any] = {"ok": False, "dir": str(base), "cases": []}
    if _IMPORT_ERROR is not None:
        report["error"] = repr(_IMPORT_ERROR)
        print(json.dumps(report, ensure_ascii=False, indent=2))
        return EXIT_ERROR

    def call(name: str, req: dict, *, expect_exit: int) -> tuple[dict, dict, int]:
        case_dir = base / name
        case_dir.mkdir(parents=True, exist_ok=True)
        req_path = case_dir / "request.json"
        res_path = case_dir / "result.json"
        req_path.write_text(json.dumps(req, ensure_ascii=False, indent=2), encoding="utf-8")
        code = main(["--request", str(req_path), "--result", str(res_path)])
        res = json.loads(res_path.read_text(encoding="utf-8")) if res_path.is_file() else {}
        case = {"name": name, "request": str(req_path), "result": str(res_path),
                "exit_code": code, "expect_exit": expect_exit, "status": res.get("status"),
                "files": res.get("files", []), "reason": res.get("reason", ""), "checks": [], "passed": False}
        report["cases"].append(case)
        return case, res, code

    def check(case: dict, label: str, condition: Any) -> None:
        ok = bool(condition)
        case["checks"].append({"check": label, "ok": ok})
        case["passed"] = all(c["ok"] for c in case["checks"]) if case["checks"] else False

    def check_layered_psd(case: dict, res: dict, *, expect_dux: str | None = None,
                          size: tuple[int, int] | None = None,
                          side_crops: dict[str, tuple[int, int, int, int]] | None = None) -> None:
        info = res.get("psd") or {}
        pth = Path(info.get("path") or "")
        check(case, "layered PSD exists and verified (got %s)" % (pth.name or "-"),
              bool(info.get("path")) and info.get("verified") is True and pth.is_file() and pth.stat().st_size >= 1024)
        if not pth.is_file():
            return
        try:
            rp = PSDImage.open(str(pth))
            dux = [(l.name, l.visible) for l in rp.descendants() if (l.name or "").startswith("DUX - ")]
            if size is not None:
                check(case, "PSD reopens %dx%d (got %s)" % (size[0], size[1], rp.size), tuple(rp.size) == size)
            if expect_dux:
                check(case, "PSD has visible DUX layers: %s" % ([n for n, v in dux],),
                      any(n.startswith("DUX - ") and v for n, v in dux))
                check(case, "PSD contains layer %r" % expect_dux, any(n == expect_dux for n, _v in dux))
            if res.get("files"):
                comp = rp.composite().convert("RGB")
                if len(res["files"]) == 1:
                    jpg_im = Image.open(res["files"][0]).convert("RGB")
                    d = _mean_abs_diff(comp, jpg_im)
                    check(case, "PSD composite matches JPG (mean|diff|=%.2f < 2.0)" % d, d < 2.0)
                elif side_crops:
                    sides_res = res.get("sides") or {}
                    for side, crop_box in side_crops.items():
                        sp = Path(sides_res.get(side) or "")
                        if sp.is_file():
                            d = _mean_abs_diff(comp.crop(crop_box), Image.open(sp).convert("RGB"))
                            check(case, "PSD composite crop matches %s JPG (mean|diff|=%.2f < 2.0)" % (side, d), d < 2.0)
                if "2025 - 2026" in [l.name for l in rp.descendants()]:
                    old = [l for l in rp.descendants() if l.name == "2025 - 2026"]
                    check(case, "original text layer hidden after DUX raster insert", all(not l.visible for l in old))
                if expect_dux and size and size[0] * size[1] <= 1_000_000:
                    try:
                        forced = rp.composite(force=True).convert("RGB")
                        fd = _mean_abs_diff(forced, comp)
                        check(case, "forced layer composite matches stored preview (mean|diff|=%.2f < 2.0)" % fd, fd < 2.0)
                    except Exception as exc:
                        check(case, "forced layer composite (%s: %s)" % (type(exc).__name__, exc), False)
        except Exception as exc:
            check(case, "layered PSD reopens with psd-tools (%s: %s)" % (type(exc).__name__, exc), False)

    # ---- Case 1: real PSD (PLW-001) + synthetic text value + sample photo ---
    if not master.is_file():
        case = {"name": "real_plw001", "checks": [{"check": "master exists: %s" % master, "ok": False}],
                "passed": False, "exit_code": None, "expect_exit": EXIT_QC}
        report["cases"].append(case)
    elif not photo.is_file():
        case = {"name": "real_plw001", "checks": [{"check": "photo exists: %s" % photo, "ok": False}],
                "passed": False, "exit_code": None, "expect_exit": EXIT_QC}
        report["cases"].append(case)
    else:
        req1 = {
            "master": str(master).replace("\\", "/"),
            "photo": str(photo).replace("\\", "/"),
            "columns": {"2025 - 2026": "2026 - 2027"},
            "column_order": ["2025 - 2026"],
            "output_dir": str(base / "real_plw001" / "out").replace("\\", "/"),
            "base_name": "selftest-plw",
            "options": {"overwrite": True},
        }
        case, res, code = call("real_plw001", req1, expect_exit=EXIT_QC)
        check(case, "exit code 3 (Perlu QC, outputs exist)", code == EXIT_QC)
        check(case, "result.ok true and status 'Perlu QC'", res.get("ok") is True and res.get("status") == STATUS_QC)
        files = res.get("files") or []
        check(case, "exactly one JPG returned", len(files) == 1)
        jpg = Path(files[0]) if files else None
        check(case, "JPG exists", bool(jpg and jpg.is_file()))
        if jpg and jpg.is_file():
            check(case, "JPG >= 20000 bytes (got %d)" % jpg.stat().st_size, jpg.stat().st_size >= 20000)
            try:
                out_im = _open_jpg(jpg)
                check(case, "PIL reopens JPG: format=%s size=%s mode=%s" % ("JPEG", out_im.size, out_im.mode),
                      out_im.format == "JPEG" and out_im.size == (1299, 1772))
                # text redraw actually changed pixels inside the layer bbox
                m_psd = PSDImage.open(str(master))
                base_psd = m_psd.composite().convert("RGB")
                base_psd.load()
                text_box = (449, 1466, 856, 1504)  # bbox of the '2025 - 2026' type layer
                diff = _mean_abs_diff(out_im, base_psd, text_box)
                check(case, "text redraw changed pixels in layer bbox (mean|diff|=%.2f > 0.5)" % diff, diff > 0.5)
                outside = _mean_abs_diff(out_im, base_psd, (0, 0, 200, 200))
                check(case, "photo NOT applied (FOTO region unusable): top-left unchanged (mean|diff|=%.2f < 1.0)" % outside,
                      outside < 1.0)
            except Exception as exc:
                check(case, "JPG reopens with PIL (%s: %s)" % (type(exc).__name__, exc), False)
        check(case, "warnings mention the unusable FOTO region", "FOTO" in (res.get("reason") or ""))
        check_layered_psd(case, res, expect_dux="DUX - 2025 - 2026", size=(1299, 1772))

    # ---- Case 2: synthetic master with a real FOTO region -> OK -------------
    syn = base / "synthetic_foto.psd"
    syn_info = _build_synthetic_master(syn, with_foto=True, with_artboards=False)
    req2 = {
        "master": str(syn).replace("\\", "/"),
        "photo": str(photo).replace("\\", "/"),
        "columns": {},
        "column_order": [],
        "output_dir": str(base / "synthetic_foto" / "out").replace("\\", "/"),
        "base_name": "selftest-foto",
        "options": {"overwrite": True},
    }
    case, res, code = call("synthetic_foto", req2, expect_exit=EXIT_OK)
    check(case, "exit code 0 (OK)", code == EXIT_OK)
    check(case, "result.ok true and status 'OK'", res.get("ok") is True and res.get("status") == STATUS_OK)
    files = res.get("files") or []
    check(case, "exactly one JPG returned", len(files) == 1)
    jpg = Path(files[0]) if files else None
    check(case, "JPG exists", bool(jpg and jpg.is_file()))
    if jpg and jpg.is_file():
        check(case, "JPG >= 5000 bytes (got %d)" % jpg.stat().st_size, jpg.stat().st_size >= 5000)
        try:
            out_im = _open_jpg(jpg)
            check(case, "PIL reopens JPG: size=%s mode=%s" % (out_im.size, out_im.mode),
                  out_im.format == "JPEG" and out_im.size == tuple(syn_info["size"]))
            s_psd = PSDImage.open(str(syn))
            syn_base = s_psd.composite().convert("RGB")
            syn_base.load()
            region = tuple(syn_info["foto_region"])
            diff_in = _mean_abs_diff(out_im, syn_base, region)
            check(case, "photo replaced in FOTO region (mean|diff|=%.2f > 5)" % diff_in, diff_in > 5.0)
            diff_out = _mean_abs_diff(out_im, syn_base, (0, 0, 60, 60))
            check(case, "outside FOTO region unchanged (mean|diff|=%.2f < 1.5)" % diff_out, diff_out < 1.5)
            check(case, "photo.applied true, region reported", bool(res.get("photo", {}).get("applied"))
                  and res.get("photo", {}).get("region") == list(region))
        except Exception as exc:
            check(case, "JPG reopens with PIL (%s: %s)" % (type(exc).__name__, exc), False)
    check_layered_psd(case, res, expect_dux="DUX - render", size=tuple(syn_info["size"]))

    # ---- Case 3: overwrite guard (same target, overwrite omitted) -----------
    req3 = dict(req2)
    req3["options"] = {}
    case, res, code = call("overwrite_guard", req3, expect_exit=EXIT_ERROR)
    check(case, "exit code 2 (error)", code == EXIT_ERROR)
    check(case, "result.ok false and error FileExistsError",
          res.get("ok") is False and (res.get("error") or {}).get("type") == "FileExistsError")
    check(case, "reason mentions existing output", "sudah ada" in (res.get("reason") or ""))

    # ---- Case 4: synthetic two-artboard master -> front/back JPGs ------------
    syn_ab = base / "synthetic_artboards.psd"
    ab_info = _build_synthetic_master(syn_ab, with_foto=True, with_artboards=True)
    req4 = {
        "master": str(syn_ab).replace("\\", "/"),
        "photo": str(photo).replace("\\", "/"),
        "columns": {},
        "column_order": [],
        "output_dir": str(base / "synthetic_artboards" / "out").replace("\\", "/"),
        "base_name": "selftest-ab",
        "options": {"overwrite": True},
    }
    case, res, code = call("synthetic_artboards", req4, expect_exit=EXIT_OK)
    check(case, "exit code 0 (OK)", code == EXIT_OK)
    check(case, "status 'OK'", res.get("ok") is True and res.get("status") == STATUS_OK)
    check(case, "master.artboards == 2", res.get("master", {}).get("artboards") == 2)
    sides = res.get("sides") or {}
    check(case, "sides are front and back", set(sides) == {"front", "back"})
    for side in ("front", "back"):
        path = Path(sides[side]) if side in sides else None
        check(case, "%s JPG named *-%s.jpg exists" % (side, side), bool(path and path.is_file() and path.name == "selftest-ab-%s.jpg" % side))
        if path and path.is_file():
            try:
                im = _open_jpg(path)
                check(case, "%s JPG is 450x500 (got %s)" % (side, im.size), im.size == (450, 500))
            except Exception as exc:
                check(case, "%s JPG reopens with PIL (%s: %s)" % (side, type(exc).__name__, exc), False)
    check_layered_psd(case, res, expect_dux="DUX - render", size=tuple(ab_info["size"]),
                      side_crops={"front": (0, 0, 450, 500), "back": (450, 0, 900, 500)})

    # ---- Case 5: real adjustments PSD, no text / no FOTO, no photo -> OK -----
    if adjust_master.is_file():
        req5 = {
            "master": str(adjust_master).replace("\\", "/"),
            "columns": {},
            "column_order": [],
            "output_dir": str(base / "real_adjustments" / "out").replace("\\", "/"),
            "base_name": "selftest-adj",
            "options": {"overwrite": True},
        }
        case, res, code = call("real_adjustments", req5, expect_exit=EXIT_OK)
        check(case, "exit code 0 (OK)", code == EXIT_OK)
        check(case, "status 'OK', no text layers, no artboards",
              res.get("status") == STATUS_OK and res.get("master", {}).get("text_layers") == []
              and res.get("master", {}).get("artboards") == 0)
        files = res.get("files") or []
        jpg = Path(files[0]) if files else None
        check(case, "JPG exists", bool(jpg and jpg.is_file()))
        if jpg and jpg.is_file():
            check(case, "JPG >= 20000 bytes (got %d)" % jpg.stat().st_size, jpg.stat().st_size >= 20000)
            try:
                im = _open_jpg(jpg)
                check(case, "PIL reopens JPG 2953x4488 (got %s)" % (im.size,), im.size == (2953, 4488))
            except Exception as exc:
                check(case, "JPG reopens with PIL (%s: %s)" % (type(exc).__name__, exc), False)
        check_layered_psd(case, res, size=(2953, 4488))
    else:
        report["cases"].append({"name": "real_adjustments", "skipped": True,
                                "checks": [{"check": "adjustments PSD not found: %s" % adjust_master, "ok": True}],
                                "passed": True})

    # ---- Case 6: batch CLI (one process, two cards) --------------------------
    batch_dir = base / "batch_mode"
    batch_dir.mkdir(parents=True, exist_ok=True)
    batch_path = batch_dir / "requests.jsonl"
    batch_result = batch_dir / "results.jsonl"
    batch_items = []
    for bi in (1, 2):
        batch_items.append({
            "id": "b%d" % bi,
            "request": {
                "master": str(syn).replace("\\", "/"),
                "photo": str(photo).replace("\\", "/"),
                "columns": {}, "column_order": [],
                "output_dir": str(batch_dir / "out").replace("\\", "/"),
                "base_name": "selftest-batch-%d" % bi,
                "options": {"overwrite": True},
            },
        })
    batch_path.write_text("\n".join(json.dumps(x) for x in batch_items) + "\n", encoding="utf-8")
    batch_case = {"name": "batch_mode", "checks": [], "passed": False}
    report["cases"].append(batch_case)
    bcode = main(["--batch", str(batch_path), "--result", str(batch_result)])
    check(batch_case, "batch exit code 0", bcode == EXIT_OK)
    blines = []
    if batch_result.is_file():
        blines = [json.loads(x) for x in batch_result.read_text(encoding="utf-8").splitlines() if x.strip()]
    check(batch_case, "batch returned 2 results", len(blines) == 2)
    for bi, bline in zip((1, 2), blines):
        check(batch_case, "batch id b%d present" % bi, bline.get("id") == "b%d" % bi)
        bres = bline.get("result") or {}
        check(batch_case, "batch b%d ok + status OK" % bi, bres.get("ok") is True and bres.get("status") == STATUS_OK)
        bp = Path((bres.get("psd") or {}).get("path") or "")
        check(batch_case, "batch b%d PSD exists" % bi, bp.is_file())
    if blines:
        bres0 = blines[0].get("result") or {}
        check(batch_case, "batch first PSD has DUX render layer",
              "DUX - render" in ((bres0.get("psd") or {}).get("dux_layers") or []))
        check(batch_case, "batch first PSD used fast preview",
              (bres0.get("psd") or {}).get("fast_preview") is True)

    # ---- Case 7: column -> layer mapping rules (pure function, no I/O) ------
    def _fake_specs(keys: Sequence[str]) -> dict[str, TextSpec]:
        return {
            k: TextSpec(key=k, layer_name=k, layer=None, bbox=(0, 0, 1, 1), font_names=[], font_ps="",
                        font_size=12, color=(0, 0, 0, 255), align="left", tracking=0, leading=12,
                        all_caps=False, point_text=True, source_text="")
            for k in keys
        }

    fake = _fake_specs(("JUDUL", "NAMA", "DATA1", "DATA2"))
    unit: dict[str, Any] = {"name": "mapping_rules", "kind": "unit", "checks": [], "passed": False}
    report["cases"].append(unit)
    cols1, order1 = _norm_columns(
        {"Nama Lengkap": "Adinda", "Kelas": "X AKL 1", "TTL": "Bandung, 14 Mei 2007", "Catatan": ""}, None
    )
    edits1, mapping1 = map_values(fake, cols1, order1)
    check(unit, "NAMA <- column containing 'nama' (got %r)" % mapping1.get("NAMA"), mapping1.get("NAMA") == "Nama Lengkap")
    check(unit, "DATA1 <- first non-name column (got %r)" % mapping1.get("DATA1"), mapping1.get("DATA1") == "Kelas")
    check(unit, "DATA2 <- second non-name column (got %r)" % mapping1.get("DATA2"), mapping1.get("DATA2") == "TTL")
    check(unit, "only mapped, non-empty layers are redrawn (%r)" % sorted(edits1), sorted(edits1) == ["DATA1", "DATA2", "NAMA"])

    cols2, order2 = _norm_columns({"NAMA": "Budi", "Kelas": "XI"}, ["NAMA", "Kelas"])
    edits2, mapping2 = map_values(fake, cols2, order2)
    check(unit, "exact match wins for NAMA (got %r)" % mapping2.get("NAMA"), mapping2.get("NAMA") == "NAMA")
    check(unit, "DATA1 <- 'Kelas' after the NAMA exact match (got %r)" % mapping2.get("DATA1"), mapping2.get("DATA1") == "Kelas")
    check(unit, "edited keys are DATA1 + NAMA (%r)" % sorted(edits2), sorted(edits2) == ["DATA1", "NAMA"])

    report["ok"] = bool(report["cases"]) and all(c.get("passed") for c in report["cases"])
    print(json.dumps(report, ensure_ascii=False, indent=2))
    return EXIT_OK if report["ok"] else 1


if __name__ == "__main__":
    sys.exit(main())