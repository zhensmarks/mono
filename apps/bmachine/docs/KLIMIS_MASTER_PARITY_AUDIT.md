# Audit Paritas Fungsi Photoshop Lanjutan — Dater v0.15.33 vs BMachine

Referensi: `PANDUAN.txt`, `_internal/resources/prepare_klimis_master.jsx`,
`_internal/resources/robot_idcard_experiment.jsx` (versi 0.15.33).
Pembanding lokal: `Scripts/bdater_process.jsx`, `src/BMachine.UI/Services/MantraData/*`.

## Hasil audit (status, bukan TODO implementasi massal)

| Fungsi Dater | Referensi | Status di BMachine |
|---|---|---|
| Robot / Isi Data PSD (klimis + spaces) | `robot_idcard_experiment.jsx` (klimisValues, prepareKlimisFields, alignColon*, PERLU QC, audit canonicalAuditText,Presisi migration, tanpa save/close) | Ter-porting di `Scripts/bdater_process.jsx` (jangan diubah pada tugas ini); lapisan C# `PhotoshopBridgeService.RunProcessAsync` + report JSON |
| Revisi Data PSD / Revisi Foto PSD | `replacePhotoRevisionTargets`, target FOTO/FOTO1/FOTO2 | Ter-porting (mode `revision` / `photo_revision` di `RunProcessAsync`) |
| Periksa Excel vs PSD (audit dokumen terbuka) | `canonicalAuditText`, `auditChecked/auditMatched/auditDifferences` | Ter-porting di JSX; belum ada planner C# pra-mutasi |
| **Bikin Master Klimis (F11)** | `prepare_klimis_master.jsx` | **Slice baru**: `KlimisMasterPlanner.cs` (preview/verifikasi rencana, murni C#, tanpa Photoshop) |
| Copy in Master (F12), konflik file tidak ditimpa | PANDUAN §Copy in Master | Belum di-port (di luar slice ini) |
| Uji koneksi COM / fallback CLI Photoshop | PANDUAN §LOKASI PHOTOSHOP | Ter-porting di `PhotoshopBridgeService` (STA COM → fallback `PhotoshopExePath`) |

Aturan keamanan yang wajib dipertahankan (semua jalur): JSX/planner tidak pernah
menyimpan dan tidak menutup PSD; pemeriksaan struktural dijalankan sebelum satu
layer pun diubah; migrasi Presisi lama hanya membuang layer bertanda
`__DATER_PRECISION__|` dan menampilkan kembali sumbernya.

## Slice yang diimplementasikan: Master Klimis preview/verification

`src/BMachine.UI/Services/MantraData/KlimisMasterPlanner.cs` — static planner murni:

- `BuildPlan(masterFileExists, masterPath, openDocSaved, layers, fields, labelRightProvider)`
  menghasilkan `KlimisMasterPlan` (IsValid, Errors, Slots). Semua pesan error
  mengikuti teks JSX (`Master PSD tidak ditemukan: …`, `Master sudah memiliki
  LABEL_/COLON_{header}…`, `Text Layer {header} tidak ditemukan.`, `Jumlah layer
  NAMA dan DATA berbeda…`, peringatan master terbuka belum tersimpan).
- Pemeriksaan struktural seluruhnya sebelum slot pertama direncanakan — meniru
  "All structural checks above run before any layer is modified".
- Geometri per slot: `baseX` = X minimum antar field; `colonX` = kanan LABEL
  terlebar + 8 px; `valueX` = colonX + 16 px; Y tiap layer mengikuti layer
  sumber; isi COLON = `':'` per baris label non-kosong (trim), `''` untuk kosong;
  pemisah baris `\r` (fromLines). LABEL memakai teks mentah (hanya COLON yang trim).
- `labelRightProvider`: JSX mengukur bounds duplikat LABEL setelah isi diganti —
  lebar glyph hanya diketahui di Photoshop. Tanpa provider, planner memakai
  `bounds[2]` sumber (dengan komentar eksplisit di kode).
- `ExtractLabelPattern(dataValues)`: pola label terumum dari kolom DATA hasil Atur
  Kolom ("pola label yang paling umum dipakai untuk master"); baris kosong/label
  hilang hanya jadi warning, tidak menghalangi (PANDUAN).

Payload `KlimisSlotPlan` dapat ditampilkan sebagai preview (daftar layer baru +
isi + posisi) sebelum `prepare_klimis_master.jsx` benar-benar dijalankan lewat
COM/CLI — preview tidak menyentuh dokumen.

### Call sites

- Terpasang: tidak ada pemanggil di VM/View (sesuai batasan tugas — VM/View dan
  `bdater_process.jsx` tidak diubah).
- Titik integrasi yang disiapkan:
  - `MantraDataViewModel` (baris ~391 `new PhotoshopBridgeService(_settings)` dan
    ~1696 `RunProcessAsync`): sebelum memanggil JSX master, panggil
    `KlimisMasterPlanner.BuildPlan(...)` untuk verifikasi, tampilkan
    `Errors`/`Slots` bila invalid, dan baru jalankan JSX master bila valid.
  - `PhotoshopBridgeService.RunProcessAsync`: pola dispatch yang sama (COM STA →
    fallback CLI) dapat dipakai untuk menjalankan `prepare_klimis_master.jsx`
    dengan config `DATER_KLIMIS_MASTER` (master path + fields).
  - Inventory layer `KlimisLayer` diproduksi dari JSX pembaca layer (read-only)
    di Photoshop; tidak ada akses file PSD dari C#.

### Verifikasi (jujur)

- `dotnet test tests/BMachine.UI.RegressionTests --filter KlimisMasterPlannerTests`
  → 13/13 pass (geometri, semua jalur error, kolon kosong, pola label).
- Subset Mantra Data lain yang relevan (`PhotoMatcherServiceTests`,
  `MantraDataSession/Dater/Nav/Rename/Ganda`) → 47/47 pass.
- `MantraDataColumnPresetTests` (7 gagal) berasal dari `ColumnPresetService.cs`
  milik tugas paralel lain yang masih dalam pengerjaan; tidak bersentuhan dengan
  slice ini.
- Tidak menjalankan Photoshop; tidak menyentuh dokumen pengguna; tidak ada publish.
