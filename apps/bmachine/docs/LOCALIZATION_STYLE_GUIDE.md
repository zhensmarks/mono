# Panduan Bahasa BMachine (English / Indonesia)

## Tujuan

Pilihan bahasa harus mengubah **seluruh teks antarmuka yang ditulis BMachine** secara konsisten, termasuk shell, halaman, dialog, menu konteks, tooltip, status/toast, validasi, error yang ditampilkan, dan label aksesibilitas. Ini pekerjaan editorial produk, bukan terjemahan otomatis atau penggantian kata satu-per-satu.

## Suara produk

### English (`en-US`)
- Ringkas, jelas, ramah, dan profesional. Gunakan idiom UI yang memang dipakai penutur Inggris; jangan pertahankan susunan kalimat Indonesia.
- Label tombol berupa tindakan spesifik, umumnya sentence case: `Save`, `Cancel`, `Choose folder`, `Retry`.
- Hindari jargon internal, singkatan buatan, dan pesan debug di UI. Jelaskan akibat/error dan langkah berikutnya.

### Indonesia (`id-ID`)
- Bahasa Indonesia kontemporer yang wajar untuk aplikasi kerja kreatif/operasional. Gunakan kata yang benar-benar lazim bagi operator BMachine; jangan memaksakan padanan baku yang terasa asing atau menyalin tata bahasa Inggris.
- Utamakan frasa pendek tanpa subjek bila konteks kontrol sudah jelas. Jika pesan butuh penjelasan, gunakan kalimat Indonesia lengkap yang natural, bukan terjemahan struktur English.
- Hindari bahasa birokratis/kaku, kata ganti yang tidak perlu, campur Inggris-Indonesia secara acak, dan variasi istilah untuk konsep yang sama.
- Aksi harus tetap konkret: pengguna tahu apa yang akan terjadi dan apakah data disimpan, dibatalkan, dihapus, atau hanya dipratinjau.

## Glosarium awal (terapkan konsisten; tinjau bila konteks domain perlu)

| Konsep | `en-US` | `id-ID` | Aturan |
|---|---|---|---|
| Simpan perubahan | Save | Simpan | Jangan pakai “Submit” untuk pengaturan lokal. |
| Buang perubahan draft | Cancel | Batal | Bedakan dari menghapus data. |
| Kembali ke pilihan awal | Reset to defaults | Kembalikan bawaan | Sebut cakupannya bila reset tidak mencakup semua pengaturan. |
| Pengaturan aplikasi | Settings | Pengaturan | Judul/menu utama. |
| Tampilan visual | Appearance | Tampilan | Bukan “Penampilan”. |
| File pada komputer | File | File | “File” lebih lazim bagi pengguna BMachine; gunakan konsisten, jangan selang-seling “berkas”. |
| Folder | Folder | Folder | Pertahankan istilah lazim pada OS/UI. |
| Refresh daftar/data | Refresh | Muat ulang | Gunakan “Perbarui” hanya untuk update versi aplikasi. |
| Update versi aplikasi | Update | Pembaruan | Bedakan dari “muat ulang”. |
| Upload / download | Upload / Download | Unggah / Unduh | Jika label fitur tetap memakai istilah umum “Upload”, tetapkan keputusan per modul dan jangan campur pada layar yang sama. |
| Due date | Due date | Tenggat | Gunakan pada konteks kerja; format tanggal mengikuti culture. |
| Error yang bisa dipulihkan | Try again | Coba lagi | Pesan harus menyebut tindakan yang aman. |
| Busy state | Loading… / Saving… | Memuat… / Menyimpan… | Jangan pakai “Processing...” tanpa konteks. |
| Clipboard | Clipboard | Clipboard | Pertahankan nama konsep OS yang dikenal; kalimat tindakan Indonesia: “Salin ke clipboard”. |
| Task Monitor / Dynamic Island | Nama produk/fitur | Nama produk/fitur | Jangan diterjemahkan sebagai nama diri; deskripsi di sekitarnya tetap dilokalkan. |
| Trello, Photoshop, Google Drive, DATER, BMachine, Sakuga | Nama produk | Nama produk | Jangan dilokalkan atau diubah ejaannya. |
| API, PSD, CSV, JPG, PNG, ID, URL, RGB | Akronim/format teknis | Akronim/format teknis | Pertahankan; terjemahkan penjelasan biasa di sekitarnya. |

Glosarium ini baseline, bukan izin untuk menerjemahkan istilah domain secara mekanis. Tambah keputusan baru di tabel yang sama setelah melihat konteks nyata; satu konsep harus punya padanan stabil di seluruh UI.

