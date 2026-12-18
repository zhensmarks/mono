# TEAM IT — rekonsiliasi backlog BMachine sebelum Inkfolk

Task Lead: `t_7edf697d` · snapshot 18 Desember 2026, sekitar 09:30–09:40 WIB.
Status: **temuan siap untuk review dex/default, bukan izin commit atau deploy**.

## 1. Kesimpulan dan keputusan Lead

1. Backlog tidak hilang: banyak implementasi berada di working tree, termasuk yang sudah pernah dirilis. Status kartu `done` tidak berarti committed, dan `ready`/`blocked` tidak berarti belum ada implementasi fallback.
2. Baseline harian, output publish, payload lokal dan payload NAS saat pemeriksaan identik **15.25.36.0**. Sakuga/Seigaiha/HOME polish sesudah baseline itu masih source/dev, bukan harian.
3. Jangan jalankan ulang kartu lama secara otomatis. Cocokkan scope/handoff/source terlebih dahulu; jangan membuat implementer duplikat untuk pekerjaan yang sudah ada.
4. **Lead menyetujui arah arsitektur Inkfolk dengan syarat, bukan integrasi/production readiness.** Embedded Jint core + renderer asli offline, Magick Q8, resolver bersama dan persistence additive adalah pilihan yang diterima. Backend tetap satu pemilik task `t_268d69f6`. Kartu tetap blocked sampai dex membaca handoff ini, menyepakati baseline/hotspot dengan pemilik terkait, dan melepasnya secara eksplisit. Spike bounded/parity harus lulus sebelum integrasi.
5. **Dex/default satu publisher dan penutup tracked work.** Backend/frontend/bmachine/reviewer/qa tidak publish atau bump versi sendiri. Tidak ada perubahan assignee/status kartu lain pada triage ini.
6. K-3 tidak boleh ditafsirkan selesai atau disetujui: review `t_7688e599` done dengan verdict **BELUM DISETUJUI**, masih rencana tanpa implementasi.

Alasan: source, biner, pengujian, dan status board merupakan empat bukti berbeda. Mencampurnya akan mengulang edit, menyeret aset privat, atau mengirim biner yang tidak mewakili kode terbaru.

## 2. Bukti aktual yang diperiksa

### Git

- Workspace: `D:\#DATA ABENG\#PROJECT\mono`.
- `git rev-parse HEAD origin/main`: keduanya `5bd761dc6fa386f72f9ef86ce793c54c2de09a0c`.
- `git rev-list --left-right --count HEAD...origin/main`: `0 0`. Ini **ref origin/main lokal**, tidak ada fetch/push atau pembuktian remote baru pada triage ini.
- HEAD log: `5bd761d`, 16 Des 2026 16:14:14 +07:00, TONE clipping mask bawah-ke-atas. Commit bump sebelumnya yang terlihat: `3200879` 15.25.18; versi csproj pada index sekarang 15.25.21, working copy 15.25.36.
- `git status --porcelain=v1 -z`: **99 modified entries + 146 untracked entries**. Tidak ada staged entry atau whole-path deletion.
- `--untracked-files=all`: **1.318 untracked files**, bukan 146 file. Kelompok: `apps/bmachine-island` 10; `apps/bmachine-plugin-buleen` 974; `apps/bmachine-rs` 2; `apps/bmachine` 186; `dev/evidence` 37; `docs/sakuga-preparation` 109.
- `git diff --stat`: 97 file dengan content diff, 5.165 insertions dan 2.027 deletions. Dua status-only tanpa content diff: `Views/CommentListView.axaml` dan `tests/BMachine.UI.RegressionTests/BMachine.UI.RegressionTests.csproj`. Jangan normalisasi massal untuk menghilangkan noise.
- Diff csproj mencakup bump 15.25.21 → 15.25.36 dan blank lines dari proses publish. Jangan menganggap bump sudah committed.

### Harian / local / NAS

