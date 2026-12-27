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
```

Alias: `status`/`activity`/`set-activity`, `clear`/`clear-activity`, `toast`, `note`/`send-note`.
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

Protokol MCP stdio: JSON-RPC 2.0 per baris (`initialize`, `ping`, `tools/list`, `tools/call`), protocol version `2024-11-05`. Notification tanpa `id` (mis. `notifications/initialized`) tidak dibalas.

## Perilaku island

- Pill idle menampilkan `judul · detail/progress` selama agent activity aktif dan tidak menyusut ke garis sampai activity dibersihkan.
- Toast tampil 4 detik di pill lalu kembali ke jam.
- Catatan agent masuk ke daftar catatan halaman percakapan island.
