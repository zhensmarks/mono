# DAFTAR KERJA — laporan pengguna (perlu dikerjakan)

- Status umum: **BELUM SESEHINGGI DIKERJAKAN**. Semua item = pemantauan bug / permintaan baru.
- Hanya dijalankan saat pengguna berkata "mulai kerjakan" (atau menyebut ID item). Diskusi boleh dulu, tidak ada edit.
- Target aplikasi per item masih perlu dikonfirmasi: ada di `apps/bmachine/` (Avalonia/.NET BMachine.v2) dan/atau `apps/bmachine-rs/` (port Rust/Slint). Banyak item terasa dua-duanya; tanda **[RS]** = utamanya port Rust, **[CS]** = utamanya BMachine v2, **[?]** = belum jelas.
- Konvensi: verifikasi di VM (bukan host), screenshot terlampir di laporan; UI Bahasa Indonesia; tanpa ikon/emoji Unicode di UI; tidak ada tombol "← Kembali" (tutup = klik kanan / Esc, kecuali yang sudah disengaja).

### Perbaikan sidebar Explorer (5 Des 2026) — SELESAI, test 498/498
- **"Bagian atas kenapa kosong?"**: akar = Slint menempatkan anak layout tanpa `y` eksplisit ~42px ke bawah dari top parent. Terbukti pakai marker: bg sidebar y=181, anak pertama y=223 meski `padding-top:0` + `alignment:start`. Fix: `y:0px; x:0px` eksplisit pada VerticalLayout sidebar → ikon QA naik 258→216.
- **Sejajar baris file**: `padding-top` 6px (tanpa grup) / 24px (grup +18px header) → QA1 center 201 vs baris file 1 center 202.5 (Δ1.5px).
- **Pitch sama**: baris QA 28→30px = pitch daftar file (terukur 196/226/256 = 30px); sebelumnya pitch 28 menyimpang 14px di baris ke-8.
- **Rata tengah ikon rail**: `alignment: center` HorizontalLayout baris QA saat `ex-sidebar-width < 80px` (label/spacer dipaksa 0px — `visible:false` saja tidak cukup, teks tetap makan ruang).
- **Baris QA tanpa `visible:`** — Slint kadang mengabaikan `height:0px` pada elemen `visible:false` (memakai preferred height), baris kosong tetap makan ruang.
- Verifikasi VM (`s_expP.png`): ikon rata tengah, tak ada ruang kosong di atas ikon pertama, gear + « utuh, bar status "60 items" tak terpotong.
- Test: **498 passed / 0 failed / 1 ignored + installer 3 passed** (`test-b90.log`).

---

### Perilaku popup standar: klik ke-2 anchor = TUTUP (8 Des 2026) — SELESAI 0.3.32
- **Laporan**: "kaya flyout atau pop up tuh kalo 1x klik dia tampil tapi klik ke 2 ya tutup bukan buka lagi — semua komponen yang ada dong".
- **Akar** (berlaku untuk SEMUA popup OS-window, bukan satu komponen): dismiss klik-di-luar berjalan di event PRESS
  (`src/main.rs` timer drain `RadialHookEvent::GlobalClick` → `close_popup_windows`), sementara handler anchor
  men-toggle di event RELEASE (`ui/main.slint:2892` avatar, `field-touch.clicked` ComboBox/AutoCompleteBox).
  Press menutup + mematikan `show-flyout`/`open`, lalu release membaca state false → membuka lagi.
- **Perbaikan**: `popup::DismissGuard` + `consume_reopen_block` (`src/popup.rs`); guard ditulis saat dismiss,
  dikonsumsi saat request buka yang id-nya sama, dibuang tiap press baru. Dipasang di `open_flyout`,
  `open_popup_list`, `open_popup_list_batch`, `open_theme_popup`, `open_trello_picker_popup`.
- **Kriteria verifikasi**: flyout (4 gaya), dropdown Theme, ComboBox popup Settings/Forja, pemilih Trello —
  klik-1 buka, klik-2 tutup (bukan buka lagi), klik-3 buka lagi; klik anchor lain saat popup terbuka
  langsung membuka popup baru; klik area kosong menutup.
- **Bukti**: `cargo test -- popup::` (4 test guard). Verifikasi klik VM dicatat di PERUBAHAN.md 0.3.32.

---

