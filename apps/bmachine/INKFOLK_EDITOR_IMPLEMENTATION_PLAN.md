# Inkfolk editor — rencana fondasi untuk persetujuan

Task: `t_268d69f6`. Status: menunggu persetujuan Lead/abeng sebelum kode aplikasi diubah.

## Temuan sumber nyata

- Upstream diklon di `apps/bmachine/obj/t_268d69f6/inkfolk-upstream`.
- `git ls-remote` menghasilkan HEAD `e93ce53ed09f4bbb6ed82edd0debbf25ff87ef36`.
- `packages/avatars/package.json` menyatakan versi `1.1.0`, lisensi MIT.
- `lib/generate.ts` menghasilkan SVG lewat `createAvatar`, tidak memerlukan browser untuk menggambar. Dependensi inti: hash, illustrations, styles, studio, clay, doodle.
- `queryFor` memakai `URLSearchParams`. Embedded engine perlu implementasi kompatibel atau shim terbatas yang diuji terhadap Node. Jangan mengubah algoritma renderer/artwork.
- Motion default mengikuti `info.animated`, bernilai true pada keenam style. Semua operasi wajib mengirim `motion:false`.
- Metadata `styles` memuat pilihan traits, palette, dan nama Folks/Ink/Studio/Clay/Doodle/Pop; gunakan metadata ini, jangan buat pilihan fiktif.
- Picker saat ini mendecode 33 bitmap penuh dengan `new Bitmap(stream)`. Upload juga decode penuh dan exception ditelan.
- `SettingsView.OpenAvatarSelection` membuat VM tanpa nama/config. Event Save hanya menulis `AvatarSource`.
- `SettingsViewModel.OnAvatarSourceChanged` menulis `User.Avatar`, mengirim pesan, dan mendecode penuh. Dashboard juga mendecode penuh. Stream resource tidak selalu dibuang.
- DESIGN_SYSTEM.md dan picker/persistence telah dibaca. Banyak file produksi sudah dirty; tidak boleh reset/stash atau mengganti kerja lain.

## Rancangan yang diminta persetujuan

### 1. Renderer offline asli

Pilihan utama: paket Jint core terpin versi stabil kompatibel .NET 8; jalankan bundle JS dari renderer asli Inkfolk. Tidak memasang Jint.Browser, Node server, Next, WebView, CLR access, network, atau module loader saat runtime.

Node/esbuild hanya tooling pengembang untuk membundel TypeScript; hasil JS dan lisensi disertakan sebagai resource. Pengguna akhir tidak membutuhkan Node. Simpan provenance SHA upstream, versi, langkah bundle dan checksum.

Spike pertama harus membuktikan engine menjalankan semua enam style dan output identik dengan renderer upstream pada Node. Batas awal yang diuji: heap eksekusi 16 MiB, deadline 2 detik, batas statement/rekursi, input seed 128 karakter, output SVG maksimum 512 KiB. Batas ini belum klaim measured RAM total.

`URLSearchParams` shim harus meniru encoding form-urlencoded, urutan insertion dan `set` yang digunakan renderer; paritas diuji dengan seed Unicode/punctuation. Jika dukungan engine atau memori tidak memadai, laporkan hasil nyata dan minta keputusan alternatif API, bukan mengganti renderer dengan lookalike.

Rasterisasi SVG memakai jalur offline dari dependency yang sudah ada (`Magick.NET`) jika spike membuktikan tidak memanggil delegate eksternal dan output keenam style benar. Jika jalur ini gagal/terlalu berat, pilih rasterizer SVG native kompatibel setelah review; jangan diam-diam memakai browser.

### 2. State picker dan UI native

- Tambah model settings immutable/versioned berisi seed, style, shape, background, traits, flip/rotate/scale sesuai dukungan renderer.
- VM menerima nama pengguna dan sumber committed. Nama menjadi seed pertama; sumber generated mengembalikan config terakhir.
- Enam pilihan style berbasis metadata asli. Editor traits dinamis, background/shape, reset dan randomize; semua input divalidasi.
- Debounce 250 ms. Satu render aktif per picker, satu snapshot pending terbaru. Generation id dan cancellation mencegah stale result.
- Save nonaktif selama preview belum sesuai snapshot terbaru, invalid, atau gagal. Save menghasilkan sumber committed; Cancel tidak menulis file/DB dan tidak menimpa avatar sebelumnya.
- Upload tetap memakai StorageProvider dan menyimpan sumber asli, bukan thumbnail.
- Layout responsive memakai token desain. Gallery legacy tetap kompatibel sebagai pilihan tambahan; jangan decode 33 gambar 512 px penuh.

