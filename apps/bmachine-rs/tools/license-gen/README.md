# Generator Kode Lisensi Sakuga

Tool offline untuk abeng — membuat kode lisensi tema Sakuga.
**Jangan dibagikan ke pembeli, jangan dimasukkan ke binary app.**

## Aplikasi (klik 2x) — `keygen.html`

Dobel-klik `keygen.html` (buka di Chrome / Edge / Firefox) → masukkan
**password generator** → tempel ID komputer pembeli → klik Generate →
salin kodenya. Ada juga tombol Kode Admin.

- **Terkunci password:** aplikasi minta password yang abeng setting.
  Bila ada yang menyalin file ini, mereka tetap tidak bisa memakai
  tanpa password. 3x salah → terkunci 15 menit.
- **Password dienkripsi gila-gilaan:** password TIDAK disimpan polos —
  hanya salt + hash **PBKDF2-HMAC-SHA256, 600.000 iterasi** (OWASP).
  Verifikasi pakai WebCrypto (native). Ganti password dengan:
  `python3 set_password.py` (minta password baru 2x, lalu
  `keygen.html` diperbarui).
- Kode yang dihasilkan SAMA PERSIS dengan `gen_license.py` (sudah
  diverifikasi: admin + 3 ID komputer contoh cocok).

## CLI — `gen_license.py`

```bash
# Kode pembeli (nempel ke satu komputer):
python3 gen_license.py --machine-id "AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE"
# → SAKUGA-XXXX-XXXX-XXXX

# Kode admin (buka Sakuga di komputer mana saja, khusus abeng):
python3 gen_license.py --admin
# → SAKUGA-ADMIN-XXXX-XXXX
```

Pembeli mengirim "ID Komputer Saya" (tampil di Settings → Tema →
Aktivasi Sakuga) ke abeng; abeng generate kode dengan ID itu dan
mengirim kodenya ke pembeli. Kode hanya jalan di komputer itu —
dipakai di komputer lain, app menolak ("Kode ini untuk komputer
lain").

## Secret

Secret dibaca dari env `BMACHINE_LICENSE_SECRET`. Bila tidak diset,
dipakai default yang sama dengan `src/license.rs`
(`DEFAULT_LICENSE_SECRET`) — **sejak 2 Des 2026 default itu sudah
secret ASLI** (bukan placeholder lagi; abeng: "cantumkan saja karena
nantinya github akan di private").

Mengganti secret membatalkan **semua** kode yang sudah diterbitkan
(pembeli + admin) — jadi ganti sekali sebelum rilis, lalu jangan
diubah. Jangan tulis secret di repo / chat / screenshot.
**Repo masih publik saat secret dicantumkan — segera private-kan.**

## Batasan (jujur)

Validasi offline pakai HMAC-SHA256 (simetris): secret verifikasi ada
di binary app — cukup untuk cegah pemalsuan kasual + bagi-bagi kode,
bukan DRM anti-bajak sempurna. Siapa pun yang mengekstrak secret
dari binary bisa generate kode. Kode admin juga terikat secret yang
sama (domain pesan terpisah), jadi jaga secret + jangan sebar kode
admin.
