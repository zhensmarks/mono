# DuxRender — direct DUX-style JPG + layered PSD renderer (no Photoshop)

`dux_render.py` renders a master PSD straight to **JPG + layered PSD** with
**psd-tools + Pillow**: composite the PSD, optionally drop a photo into the `FOTO`
region, optionally redraw the editable text layers from data columns, save the modified
tree as a verified layered PSD, then export JPG q95 (4:4:4, 300 dpi) from the reopened
PSD preview. The master PSD is never modified; no Photoshop / COM / JSX is used.

v1.2 adds **batch mode** (one Python process for all cards: shared font catalog, cached
parsed masters cloned per card), a **fast preview write** (one composite per card instead
of three), and JPEG **draft decode** for large photos.

Adapted as a pragmatic subset of DUX's preview + beta writer pipeline (see
`Temp/re/dater/findings/06_dux_direct_render.md` §3–§7, §8.3). Public psd-tools APIs only.

## Runtime

System Python 3.13 (`py -3`), verified with Pillow 11.3.0 + psd-tools 1.23.0 + numpy 2.2.6.
`scipy` / `scikit-image` are **not** installed here: masters that need them for layer
effects make `psd.composite()` raise, which is reported as an error (exit 2).

## CLI

```bash
py -3 dux_render.py --request req.json --result res.json
py -3 dux_render.py --batch requests.jsonl --result results.jsonl
py -3 dux_render.py --self-test [--self-test-dir DIR] [--self-test-master PSD] [--self-test-photo IMG]
```

Exit codes for `--request`: `0` = OK, `3` = Perlu QC (outputs exist — read `warnings` / `reason`),
`2` = error (`res.json` still written with `ok:false` + `error`). `--batch` returns `0` when the
result JSONL is written; each line carries its own `exit_code` (`0`/`3`/`2`) and full `result`.

### Batch mode (`--batch`)

Input JSONL, one request per line:

```json
{"id":"card-0","request":{"master":"D:/.../MASTER.psd","photo":"D:/.../foto.jpg","columns":{},"output_dir":"D:/.../out","base_name":"001_A","options":{"overwrite":false}}}
{"id":"card-1","request":{"master":"D:/.../MASTER.psd","photo":"D:/.../foto2.jpg","columns":{},"output_dir":"D:/.../out","base_name":"002_B","options":{"overwrite":false}}}
```

Output JSONL, one result per input id in the same order:

```json
{"id":"card-0","exit_code":0,"result":{"ok":true,"status":"OK","files":["D:/.../001_A.jpg"],"psd":{"path":"D:/.../001_A.psd","verified":true,"fast_preview":true,"dux_layers":["DUX - render"]},...}}
```

A bare request object per line is also accepted (id defaults to the line index). One bad line
produces an error result for that id without aborting the rest. Reusable state: the parsed master
PSD is cached per path + size/mtime and deep-cloned per card, and the installed-font catalog is
built once.

## Request

```json
{
  "master": "D:/.../MASTER.psd",
  "photo": "D:/.../FOTO.jpg",
  "columns": {"NAMA": "Adinda", "Kelas": "X AKL 1", "TTL": "Bandung, 14 Mei 2007"},
  "column_order": ["NAMA", "Kelas", "TTL"],
  "output_dir": "D:/.../hasil",
  "base_name": "45. ADINDA NURLENI",
  "options": {
    "overwrite": false,
    "save_psd": true,
    "photo_adjust": {"fit": "cover", "zoom": 1.0, "pan_x": 0.0, "pan_y": 0.0, "rotation": 0.0},
    "text_adjust": {"NAMA": {"size": 100, "dx": 0, "dy": 0}},
    "font_overrides": {"Adumu": "D:/fonts/Alternative.ttf"},
    "quality": 95
  }
}
```

