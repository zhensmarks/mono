# DuxRender — direct DUX-style JPG renderer (no Photoshop)

`dux_render.py` renders a master PSD straight to JPG with **psd-tools + Pillow**:
composite the PSD, optionally drop a photo into the `FOTO` region, optionally redraw
the editable text layers from data columns, export JPG q95 (4:4:4, 300 dpi).
Nothing is written back to the PSD, nothing is committed, no Photoshop / COM / JSX.

Adapted as a pragmatic subset of DUX's preview pipeline (see
`Temp/re/dater/findings/06_dux_direct_render.md` §3–§7, §8.3). Public psd-tools APIs only.

## Runtime

System Python 3.13 (`py -3`), verified with Pillow 11.3.0 + psd-tools 1.23.0 + numpy 2.2.6.
`scipy` / `scikit-image` are **not** installed here: masters that need them for layer
effects make `psd.composite()` raise, which is reported as an error (exit 2).

## CLI

```bash
py -3 dux_render.py --request req.json --result res.json
py -3 dux_render.py --self-test [--self-test-dir DIR] [--self-test-master PSD] [--self-test-photo IMG]
```

Exit codes: `0` = OK, `3` = Perlu QC (JPG files exist — read `warnings` / `reason`), `2` = error
(`res.json` still written with `ok:false` + `error`).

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
| `options.overwrite` | default `false`: an existing target raises `FileExistsError` before any file is written |
| `options.photo_adjust` | `fit`: `cover` (default, fills the region) or `whole`; `zoom` 0.2–5.0; `pan_x`/`pan_y` −0.5–0.5 of region size; `rotation` degrees |
| `options.text_adjust` | per layer key (`NAMA`, `DATA1`, layer name…): `size` percent 20–300, `dx`, `dy` px |
| `options.font_overrides` | PostScript font name → font file, tried before the installed-font catalog |
| `options.quality` | JPEG quality, default 95 (clamped 60–100) |

## Result

```json
{
  "ok": true, "status": "OK", "files": ["D:/.../base-front.jpg", "D:/.../base-back.jpg"],
  "reason": "", "master": {"width": 1299, "height": 1772, "text_layers": ["NAMA", "DATA1"], "artboards": 2},
  "sides": {"front": "...", "back": "..."},
  "outputs": [{"side": "front", "path": "...", "width": 1240, "height": 1754, "bytes": 366754}],
  "warnings": [], "notes": ["teks 'NAMA' <- kolom 'NAMA' ('Adinda')"],
  "photo": {"source": "D:/.../FOTO.jpg", "applied": true, "region": [300, 420, 900, 1150]},
  "duration_ms": 812
}
```

* `files` — list of exported JPG paths in export order (`sides` maps side → path).
* `master` — required keys `width`, `height`, `text_layers` (editable layers found, document order),
  `artboards` (count); extras: `artboard_names`, `mapping` (layer → column).
* `warnings` — every item flips `status` to `Perlu QC` (exit 3); `reason` is `"; ".join(warnings)`.
* `notes` — informational only (mapping applied, shrink applied, stroke emulated).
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
   alpha,r,g,b), paragraph alignment, tracking, leading, `FontCaps == 2`.
   Caveats become warnings: multiple style runs, `HorizontalScale != 1`, x/y scale mismatch,
   skew/rotation, faux bold/italic.
5. **Text redraw** — the layer's cached raster is hidden and the value is drawn in a Pillow
   RGBA layer with the installed font (catalog from `%WINDIR%\Fonts` +
   `%LOCALAPPDATA%\Microsoft\Windows\Fonts`, indexed by PostScript/full/family name and file
   stem; temp-file cache `dux_render_fontcache_v1.json`), fallback chain
   Arial Bold → Arial → Segoe UI → Calibri → Tahoma → Verdana → DejaVu Sans.
   Ink box is aligned inside the PSD layer bbox per alignment; the font is shrunk only when the
   value does not fit (warning). An explicit `text_adjust[..].size` disables the shrink and the
   overflow is reported as a warning instead. An enabled `Stroke` effect on the layer or an ancestor group is
   emulated as a Pillow outline (`stroke_width`), recorded in `notes`; all other effects are
   reported as warnings.