### 3. Persistence additive tanpa migrasi destruktif

Pertahankan `default`, `preset:<filename>` dan `custom:<path>` apa adanya. Tambah sumber generated versioned yang menunjuk artefak PNG dan config dalam direktori data aplikasi. PNG/config dibuat sebagai satu artefak konsisten dengan penulisan temp dan atomic rename sebelum `User.Avatar` diganti; sumber committed lama tidak ditimpa saat Save gagal.

Resolver bersama membaca generated PNG/config untuk reopen/settings/dashboard. Config tidak bergantung layanan internet; restart menggunakan gambar yang sudah disimpan, tidak wajib menjalankan renderer.

Jangan menambahkan penulisan seed per-keystroke ke database. Save event ditangani hanya setelah persist gambar/config berhasil. Jangan mengubah penulisan nama/pengaturan unrelated.

### 4. Ownership dan batas decoded images

- Preview generated/upload maksimum 256 px pada sisi terpanjang; thumbnail legacy maksimum 80 px dan lazy bila layak. Dashboard/settings maksimum 128 px.
- Jangan global-cache bitmap/generated history. Picker memiliki sendiri preview dan thumbnail; resolver settings/dashboard membuat bitmap milik masing-masing host.
- Saat mengganti gambar: lepaskan binding/reference lama sebelum dispose bitmap yang benar-benar dimiliki. Jangan membuang bitmap yang masih direferensikan consumer lain.
- Tutup picker: batalkan CTS, tunggu/lepaskan worker secara aman, buang preview/thumbnail dan engine; jangan dispose CTS saat task masih melakukan registrasi token.
- Upload tidak mengubah file asli. Tambah batas file/input dan jalur decode-to-size yang diuji, bukan hanya resize setelah decode penuh.

## Tahap kerja dan acceptance checkpoint

1. Spike engine + rasterizer di `obj/t_268d69f6`: keenam style, paritas asli, motion off, validation, resource limits. Review hasil sebelum integrasi jika pilihan utama gagal.
2. Model/resolver generated + render service + tes determinisme/different seed/traits/style switches/validation. Pertahankan semua format lama.
3. Integrasi VM/UI + Save/Cancel/reopen + debounce/stale-result + ownership/disposal tests. Perbarui tes gallery hanya untuk perilaku yang memang berubah.
4. Audit decode settings/dashboard dan repeat-edit/open-close workload pada proses tes nyata. Rekam baseline, warmup, jumlah operasi, working set/private bytes, decoded bounds dan keterbatasan.
5. Full RegressionTests, Release SelfContained=false, screenshot picker headless dari view asli, inspect screenshot, handoff implementation result, request review.

## Verifikasi wajib saat implementasi

Dari `apps/bmachine`:

- `dotnet test tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj --logger "trx;LogFileName=inkfolk.trx"`
- `dotnet build src/BMachine.App/BMachine.App.csproj -c Release -p:SelfContained=false`
- `git -c core.whitespace=cr-at-eol diff --check` pada file yang berubah oleh task.

Jika lock: output/intermediate hanya di `bin/t_268d69f6` dan `obj/t_268d69f6`, bukan sibling obj-foo; jangan menghentikan proses harian.

Artefak final `INKFOLK_EDITOR_IMPLEMENTATION_RESULT.md` harus berisi perintah sebenarnya, total tes tepat dari output, memory log, screenshot dan batas verifikasi. Belum ada klaim build/tests/memory atau UI sukses pada tahap rencana.

## Batas operasional

Tidak publish/install/restart, tidak membuka/fokus/menggerakkan GUI harian atau Photoshop. Reviewer independen `t_24874797` dapat menilai rancangan. Scope persetujuan: penambahan embedded JS engine, bundling renderer MIT, format generated persistence additive, dan penggantian ownership/decode picker/settings/dashboard seperti di atas.