| Target dibaca | FileVersion / versi | SHA256 aktual |
|---|---|---|
| `D:\#DATA ABENG\BMachine v2\BMachine.App.exe` | 15.25.36.0 | `C9EEB77AF606AAA8995182CD1C727F3D524C3F796B3ED0CFE79A0E2C42573014` |
| `mono\BMachine\BMachine.App.exe` | 15.25.36.0 | sama |
| `mono\updates\payload\BMachine.App.exe` | 15.25.36.0 | sama |
| `U:\#MASTER DESIGN\SOFTWARE\#PROJECT ROBOT\BMachine\payload\BMachine.App.exe` | 15.25.36.0 | sama |
| manifest lokal + mapped NAS | 15.25.36 | field sha256 sama dengan exe |

Empat exe masing-masing 159.185.004 byte; mtime 17 Des 2026 15:51:52 +07:00. Manifest lokal/NAS sendiri identik hash `9B70A73671D3C0E28359609BAE85019F76DEED0640B7C7902A2A0645777633C2`. Changelog lokal/NAS identik `7AD49ACDAFB787D6A8E1801A1DCDCF7FA6FF2B3B5894A095A9431DAB70371C78`, 26.729 byte; versi tertinggi dan entri pertama 15.25.36.

`net use`: U: mapped ke `\\delapanmataair\Editor`. UNC manifest yang dibaca terpisah juga 15.25.36/hash sama, tidak ditemukan mismatch UNC/mapped pada snapshot ini. Hash NAS diambil dengan PowerShell `Get-FileHash`, bukan MSYS stat.

Proses harian aktif: PID **25992**, executable path install harian di atas. Tidak disentuh. Hash file di disk tidak membuktikan image dalam proses sudah direstart atau perilaku UI saat ini. Tidak ada dotnet/cargo/rustc pada enumerasi nama proses saat pemeriksaan; tetap cek ulang sebelum build lain.

Bukti penunjang untuk source sesudah release: mtime `WidgetDecoration.cs`, `StatValuePanel.cs`, `SakugaFxHost.cs` lebih baru daripada exe baseline. Pencarian metadata biner harian menemukan `ApplicationAppearance` dan `AvatarSelectionViewModel`, tidak menemukan `SakugaFxHost`, `SakugaMotionPolicy`, `StatValuePanel`. Marker negatif hanya penunjang, bukan pengganti uji perilaku.

### Board / sumber sesi

Query SQLite **URI mode=ro** pada DB aktif dari `HERMES_KANBAN_DB` untuk discovery, lalu native `kanban_show` untuk kartu kunci. Snapshot: 55 done, 10 blocked, 4 ready, 1 running (Lead ini), 1 archived. Tidak ada board mutation lewat SQL/CLI.

`hermes profile list` membuktikan profil backend, frontend, qa, reviewer, bmachine, lead dan default ada; **coding/asisten tidak ada**. Status gateway tersedia tidak menjamin provider dapat menjalankan tugas: kartu bmachine pernah mencatat HTTP403, jangan retry provider yang sama tanpa verifikasi.

Sesi yang diminta dibaca melalui `session_search(profile="default", session_id="local-0eaec1a6ece9b19c994615be6aa172d411d4e5c116d77f4c5505ae9eb389a6e9")`:
- Pesan 51421 berisi output nyata Release build 222 warnings/0 errors dan full rebuilt **605 passed, 0 failed, 0 skipped**.
- Pesan 51423–51424 adalah inspeksi screenshot produksi Skia untuk Seigaiha dark1200/light650.
- Pesan 51427 menyatakan source/dev, belum dipasang harian.
- Pesan 51461–51463 memulai permintaan audit struktur/design/RAM/DB dan membuat `t_70791ed8`; bukan bukti perbaikan audit selesai.

## 3. Matriks workstream: source / commit / test / deploy

Semua angka tes historis di bawah **bukan rerun oleh Lead**, dan tidak dijumlahkan karena suite saling overlap/berubah. Tidak ada bukti tes kandidat kumulatif saat ini dari run Lead.

