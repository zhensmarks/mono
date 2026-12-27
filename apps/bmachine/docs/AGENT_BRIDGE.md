# AI Agent Bridge (CLI + MCP)

BMachine Dynamic Island bisa dipakai oleh agent coding lokal (Claude Code, Codex, Cursor, Antigravity, atau script PowerShell) tanpa membuka jendela utama. Adaptasi dari pola Luna Land: satu antrean file JSON lokal + server MCP stdio.

## Antrean

- Lokasi: `%APPDATA%\BMachine\agent-queue\` (mengikuti `BMACHINE_APPDATA_ROOT` jika di-set).
- CLI/MCP menulis `*.json` secara atomik (`.next` lalu rename).
- Proses BMachine yang berjalan membaca antrean tiap 350 ms dan menerapkannya ke Dynamic Island lewat UI thread.
- Jika BMachine sedang tidak berjalan, perintah tetap tersimpan dan diproses saat aplikasi dibuka.

## CLI

```powershell
# Progress live di pill island
& "C:\path\to\BMachine.App.exe" agent status -t "Building" -d "Compiling release" -p 75

# Selesai + toast
& "C:\path\to\BMachine.App.exe" agent status --clear -m "Build complete"

# Toast biasa
& "C:\path\to\BMachine.App.exe" agent toast -t "Agent" -b "Tests passed"

# Simpan catatan/link ke halaman Catatan island + toast
& "C:\path\to\BMachine.App.exe" agent note "https://example.com" -t "Agent"

# Taruh file hasil build ke rak Phone Transfer (langsung bisa diunduh dari HP)
& "C:\path\to\BMachine.App.exe" agent drop "C:\path\to\build.zip"
```

Alias: `status`/`activity`/`set-activity`, `clear`/`clear-activity`, `toast`, `note`/`send-note`, `drop`/`drop-file`/`send`.
Opsi: `-t/--title`, `-d/--detail`, `-p/--progress` (0..100), `-b/--body`, `-x/--text`, `-m/--message`, `--clear`.

Exit code: `0` perintah masuk antrean / bantuan, `2` argumen salah.

## MCP server

Tambahkan ke konfigurasi MCP agent (ganti path exe sesuai instalasi):

```json
{
  "mcpServers": {
    "bmachine": {
      "command": "C:\\path\\to\\BMachine.App.exe",
      "args": ["--mcp"]
    }
  }
}
```

Tool yang tersedia:

| Tool | Fungsi |
| --- | --- |
| `bmachine_set_activity` | Tampilkan judul, detail, dan progress 0–100 di pill island |
| `bmachine_clear_activity` | Hapus progress; opsional tampilkan pesan selesai |
| `bmachine_toast` | Toast singkat di island (default judul `AI Agent`) |
| `bmachine_send_note` | Simpan teks/link ke catatan island |
| `bmachine_drop_file` | Salin satu file lokal (APK, ZIP, laporan) ke rak Phone Transfer agar bisa diunduh dari HP |

Protokol MCP stdio: JSON-RPC 2.0 per baris (`initialize`, `ping`, `tools/list`, `tools/call`), protocol version `2024-11-05`. Notification tanpa `id` (mis. `notifications/initialized`) tidak dibalas.

## Perilaku island

- Pill idle menampilkan `judul · detail/progress` selama agent activity aktif dan tidak menyusut ke garis sampai activity dibersihkan.
- Toast tampil 4 detik di pill lalu kembali ke jam.
- Catatan agent masuk ke daftar catatan halaman percakapan island.

## Phone Transfer (LAN)

- Kartu **Transfer HP** ada di halaman File Dynamic Island (widget `files.phone`, bisa disembunyikan di Settings → Dynamic Island).
- Tombol **Aktifkan** menyalakan server HTTP lokal di port `51820` (fallback port acak bila terpakai), token pairing 32 hex tersimpan di `%APPDATA%\BMachine\phone-transfer\config.json`, QR berisi `http://<LAN-IP>:<port>/<token>/`.
- HP di Wi-Fi yang sama memindai QR → halaman web mandiri (tanpa aset eksternal). Upload maks 4 GB (streaming ke `phone-transfer\inbox`), download dari `phone-transfer\shelf`, catatan dari HP masuk ke Catatan Dynamic Island + toast.
- Tombol `+` memilih file untuk rak; tombol **Reset** merotasi token sehingga QR lama tidak berlaku. Server tetap aktif di sesi berikutnya bila terakhir dinyalakan.
- Catatan dari HP memicu `PhoneTransferService.NoteReceived` → `SendAgentNote(..., "HP")`; file masuk memicu toast `HP`.