| field | notes |
| --- | --- |
| `master` | required, `.psd`; opened read-only |
| `photo` | optional, any Pillow-readable image (EXIF transpose applied) |
| `columns` | `{column_name: value}` (also accepts `[{"name":..., "value":...}]` or `[[name, value]]`) |
| `column_order` | optional list of column names; controls the order used for `DATA1..` |
| `output_dir` | required, created when missing; relative paths resolve against the process cwd |
| `base_name` | optional, default `<master stem>-render` |
| `options.overwrite` | default `false`: any existing target (JPG or PSD) raises `FileExistsError` before writing |
| `options.save_psd` | default `true`: write `<base>.psd` (layered, verified) alongside JPGs |
| `options.photo_adjust` | `fit`: `cover` (default) or `whole`; `zoom` 0.2–5.0; `pan_x`/`pan_y` −0.5–0.5; `rotation` degrees |
| `options.text_adjust` | per layer key (`NAMA`, `DATA1`, layer name…): `size` percent 20–300, `dx`, `dy` px |
| `options.font_overrides` | PostScript font name → font file, tried before the installed-font catalog |
| `options.quality` | JPEG quality, default 95 (clamped 60–100) |

## Result

```json
{
  "ok": true, "status": "OK", "files": ["D:/.../base-front.jpg", "D:/.../base-back.jpg"],
  "all_files": ["D:/.../base-front.jpg", "D:/.../base-back.jpg", "D:/.../base.psd"],
  "psd": {"path": "D:/.../base.psd", "bytes": 2749240, "width": 900, "height": 500,
          "layers": 20, "dux_layers": ["DUX - NAMA", "DUX - render"],
          "verified": true, "fast_preview": true, "composite_diff": 0.01},
  "reason": "", "master": {"width": 900, "height": 500, "text_layers": ["NAMA", "DATA1"], "artboards": 2},
  "sides": {"front": "D:/.../base-front.jpg", "back": "D:/.../base-back.jpg"},
  "outputs": [{"side": "front", "path": "D:/.../base-front.jpg", "width": 450, "height": 500, "bytes": 366754}],
  "warnings": [], "notes": ["teks 'NAMA' <- kolom 'NAMA' ('Adinda')"],
  "photo": {"source": "D:/.../FOTO.jpg", "applied": true, "region": [300, 420, 900, 1150]},
  "duration_ms": 812
}
```

* `files` — exported JPG paths in export order (`sides` maps side → path).
* `all_files` — JPG paths + the layered PSD path when `save_psd` is true.
* `psd` — `path`, byte size, canvas size, total layer count, `dux_layers` names, `verified`
  (reopened with psd-tools), `fast_preview` (preview encoded from the working composite instead of
  a second composite inside `psd.save`), and `composite_diff` (mean abs diff between the working
  composite and the reopened PSD preview; > 2.0 adds a `Perlu QC` warning).
* `master` — required keys `width`, `height`, `text_layers` (editable layers found, document order),
  `artboards` (count); extras: `artboard_names`, `mapping` (layer → column).
* `warnings` — every item flips `status` to `Perlu QC` (exit 3); `reason` is `"; ".join(warnings)`.
* `notes` — informational only (mapping applied, shrink applied, stroke emulated, raster layer saved).
* On error: `{"ok": false, "status": "Error", "files": [], "reason": "Type: message", "error": {...}}`.

## Pipeline

1. **Open** master with `PSDImage.open`; read size, colour mode (non-RGB → warning).
2. **Text discovery** — type layers (`kind == "type"`, visible) whose name is `JUDUL`, `NAMA`,
   `DATA<n>` or matches a `columns` key case-insensitively.
3. **Mapping** — exact column/layer name match first; `NAMA` falls back to a column containing
   `nama`/`name` (exact `nama`/`name` preferred); `DATA1..DATA<n>` take the remaining non-name
   columns in `column_order`. Empty values leave the original PSD text untouched.