| Workstream dan sumber | Source / pemilik terakhir | Commit | Test/review yang tersedia | Deploy state |
|---|---|---|---|---|
| Baseline Ink theme + radial shortcut hotfix: `t_02879f4b`, `t_95c7ef41`, `INK_APPLICATION_STYLE_HANDOFF.md` | App/Settings/Dashboard/theme dirty; fallback dex, legacy label coding | tidak committed sebagai perubahan backlog; HEAD masih 5bd761d | kartu hotfix mencatat 499 full +13 pixel dan 5 thread regressions; handoff Ink sendiri memperingatkan suite sebelumnya mendahului fix final | 15.25.36 terbukti disk lokal/NAS/harian; restart image aktif tidak diverifikasi |
| Static Inkfolk gallery: `t_4e3b1c7b`, avatar source dan picker | 33 PNG unik + license/manifest; legacy coding/fallback dex | avatar_01..20 modified, tambahan aset untracked | kartu: 20 focused + debug build; Lead menghitung 33 file/33 SHA unik dan semua hash cocok manifest baseline | aset ada di manifest 15.25.36; ini **bukan editable renderer** |
| Forja/BATCH: `t_b125dc5d`, `t_9b5aeafc`, `t_3760bae2`, `t_b06a21fb`, handoff FORJA_* | services/viewmodel/views/tests baru + dirty; legacy coding/fallback dex | belum committed sebagai backlog | 318 pada initial partial parity, kemudian 352 full pipeline di handoff; initial kartu ready masih mencatat omissions periodic sync/TUGAS/LEPAS/PSD cache | kartu lain melaporkan 15.25.6 dan baseline kumulatif sesudahnya; current exe hash tidak membuktikan tiap omission teratasi |
| Floating BATCH/TONE/DOC + LOG: `t_08ad6a93`, `t_9140be4f` | FloatingPanelHost, PanelFloatingWindow, TabDetachGesture, workspace prefs dirty/untracked | belum committed | kartu lanjutan done: 368 headless; native restart/update belum exercised | historis 15.25.9, current baseline 15.25.36; `t_08ad6a93` ready berpotensi stale, jangan implement ulang |
| Settings/sidebar/profile/nav/update polish: `t_f7085535`, handoff SETTINGS/DASHBOARD/UPDATE_* | Settings/Dashboard/shared styles sangat dirty; legacy coding/fallback dex | belum committed | sidebar handoff 38 focused; saat itu 433 passed/1 nav failure. Banyak kartu kemudian done; final source perlu suite baru, jangan membawa failure lama sebagai current defect | beberapa handoff source-only, baseline release sudah lebih baru; per-feature parity perlu uji kandidat |
| SEND-LOGO / _place_on_layer | dua JSX modified | diff masih uncommitted | tidak ada Photoshop behavioral test baru pada triage | **source = payload lokal = harian = NAS aktual**. Hash SEND-LOGO `CDAF15936F1DBECD3D64E75C6386029241FAF4D777567551F51D0EF00CE7848A`; place `5E88E70A770B50956F2EF3207CFE39DC93E606A70863F53280D147CA186E6EA9`. Jangan rilis ulang hanya karena dirty |
| Buleen adapter/native + island: `t_8ff75cfa`, `t_c969f372`, `t_40728a5c` | PluginManager dirty; managed adapter dan native crate/island untracked; legacy fallback dex | belum committed, native crate target juga untracked | matte kartu ready mencatat cargo release/snapshot; hover ready mencatat 5 tests dan hash lama `40AC...` | actual daily/NAS DLL saat ini `B20DC6D31D9EFFB3E2EC027780B64C74B90371825FD67F81FBBAF7093FC8160E`, sesuai manifest. **Berbeda hash klaim hover lama**, jangan klaim hover fix live tanpa identifikasi biner ulang |
| Sakuga fondasi: `t_6bd78e09`, `SAKUGA_IMPLEMENTATION_HANDOFF.md` | aset/services/controls/Settings/theme source ada, bmachine + fallback dex | baru/uncommitted | handoff 34 focused; kartu parent mencatat full 512, Release dan Skia. 30-effect parity, atlas/HiDPI/performance/transaction masih backlog | tidak harian/NAS baseline; kartu tetap blocked untuk remaining acceptance |
| Sakuga continuation: `t_fdadf594`, `SAKUGA_CONTINUATION_HANDOFF.md` | outline, motion OS policy, SFX bounded source ada; bmachine/fallback | baru/uncommitted | Lead membaca log aktual **40/0/0**; kartu parent full527/Release/Skia | source/dev, no deploy; atlas/full30/performance belum selesai |
| Doodle / Rust widget variants / Seigaiha: `t_2a5de2cc` s.d. `t_e0481d00`, handoff WIDGET/DOODLE/SEIGAIHA_* | WidgetDecoration.cs dan tests untracked; pemilik bmachine, keputusan visual dex | belum committed | exact log **62/0/0**, uniform log **72/0/0** dibaca Lead; parent uniform full599 dan screenshot dicatat kartu | source/dev. Interpretasi tile lama **superseded** oleh lima corner circles uniform |
| HOME Sakuga polish: `t_e6295f42`, `SAKUGA_POLISH_HANDOFF.md` | StatWidget dirty + StatValuePanel untracked; bmachine | belum committed | handoff82 focused; sesi output51421 dan kartu parent full605/Release/Skia | source/dev, bukan 15.25.36 |
| Audit/K-3: `t_70791ed8`, `t_de39ef48`, `t_6f803f7a`, `t_7688e599`, ARCHITECTURE_AUDIT_FOUNDATION.md | audit/rencana saja; backend pemilik rencana, reviewer pemeriksa | tidak ada implementasi K-3 dari kartu tersebut | reviewer Roslyn ledger293/71files cocok; **BELUM DISETUJUI** untuk async placebo, callsites, delta53 dan helper baru | tidak ada deploy K-3; done artinya penyusunan/review rencana selesai |
| Editable Inkfolk: `t_268d69f6`, `t_24874797`, INKFOLK_EDITOR_IMPLEMENTATION_PLAN/REVIEW.md | **belum implementasi**, backend satu pemilik | tidak ada commit | reviewer membuktikan Node/API6style dan Magick raster, tetapi **spike Jint belum**; Lead conditional design approval | tidak deploy; preserve blocked sampai dex release gate |
| Rust independent changes | db.rs/main.slint/radial.slint modified, plugins.rs/native DLL untracked | tidak committed | tidak ada verifikasi Rust baru pada triage | kanal Rust terpisah; jangan ikut payload C# karena kebetulan satu repo |