6. **Photo** — target = group matching `foto\d*` (with its first smart-object descendant), else
   the first smart object with a sane bbox. Region = first non-empty, non-trivial box of:
   FOTO group bbox → smart-object bbox → smart-object `transform_box`, clipped to the canvas and
   to the artboard that holds the target. A box covering ≥ 90 % of the canvas is rejected.
   With a valid region the placeholder smart objects (and `DUX - *` children) are hidden and a
   `PixelLayer.frompil` is inserted above the smart object inside the same parent, so the photo
   is composited in the PSD's own z-order and inherits the group mask. With no usable region
   the photo is skipped, the plain master composite is exported, and a warning → `Perlu QC`.
7. **Composite** — `psd.composite()` (the modified in-memory tree), redrawn text composited on
   top, alpha flattened on white for JPEG.
8. **Export** — artboards (`kind == "artboard"`, top level) are cropped from the composite;
   order: explicit `depan`/`front` first, `belakang`/`back` second, rest by position, else the
   artboard holding the photo region first. Sides `front`, `back`, `extra_3`… → files
   `<base>-front.jpg`, `<base>-back.jpg`, `<base>-extra_3.jpg`. No artboards → `<base>.jpg`
   (side `card`). Each file is written to `.<name>.<token>.tmp` in the target folder, renamed with
   `os.replace`, then reopened with Pillow to verify format/size.

## Supported / not supported

Supported: pixel/shape/group layers, masks, adjustment layers, smart-object placeholders, artboards,
editable text (`JUDUL`/`NAMA`/`DATA<n>`/column-named), group masks on the FOTO group, one emulated
`Stroke` effect for redrawn text, photo cover/whole/zoom/pan/rotation, overwrite guard, atomic writes.

Not supported (becomes `Perlu QC` or exit 2):
* redrawing text with multiple styles, skew/rotation, horizontal scale ≠ 1, faux bold/italic → warning;
* layer/group effects other than a single `Stroke` → warning (they are lost for the redrawn text);
* masters where the FOTO region is empty or covers (almost) the whole canvas → photo skipped + warning;
* layer effects that need `scikit-image` (not installed) → `psd.composite()` error (exit 2);
* PSD writing (no `.psd` output by design), PNG output, PSB output.

## Verified on this machine (2026-12-27)

`py -3 dux_render.py --self-test` → exit 0, 6/6 cases passed:

| case | master | expect | result |
| --- | --- | --- | --- |
| `real_plw001` | `PLAKAT/WISUDA/PLW-001.psd` + `DUX/_internal/assets/front.png`, column `"2025 - 2026": "2026 - 2027"` | exit 3 (FOTO region unusable) | JPG 1299×1772, 410 542 B, text redrawn at the PSD bbox (teal ink bbox 450–854 × 1466–1503 vs original 449–854 × 1466–1503), white 7 px outline emulated, photo skipped, warning present |
| `synthetic_foto` | generated 800×600 PSD with `FOTO` group (450,60,760,540) | exit 0 | JPG 800×600, 79 449 B, photo applied in region (mean |diff| 70.8 inside, 0.53 outside) |
| `overwrite_guard` | same target, `overwrite` omitted | exit 2 | `FileExistsError`, no file touched |
| `synthetic_artboards` | generated 900×500 PSD, artboards `depan`/`belakang`, `FOTO` in `depan` | exit 0 | `selftest-ab-front.jpg` + `selftest-ab-back.jpg`, both 450×500 |
| `real_adjustments` | `MASTER/default_adjustments.psd`, no text, no FOTO, no photo | exit 0 | JPG 2953×4488, 363 875 B |
| `mapping_rules` | pure function | — | exact match, `NAMA` fallback, `DATA1..` sequencing, empty values skipped |

Known caveats on the real PSDs:
* `PLW-001.psd` is not a DUX master: no artboards, `FOTO` group + smart object `XL` have zero
  bbox (placeholder PNG is fully transparent), so the photo is **not** applied; the JPG is the
  poster composite with redrawn text. Its `REDAKSI SEKOLAH` group carries a 7 px white `Stroke`
  effect; that is emulated for redrawn text, but the text layer's own outline/shadow offsets may
  differ from Photoshop by a pixel or two.
* No PSD with real `artboard` layers exists on this machine — the artboard path is covered only by
  a psd-tools-generated PSD (`ARTBOARD_DATA1` injected); Photoshop-authored artboards are untested.
* Not exercised on a canonical DUX master (`JUDUL`/`NAMA`/`DATA1..` + 2 artboards + FOTO smart
  object): none is available here. The mapping and redraw rules are covered by unit case
  `mapping_rules` and by the PLW-001 column-named layer.