# Capability Map: Dynamic Island Work Hub

## Tujuan
Mengembangkan Dynamic Island BMachine menjadi permukaan glanceable untuk berpindah cepat, melacak pekerjaan, dan menjalankan interaksi yang dipilih user; tetap ringkas, dapat dikustomisasi, dan aman untuk data kerja.

## Modul

| Module id | Tanggung jawab | Bergantung pada |
|---|---|---|
| `island-navigation` | Pin/sembunyikan/urutkan tab, pemilih Semua Fitur, persistensi pilihan | — |
| `island-shortcuts` | Pintasan pilihan ke halaman/modul BMachine dan tampilan Trello | `island-navigation` |
| `island-tracking` | Pill status/progres dan metrik BMachine, bersumber dari event/state yang ada | `island-navigation` |
| `island-trello` | Ringkasan Trello read-only dan jalan ke tampilan kartu/daftar | `island-shortcuts`, `island-tracking` |
| `island-customization` | Pengaturan sumber, urutan, preferensi privasi, reset, migrasi konfigurasi | semua modul |

## Build order
`island-navigation` → `island-shortcuts` → `island-tracking` → `island-trello` → `island-customization`.

Customization bukan proyek editor bebas: setiap modul memberi kontrol minimum untuk pilihan yang diperkenalkannya; modul terakhir menyatukan kontrol, privasi, migrasi, dan reset ke satu panel setelah katalog tersedia. Setiap modul dapat diuji sendiri, tetap mempertahankan perilaku yang sudah ada, dan rilis bertahap tidak boleh menghapus akses ke halaman lama.

## Invariants
- Delapan halaman Dynamic Island dan widget sekarang tetap bisa dicapai; yang tidak dipin masuk ke “Semua fitur”, tidak dihapus.
- Pilihan disimpan di database setting BMachine, bukan file kredensial atau payload Trello.
- Data privat tidak otomatis tampil di pill. Trello read-only pada iterasi pertama.
- Aksi mutatif (mis. checklist, pemindahan kartu, eksekusi script) tidak termasuk MVP.
- Jangan membuat polling berat ketika Island tidak terlihat/fitur tidak aktif; pakai state/event saat tersedia.
- Perubahan kode Dynamic Island wajib build/test, verifikasi runtime di VM dan publish ke update server LAN mengikuti skill `mono-publish-guard`.

## Status
Disetujui user pada 2026-12-26 sebagai peta dan urutan. Belum ada implementasi; spesifikasi modul mengikuti.