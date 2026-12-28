# Riset Dynamic Island BMachine — keputusan implementasi

## Acuan teknis dan visual

- **Aeri**: kode mini player menjaga lebar pill ketika lirik muncul dan membatasi area yang digambar selama transisi; catatan rilis juga mengonfirmasi impor lirik lokal. Ambil pola satu bentuk yang berubah, bukan menumpuk mini player di atas panel.[1][2]
- **Oyenza Studio**: layanan Windows berlangganan perubahan sesi, media, playback, dan timeline. Pill memakai cover kecil dan aksen warna; halaman fokus menampilkan countdown dan progres. Adaptasi event media dan hierarki informasi, bukan renderer atau asetnya.[3][4][5]
- **SelaBar**: arsitektur memisahkan display/hit-test dari watcher SMTC; thumbnail didekode saat berubah. Ini mendukung cache satu cover per lagu dan hitbox garis yang terpisah dari panel.[6]
- **Nusa, ReyLand, Dynamic Edge**: referensi produk untuk batas lingkup: musik/timer, cara menampilkan jadwal, dan docking. Bukan rujukan API atau kode implementasi.[7][8][9]
- **Microsoft**: GSMTC memberikan metadata, status, timeline, event perubahan, dan metode kontrol yang hanya berfungsi bila player mendukungnya.[10]

## Kontrak BMachine

1. Pertahankan tiga keadaan eksklusif: garis menempel ke tepi area kerja, pill mengambang, dan panel. Panel tidak menumpuk di bawah pill; navigasi tab tetap dan dapat digulir jika sempit.
2. Saat memainkan media, pill menampilkan cover kecil + satu info relevan, bukan jam kedua. Panel Musik memuat judul/artis, timeline dan kontrol sesi; kosong berarti tidak ada sesi, bukan metadata contoh.
3. Simpan impor `.lrc` lokal per lagu. Sinkronkan baris aktif dari posisi sesi; jeda atau seek mengikuti timeline Windows. Jangan mengunduh audio atau lirik online. Aeri dipakai sebagai referensi UX, bukan sebagai mesin pemutar.
4. Fokus memakai deadline, dengan mulai/jeda/lanjut/reset dan mode kerja/istirahat. Minum opt-in: interval, jam tenang, snooze, dan pengakuan. Jangan membuat polling ketika fitur idle.
5. Gunakan Avalonia dan tema Sakuga yang ada. Tempatkan adapter WinRT di batas Windows agar UI dan tes inti tetap dapat berjalan tanpa Windows Media. Tidak ada WebView, port renderer, atau penambahan layanan eksternal.

## Bukti lokal

Probe C# `.NET 8` membuka Windows Media Session Manager di mesin ini. Manajer merespons dengan `Session count: 0`; metadata lagu, kontrol, dan timeline saat media aktif masih perlu uji dengan player yang sudah dibuka pengguna. Probe tidak memutar musik atau mengubah instalasi harian.

## Sources

[1] https://github.com/grapedjuice/ytm-rs/blob/main/src/ui/mini.rs
[2] https://github.com/grapedjuice/ytm-rs/releases/tag/v0.5.0
[3] https://github.com/lucacadalora/oyenza-studio/blob/main/crates/poni/src/services/media.rs
[4] https://github.com/lucacadalora/oyenza-studio/blob/main/crates/poni/src/pill/media.rs
[5] https://github.com/lucacadalora/oyenza-studio/blob/main/crates/poni/src/pages/focus.rs
[6] https://raw.githubusercontent.com/kyyyyraa/SelaBar/main/ARCHITECTURE.md
[7] https://github.com/rama2555/nusa
[8] https://www.microsoft.com/en-ph/p/reyland/9n9l2wdmkjrg
[9] https://apps.microsoft.com/detail/9pf1587ksn2k?hl=en-US&gl=US
[10] https://learn.microsoft.com/en-us/uwp/api/windows.media.control.globalsystemmediatransportcontrolssession?view=winrt-28000
