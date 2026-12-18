"""Read-only Rust parity checks; run from any directory with Python."""
import json
import re
import unittest
from pathlib import Path
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
RUST = ROOT.parent / 'bmachine-rs'
ASSETS = ROOT / 'src/BMachine.UI/Assets/Icons'


def rust_catalog():
    registry = (RUST / 'src/icons.rs').read_text(encoding='utf-8')
    names_block = registry.split('pub const ALL_ICON_NAMES:')[1].split('];')[0]
    names_block = re.sub(r'//[^\n]*', '', names_block)
    names = re.findall(r'"([a-z0-9-]+)"', names_block)
    packs = re.findall(r'\("([a-z]+)", "([^"]+)"\)', registry.split('pub const PACKS:')[1].split('];')[0])
    data = (RUST / 'src/icons_data.rs').read_text(encoding='utf-8')
    paths = {}
    for pack, block in re.findall(r'"([a-z]+)" => match name \{(.*?)\n        \},', data, re.S):
        paths[pack] = dict(re.findall(r'"([a-z0-9-]+)" => Some\("([^"]+)"\)', block))
    return names, packs, paths


class SettingsCatalogParity(unittest.TestCase):
    def test_entire_rust_catalog_and_fallback_paths_are_preserved(self):
        file = ASSETS / 'RustIconCatalog.json'
        self.assertTrue(file.exists(), 'Rust catalog has not been ported')
        catalog = json.loads(file.read_text(encoding='utf-8'))
        names, packs, paths = rust_catalog()
        self.assertEqual(names, catalog['Names'])
        self.assertEqual([p for p, _ in packs], [p['Id'] for p in catalog['Packs']])
        self.assertEqual(len(names) * len(packs), len(catalog['Icons']))
        self.assertEqual(len(catalog['Icons']), len({i['Key'] for i in catalog['Icons']}))
        mapping = json.loads((RUST / 'tools/icons-mapping.json').read_text(encoding='utf-8'))['map']
        for icon in catalog['Icons']:
            pack, name = icon['Pack'], icon['Name']
            self.assertEqual(paths[pack].get(name, paths['lucide'][name]), icon['Path'])
            self.assertEqual(name not in paths[pack], icon['IsFallback'])
            self.assertEqual(mapping[name].get(pack), icon['Source'])
            self.assertEqual(pack in ('phosphor', 'material') or name.endswith('-filled'), icon['IsFilled'])
        print(f'PARITY: {len(names)} names x {len(packs)} packs = {len(catalog["Icons"])}; {sum(i["IsFallback"] for i in catalog["Icons"])} Lucide fallbacks')

    def test_group_headers_do_not_add_or_reorder_selectable_panels(self):
        doc = ET.parse(ROOT / 'src/BMachine.UI/Views/SettingsView.axaml')
        ns = {'a': 'https://github.com/avaloniaui'}
        name_key = '{http://schemas.microsoft.com/winfx/2006/xaml}Name'
        menu = next(e for e in doc.iter() if e.get(name_key) == 'SettingsSectionList')
        items = menu.findall('a:ListBoxItem', ns)
        self.assertEqual(['SettingsItem' + n for n in ['General', 'Appearance', 'Account', 'Extensions', 'ScriptManager', 'Paths', 'About']], [i.get(name_key) for i in items])
        headers = [i.get('Tag') for i in items if i.get('Tag')]
        self.assertEqual(['APLIKASI', 'AKUN', 'SKRIP & FILE', 'INFO'], headers)
        self.assertEqual('{Binding SelectedMenuIndex}', menu.get('SelectedIndex'))
        self.assertEqual('{Binding !IsMobileContentOpen}', menu.get('IsHitTestVisible'))


if __name__ == '__main__':
    unittest.main()
