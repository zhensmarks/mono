# Rencana implementasi lokalisasi BMachine

## Sasaran

Membuat bahasa pilihan aplikasi (`en-US` atau `id-ID`) berlaku untuk seluruh UI milik BMachine tanpa restart, dengan copy yang ditulis dan ditinjau menurut pedoman `LOCALIZATION_STYLE_GUIDE.md`. Ini bukan mekanisme terjemahan otomatis. Konten pengguna, Trello, file, PSD, spreadsheet, identitas, payload, identifier dan protokol tidak boleh berubah.

## Temuan dasar

- `BMachine.UI.Services.LanguageService` berisi hanya sekitar belasan pasangan string; sebagian besar tidak dipakai di AXAML.
- Pencarian awal menemukan sekitar 29 binding `Language[...]` pada Settings dan sebagian Dashboard; inventory kasar menemukan 1,563 nilai literal di properti teks AXAML pada sekitar 53 file. Angka ini masih mencakup brand, status code, data teknis dan label mikro yang harus dipilah, bukan diterjemahkan semuanya.
- `MainWindowViewModel` membuat `LanguageService` sendiri; child Dashboard/Settings kebagian service itu, sementara banyak window/controls tidak menerima service.
- `LanguageService` belum jadi owner stabil aplikasi; perubahan saat ini mengandalkan `PropertyChanged` indexer dan menyimpan setting, tetapi literal AXAML tidak ikut refresh.
- Startup Bootstrapper dan context menu shell menulis kalimat langsung tanpa locale.
- Target framework UI adalah .NET 8, Avalonia 11.3.22.

## Keputusan teknis awal

1. Satu instance `LanguageService` untuk lifetime aplikasi. Baca pilihan bahasa dari DB sebelum membuat Splash/Main UI; injeksikan ke MainWindowViewModel dan seluruh child VM yang sudah memiliki interface tersebut.
2. Tetap sediakan indexer service untuk binding lama, dan migrasikan literal XAML/controls ke `Loc` markup extension yang menghasilkan binding ke satu proxy observable stabil. Proxy ini di-refresh ketika service aktif diganti/locale berubah, jadi view yang dibuat sebelum inisialisasi bahasa pun ikut terlokalisasi setelah service siap; fallback sementara bukan binding mati. Avalonia mendukung markup extension yang mengembalikan Binding.
3. Copy disimpan di JSON UTF-8 per surface dan locale: `Assets/i18n/en-US/<surface>.json` dan `id-ID/<surface>.json`; key namespaced stabil (mis. `trello.card.delete.confirm`). Resource flat key-value; tidak memakai penyusun kalimat/konkatenasi.
4. Semua locale diwajibkan punya set key seimbang dan placeholder format sama. Locale kedua ditulis manual dengan konteks nyata; tidak ada auto-translate, machine-translate, atau copy key fallback yang dianggap selesai.
5. Missing translation kembali ke copy `en-US` dan key dicatat ke trace diagnostik. Jika key tidak ada pada kedua locale, production menampilkan pesan fallback yang dilokalkan (bukan `[Key]` atau teks debug); `MissingKeys` serta parity test menampakkan sumbernya saat development/test.
6. Bahasa UI tidak mengganti global `CurrentCulture` secara diam-diam. Format teks bernomor menerima culture dari service; format data spreadsheet/file tetap mengikuti aturan data-nya, bukan side effect bahasa UI.
7. Status/progress startup dan menu context native yang dibangun via C# juga memakai localizer. API/platform enum dan external content tetap fixed/data-driven.

## Fase implementasi

### A. Fondasi + kontrak resource (parent)
- RED tests: resource parity, curated strings, formatting/plurals, language switch persistence/event, missing-key behavior, markup extension binding.
- `LanguageService` memuat embedded JSON, satu instance current runtime, canonical `en-US`/`id-ID`, formatting helpers, key diagnostics dan notify indexer.
- `LocExtension` di namespace `BMachine.UI.Localization`, markup: `{loc:Loc Key=dashboard.stats.editing}`.
- App menginisialisasi bahasa persisted sebelum splash, berbagi service untuk shell/dashboard/settings, tidak membuat duplikat service.
- Build + tes dasar sebelum delegasi implementasi konten.