4. **Text spec** (best effort from `engine_dict` / `layer.transform`): font PostScript name
   (`font_names[0]`), point size × `|d|` of the transform, fill colour (`FillColor.Values` =
   alpha,r,g,b), paragraph alignment, tracking, leading, `FontCaps == 2`. Caveats become warnings:
   multiple style runs, `HorizontalScale != 1`, x/y scale mismatch, skew/rotation, faux bold/italic.
5. **Text redraw** — each changed value is drawn on its own transparent canvas with the installed
   font (catalog from `%WINDIR%\Fonts` + `%LOCALAPPDATA%\Microsoft\Windows\Fonts`; fallback chain
   Arial Bold → Arial → Segoe UI → Calibri → Tahoma → Verdana → DejaVu Sans). Ink box is aligned
   inside the PSD layer bbox; font shrinks only when the value does not fit (warning). An enabled
   `Stroke` effect on the layer/ancestor group is emulated as a Pillow outline (recorded in `notes`);
   other effects → warning. The ink crop is inserted as a visible `PixelLayer` named
   `DUX - <layer>` into the **same parent** just above the original, then the original type layer is
   hidden. Z-order/group masks are preserved; the original editable type layer still exists in the
   PSD but hidden (its text engine data is not rewritten).
6. **Photo** — target = group matching `foto\d*` (first smart-object descendant), else first smart
   object with a sane bbox. Region = first non-empty, non-trivial box of FOTO group bbox →
   smart-object bbox → smart-object `transform_box`, clipped to canvas and the artboard holding the
   target. A box covering ≥ 90 % of the canvas is rejected. With a valid region placeholder smart
   objects and `DUX - *` children are hidden and a `PixelLayer` named `DUX - render` is inserted
   above the smart object in the same parent. With no usable region the photo is skipped and a
   warning → `Perlu QC`. For JPEG sources in a valid region, Pillow `draft("RGB", region*2*zoom)`
   decodes a reduced draft (2× region margin, up to 8× zoom) instead of the full camera image.
7. **Composite** — `psd.composite()` on the modified tree (one composite per card). With `save_psd`:
   - target list (JPGs + `<base>.psd`) checked for overwrite before anything is written;
   - for 8-bit RGB masters the working composite is encoded into the PSD merged-image preview via
     `numpy_io.encode_image_data`, then `_updated = False` so `psd.save()` skips its own expensive
     `_update_preview()` (the single biggest cost on large masters); other modes fall back to
     normal `psd.save()`;
   - tree saved atomically via `psd.save(tmp)` → reopened with `PSDImage.open(tmp)` → size, layer
     names and stored preview checked → `os.replace(tmp, <base>.psd)`;
   - reopened preview is compared with the working composite; if `mean|diff| > 2.0` a warning
     is added; otherwise JPGs are cropped/exported from that preview so PSD and JPG match.
   - `--batch` reuses one `RenderContext`: parsed masters cached by path + size/mtime and
     deep-cloned per card, plus one shared `FontCatalog`.
8. **Export** — artboards (`kind == "artboard"`, top level) are cropped from the composite;
   order: explicit `depan`/`front` first, `belakang`/`back` second, rest by position, else the
   artboard holding the photo region first. Sides `front`, `back`, `extra_3`… → files
   `<base>-front.jpg`, `<base>-back.jpg`, `<base>-extra_3.jpg`. No artboards → `<base>.jpg`
   (side `card`). Each file is written to a sibling temp, renamed with `os.replace`, then reopened
   with Pillow to verify format/size. PSD is `<base>.psd` (full canvas, all artboards inside).

## Supported / not supported

Supported: pixel/shape/group layers, masks, adjustment layers, smart-object placeholders, artboards,
editable text (`JUDUL`/`NAMA`/`DATA<n>`/column-named), group masks on the FOTO group, one emulated
`Stroke` effect for redrawn text, photo cover/whole/zoom/pan/rotation, overwrite guard, atomic writes,
layered PSD output with hidden-original + `DUX - <layer>` raster text layers and `DUX - render`
photo layer, PSD reopen + composite verification.

