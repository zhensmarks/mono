"""Offline Inkfolk bundle contract. Run with python (Pillow required)."""
import hashlib
import json
import unittest
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / 'src/BMachine.UI/Assets/Avatars'

class InkfolkAssetsTests(unittest.TestCase):
    def test_collection_is_large_unique_and_matches_manifest(self):
        files = sorted(ASSETS.glob('*.png'))
        self.assertGreaterEqual(len(files), 24)
        manifest = json.loads((ASSETS / 'inkfolk-manifest.json').read_text(encoding='utf-8'))
        entries = manifest['portraits']
        self.assertEqual({p.name for p in files}, {p['filename'] for p in entries})
        self.assertEqual(len(entries), len(files))
        hashes, pixels = set(), set()
        for entry in entries:
            path = ASSETS / entry['filename']
            digest = hashlib.sha256(path.read_bytes()).hexdigest()
            self.assertEqual(entry['sha256'], digest)
            hashes.add(digest)
            with Image.open(path) as image:
                self.assertEqual(image.format, 'PNG')
                self.assertEqual(image.size, (512, 512))
                pixels.add(hashlib.sha256(image.convert('RGBA').tobytes()).hexdigest())
            self.assertEqual(entry['style'], 'ink')
            self.assertEqual(entry['license'], 'MIT')
            if entry['filename'] != 'avatar_ink.png':
                self.assertEqual(entry['download_http_status'], 200)
                self.assertTrue(entry['source_url'].startswith('https://ink-folk.vercel.app/api/v1/ink/png?'))
                self.assertNotEqual(digest, manifest['legacy_sha256'][entry['filename']] if entry['filename'] in manifest['legacy_sha256'] else '')
        self.assertEqual(len(hashes), len(files))
        self.assertEqual(len(pixels), len(files))
        self.assertEqual(manifest['default'], 'avatar_ink.png')
        self.assertEqual(next(e['sha256'] for e in entries if e['filename'] == manifest['default']), manifest['retained_default_sha256'])
        for index in range(1, 21):
            self.assertIn(f'avatar_{index:02}.png', {p.name for p in files})
        self.assertIn('Copyright (c) 2026 mdanassaif (Inkfolk)', (ASSETS / 'INKFOLK-LICENSE.txt').read_text(encoding='utf-8'))

    def test_picker_catalog_covers_only_new_bundle(self):
        source = (ROOT / 'src/BMachine.UI/ViewModels/AvatarSelectionViewModel.cs').read_text(encoding='utf-8')
        self.assertIn('new[] { "avatar_ink.png" }', source)
        self.assertIn('Enumerable.Range(1, 32)', source)
        self.assertIn('HashSet<string>(StringComparer.OrdinalIgnoreCase)', source)
        self.assertNotIn('Directory.GetFiles', source)
        self.assertNotIn('SearchOption.AllDirectories', source)
        self.assertNotIn('BMachine.App\", \"BMachine', source)

if __name__ == '__main__':
    unittest.main(verbosity=2)
