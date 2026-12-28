"""Import the committed Rust registry, not upstream package downloads.
Run after changing bmachine-rs icon sources; then run RustIconResourceGenerator.
"""
import importlib.util
import json
from pathlib import Path
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('parity', ROOT / 'tests/settings_catalog_parity.py')
assert spec is not None and spec.loader is not None
parity = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parity)
names, packs, paths = parity.rust_catalog()
mapping = json.loads((parity.RUST / 'tools/icons-mapping.json').read_text(encoding='utf-8'))['map']
icons = []
for pack, display in packs:
    for name in names:
        icons.append(dict(Key=f'RustIcon:{pack}:{name}', Pack=pack, Name=name,
                          Path=paths[pack].get(name, paths['lucide'][name]),
                          IsFallback=name not in paths[pack], Source=mapping[name].get(pack),
                          IsFilled=pack in ('phosphor', 'material') or name.endswith('-filled')))
folder = ROOT / 'src/BMachine.UI/Assets/Icons'
folder.mkdir(parents=True, exist_ok=True)
(folder / 'RustIconCatalog.json').write_text(json.dumps(dict(
    Attribution='Imported verbatim from bmachine-rs/src/icons_data.rs: Hairline 0.1.0 MIT; Lucide 1.82.0 ISC; Tabler 3.53.0 MIT; Phosphor 2.1.1 MIT; Heroicons 2.2.0 MIT; Feather 4.29.2 MIT; Material Symbols 0.49.0 Apache-2.0. Missing equivalents use the committed Lucide fallback.',
    Names=names, Packs=[dict(Id=p, DisplayName=d) for p, d in packs], Icons=icons), indent=2), encoding='utf-8')
legacy = ET.parse(ROOT / 'src/BMachine.UI/Styles/TablerIcons.axaml')
legacy_keys = [e.get('{http://schemas.microsoft.com/winfx/2006/xaml}Key') for e in legacy.iter() if e.tag.endswith('StreamGeometry')]
(folder / 'LegacyIconKeys.json').write_text(json.dumps(legacy_keys, indent=2), encoding='utf-8')
print(f'Imported {len(names)} names, {len(packs)} packs, {len(icons)} paths; {len([i for i in icons if i["IsFallback"]])} fallbacks; {len(legacy_keys)} legacy keys')