## 4. Pemulihan aman dan scope yang harus ditahan

### Aman dipersiapkan setelah izin dex (tidak dilakukan Lead)

- Buat snapshot byte-level working tree dan inventory path/status/hash di lokasi aman yang disepakati; simpan file tracked/untracked relevan tanpa reset/stash/clean. Jangan upload snapshot mentah ke repo publik.
- Pisahkan allowlist **source + tests + provenance/license** tiap slice. Pertahankan satu baseline cumulative dependency graph; jangan mengekstrak patch berdasarkan nama kartu saja karena satu file berisi beberapa workstream.
- Pertahankan biner baseline15.25.36, manifest/changelog matching dan backup harian sebagai rollback. Git HEAD saja tidak dapat membangun ulang baseline rilis karena source-nya uncommitted.
- Pulihkan bukti tes/screenshot yang masih ada. Lead menemukan exact/uniform/continuation logs dan dua screenshot Seigaiha yang dirujuk sesi; full605 dibuktikan output sesi, bukan file build.log/full.log/tests.log (tiga kandidat path itu tidak ditemukan). Jangan invent log path baru.
- Source Forja, workspace floating, gallery, Sakuga dan Seigaiha dapat dipertahankan, tetapi completeness diverifikasi pada kandidat, bukan dipercaya dari `done`.

### Wajib konfirmasi Abeng/dex sebelum masuk commit atau release

- Tidak ada whole-file deletion saat snapshot, tetapi ada banyak penghapusan baris (mis. DOC code-behind/ikon/style). Unknown deletions atau penghapusan aset/private-looking folder tidak dianggap otomatis diizinkan. Jangan mengulang konfirmasi deletion yang sudah punya bukti izin; periksa provenance spesifiknya.
- `apps/bmachine-plugin-buleen/target/**` mengandung ratusan generated build files dan DLL; **bukan source commit allowlist**. Exclude dari staging, tidak perlu dihapus.
- `apps/bmachine-island/**`, native/managed Buleen integration, Rust plugins, `dev/evidence/**`, `docs/sakuga-preparation/reference/**`: tentukan kepemilikan, kebutuhan distribusi, license dan apakah bukti memuat data pelanggan. Jangan `git add -A`.
- Materi legacy Sakuga licensing/compatibility harus security review sebelum masuk repo publik. Tidak menampilkan/merotasi key atau menyimpan raw secret pada handoff/board. Nama/seed/config avatar jangan dimasukkan log publik.
- Changes yang terkait kanal Rust, pekerjaan unrelated dan private customer assets harus terpisah; tidak ikut C# release tanpa keputusan eksplisit.
- Perubahan default komponen Action/Master/payload memengaruhi PC kantor. Manifest saat ini Aplikasi/Master/Action `included:true`; pertahankan perilaku, jangan mengubah scope update diam-diam.
- Native DLL Buleen hash kini berbeda dari bukti hover terdahulu: konfirmasi lineage biner/source/ABI sebelum memasukkan native rebuild kumulatif.
- Izin deploy harian/restart terpisah dari persetujuan arsitektur atau publish NAS. Harian masih aktif, jangan stop/copy-launch diam-diam.

