# Kontrak layout adaptif BMachine

## Arahan Abeng

- Gunakan C# di `apps/bmachine/` sebagai sumber perilaku, bukan batas perkembangan UX.
- Window kecil tetap dapat dipakai; prioritasnya tidak ada kontrol atau border yang terpotong.
- Pada Forja Reguler, tabel adalah area utama. Toolbar tidak boleh menghabiskan tinggi tabel.
- Textbox dan dropdown boleh lebih pendek. Tombol ikon + teks boleh menjadi ikon saja.
- Aksi sekunder boleh dipindahkan ke menu Lainnya pada ruang sempit (disetujui lewat klarifikasi).
- Interaksi harus segera merespons; animasi tidak boleh menunda navigasi.

## Keputusan implementasi

1. Hitung responsivitas dari lebar konten yang tersedia setelah panel samping, bukan ukuran layar.
2. Pertahankan pencarian dan pemilih bulan langsung di toolbar Reguler.
3. Kurangi lebar kontrol elastis sebelum mengubah struktur. Tinggi kontrol dan ukuran teks tetap nyaman dibaca.
4. Bila toolbar tidak cukup: tombol sekunder menjadi ikon dengan nama aksesibel; pada ruang lebih sempit pindahkan ke Lainnya.
5. Wrap menjadi fallback untuk kelompok kontrol yang memang tidak muat, bukan kebijakan semua kontrol langsung turun baris.
6. Tabel mengisi sisa tinggi; nama sekolah mendapat porsi kolom terbesar. Kolom pendukung menyusut lebih dahulu.
7. Elipsis hanya untuk isi teks panjang di dalam kontrol utuh. Nilai lengkap tetap tersedia melalui popup atau informasi konteks.
8. Shared Settings rows menggunakan lebar kontrol yang dibatasi ruang sebenarnya; tidak memaksa ukuran pilihan melewati panel.
9. Jangan menghilangkan validasi, konfirmasi, state, shortcut, ataupun fungsi C# saat memadatkan layout.

## Bukti fungsi C# yang sudah diperiksa

`src/BMachine.UI/Views/DashboardView.axaml` baris 948–970: tombol berlabel BUAT MASTER memanggil `BatchVM.ExecuteBuatMasterDuplikatCommand`. Perbedaan label DUPLIKAT dan BUAT MASTER di Rust perlu ditelusuri hingga callback sebelum merapikan affordance.

## Kriteria verifikasi

- Uji release pada window kecil dan lebar di VM, termasuk dengan panel samping mengurangi ruang konten.
- Ukur batas kanan textbox/dropdown terhadap panel, bukan hanya tepi window.
- Ukur toolbar dan ruang tabel; jangan klaim beres berdasarkan source atau compile saja.
- Uji pencarian, popup bulan, menu Lainnya dan aksi yang dipindahkan.
- Ikon rail diukur terhadap batas sidebar sebenarnya.
- Screenshot harus terkait executable yang benar; build lama bukan bukti perubahan.

Status: kontrak disepakati; implementasi dan verifikasi belum selesai.