## 1. Ukuran dashboard di-reset saat restart **[RS]** — DIKERJAKAN 4 Des 2026
- Akar (terbukti): `window_looks_maximized` memakai `fullscreen::classify_coverage` yang bertoleransi 80px, jadi window besar yang BUKAN maximise (mis. selebar layar + tinggi ≥ work area−80) dianggap maximise → `save_window_state_to_db` hanya menulis `State` dan **geometri tidak pernah tersimpan** → relaunch kembali ke ukuran lama. Bukti VM: autosave & restore sendiri terbukti benar (drag 1000x720 → 850x720 tersimpan <3 detik dan dipulihkan setelah restart).
- Perbaikan: `geometry_covers_screen` (toleransi 8px) + unit test `geometry_covers_screen_is_strict`.
- Status: kode selesai; verifikasi VM (drag ke ukuran hampir penuh → cek DB) dikerjakan di batch ini.
- Masalah (asli): ukuran window dashboard (mungkin juga posisi) selalu reset ke ukuran awal setelah restart.
- Keterangan pengguna: posisi dianggap sudah aman, prioritas ukuran.
- Perlu diputuskan: ukuran vs posisi mana yang disimpan (file settings, SQLite, atau `Configs` seperti yang dipakai kolom/sheet), dan apakah per-app (dashboard) saja.
- Klarifikasi: ukuran berapa yang "benar" (ukuran terakhir? ukuran default lama?), apakah perlu untuk window dashboard embedded, Trello window, dan/atau hanya window utama.
- Kemungkinan akar yang perlu dicek: tidak ada write path menyimpan size/posisi ke store yang dibaca saat startup (bandingkan dengan logika setelan lain yang sudah tersimpan).

## 2. Jarak panel samping terminal + expand tidak jalan **[RS]** — DIKERJAKAN 4 Des 2026
- Akar (celah): `log-resize-handle` hanya 8px saat panel TERBUKA penuh (`show-logpanel && !collapsed`) padahal `content-width` sudah mengurangi 8px di kedua keadaan → saat diciutkan celahnya hilang. Diperbaiki: celah 8px selalu ada saat panel terbuka; area drag hanya aktif saat panel terbuka penuh.
- Akar (drag tersendat): delta drag memakai `mouse-x` RELATIF handle, sementara handle bergeser mengikuti lebar panel → umpan balik. Diperbaiki: delta dari kursor absolut (`handle.x + mouse-x`).
- Kemungkinan expand tidak jalan: binding `collapsed` satu arah + callback toggle; sekarang `collapsed` dibuat `in-out` + `<=>` supaya tidak bisa desync. Perlu verifikasi klik di VM.
- Status: kode selesai; verifikasi klik (collapse → klik chevron → harus melebar) dikerjakan di batch ini.
- Gejala: panel samping dari terminal — saat expand, ada jarak antara dashboard dan panel; saat collapse, jaraknya hilang; saat klik expand lagi, klik terasa berfungsi tapi panel **tidak** mengembang.
- Kemungkinan akar (hypotesis, belum diverifikasi): kondisi layout setelah `visible`/lebar berubah tidak direflow (elemen tetap dihitung di posisi lama), atau handler klik men-set state tapi tidak memicu ulang layout/measure; cek juga apakah panel itu sebenarnya overlay (floating) dan di mana gap-nya dihitung.
- Klarifikasi: panel terminal itu embedded atau window; di halaman apa (HOME/TOOLBOX); apakah "expand" memindahkan panel ke sisi kanan/kiri atau mengubah ukuran.

## 3. New window Explorer — ukuran berubah saat menggulir/masuk folder **[RS]** — SEBAGIAN DIKERJAKAN 4 Des 2026
- (a) **window membesar**: BELUM direproduksi. Uji pasif VM: folder 200 file + layout List, window tetap `10,10,1000x720` (tidak ada perubahan ukuran). Butuh skenario persis (ukuran window saat itu, folder mana, layout apa) untuk lanjut.
- (b) **roda List → kiri/kanan**: DIKERJAKAN. `Flickable` Slint 1.19 tak punya `scroll-event`, jadi roda dipasang di `TouchArea` kartu + latar (`ExpCard.wheel(length)`), lalu `list-flick.content-x` digeser (`content-x` negatif saat konten ke kanan). Build hijau; verifikasi GUI belum (harness input VM bermasalah, lihat catatan di PERUBAHAN.md).
- (c) **tombol "KIRIM KE FORJA"**: DIHAPUS — terverifikasi lewat screenshot toolbar sesudah build baru.
- Gejala asli: window berubah ukuran saat masuk folder (seperti membesar dulu); List harusnya scroll kiri/kanan tanpa Shift; tombol kirim ke Forja tidak perlu.
- Klarifikasi: klik folder yang membesar itu berubah **ukuran window** (bukan isi), ya? Apakah karena `Flickable`/Resize mengikuti preferred width konten? Apakah delay nyata (milidetik terukur) atau justru besar karena beban?