### B. Copy inventory dan konversi per surface
- **Settings + Dashboard** (seluruh Settings 296 kandidat, Dashboard 96) beserta language selector/format.
- **Dynamic Island + common controls/toast/loading** (Dynamic Island 106 kandidat + controls audit) termasuk strings yang dirakit code-behind/VM.
- **Trello + komentar + list cards** (UnifiedTrello, editing, revision, late, card panel, comment window/list); jangan menerjemahkan judul/isi data Trello.
- **MantraData / Forja / PSD / Robot**: istilah workflow yang diterima operator dipilih secara manual bersama glosarium; jangan ubah nama kolom/worksheet/data eksternal.
- **Explorer / FolderLocker / spreadsheet / task monitor / docs / dialogs / avatars / toolbox / plugin surfaces**.
- **Shell/splash/app dialogs, context menu, update and runtime notifications**.
- Setiap area memiliki file JSON English/Indonesia sendiri dan daftar file AXAML/C# miliknya. Subagent tidak berbagi file yang sama; parent review copy dan integrasi.

### C. Quality gates + UI review
- Scan ulang semua surface text-bearing, audit pengecualian brand/data/teknis; bukan cuma grep `Text=`.
- Test fallback key, JSON schema, parity key, placeholder parity/formatting, default locale, switching open window, new window, persistence, plural category, locale number/date output.
- Semua copy kedua bahasa direview dalam konteks per modul: grammar, naturalness, konsekuensi tindakan, overflow/compact layout.
- Build + seluruh RegressionTests + semua relevant pixel tests; verifikasi runtime dua bahasa. VM final wajib bila tersedia; kalau tidak, label render headless secara jujur.
- Setelah user-facing capability lengkap, isolasi perubahan sendiri, update UI design/localization docs. Publish LAN melalui `mono-publish-guard` hanya setelah memastikan scope worktree dan acceptance lengkap; jangan deploy langsung ke daily app.

## Risiko / mitigasi

| Risiko | Mitigasi |
|---|---|
| Ada banyak string literal tersembunyi di code-behind/VM/plugin | Audit spesifik surfaces, generator inventory regex/parser, runtime scan pass; jangan klaim lengkap dari pencarian AXAML saja. |
| Layout pecah karena string Bahasa Indonesia lebih panjang | Review per viewport + pixel tests; tulis copy ringkas alami, bukan potong paksa/ellipsis. |
| Bukan semua English harus dihilangkan dari Indonesia | Glosarium dan pengecualian teknis/brand/data eksplisit, review konteks operator. |
| Binding `{loc:Loc}` gagal di DataTemplate atau popup | Prototype focused test menggunakan Avalonia headless sebelum bulk migration. |
| Culture global mengubah parse/format data | Jangan ubah global culture; lokalkan format display secara eksplisit. |
| XAML/tooling banyak file dan merge conflict | Resources per-surface, owner area disjoint, no parallel edits same file. |
| DB/API strings dianggap bagian UI | Hanya copy yang dibuat aplikasi yang dilokalkan; value user/service tidak ditransformasikan. |

## Kriteria selesai

Ikuti Definition of done di `LOCALIZATION_STYLE_GUIDE.md`; worktree ini memuat perubahan besar lain yang tidak terkait dan tidak boleh tertarik ikut commit/publish.

## Referensi framework

- Avalonia custom markup extension dan binding-returning extension: https://docs.avaloniaui.net/docs/data-binding/markup-extensions
- Avalonia localization, runtime culture switch dan batas `x:Static`: https://docs.avaloniaui.net/docs/app-development/localizing
- Avalonia binding path/indexer/format: https://docs.avaloniaui.net/docs/data-binding/data-binding-syntax