## 5. One-owner dan collision gates

Tidak ada mass reassignment. Daftar ini adalah routing yang harus dikonfirmasi dex pada kartu existing sebelum worker diberi lease; satu task tetap satu pemilik.

| Area/tahap | Pemilik | Gate / urutan |
|---|---|---|
| Keputusan scope/architecture/hotspot | Lead | satu keputusan teknis dicatat di handoff + kartu pemilik |
| Recovery baseline + publisher | dex/default | preserve existing fallback; konfirmasi allowlist/izin, no otomatis close duplicates |
| Sakuga/widget current source | bmachine (pemilik existing) | satu lease; jika provider tak bisa jalan dex memilih fallback eksplisit, bukan dua worker |
| Inkfolk engine/model/resolver/persist + task268d69f6 | backend | spike → resolver/persist → integrasi; no frontend edit serentak pada task yang sama |
| UI baseline reconciliation/visual fixes bila memang diperlukan | frontend | tugas terpisah setelah scope disepakati; tidak mengambil alih task Inkfolk atau mengubah shared files saat backend pegang lease |
| Pemeriksaan code/design/security | reviewer | cek diff/contract final, no implementation/publish |
| Pengujian kandidat | qa | rebuilt suites + actual VM/native evidence, isolated data; no daily focus/mouse user |
| Publish/installation/closure | dex/default | reviewer + QA lulus, izin user untuk deploy; verifikasi source→artifact→NAS→daily bila diizinkan |

**Hotspots:**
- `src/BMachine.UI/ViewModels/SettingsViewModel.cs`: sidebar, appearance/Sakuga, avatar/save, shortcut guard dan calon K-3. Backend Inkfolk boleh scope avatar hanya setelah lease; K-3 tidak concurrent.
- `src/BMachine.UI/Views/SettingsView.axaml[.cs]`: sidebar/chrome, avatar event, Sakuga activation, thread-affinity handler. Pertahankan guard hotfix; periksa event Save ganda.
- `src/BMachine.UI/Views/DashboardView.axaml[.cs]` + `DashboardViewModel.cs`: profile stationary/appearance, nav, Forja/floating, avatar resolver.
- `src/BMachine.UI/Controls/StatWidget.axaml[.cs]`, `WidgetDecoration.cs`, `Styles/BMachineDesignSystem.axaml`, `Services/ThemeService.cs`: Ink + Sakuga + widget geometry + HOME polish. Jangan menghidupkan lagi wave/tile lama; final accepted5circles scale `min(w,h)/180`.
- `src/BMachine.App/App.axaml.cs`, `MainWindowViewModel.cs`, `Services/Bootstrapper.cs`: startup/wiring, theme, shortcut, future logger/renderer. Integrasi serial, bukan dua constructor redesign.
- `updates/publish-update.ps1`, `updates/notes.txt`, App csproj: publisher-only. Publish script dirty sudah menambah extensions pada copy dan component maps; jangan restore versi lama tanpa audit.

