# Inkfolk editor — review independen integrasi, RAM, persistensi, keamanan

Reviewer: `reviewer` (task `t_24874797`) · implementasi: `t_268d69f6`
Lingkup: read-only. Tidak ada file produksi yang diubah, tidak ada GUI dijalankan.
Dokumen acuan: `INKFOLK_EDITOR_CODING_HANDOFF.md`, `INKFOLK_EDITOR_IMPLEMENTATION_PLAN.md`.

## Keputusan

**SETUJU DENGAN SYARAT** untuk fondasi (embedded Jint core + renderer asli, Magick.NET sebagai rasterizer, persistensi generated yang additive, penggantian ownership/decode).

Alasan singkat: jalur yang dipilih sudah saya buktikan sendiri di mesin ini (renderer asli bisa dijalankan offline tanpa DOM, dan Magick.NET Q8 yang sudah menjadi dependency BMachine mampu meraster keenam style offline). Syarat yang wajib dipenuhi ada di bagian *Syarat wajib* di bawah.

## Fakta yang saya verifikasi sendiri (bukan dari ringkasan penulis)

| # | Klaim | Bukti | Hasil |
|---|---|---|---|
| 1 | Upstream yang diklon adalah renderer yang benar-benar dipakai situs/API | Render `createAvatar({style, seed:"Abeng", size:512, motion:false})` dari `obj/t_268d69f6/inkfolk-upstream/lib/generate.ts` (langsung dijalankan Node 24 native type-stripping) lalu dibandingkan byte-per-byte dengan `https://ink-folk.vercel.app/api/v1/{style}/svg?seed=Abeng&size=512&motion=false` | **6/6 IDENTIK** (folk 2851 B, ink 2819 B, studio 2657 B, clay 6935 B, doodle 3974 B, pop 4078 B) |
| 2 | Renderer tidak butuh browser/DOM | Enumerasi import graph `lib/`: hash, illustrations, styles, studio, clay, doodle; satu-satunya referensi web API adalah `URLSearchParams` (`generate.ts:109,130`, `gallery.ts:5,13`) | DOM-free terkonfirmasi; Jint layak selama ada shim `URLSearchParams` |
| 3 | Motion default ON | `generate.ts:55` `motion = input.motion ?? info.animated`, dan `/api/styles` melaporkan `animated:true` untuk keenam style | Setiap request/render **wajib** `motion:false`; `queryFor` hanya menulis `motion` bila berbeda dari default, jadi `motion=false` akan selalu tertulis karena default true (`generate.ts:137-138`) |
| 4 | Encoding query aktual | `queryFor({style:"ink", seed:" Abêng  ĝ#1+& ", traits:{glasses:"round"}})` | `seed=Ab%C3%AAng++%C4%9D%231%2B%26&motion=false&glasses=round` — spasi menjadi `+`, UTF-8 percent-encoding huruf besar, `#`→`%23`, `+`→`%2B`, `&`→`%26`, seed di-`trim()` (`generate.ts:94`), trait diurutkan (`generate.ts:139`) |
| 5 | Magick.NET Q8 bisa meraster SVG Inkfolk offline | Proyek tes terpisah di scratch (`svgtest`, Magick.NET-Q8-AnyCPU 14.17.2, tanpa delegate eksternal) | Keenam style menghasilkan PNG 256×256 non-kosong; waktu 36–89 ms/style; working set proses 31–33 MiB; inspeksi visual clay dan ink = portrait utuh, bukan kotak kosong |
| 6 | Avalonia tidak punya SVG native | `grep Svg` di semua `*.csproj` mono | 0 hasil; tidak ada `Avalonia.Svg`/`Svg.Skia` di proyek mana pun |
| 7 | Picker saat ini mendekode penuh 33 bitmap 512px | `AvatarSelectionViewModel.cs:76` `new Bitmap(stream)` untuk `avatar_ink.png` + `avatar_01..32.png`; aset total 1.1 MB PNG | 33 × 512 × 512 × 4 B = **33 MiB** decoded RGBA saat picker dibuka, dan VM tidak `IDisposable` (tidak pernah dibuang) |
| 8 | API PNG resmi berlatar transparan, Magick default tidak | Perbandingan piksel `api_ink256.png` vs hasil Magick | sudut API `[0,0,0,0]`, Magick `[255,255,255,255]`, selisih rata-rata 54/255 → rasterizer Magick **wajib** disetel latar transparan + perbandingan dilakukan di dalam lingkaran saja |
| 9 | Jint stabil terbaru untuk net8.0 | `jint.nuspec` 4.18.2 | grup `net8.0` ada, dependency tunggal `Acornima 1.9.1` |