Not supported (becomes `Perlu QC` or exit 2):
* patching PSD text engine data so redrawn text stays editable in Photoshop — redrawn text is a
  visible raster pixel layer above the hidden original; use the original layer if text editing in
  Photoshop is needed;
* redrawing text with multiple styles, skew/rotation, horizontal scale ≠ 1, faux bold/italic → warning;
* layer/group effects other than a single `Stroke` → warning (lost for the redrawn text);
* masters where the FOTO region is empty or covers (almost) the whole canvas → photo skipped + warning;
* layer effects that need `scikit-image` (not installed) → `psd.composite()` error (exit 2);
* PNG output, PSB output.

## Verified on this machine (2026-12-27)

`py -3 dux_render.py --self-test` → exit 0, **7/7 cases passed** (66 checks in 6 I/O cases + 7 unit checks):

| case | master | expect | result |
| --- | --- | --- | --- |
| `real_plw001` | `PLAKAT/WISUDA/PLW-001.psd` + `DUX/_internal/assets/front.png`, column `"2025 - 2026": "2026 - 2027"` | exit 3 (FOTO region unusable) | JPG 1299×1772; layered PSD 1299×1772, 2.75 MB, `DUX - 2025 - 2026` visible, original `2025 - 2026` hidden, reopened composite diff 0.01, PSD vs JPG mean diff 0.59; photo skipped (FOTO bbox zero), white 7 px outline emulated |
| `synthetic_foto` | generated 800×600 PSD with `FOTO` group (450,60,760,540) | exit 0 | JPG + PSD, `DUX - render` visible, photo applied (mean diff > 5 in region), PSD vs JPG mean diff < 2 |
| `overwrite_guard` | same target, `overwrite` omitted | exit 2 | `FileExistsError`, no file touched (JPG or PSD) |
| `synthetic_artboards` | generated 900×500 PSD, artboards `depan`/`belakang`, `FOTO` in `depan` | exit 0 | `selftest-ab-front.jpg` + `selftest-ab-back.jpg` 450×500 + one 900×500 layered PSD; PSD crops match both JPGs |
| `real_adjustments` | `MASTER/default_adjustments.psd`, no text, no FOTO, no photo | exit 0 | JPG 2953×4488 + layered PSD 2953×4488, verified |
| `batch_mode` | two cards on `synthetic_foto.psd` via `--batch` | exit 0 | 2 JSONL results, both OK, both PSD verified, `DUX - render` present, fast preview used |
| `mapping_rules` | pure function | — | exact match, `NAMA` fallback, `DATA1..` sequencing, empty values skipped |

Known caveats on the real PSDs:
* Performance measured on `PLW-001.psd` (3 cards, same master, 1299×1772, Win11/Python 3.13):
  before v1.2 a single card took **7.31 s**; v1.2 single card **4.49 s** (~1.6×) and 3-card batch
  **11.70 s** (~1.9× vs 3 serial v1.1 calls), because `psd.save()`'s internal preview composite and
  the second reopened composite were removed. A 12 MP JPEG test photo rendered through
  `synthetic_foto.psd` in **1.59 s** (`draft` decode) with `status OK`.
* `PLW-001.psd` is not a DUX master: no artboards, `FOTO` group + smart object `XL` have zero
  bbox (placeholder PNG is fully transparent), so the photo is **not** applied; the outputs are the
  poster composite with redrawn text. Its `REDAKSI SEKOLAH` group carries a 7 px white `Stroke`
  effect; that is emulated for redrawn text, but outline/shadow offsets may differ from Photoshop by
  a pixel or two.
* No PSD with real `artboard` layers exists on this machine — the artboard path is covered only by
  a psd-tools-generated PSD (`ARTBOARD_DATA1` injected); Photoshop-authored artboards are untested.
* Not exercised on a canonical DUX master (`JUDUL`/`NAMA`/`DATA1..` + 2 artboards + FOTO smart
  object): none is available here. Mapping/redraw rules are covered by unit case `mapping_rules`
  and the PLW-001 column-named layer.
