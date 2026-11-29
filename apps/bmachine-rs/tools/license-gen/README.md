# Generator Kode Lisensi Sakuga

Tool offline untuk abeng — membuat kode lisensi tema Sakuga.
**Jangan dibagikan ke pembeli, jangan dimasukkan ke binary app.**

## Cara pakai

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
dipakai placeholder yang sama dengan `src/license.rs`
(`DEFAULT_LICENSE_SECRET`).

**WAJIB sebelum rilis:** set secret sendiri (string panjang acak),
pakai nilai yang SAMA saat:
1. Build app (`BMACHINE_LICENSE_SECRET=... cargo build`), dan
2. Generate kode (`BMACHINE_LICENSE_SECRET=... python3 gen_license.py ...`).

Mengganti secret membatalkan **semua** kode yang sudah diterbitkan
(pembeli + admin) — jadi ganti sekali sebelum rilis, lalu jangan
diubah. Jangan tulis secret di repo / chat / screenshot.

## Batasan (jujur)

Validasi offline pakai HMAC-SHA256 (simetris): secret verifikasi ada
di binary app — cukup untuk cegah pemalsuan kasual + bagi-bagi kode,
bukan DRM anti-bajak sempurna. Siapa pun yang mengekstrak secret
dari binary bisa generate kode. Kode admin juga terikat secret yang
sama (domain pesan terpisah), jadi jaga secret + jangan sebar kode
admin.