## Arsitektur memory-rendah yang saya rekomendasikan

1. **Renderer**: bundle JS asli Inkfolk (esbuild = tooling pengembang saja) + Jint core `4.18.2` terpin, dikunci ke upstream `e93ce53ed09f4bbb6ed82edd0debbf25ff87ef36`. Satu `Engine` per picker, dimuat on-demand saat picker dibuka, dibuang saat picker ditutup. Batas: `MaxStatements`, `TimeoutInterval` 2 s, `LimitMemory` 16 MiB, `Strict`, tanpa CLR access, tanpa modul/network. Ini sejalan dengan rencana.
2. **URLSearchParams**: shim kecil (constructor dari string/objek, `get`, `set`, `has`, `toString`, iterable). Paritas diuji dengan seed Unicode/punctuation/spasi ganda/emoji terhadap output Node (contoh nyata di tabel #4). Jangan memakai shim yang mengubah urutan insertion atau encoding `application/x-www-form-urlencoded`.
3. **Rasterisasi**: Magick.NET-Q8-AnyCPU (sudah ada) dengan `MagickReadSettings { Format = Svg, Width/Height = target }`, latar transparan, tanpa color profile, tanpa delegate eksternal. Alternatif `Avalonia.Svg.Skia` **tidak** direkomendasikan: menambah paket baru, perlu kompatibilitas dengan Avalonia 11.3.22, dan tidak lebih murah daripada jalur yang sudah terbukti.
4. **Preview/thumbnail**: `Bitmap.DecodeToWidth(stream, N)` sudah tersedia di Avalonia 11.3.22 (`Avalonia.Base.xml`) dan harus dipakai menggantikan `new Bitmap(stream)`: preview generated/upload maks 256 px, thumbnail legacy 80 px, dashboard/settings 128 px. Stream yang dibuka dari `AssetLoader`/file harus `using`/`Dispose` setelah bitmap dibuat.
5. **Debounce/stale**: satu render aktif, satu snapshot pending, `generationId` + `CancellationTokenSource`. Hasil dengan id lama dibuang. Saat Save, jika snapshot belum selesai, Save disabled.

## Persistensi

Format lama yang harus tetap jalan apa adanya: `default`, `preset:<file>.png`, `custom:<path>` (dibaca `SettingsViewModel.OnAvatarSourceChanged` dan `DashboardViewModel.LoadAvatarImage`).

Temuan penting:
- **Resolver terduplikasi 3×** (`AvatarSelectionViewModel.LoadPresets`, `SettingsViewModel.OnAvatarSourceChanged`, `DashboardViewModel.LoadAvatarImage`) dengan perilaku berbeda: Settings mencoba 3 nama assembly + fallback folder fisik, Dashboard hanya `avares://BMachine.UI/...`, picker hanya daftar filename tetap. Sumber generated baru akan menambah cabang keempat bila tidak ada resolver bersama → rekomendasi satu `AvatarSourceResolver` di BMachine.Core/UI dan tes resolusi untuk semua skema.
- `User.Avatar` disimpan di SQLite lewat `DatabaseService.SetAsync` (`SettingsViewModel.cs:2563`), sedangkan gambar hanya path/skema. Untuk generated, artefak PNG + config harus ditulis **temp → atomic rename** lalu baru `User.Avatar` di-update; kegagalan Save tidak boleh menimpa sumber lama.
- `custom:<path>` menyimpan **path absolut di luar app data**. Jika file dipindah/dihapus, DB tetap menunjuk path mati dan avatar menjadi null tanpa pesan. Untuk generated, simpan di direktori data aplikasi (yang menghormati `BMACHINE_APPDATA_ROOT`), jangan path sembarang.
- Jangan menyimpan seed per ketikan ke DB (sejalan dengan rencana).

## Keamanan

| Risiko | Lokasi | Dampak | Tingkat |
|---|---|---|---|
| Engine JS menerima input pengguna (seed/traits) tanpa batas eksekusi | Belum ada; wajib saat integrasi Jint | Loop/memori tak terbatas, DoS UI | **Kritis (desain baru)** |
| SVG hasil render dirasterisasi oleh stack Magick | Rencana §1 | Jika SVG memuat referensi eksternal (`<image href>`, `@import`), Magick dapat mencoba fetch jaringan | **Sedang** |
| Path `custom:` dibaca langsung tanpa batas ukuran | `AvatarSelectionViewModel.cs:115`, `SettingsViewModel.cs:158`, `DashboardViewModel.cs:1329` | Satu file gambar raksasa ditentukan pengguna → decode penuh → OOM UI | **Sedang** |
| Exception upload ditelan total | `AvatarSelectionViewModel.cs:123` `catch {}` | Upload gagal tanpa pesan, state lama tetap tampil seolah berhasil | Rendah-sedang |
| Nama asli dipakai sebagai seed dan mungkin ikut ke config/DB | Rencana §2/§3 | Privasi: seed = nama pengguna tersimpan plaintext di config lokal | Rendah (lokal), tetapi handoff meminta hash seed lokal, bukan kirim nama mentah ke URL publik |

Kontrol minimum: validasi seed ≤128 karakter, whitelist style/trait dari metadata asli, output SVG diperiksa (tidak boleh memuat `<script`, `on*=`, `href="http`, `<image`), engine tanpa CLR/network, dan tidak ada request jaringan sama sekali saat render offline.

## Temuan pada kode avatar yang ada (read-only, tidak saya ubah)

Diurutkan dari paling berat:

1. **33 MiB decoded + leak** — `AvatarSelectionViewModel.cs:56-88` mendekode 33 bitmap 512px penuh; VM tidak `IDisposable`, bitmap tidak pernah dibuang. Setiap kali picker dibuka ulang, alokasinya bertambah lagi.
2. **Preview lama tidak dibuang saat diganti** — `AvatarSelectionViewModel.cs:100,117` mengganti `PreviewImage` tanpa dispose bitmap sebelumnya (kepemilikan tidak jelas: bitmap item galeri juga dirujuk `AvatarItem.Image`).
3. **Dashboard: stream tidak dibuang** — `DashboardViewModel.cs:1319,1330`.
4. **Settings: stream tidak dibuang + catch kosong** — `SettingsViewModel.cs:136,159,163` (`catch { AvatarImage = null; }` menyembunyikan error nyata).
5. **Event ganda** — `SettingsView.axaml.cs:572` dan `583` sama-sama subscribe `OnAvatarSelected`; handler `async void OpenAvatarSelection` (`:554`) menelan exception.
6. **Picker dibuka tanpa nama/committed source** — `SettingsView.axaml.cs:559` `new AvatarSelectionViewModel()`, sehingga seed tidak berasal dari nama pengguna seperti yang diminta handoff.
7. **Save tanpa pilihan = diam** — `AvatarSelectionViewModel.cs:128-134`: preview sudah tampil tetapi `SelectedSource` masih `""`, jadi klik Save tidak melakukan apa-apa tanpa feedback.
8. **Duplikasi resolver** yang sudah dijelaskan di bagian Persistensi.

## Syarat wajib sebelum fondasi disetujui penuh

1. Spike Jint wajib membuktikan paritas byte-identik dengan Node untuk keenam style × minimal 3 seed (ASCII, Unicode, emoji) × kombinasi trait, `motion:false`, dan memuat hasil nyata (bukan klaim).
2. Batas eksekusi Jint dikonfigurasi eksplisit dan diuji (timeout, statement, heap) dengan input jahat yang disengaja.
3. Rasterizer Magick diuji menghasilkan latar transparan yang sesuai API dan perbandingan piksel dilakukan di dalam lingkaran; perbedaan anti-aliasing didokumentasikan sebagai batas, bukan diabaikan diam-diam.
4. Resolver sumber bersama (satu implementasi) dipakai picker, settings, dan dashboard.
5. Pola ownership bitmap terdokumentasi: siapa yang memiliki dan membuang bitmap preview/thumbnail.
6. Semua temuan #1–#8 di atas masuk ke scope atau dinyatakan eksplisit ditolak dengan alasan.

## Acceptance tests yang harus ada

1. **Determinisme**: seed sama + style sama + trait sama → SVG/PNG identik hash; dijalankan 2× dalam proses dan 2× lintas proses.
2. **Seed berbeda**: dua seed berbeda → hash berbeda untuk keenam style.
3. **Paritas upstream**: hasil engine C# byte-identik dengan `createAvatar` Node pada upstream commit terkunci untuk matriks seed/style/trait di atas.
4. **Trait berpengaruh**: mengubah satu trait yang valid mengubah output; trait tidak valid ditolak dengan pesan, bukan diam.
5. **Style switch**: trait yang tidak kompatibel dibuang/ditolak sesuai `compatibleTraits`; enam style dapat dirender dalam satu sesi tanpa crash.
6. **Motion off**: output tidak mengandung `<style`, `@keyframes`, `<animate`.
7. **URLSearchParams parity**: tabel kasus seed (spasi, spasi ganda, `#`, `+`, `&`, `=`, `%`, Unicode, emoji) → string query sama persis dengan Node.
8. **Debounce/stale**: ketik cepat 10 karakter → maksimal satu render aktif; hasil id lama tidak pernah menimpa preview terbaru.
9. **Save/Cancel/reopen**: Save hanya setelah persist sukses; Cancel tidak menulis file/DB dan tidak menimpa committed; reopen picker menampilkan config terakhir; restart (resolver dari DB) menampilkan gambar tersimpan tanpa renderer.
10. **Kompatibilitas lama**: `default`, `preset:avatar_01.png`, `preset:avatar_32.png`, `custom:<path>` tetap resolve di picker, settings, dashboard; tes lama `InkfolkAvatarRegressionTests` tetap hijau.
11. **RAM terukur**: baseline → 20× ketik → 20× ganti style → 20× buka/tutup picker; catat working set/private bytes dan decoded bounds tiap gambar; tidak boleh ada pertumbuhan linear per buka/tutup (bukti leak).
12. **Batas input**: seed 129 karakter ditolak; file upload > batas ditolak dengan pesan; decode-to-size terbukti tidak pernah decode penuh (cek dimensi bitmap hasil).
13. **Keamanan SVG**: output tidak memuat script/handler/URL eksternal sebelum dirasterisasi.
14. **Atomic persist**: simulasi gagal tulis di tengah → `User.Avatar` lama utuh, tidak ada file setengah jadi.
15. **Build/test**: `dotnet test tests/BMachine.UI.RegressionTests`, build Release SelfContained=false, `git diff --check`.

## Handoff

- Artefak review ini: `D:\#DATA ABENG\#PROJECT\mono\apps\bmachine\INKFOLK_EDITOR_REVIEW.md`
- Rencana implementasi yang direview: `apps/bmachine/INKFOLK_EDITOR_IMPLEMENTATION_PLAN.md`
- Bukti render/paritas tersimpan di scratch reviewer (`C:\Users\bengs\AppData\Local\Temp\inkfolk_rev`: `local_*.svg`, `api_*.svg`, `magick_*.png`, `svgtest/`) — scratch bisa terhapus, jadi angka bukti dicatat di dokumen ini.

Batas review: belum ada kode implementasi untuk direview; spike Jint belum dijalankan (Jint belum ada di cache NuGet mesin ini); penilaian RAM masih analitis dari ukuran decode nyata (33 MiB) plus pengukuran rasterizer (31–33 MiB WS), bukan pengukuran aplikasi BMachine utuh.