## Batas lokalisasi

**Lokalkan:** teks chrome/UI milik BMachine, bantuan, status, konfirmasi, kesalahan user-facing, placeholder, nama menu/aksi, teks accessibility, tanggal/angka/format nilai yang dibuat aplikasi.

**Jangan lokalkan:** nama/isi yang berasal dari pengguna atau layanan (nama sekolah/orang, judul/komentar kartu Trello, nama file/folder, teks Photoshop, isi spreadsheet, skrip, clipboard, alamat/path, nama akun), product/brand, ID teknis, protokol, enum/persisted values, command/API payload, file names/extensions, literal yang harus cocok dengan sistem eksternal. Format nilainya dengan culture hanya bila aman dan tidak mengubah data mentah.

## Pedoman penulisan

- Setiap key punya dua copy **ditulis terpisah berdasarkan makna dan konteks**, bukan hasil menyalin lalu mengganti kata. Review Bahasa Indonesia dan English sama-sama; jangan menjadikan salah satu salinan struktur kaku bagi yang lain.
- Pakai sentence case untuk kalimat dan label biasa. ALL CAPS boleh dipertahankan hanya pada badge/label mikro yang memang begitu di desain; istilahnya harus tetap benar pada kedua bahasa.
- Jangan gabungkan potongan string yang akan menghasilkan tata bahasa berbeda. Tulis pesan lengkap per locale; untuk jumlah gunakan bentuk tunggal/jamak atau kalimat tanpa bentuk plural yang dipaksakan.
- Placeholder bernama/posisional harus sama di kedua locale (`{0}`, `{count}`, `{name}`), berurutan valid, tidak hilang/berubah tipe. Jangan konkatenasi kata Inggris di sekitar nilai dinamis.
- Jangan terjemahkan literal untuk menghilangkan campuran bahasa jika yang benar adalah mempertahankan istilah industri. Sebaliknya, jangan biarkan kalimat UI tetap Inggris hanya karena satu istilah teknis memang perlu tetap Inggris.
- Gunakan satu istilah secara konsisten dalam satu alur: tombol → loading → sukses/error → tooltip/accessibility name.
- Jangan merubah tata nama internal/identifier hanya untuk lokalisasi. Teks UI dan data key adalah dua hal berbeda.

## Proses editorial wajib

1. Inventarisasi sumber string UI dan tandai: UI buatan aplikasi, data dinamis, product/technical term, atau log non-UI.
2. Tetapkan/glossary-kan istilah berulang sebelum menerjemahkan satu modul.
3. Susun copy dengan melihat **aksi, keadaan, siapa pelakunya, konsekuensi, dan ruang UI**. Gunakan referensi/mockup saat konteksnya belum jelas.
4. Review pasangan English/Indonesia per konteks layar: natural, konsisten, tidak ambigu, tidak lebih panjang hingga overflow.
5. Uji perubahan bahasa saat window/view sudah terbuka dan saat view baru dibuka. Tidak boleh memerlukan restart; state pilihan tetap tersimpan.
6. Tambahkan test parity key, placeholder, missing-key fallback, runtime refresh, culture/format, serta test tiap family screen.
7. Bila terjemahan domain/operasional punya dua makna masuk akal, jangan tebak secara massal: baca alur sumber dan data yang ditampilkan; hanya tanya pemilik jika maknanya tetap tidak bisa dipastikan dari repo.

## Definition of done

- Semua teks **milik aplikasi** yang tampil kepada pengguna sudah tercatat di katalog kedua locale atau ditandai eksplisit sebagai fixed brand/technical token.
- Tidak ada control/view utama yang diam-diam tetap menggunakan literal satu bahasa.
- Ganti `id-ID`↔`en-US` memperbarui semua surface yang masih hidup dan surface yang dibuka kemudian, tanpa restart.
- Bahasa tersimpan untuk sesi berikutnya; format angka/tanggal mengikuti locale; user data dan identitas eksternal tetap identik.
- Katalog pasangan seimbang, placeholder valid, fallback English terdiagnosis saat development, tidak menampilkan `[Missing.Key]` ke pemakai produksi.
- Build, regression, UI/culture tests lulus; preview/live capture disertakan dan dilabeli sumbernya.

## Catatan implementasi

Pilih struktur katalog setelah audit: satu katalog per modul/fitur supaya copy dapat ditinjau dan subagent tidak saling menimpa file. Jangan mulai terjemahan massal sebelum bentuk runtime/resource dan format key disepakati di `LOCALIZATION_IMPLEMENTATION_PLAN.md`.