**Stale assignments yang dex harus verifikasi satu-satu:**
- coding blocked `t_66cd5143`, `t_7a3d899e`: duplicate title clipping; `t_cfd59546` done memiliki implementasi/komentar lama tetapi bukan bukti current regression fixed. Jangan auto-close/assign ulang.
- coding ready `t_b125dc5d`, `t_08ad6a93`: source/handoff/lanjutan already exist; bedakan omissions dari duplikasi.
- coding ready `t_c969f372`, `t_40728a5c`: fallback nyata sudah tercatat, perlu lineage binary review bukan rewrite.
- asisten blocked `t_7f5ced22`: fallback analysis ada `docs/sakuga-preparation/ANALYSIS.md`; jangan create profile atau audit kedua tanpa kebutuhan.
- bmachine blocked `t_6bd78e09`, `t_fdadf594`: implementasi partial nyata tetapi remaining acceptance terbuka. `t_d34d0d37` Side Panel perlu cek rename sudah ikut kartu later; tidak auto-resume.
- `t_ac409c2b` Rust fase5 dan `t_8ff75cfa` Buleen perlu tetap dipisahkan dari izin Inkfolk.

## 6. Urutan kandidat kumulatif yang diusulkan (belum dieksekusi)

1. **Inventory freeze:** dex/Lead sepakati source allowlist, preserve snapshot + baseline15.25.36, resolve owner/hotspot. Tidak ada source edit baru pada shared file tanpa lease.
2. **Baseline recovery candidate:** sertakan source/runtime yang memang membentuk baseline, existing tests dan runtime extension yang disetujui; exclude target artifacts/unrelated Rust/private assets. Reviewer audit diff source dan licensing dahulu.
3. **Incremental cumulative layer:** bmachine menjaga accepted Sakuga bounded phase1+continuation, Doodle/Rust variants, exact5circles uniform dan HOME typography. Jangan cherry-pick tile intermediate. Definisikan omissions full30/HiDPI/performance/transaction sebagai tetap backlog, bukan done palsu.
4. **QA rebuilt candidate, satu build slot:** Release app `SelfContained=false`, full RegressionTests dan AvatarPixelTests, focused critical paths: shortcut dari worker thread, Settings open/close/sidebar, profile stationary, Forja actual pipeline, floating/redock/LOG, update component/payload preservation, theme Default/Ink/Sakuga, premium fail-closed. Ukur idle/active CPU/private bytes/frame workload untuk Sakuga; jangan mengandalkan teori.
5. **Actual UI gate:** QA jalankan kandidat terisolasi di VM, screenshot compact/desktop Light/Dark dan inspect actual UI; tidak menggunakan mouse/keyboard fisik user atau DB harian. Headless screenshot tetap dilabeli headless, tidak dianggap native daily verification. Build/test counts harus berasal output terbaru, tidak target angka605.
6. **Reviewer final + dex acceptance:** exact source snapshot/hash candidate, diff checks untuk path owned (CRLF diperlakukan benar), QA outputs/screenshot/memory, residual risks. Hanya setelah itu dex boleh membuat commit path-scoped dan push bila diizinkan. Remote dibaca balik; jangan menganggap origin/main lokal bukti push.
7. **Satu release kumulatif setelah izin:** tentukan nomor berdasarkan highest changelog/manifests saat itu dan semantic scope, bukan hardcode nomor sekarang. Fitur user-visible dapat membutuhkan minor. Publisher-only lock; rebuild dari snapshot yang diuji, jangan SkipBuild biner yang lebih tua daripada source. Readback payload NAS/manifest/changelog versi/hash/size/components, preserve custom data. Daily deploy/restart hanya dengan izin terpisah, dan buktikan proses baru memakai artifact bila restart diizinkan.
8. **Inkfolk setelah baseline dan hotspot aman:** backend spike terlebih dahulu; integrasi + QA/reviewer terpisah dari release recovery jika scope belum siap. Jangan menunda pemulihan backlog yang sudah siap hanya untuk memasukkan fitur baru yang belum teruji. Tidak membuat kartu duplikat selama task268d69f6 masih pemiliknya.

K-3 rencana diperbaiki setelah findings reviewer; tidak otomatis masuk recovery release atau bersamaan dengan Inkfolk pada Settings/App. Audit arsitektur besar bukan alasan refactor semua file sebelum deliver kecil yang aman.

## 7. Verdict Inkfolk yang mengikat keputusan teknis

**SETUJU DENGAN SYARAT untuk arah desain; NO-GO integrasi sebelum spike dan lease; NO-GO deploy.** Ini keputusan Lead, bukan klaim reviewer sudah menguji implementasi atau persetujuan restart Abeng.