## 4. Setting Explorer di new window / popup **[RS]** — DIKERJAKAN 4 Des 2026 (popup in-window)
- Perubahan: `ExplorerSettingsView` tidak lagi mengisi seluruh window; sekarang POPUP mengambang (scrim `#00000080` + kartu terpusat maks 680x640, klik scrim/klik kanan/Esc = tutup). Binding properti utuh → simpan/browse/ComboBox tetap jalan.
- Keputusan: dipilih popup in-window, BUKAN Window OS terpisah — `ExplorerSettingsView` punya ~25 properti dua-arah + kanal popup ComboBox yang terikat ke AppWindow; Window OS terpisah = plumbing besar + risiko regresi. Kalau abeng tetap mau Window OS sendiri, bilang (bisa dikerjakan terpisah).
- Status: build hijau; verifikasi trigger klik belum (klik Settings di VM tidak sampai ke app pada run terakhir).
- Gejala asli: settings Explorer tampil sebagai tampilan penuh di dalam window Explorer, padahal harusnya popup/new window.
- Klarifikasi: setting apa (folder root, paths, tampilan?), dan bentuk harapannya (panel di samping, popover, atau window kecil terpisah)? Bandingkan dengan C# `ExplorerSettingsWindow` kalau ada.

## 5. Panel samping Trello (new window / card detail) — ukuran kecil & tidak diingat, drag glitch **[RS]** — DIKERJAKAN 4 Des 2026
- Akar (tidak diingat): lebar panel detail hanya "sesi saja" (doc-nya sendiri menyebut begitu), padahal C# menyimpannya di `UnifiedTrello.DetailPanelWidth` (clamp 320–650). Diperbaiki: AppWindow + CardListWindow sekarang membaca kunci itu saat start dan menulisnya saat drag dilepas (paritas C#).
- Akar (kecil): CardListWindow default `detail-w-eff = 0` (stretch 50/50) → sekarang default 400px (default C#) bila belum ada simpanan.
- Akar (glitch): sama dengan item 2 — delta drag relatif handle yang bergerak → umpan balik. Diperbaiki: delta dari kursor absolut (dua window: dashboard + Trello).
- Status: kode selesai; verifikasi (klik kartu → lebar panel = nilai DB; drag → DB ter-update) dikerjakan di batch ini.
- Gejala: panel samping tampil kecil, tidak menyesuaikan ukuran terakhir yang dipakai user; saat drag untuk melebar/mengecil, gerakannya tidak mulus (glitch).
- Klarifikasi: ukuran terakhir diingat per window (per session), per user, atau per card? Apakah pengukuran pixel, persen, atau Jangan-Ubah-Bisa-Terjadi? Drag mana yang glitch (handle di bawah panel, atau seluruh panel)?

## 6. Card details: teks (deskripsi/comment) bisa blok-kopi & mengikuti format Trello **[?]**
- STATUS 4 Des 2026: DIKERJAKAN — deskripsi & komentar kini `TextInput` read-only (bisa diblok/copy); toolbar format hanya di editor. Catatan: markdown tampil apa adanya (Slint `Text` tidak selectable).
- Gejala: teks di card details (deskripsi, comment) tidak bisa di-block/select untuk copy-paste; tampilan sekarang ada markup tambahan (bold/italic/tabel) yang bukan hasil Trello → mengganggu.
- Kebutuhan: teks harus bisa dipilih/kopi, dan tampil seperti Trello (format asli), tanpa tombol/butiran formatting tambahan di tampilan Trello.
- Klarifikasi: apakah format perlu di-*render* (bold/italic asli) atau hanya raw text + copy bersih? Untuk comment yang berisi Markdown/HTML dari API, cara render mana yang dianggap "seperti Trello"?

## 7. Checklist: tambah item sendiri + card lain tidak menutup/membuka card details **[?]**
- STATUS 4 Des 2026: DIKERJAKAN — (a) tiap header checklist punya baris input "+ item" (POST /checklists/{id}/checkItems) di AppWindow & window Trello; (b) window Trello kini mereset sub-panel + draft saat kartu lain diklik (`detail-sub-panel` + `changed selected-idx`).
- Gejala: (a) di tampilan checklist belum ada cara user menambah item sendiri (hanya duplikat yang ada). (b) Saat klik card lain, panel detail tidak otomatis menutup lalu membuka card baru (sesuai list yang diklik).
- Klarifikasi: (a) tambah item dengan nama apa — apa saja kolomnya (teks saja, tanggal, keterangan)? (b) Perilaku yang diinginkan: klik baris card → detail card itu (bukan menggantung card lama); klik di luar/tutup lewat klik kanan/Esc saja? Apakah multi-select harus tetap?

## 8. Tampilan Move: autocomplete saja + tombol confirm **[?]**
- STATUS 4 Des 2026: DIKERJAKAN — panel MOVE punya kotak cari board & list (filter live `starts-with`, case-insensitive) + CONFIRM MOVE.
- Permintaan: di tampilan move, isi hanya autocomplete box (klik untuk melihat dropdown, bisa juga mengetik untuk cepat cari), plus tombol confirm move (tidak ada panel/tombol lain).
- Klarifikasi: move apa (kartu ke list/board)? tombol confirm harus "Move" atau "Pindahkan"; apakah ada tombol cancel; apakah data list/board dari API (bukan mockup).

## 9. Comment new window: tidak bisa resize/pindah posisi; semua new window harus bisa; headless harus kaya chrome **[?]**
- STATUS 4 Des 2026: DIKERJAKAN (window Comment) — resize: back-touch di-inset 8px supaya zona resize 8px terjangkau; pindah: `WindowMoveArea` bawaan menggantikan drag manual. Window lain (Batch/Doc/Spreadsheet) masih memakai drag manual `drag-start()` — belum diubah (perlu sesi terpisah + verifikasi).
- Gejala: window comment baru tidak bisa resize dan tidak bisa dipindah posisi.
- Permintaan: semua new window harus bisa resize + pindah. Untuk mode headless (user lebih suka), window harus tetap terasa sama seperti yang punya chrome OS (titlebar/tombol/resize handle), bukan tampilan "tanpa frame".
- Klarifikasi: headless di sini maksudnya mode tanpa chrome OS (custom titlebar) atau mode tanpa jendela? Kalau headless, akurasi klik mouse vs keyboard penting — sebutkan interaksi yang wajib jalan.

## 10. Dynamic bar / dynamic island: teks menabrak tombol + navigasi kiri-kanan **[?]**
 - STATUS 4 Des 2026: DIKERJAKAN SEBAGIAN - (a) teks header island tidak lagi menabrak tombol: judul halaman `width: 115px` + `overflow: elide`, klaster tengah (baterai/timer/jam) lebar `max(body-w - 176.5px, 60px)` berhenti 38px sebelum tepi kanan (dulu konstan 238px, menabrak di halaman 320px), teks jam elide; (b) navigasi kiri-kanan: tombol panah tetap di tepi panel, dot 6 halaman tetap klik-loncat, DAN ditambah scroll roda di island: roda atas = halaman sebelumnya, roda bawah = berikutnya (wrap), hanya saat panel terbuka. Handler `scroll-event` dipasang di `island-touch` - tanpa elemen baru, tanpa ubah z-order. Ctrl+scroll belum dipisah (roda biasa sudah cukup; Ctrl bebas untuk zoom).
- Gejala: teks bisa melewati/menutupi tombol.
- Bukan bug tunggal tapi rancangan ulang: cara pindah kiri-kanan agar user punya fitur yang diinginkan. Opsi yang dibicarakan: tombol "stay" (seperti sekarang tapi posisinya tidak bergeser saat ukuran island berubah), scrollbar/scroll untuk tab, `Ctrl+scroll`, atau tab-native (loncat tab 1 → tab 5).
- Klarifikasi: berapa tab dan nama tabnya; "stay" artinya tombol tetap di posisi tetap atau tab aktif yang menempel? Apakah permukaan harus mendukung all 4 sekaligus (rekomendasi: tab + scroll, Ctrl+scroll opsional)?

## 11. Settings: pintasan keyboard — bisa dikosongkan/diganti, kombinasi bebas **[?]**
- STATUS 4 Des 2026: DIKERJAKAN (hapus) — tombol "Hapus" di baris recorder menulis `ShortcutConfig` ke state nonaktif (label "Tidak ada (nonaktif)", bertahan sesudah restart). Kombinasi bebas sudah didukung perekam rdev. Belum: validasi konflik antar-hotkey.
- Permintaan: user bisa mengubah, mengganti, atau menghapus (clear) hotkey settings, termasuk kombinasi kunci bebas.
- Klarifikasi: konflik kunci dengan global hotkey (radial, middle+shift) harus dicek; "clear" = nonaktifkan trigger atau hapus? Ada yang harus tetap (mis. Esc/tutup window)?

## 12. Konsistensi ukuran kontrol (tombol/textbox/dropdown) **[?]**
 - STATUS 4 Des 2026: DIKERJAKAN (awal) - kolom kontrol di `SettingRow` diberi `min-width: 200px` supaya tombol/textbox/dropdown semua baris Settings mulai dari lebar sama (dulu campur 104/120/140/148/176px). Sisa: kontrol di luar Settings (panel Trello, Explorer Settings, dialog Batch) belum diseragamkan.
- Permintaan: semua kontrol (tombol, textbox, dropdown, dan sejenisnya) dibuat rata tinggi/lebar; tidak ada yang "menclok" beda-beda → dinilai tidak estetik.
- Klarifikasi: lingkup = satu jendela (dashboard?), seluruh app, atau antar-jendela (harus sama persis dengan C#)? Apakah ada toleransi px yang boleh, atau harus identik?

---

## Catatan untuk sesi kerja
- Sebutkan ID (1–12) saat mulai; boleh beberapa sekaligus.
- Untuk tiap item: (a) cek kode read-only dan sebutkan akarnya, (b) saran perbaikan + risiko, (c) baru mengerjakan setelah disetujui, (d) verifikasi di VM + laporan di `PERUBAHAN.md`.
- Butuh keputusan pengguna di muka bila: menaruh data baru, mengubah paritas dengan C#, atau menghapus/pindahkan sesuatu.

## 13. Sidebar Explorer (Quick Access) bisa di-resize **[RS]** — DIKERJAKAN 4 Des 2026
- Handle 8px di tepi kanan sidebar (`ex-sb-resize`), drag kanan = melebar; delta dari kursor absolut (pola sama dengan handle lain); clamp 80–400px; disimpan saat drag dilepas (`save-sidebar-req` → `Configs.Explorer.SidebarWidth`, sinkron dengan nilai di Settings). Batas 240 → 400 di load/simpan/Settings.
- Status: kode selesai; verifikasi GUI (drag di VM) belum.

## Sisa yang belum dikerjakan
- **Item 10 (sisa)** - kalau abeng mau tombol panah tidak bergerak sama sekali antar halaman, body island perlu lebar tetap per grup; Ctrl+scroll belum dipisah dari roda biasa.
- **Item 12 (sisa)** - seragamkan lebar kontrol di luar Settings (panel Trello, Explorer Settings, dialog Batch) dan angkat nilai kolom (200px) jadi konstanta design system.
- Verifikasi GUI yang masih menggantung: roda List (item 3b), popup Settings Explorer (item 4), drag sidebar (item 13), window Comment resize/move (item 9), roda navigasi island (item 10).

## Lanjutan 4 Des 2026 — daftar baru pengguna (0.2.3, belum terbit)

1. Explorer Settings ikut tema/Sakuga — **kode parsial**: window terpisah kini menerima toggle-style efektif; screenshot uji saat ini tema default, Sakuga belum dibuktikan.
2. Lebar kontrol seragam semua layar — **belum selesai**: General language/filter dan Worksheet Point tiga kolom diseragamkan; masih perlu audit semua page/controls (Trello, Batch, autocomplete, dropdown).
3. Dynamic Island selalu di atas/taskbar — kode 0.2.2 sudah `always-on-top: true` dan `hide_window_from_taskbar`; **uji taskbar-top belum dilakukan**.
4. Animasi tab Sakuga — durasi NavTab dipersingkat 400/450→260/280ms; **belum dibuktikan visual pada Sakuga**.
5. Toggle jadi pill — lebar 64px, radius 12px semua Toggle.
6. Menu shortcut dedicated + editable semua action — **belum dikerjakan**; menu saat ini masih tersebar/static untuk sebagian shortcut.
7. Textbox kontrol di screenshot — sebagian (worksheet-point: ketiga kolom sama stretch; General language/filter 200px); audit semua group masih.
8. Preview Radial harus sama tema aktual — RadialWheelPreview kini menerima radial-style efektif + gaya warna Sakuga/HUD/flat; **layout/hover/outer ring belum parity; screenshot belum**.
9. Pilihan sumber update + LAN otomatis — **kode parsial sedang dibuat**: default NAS port Rust + pilihan GitHub/LAN/otomatis; belum build/test/VM.
10. Splash terpisah dari geometri dashboard — kode restore ukuran hanya diterapkan ke splash saat `--no-splash`; splash biasa tetap 960×640, restore dashboard sesudah bootstrapper. **Belum diuji screenshot**.
11. Explorer window lambat dibuka — eager popup list/flyout/theme/radial dilewati pada proses Explorer; **belum diukur waktu start release**.
12. Folder klik resize & status bar — status bar sekarang punya toggle persisten `Configs.Explorer.ShowStatusBar`; **akar resize saat buka folder belum terbukti/terpecahkan**.
13. Quick Access selalu tampil — auto-hide dan tombol Hide dinonaktifkan; rail ikon pada lebar kecil.
14. Sidebar icon-only + drag live — min width 48px, teks/tombol X hilang di bawah 80px, lebar berubah live saat drag; **belum dites drag 48px di VM**.

Status honest (4 Des 2026, 23:45): versi **0.2.3 sudah terbit** — commit `989ff80`, build release `EXIT=0` (6/6 langkah), manifest NAS `\\delapanmataair\...\BMachine-Rust` versi 0.2.3 dengan sha256 `ed36db79…` sama dengan payload lokal. Build + `cargo test --offline -- --test-threads=1` = 492 passed / 0 failed sebelum rilis. Yang MASIH belum terbukti dan sengaja tidak diklaim selesai: item 1 (Sakuga), 3 (taskbar-top), 4 (animasi Sakuga), 6 (menu shortcut dedicated — belum dikerjakan), 8 (parity radial), 11 (waktu start release), 12 (akar resize folder), 14 (drag 48px) — semuanya butuh screenshot/ukur di VM.

## Hasil tes user 0.2.3 (4 Des 2026, malam) — daftar keluhan baris per baris

Tes yang **tidak ada perubahan sama sekali** menurut user: nomor **3** (klik folder + status bar),
**5** (Explorer Settings ikut Sakuga), **6** (animasi tab Sakuga), **7** (island vs taskbar),
**8** (preview radial). Artinya kode 0.2.3 untuk lima item itu belum menghasilkan perubahan yang
terlihat di mesin user — perlu dibuktikan ulang di VM sebelum diklaim.

| # | Keluhan user (tes 0.2.3) | Status 0.2.5 |
|---|---|---|
| A | Klik-kiri + geser = gesture ala touchscreen | **FIX 0.2.4** — `mouse-drag-pan-enabled: false` di 55 Flickable |
| B | Window di belakang / menabrak taskbar | **FIX 0.2.4** — `place_window()` + topmost island/popup/flyout |
| C | Update LAN "Format json salah" | **FIX 0.2.4** — manifest tanpa BOM + pembaca toleran BOM |
| D | Teksbox beda-beda ukuran | **FIX 0.2.4** token `Design.control-width`; **0.2.5** grid Worksheet jadi SATU GridLayout (kolom sejajar) |
| E | Pill toggle terlalu lebar | **FIX 0.2.4** pill 52px / lain 44px |
| F | Toggle menyisakan ruang kosong di kanan | **FIX 0.2.5** — `cross-axis-self-alignment: end` di Toggle (akar: `alignment` Slint = sumbu VERTIKAL, jadi perbaikan 0.2.4 salah arah dan sudah dibatalkan) |
| G | Shortcut radial tak baca Win+Shift+' dari tombol mouse | **FIX 0.2.4** (VK dua arah); **0.2.5** rekam/trigger tombol samping X1/X2 + feedback tombol tanpa VK |
| H | Icon menu shortcut kosong | **FIX 0.2.5** — ikon `keyboard` terdaftar (icons.rs 76 entri + path + mapping) |
| H2 | Record radial + tombol UI seperti C# | **FIX 0.2.5** — "REKAM BARU"/"BATAL (Esc)"/HAPUS/**RESET** + status LISTENING (paritas SettingsView.axaml) |
| I | Semua action bisa custom/hapus/reset | **DIPERBAIKI (0.2.6)** — 34 aksi: keycap bisa diklik, tombol REKAM/HAPUS/RESET per baris, override di DB `Shortcuts.Custom`, dispatch lewat `key-pressed` (keyboard) + hook (mouse, hanya dalam window app); KeyBinding bawaan dimatikan saat di-override. Rekam mouse X1/X2 + tombol tanpa VK sudah ada dari 0.2.5 |
| J | Forja Reguler window kecil | **BELUM** — butuh screenshot target (jangan ditebak) |
| K | Forja Kelola hapus sekolah | **DIPERBAIKI (0.2.6)** — tombol × di sebelah dropdown Sekolah, callback `batch-working-set-remove`, handler Rust menghapus entri working set + push ulang (folder di disk tidak disentuh) |
| L | Forja Kelola buang KIRIM/REPLACE | **DIPERBAIKI (0.2.6)** — KIRIM pindah ke header sejajar ‹ DAFTAR/TUGAS/LEPAS (2 varian: lebar & sempit), REPLACE dihapus dari footer (sudah ada di menu klik kanan tree: "Replace (Auto)") |
| M | Konten terpotong harus bisa di-scroll | **FIX 0.2.5 sebagian** — 10 halaman Settings (`content-height`), window Trello baru (Flickable), viewport-height deprecated dibersihkan; audit view lain masih BELUM |

## Batch 5 Des 2026 (rilis 0.2.5) — keluhan gambar 1-7

| Keluhan | Status |
|---|---|
| Gambar 1: grid Worksheet tidak rapi atas-bawah | **FIX** — 3 baris digabung jadi SATU `GridLayout` (kolom dihitung sekali, `colspan: 2`) |
| Gambar 2 & 4: konten terpotong + ruang kosong kanan (APPEARANCE / DYNAMIC ISLAND) | **FIX** — `content-height: max(preferred, self.height)` di 10 halaman; toggle rata kanan |
| Gambar 3: shortcut tak bisa custom, record radial tak seperti C#, ikon SHORTCUTS kosong | **PARSIAL** — record radial + tombol ala C# + ikon keyboard FIX; custom/hapus/reset per action = BELUM |
| Gambar 4: comment toolbar + tinggi textbox | **FIX** — quick-reply jadi expand/collapse (chevron, paritas C# `IsPresetPanelOpen`), semua tinggi diseragamkan 40px (= MinHeight TextBox C#) |
| Gambar 6/7: markdown tampil literal (#, *) | **FIX** — komentar + deskripsi card pakai `MarkdownView` (heading/bold/list/quote) DAN selectable (blok polos = TextInput multi-baris, segmen bergaya = TextInput read-only) |
| Trello: autocomplete di move ngaco | **FIX** — filter `contains` (bukan prefix), klik baris menulis nama ke field, seleksi dibuang saat teks diedit (paritas C# `AutoCompleteBox`) |
| Trello window baru tidak bisa scroll | **FIX** — `CardListWindow` kini punya Flickable (dulu nol) |
| Status bar Explorer tetap hilang | **FIX** — `save-explorer-settings` kini mendorong `set_ex_show_status`; chrome dibaca ulang tiap panel dibuka |
| Tema Explorer Settings tidak ikut | **FIX** — `theme::sync_design_to_explorer_settings` dipanggil saat window dibuka |
| Live view radial beda dengan roda asli | **FIX** — konstanta preview disamakan dengan `radial.slint` (pelat, pembatas, hub, slot) |


Catatan teknis item G: trigger dari mouse yang dipetakan driver ke kombinasi keyboard bisa tiba
sebagai `Key::Unknown(222)`; sekarang VK-nya diteruskan dan tombol dicocokkan dua arah. Modifier
tetap dibandingkan PERSIS (bitmask) seperti C#. Unit test regresi: `keyboard_trigger_matches_unknown_vk_variant`.



## Rilis 0.2.7 (5 Des 2026 — batch kedua)

| # | Keluhan | Status |
|---|---|---|
| N | Terpotong ke KANAN di Settings (toggle, accent, chip) | **DIPERBAIKI + VERIFIKASI VM** — akar: kolom kontrol SettingRow `min=max=200px` memaksa baris multi-kontrol masuk 200px. Kini MIN=lantai (200 / `control-preferred`), MAKS=75% baris → tumbuh sesuai isi. Terukur di VM (960x760): Kepadatan `COMPACT/NORMAL/COMFORTABLE` lengkap, Accent swatch+hex+5 dot utuh, 0 piksel menyentuh tepi jendela.23 baris multi (input+tombol, chip, dsb.) dilepas dari kunci 200px. |
| O | Status bar Explorer hilang saat klik folder | **DIPERBAIKI** — bar status dipindah KE LUAR VerticalLayout jadi footer absolut (y = tepi bawah −28px); tinggi layout dikurangi 29px. Tidak lagi tergantung akumulasi posisi anak (akar terdorong keluar saat konten membesar). Terverifikasi render "60 items" di VM. Klik-folder perlu tes user. |
| P | Forja window kecil: prioritas tree, footer 1 baris, chip scroll | **DIPERBAIKI** — header `vertical-stretch:0` (sisa ruang → tree); footer `root.narrow` = SATU baris (56px): status ✓/✗ Master + BUAT MASTER + STOP + chip script dalam Flickable scroll horizontal; lebar normal tetap 100px dua baris. |
| Q | Tombol buat_master_duplikat sejajar KIRIM | **DIPERBAIKI** — tombol "DUPLIKAT PSD" (Fase 2, `buat_master_duplikat.py`) ditambahkan di header tree, sebaris & sejajar → KIRIM, dua varian (lebar & sempit), `enabled = has-manifest`. |
| R | Live ganti tema harus menjangkau window yang sudah terbuka | **DIPERBAIKI** — akar: Slint memberi tiap window OS instance `Design` sendiri; `ex_set_cell` dideklarasikan terlambat (tak terjangkau handler) & `theme_win_cell` tak di-clone. Kini `sync_chrome_to_windows` membawa ExplorerSettingsWindow + ThemePopupWindow, deklarasi cell di-hoist, semua handler tema (apply/reset/preset/user/icon-pack) di-isi. |
| S | Window anak (Explorer Ctrl+N) tetap hidup saat app utama ditutup/logout | **DIPERBAIKI** — spawn anak kini bawa `--parent-pid`; `platform::watch_parent` (OpenProcess handle dipegang, cek `GetExitCodeProcess==259` tiap 1 dtk via `slint::Timer`) → induk mati → `invoke_confirm_exit()` (simpan geometri lalu exit). Induk sudah mati saat start → exit langsung. `on_restart_app` sengaja TANPA `--parent-pid`. |
| J | Forja Reguler window kecil (prioritas tabel) | **BELUM** — butuh screenshot target |
| M | Sisa view terpotong | **SEBAGIAN** — Settings (semua halaman: content-height + content-width + kolom kontrol) beres & terverifikasi; view lain menyusul kalau ada laporan |

## Tambahan 8 Des 2026 (laporan abeng, belum dikerjakan)

### Widget dashboard terpotong saat Window chrome aktif **[RS]** — BELUM
- Gejala: grid 2x2 StatWidget di HOME terpotong (baris bawah / kartu LATE-POINTS terpangkas) begitu Settings → Appearance → Window chrome dipakai (native/custom/wrapped), padahal di mode lain utuh.
- Akar (dari kode, belum direproduksi di VM): tinggi baris widget memakai `root.height` mentah, tidak sadar offset chrome.
  - `ui/main.slint:2956` tinggi area konten: `root.height - root.chrome-content-y - (wrapped ? 8px : 16px) - 68px*ui-scale` — ini SUDAH sadar chrome.
  - `ui/main.slint:2976` + `:3030` tinggi tiap baris: `min((root.height - 68px*ui-scale - 42px)/2, 240px)` — masih pakai `root.height` dan konstanta 42px.
  - Saat cap 240px TIDAK aktif, isi grid = `(h - 68u - 42) + spacing 12 + padding-bottom 24 = h - 68u - 6`, sedangkan ruang tersedia `h - chrome-content-y - chrome-content-bottom - 68u` → lebih isi sebesar `chrome-content-y + chrome-content-bottom - 6`: **native 10px, custom 38px, wrapped 38px, headless 10px**. Cap hanya aktif bila `h >= 590px` (ui-scale 1); di bawah itu baris bawah terpotong. Native chrome memotong client area ±31px (titlebar OS) sehingga ambang 590px tercapai lebih cepat → keluhan muncul "hanya kalau pakai window chrome".
- Perbaikan yang direncanakan:
  1. Satu properti turunan `content-h` = `root.height - root.chrome-content-y - (chrome-wrapped ? 8px : 16px) - 68px*ui-scale`; pakai untuk tinggi Rectangle konten (`:2956`), bukan rumus terpisah.
  2. Tinggi baris = `max(88px, min((root.content-h - Design.space-md - 24px)/2, 240px))` — padding-bottom 24 + spacing 12 ikut dihitung, chrome otomatis terpakai.
  3. `card-scale` (`:2413`) dihitung dari `content-h`, bukan `root.height`, supaya teks/angka di kartu ikut mengecil sebelum terpotong.
  4. Guard `max(0px, ...)` supaya window sangat pendek tidak menghasilkan tinggi negatif.
  5. Alternatif lebih tahan banting (kalau mau sekali beres): buang tinggi eksplisit kedua HorizontalLayout, beri `vertical-stretch: 1` + `min-height: 88px` + `clip: true` → Slint membagi sisa ruang sendiri, apa pun gaya chrome-nya.
- Verifikasi wajib: build, jalankan di VM (`--size=960x640` lalu turunkan ke 960x560 / 520x480) di tiga gaya chrome, screenshot, ukur bbox kartu bawah vs tepi window (harus 0 px terpotong).

### Tombol master footer Forja bisa diatur di Script Manager **[RS]** — SELESAI 0.3.43
- Permintaan abeng (8 Des 2026): "buat footer tombol master masternya bisa di atur dong di pengaturan menu script manager untuk mengatur hide/show tombol, edit nama tombol bisa teks atau icon saja misal jika icon saja berarti harus ada tooltips, lalu bisa edit urutan tombol".
- Akar: halaman Script Manager port Rust masih placeholder — `ui/settings.slint` hanya 3 tombol toast ("Folder … belum dikonfigurasi", "Metadata skrip berhasil direload"); tidak ada cara menyembunyikan/mengganti nama/mengurutkan chip, dan `BatchScriptEntry` hanya membawa nama+file sehingga `IconKey`/`Enabled` dari `scripts.json` tidak pernah dipakai.
- Perbaikan: `BatchScriptEntry` + scan membaca `IconKey`/`Enabled`; writer `update_script_meta` + `apply_script_order`; kartu Script Manager (TAMPIL/SEMBUNYI, ubah nama, TEKS/IKON + picker ikon, ↑↓); chip ikon memakai `IconBtn.icon` (vektor) + `Tooltip` di BatchView; semua perubahan langsung ke `scripts.json` dan footer dibangun ulang tanpa restart.
- Verifikasi: unit test `batch_exec::` (ikon dua arah, entri tersembunyi tetap terdaftar, tulis Name/IconKey/Enabled/Order) + screenshot VM halaman Script Manager + footer chip ikon (lihat PERUBAHAN.md 0.3.42).

### Scroll horizontal wajib REVERSE **[RS]** — SELESAI 0.3.43 (arah dikunci di kode)
- Laporan abeng (8 Des 2026, diulang): "item atau tampilan yang menampilkan atau yang harus scroll horizontal masih harus reverse scroll mouse".
- Kontrak yang sudah dicatat sesi sebelumnya (13:15) tapi belum diimplementasikan: roda ke ATAS menuju item di KANAN, roda ke BAWAH menuju item di KIRI (arah viewport, bukan arah gerak konten); scroll vertikal & drag scrollbar tidak dibalik.
- Perbaikan: `ui/batch.slint` (dock chip footer) dan `ui/explorer.slint` (List Explorer: handler roda kartu + latar) — tanda `delta-y` dibalik; `delta-x` (tilt/trackpad) tetap natural.
- Verifikasi: perlu uji roda di VM (dock chip sempit + List Explorer) — scroll ke atas harus memunculkan item kanan.
