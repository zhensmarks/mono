"""Derive bounded native atlas from upstream toggle.js (MIT).
Usage: python derive.py PATH_TO_UPSTREAM_CHECKOUT
Requires Pillow. Output cells preserve all painted pixels and original placement.
"""
import base64
import io
import json
from pathlib import Path
import re
import sys
from PIL import Image

source = Path(sys.argv[1])
output = Path(__file__).parent
text = (source / 'toggle/toggle.js').read_text(encoding='utf-8')
match = re.search(r'data:image/[^;]+;base64,([A-Za-z0-9+/=]+)', text)
assert match is not None, 'Missing upstream encoded atlas'
encoded = match.group(1)
original = Image.open(io.BytesIO(base64.b64decode(encoded))).convert('RGBA')
assert original.size == (2400, 1950), original.size
# Native 44 DIP track paints 61.12 DIP wide; 128px covers a 2x display.
# Do not ship/decode the original 18.72 MB atlas in the application.
w, h = 128, 139
atlas = Image.new('RGBA', (w * 8, h * 6))
for index in range(43):
    x, y = index % 8 * 300, index // 8 * 325
    frame = original.crop((x, y, x + 300, y + 325)).resize((w, h), Image.Resampling.LANCZOS)
    atlas.paste(frame, (index % 8 * w, index // 8 * h))
    if index in (0, 42):
        frame.save(output / f'{index:02}.png', optimize=True)
atlas.save(output / 'atlas.png', optimize=True)
(output / 'LICENSE.txt').write_text((source / 'LICENSE').read_text(encoding='utf-8'), encoding='utf-8')
manifest = {
    'upstream': 'sakuga-vfx/toggle/toggle.js',
    'copyright': '2026 Justin Finkelman', 'license': 'MIT',
    'frames': 43, 'fps': 30, 'columns': 8, 'rows': 6,
    'original_cell': [300, 325], 'derived_cell': [w, h],
    'on': list(range(43)), 'off': list(range(11, -1, -1)),
    'placement': 'canvas 150x162.5 relative to track 108x54; center offset (0,-34.35)',
    'maximum_atlas_rgba_bytes': w * h * 48 * 4,
    'maximum_endpoint_rgba_bytes': w * h * 2 * 4,
    'png_bytes': {p.name: p.stat().st_size for p in output.glob('*.png')}
}
(output / 'manifest.json').write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8')
print(json.dumps(manifest, indent=2))