Diterima:
- Upstream package1.1.0, SHA `e93ce53ed09f4bbb6ed82edd0debbf25ff87ef36`; renderer MIT asli, developer-only Node/esbuild, provenance/bundle checksum/license. No runtime Node/server/WebView/browser/network/CLR.
- Jint core **4.18.2 terpin** (net8 menurut review), satu engine on-demand per picker. Magick.NET Q8 existing dengan transparan, resource limits dan external resource/delegate deny.
- Enam style asli, metadata traits whitelist; `motion:false` selalu. URLSearchParams parity form-urlencoded, Unicode/emoji/punctuation, insertion order dan trait sorting.
- Immutable generated config versioned; skema sumber **`generated:v1:<artifact-id>`**, artifact-id opaque/local, bukan absolute arbitrary path. Direktori `Avatars/generated/<artifact-id>/` di app data root berisi `avatar.png` + `config.json`. Backend tulis temp directory lalu publish atomic directory rename pada filesystem sama; baru update `User.Avatar`. Tidak menimpa artefak committed lama; DB failure meninggalkan orphan baru yang boleh dibersihkan nanti, bukan mengganti avatar lama. Reject traversal/unknown version; fallback yang jelas bila file hilang. Resolver satu untuk picker/settings/dashboard.
- `default`, `preset:<filename>`, `custom:<path>` tetap kompatibel. Save explicit, Cancel tidak menulis; reopen generated memuat config, restart memuat PNG tanpa engine wajib hidup.
- Preview max256 sisi terpanjang, legacy thumb80, settings/dashboard128; decode-to-size, owned bitmap lifetime, stream disposal. Jangan eager decode33x512 atau global history/cache.

Syarat keras sebelum integrasi:
1. Jint nyata parity Node semua6style × minimal3seed (ASCII/Unicode/emoji) × traits, determinisme intra/lintas proses; batas2s/16MiB engine heap/statements/recursion, seed≤128 dan SVG≤512KiB diuji. **16MiB bukan total RAM aplikasi.**
2. Raster transparent offline/parity visual/pixel dengan batas anti-aliasing terdokumentasi. Deny external image/URL/script/event/style import secara struktural dan kebijakan rasterizer, tidak cukup string filter tunggal.
3. Tutup findings current avatar #1–#8 reviewer: bitmap ownership, old preview disposal, Settings/Dashboard stream, event duplicate, missing seed/current config, silent upload failure dan Save tanpa pilihan. Tidak menyentuh nama/setting unrelated.
4. Cancellation/latest-generation dan satu render aktif, satu latest pending; Save disabled sampai output terbaru valid; safe close worker/CTS tanpa dispose-race.
5. File-size/dimension upload bounds dengan feedback dan preservation original; atomic PNG/config/DB failure tests; no plaintext name/seed pada network/log/board. Nama lokal sebagai seed boleh tersimpan config lokal sesuai fitur, bukan URL publik.
6. Full rebuilt suite/Release + measured WS/private bytes workload20typing/20style/20open-close, bounded decoded dimensions + checked offscreen real-picker screenshot. QA dan reviewer independen harus menyatakan hasil implementasi, bukan hanya desain.

Jika Jint/rasterizer spike gagal: backend melaporkan bukti dan kembali ke Lead. Tidak diam-diam mengganti menjadi lookalike atau API internet; alternatif memerlukan keputusan baru.

## 8. Batas pekerjaan Lead dan handoff dex

Lead hanya membaca Git/board/session/files/hash/proses dan menulis dokumen ini serta komentar Kanban. Tidak menjalankan build/test baru (read-only production triage), tidak mengubah kode runtime, stage/commit/push/deploy/reset/stash/clean, tidak menjalankan/fokus GUI atau restart harian, tidak mengubah profile config, tidak DM Telegram.

Dokumen ini harus direview dex/default. Tidak ada klaim hasil runtime baru atau QA terbaru; status software backlog/Inkfolk belum final. Dex memverifikasi temuan, mengonfirmasi scope pada Abeng bila perlu, memperbarui kartu existing secara individual, serta menutup tracked work setelah bukti reviewer dan QA tersedia.
