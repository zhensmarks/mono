#target photoshop

/*
    seleksi_alam.jsx
    Fitur: Menu Seleksi Layer Otomatis (Hide/Show specific layers)

    Daftar layer TIDAK lagi hardcode: user bisa TAMBAH layer/group sendiri (nama + alias),
    dan menyimpan centangan jadi tombol custom (klik = pakai, E = ubah, X = hapus) —
    pola sama seperti Advanced di save_master.jsx.
    Config: Folder.userData/bmachine_seleksi_alam.json
*/

(function () {
    if (app.documents.length === 0) {
        alert("Tidak ada dokumen yang terbuka!");
        return;
    }

    // === UTILS: Window Position Persistence ===
    function loadWindowLocation() {
        var f = new File(Folder.userData + "/bmachine_seleksi_alam_pos.json");
        if (f.exists) {
            f.open("r");
            var data = f.read();
            f.close();
            try {
                var obj = eval("(" + data + ")");
                if (obj && typeof obj.x === 'number' && typeof obj.y === 'number') return obj;
            } catch (e) { }
        }
        return null;
    }

    function saveWindowLocation(loc) {
        if (!loc) return;
        var f = new File(Folder.userData + "/bmachine_seleksi_alam_pos.json");
        f.open("w");
        f.write('{"x": ' + Math.round(loc.x) + ', "y": ' + Math.round(loc.y) + '}');
        f.close();
    }

    // ==== SELEKSI ALAM CONFIG ====
    function trimStr(s) { return String(s).replace(/^\s+|\s+$/g, ""); }

    function saHas(arr, s) {
        for (var i = 0; i < arr.length; i++) if (arr[i] === s) return true;
        return false;
    }

    function saCfgPath() { return Folder.userData + "/bmachine_seleksi_alam.json"; }

    function saDefaultItems() {
        return [
            { label: "REDAKSI SEKOLAH", hide: ["REDAKSI SEKOLAH"] },
            { label: "ASET", hide: ["ASET"] },
            { label: "KOLASE", hide: ["KOLASE"] },
            { label: "BG KOLASE", hide: ["BG KOLASE"] },
            { label: "BG", hide: ["BG"] },
            { label: "PROP", hide: ["PROP"] },
            { label: "KARPET", hide: ["KARPET", "karpet"] },
            { label: "UTAMA", hide: ["UTAMA"] }
        ];
    }

    function saDefaultButtons() {
        return [
            { name: "ANAK SAJA", ortu: false,
              on: ["REDAKSI SEKOLAH", "ASET", "KOLASE", "BG KOLASE", "BG", "PROP", "KARPET"] },
            { name: "ORTU SAJA", ortu: true,
              on: ["REDAKSI SEKOLAH", "ASET", "BG KOLASE", "BG", "PROP", "KARPET", "UTAMA"] }
        ];
    }

    function saDefaultCfg() { return { version: 1, items: saDefaultItems(), buttons: saDefaultButtons() }; }

    // Bersihkan daftar nama; kalau kosong pakai fallback (=label).
    function saNameList(arr, fallback) {
        var out = [];
        if (arr && arr.constructor === Array) {
            for (var i = 0; i < arr.length; i++) {
                var s = trimStr(arr[i]);
                if (s && !saHas(out, s)) out.push(s);
            }
        }
        if (!out.length && fallback) out.push(fallback);
        return out;
    }

    function saLoadCfg() {
        var f = new File(saCfgPath());
        if (!f.exists) return saDefaultCfg();
        var raw = "";
        try { f.open("r"); raw = f.read(); f.close(); } catch (e) { try { f.close(); } catch (x) { } return saDefaultCfg(); }
        var d = null;
        try { d = eval("(" + raw + ")"); } catch (e2) { return saDefaultCfg(); }
        if (!d || typeof d !== "object") return saDefaultCfg();

        var cfg = { version: 1, items: [], buttons: [] };
        if (d.items && d.items.constructor === Array) {
            for (var i = 0; i < d.items.length; i++) {
                var it = d.items[i];
                if (!it) continue;
                var label = trimStr(it.label ? it.label : it.name);
                if (!label || saItem(cfg, label)) continue;
                cfg.items.push({ label: label, hide: saNameList(it.hide, label) });
            }
        }
        if (d.buttons && d.buttons.constructor === Array) {
            for (var j = 0; j < d.buttons.length; j++) {
                var b = d.buttons[j];
                if (!b) continue;
                var nm = trimStr(b.name);
                if (!nm || saButton(cfg, nm)) continue;
                cfg.buttons.push({ name: nm, on: saNameList(b.on, ""), ortu: !!b.ortu });
            }
        }
        return cfg;
    }

    function saSaveCfg(cfg) {
        var f = new File(saCfgPath());
        try { f.open("w"); f.write(cfg.toSource()); f.close(); return true; }
        catch (e) { try { f.close(); } catch (x) { } return false; }
    }

    function saItem(cfg, label) {
        for (var i = 0; i < cfg.items.length; i++) if (cfg.items[i].label === label) return cfg.items[i];
        return null;
    }

    function saButton(cfg, name) {
        for (var i = 0; i < cfg.buttons.length; i++) if (cfg.buttons[i].name === name) return cfg.buttons[i];
        return null;
    }

    // checks = [{label, value}] dari UI -> daftar nama layer yang harus di-hide.
    function saResolveSelection(cfg, checks) {
        var list = [];
        for (var i = 0; i < checks.length; i++) {
            if (!checks[i].value) continue;
            var it = saItem(cfg, checks[i].label);
            var hide = (it && it.hide.length) ? it.hide : [checks[i].label];
            for (var j = 0; j < hide.length; j++) if (!saHas(list, hide[j])) list.push(hide[j]);
        }
        return list;
    }

    // Kembalikan item/tombol bawaan yang sudah hilang (punya user tetap ada).
    function saReseedDefaults(cfg) {
        var added = 0, i;
        var di = saDefaultItems();
        for (i = 0; i < di.length; i++) if (!saItem(cfg, di[i].label)) { cfg.items.push(di[i]); added++; }
        var db = saDefaultButtons();
        for (i = 0; i < db.length; i++) if (!saButton(cfg, db[i].name)) { cfg.buttons.push(db[i]); added++; }
        return added;
    }
    // ==== /SELEKSI ALAM CONFIG ====

    // === CORE LOGIC ===
    function findLayerRecursive(root, name) {
        // 1. Cek di level saat ini
        try { return root.layers.getByName(name); } catch (e) { }

        // 2. Cek di dalam Group (LayerSet)
        for (var i = 0; i < root.layers.length; i++) {
            if (root.layers[i].typename == "LayerSet") {
                var found = findLayerRecursive(root.layers[i], name);
                if (found) return found;
            }
        }
        return null; // Akan otomatis skip (return null) jika tidak ditemukan
    }

    function hideLayers(doc, names) {
        for (var i = 0; i < names.length; i++) {
            var layer = findLayerRecursive(doc, names[i]);
            if (layer) layer.visible = false;
        }
    }

    function processDocument(list, useOrtuLogic, isBatch) {
        if (isBatch) {
            for (var i = 0; i < app.documents.length; i++) {
                app.activeDocument = app.documents[i];
                applyToDoc(app.activeDocument, list, useOrtuLogic);
            }
        } else {
            applyToDoc(app.activeDocument, list, useOrtuLogic);
        }
    }

    function applyToDoc(doc, list, useOrtuLogic) {
        var baseName = doc.name.replace(/\.[^\.]+$/, ""); // Ambil nama file tanpa ekstensi (misal "3" dari "3.psd")

        var finalList = list.slice(); // Copy

        if (useOrtuLogic) {
            // 1. Selalu hide X(1) dan X (1)
            finalList.push(baseName + "(1)", baseName + " (1)");

            // 2. Cek apakah ada layer X(3) atau X (3)
            var hasLayer3 = findLayerRecursive(doc, baseName + "(3)") || findLayerRecursive(doc, baseName + " (3)");

            // 3. Hide X(2) dan X (2) HANYA JIKA X(3) ada
            if (hasLayer3) {
                finalList.push(baseName + "(2)", baseName + " (2)");
            }

            // 4. Jika "BG KOLASE" tidak di-hide, lepaskan clipping mask dari "BG copy"
            var bgKolaseHidden = saHas(list, "BG KOLASE");
            if (!bgKolaseHidden) {
                var bgCopyLayer = findLayerRecursive(doc, "BG copy");
                if (bgCopyLayer && bgCopyLayer.grouped) {
                    try {
                        bgCopyLayer.grouped = false;
                    } catch (e) {
                        // Abaikan jika tidak bisa dilepas
                    }
                }
            }
        }

        hideLayers(doc, finalList);
    }

    // Daftar semua layer/group dokumen (untuk dropdown "Ambil dari dokumen").
    function collectNames(layers, depth, out) {
        for (var i = 0; i < layers.length; i++) {
            var L = layers[i];
            var pad = "";
            for (var d = 0; d < depth; d++) pad += "    ";
            out.push({ label: pad + (L.typename === "LayerSet" ? "[G] " : "") + L.name, name: L.name });
            if (L.typename === "LayerSet") collectNames(L.layers, depth + 1, out);
        }
        return out;
    }

    function docLayerNames(doc) {
        try { return collectNames(doc.layers, 0, []); } catch (e) { return []; }
    }

    // === UI ===
    var cfg = saLoadCfg();
    var stateChecks = [];  // { label, value } = centangan terakhir (biar tidak hilang saat daftar di-render ulang)
    var boxes = [];        // { label, cb }

    var COL_ITEM = 178;    // lebar checkbox item -> 2 kolom rata
    var COL_BTN = 150;     // lebar tombol custom -> 2 kolom rata
    var W_SMALL = 22;      // lebar tombol kecil E / X
    var H_ROW = 24;

    function readChecks() {
        for (var i = 0; i < boxes.length; i++) {
            var found = false;
            for (var j = 0; j < stateChecks.length; j++) {
                if (stateChecks[j].label === boxes[i].label) { stateChecks[j].value = boxes[i].cb.value; found = true; break; }
            }
            if (!found) stateChecks.push({ label: boxes[i].label, value: boxes[i].cb.value });
        }
        return stateChecks;
    }

    function restoreChecks() {
        for (var i = 0; i < boxes.length; i++) {
            for (var j = 0; j < stateChecks.length; j++) {
                if (stateChecks[j].label === boxes[i].label) { boxes[i].cb.value = stateChecks[j].value; break; }
            }
        }
    }

    function setCheck(label, val) {
        for (var i = 0; i < boxes.length; i++) if (boxes[i].label === label) { boxes[i].cb.value = !!val; return; }
    }

    function currentChecked() {
        var out = [];
        for (var i = 0; i < boxes.length; i++) if (boxes[i].cb.value) out.push(boxes[i].label);
        return out;
    }

    function clearKids(g) { while (g.children.length) g.remove(g.children[0]); }

    function newColumn(parent) {
        var c = parent.add("group");
        c.orientation = "column";
        c.alignChildren = ["left", "top"];
        c.spacing = 3;
        return c;
    }

    function hint(parent, text) {
        var t = parent.add("statictext", undefined, text);
        t.enabled = false;
        return t;
    }

    var w = new Window("dialog", "Seleksi Alam");
    w.orientation = "column";
    w.alignChildren = ["fill", "top"];
    w.spacing = 10;
    w.margins = 14;

    // --- Panel 1: daftar layer ---
    var panelCb = w.add("panel", undefined, "Daftar Layer  (ceklis = hide)");
    panelCb.orientation = "column";
    panelCb.alignChildren = ["fill", "top"];
    panelCb.spacing = 8;
    panelCb.margins = 12;

    var headItems = panelCb.add("group");
    headItems.orientation = "row";
    headItems.alignment = ["right", "center"];
    headItems.spacing = 8;
    hint(headItems, "X = hapus item dari daftar");
    var btnAdd = headItems.add("button", undefined, "TAMBAH LAYER/GROUP");
    btnAdd.preferredSize = [172, 26];
    btnAdd.helpTip = "Tambah layer/group sendiri: pilih dari daftar layer dokumen atau ketik nama manual. Alias dipisah koma (mis. karpet).";
    var btnReset = headItems.add("button", undefined, "BAWAAN");
    btnReset.preferredSize = [84, 26];
    btnReset.helpTip = "Kembalikan item + tombol bawaan yang sudah dihapus (punya sendiri tetap ada).";

    var rowItems = panelCb.add("group");
    rowItems.orientation = "row";
    rowItems.alignChildren = ["left", "top"];
    rowItems.spacing = 24;
    var colItemsA = newColumn(rowItems);
    var colItemsB = newColumn(rowItems);

    // --- Panel 2: tombol custom ---
    var panelBtn = w.add("panel", undefined, "Tombol Custom  (klik = pakai)");
    panelBtn.orientation = "column";
    panelBtn.alignChildren = ["fill", "top"];
    panelBtn.spacing = 8;
    panelBtn.margins = 12;

    var headBtns = panelBtn.add("group");
    headBtns.orientation = "row";
    headBtns.alignment = ["right", "center"];
    headBtns.spacing = 8;
    hint(headBtns, "E = ubah,  X = hapus");
    var btnSaveNew = headBtns.add("button", undefined, "SIMPAN DARI CENTANGAN");
    btnSaveNew.preferredSize = [172, 26];
    btnSaveNew.helpTip = "Simpan centangan yang sedang aktif sekarang sebagai tombol baru.";

    var rowBtns = panelBtn.add("group");
    rowBtns.orientation = "row";
    rowBtns.alignChildren = ["left", "top"];
    rowBtns.spacing = 24;
    var colBtnsA = newColumn(rowBtns);
    var colBtnsB = newColumn(rowBtns);

    // --- Panel 3: opsi proses ---
    var panelOpt = w.add("panel", undefined, "Opsi Proses");
    panelOpt.orientation = "row";
    panelOpt.alignChildren = ["left", "center"];
    panelOpt.spacing = 24;
    panelOpt.margins = 12;
    var cbOrtuLogic = panelOpt.add("checkbox", undefined, "Logika Ortu (Layer Anak)");
    cbOrtuLogic.helpTip = "Hide X(1)/X (1), plus X(2)/X (2) kalau X(3) ada (X = nama file PSD). Lepas clipping 'BG copy' kalau BG KOLASE tidak diceklis.";
    var cbBatch = panelOpt.add("checkbox", undefined, "Batch (semua file terbuka)");
    var lblOptHint = hint(panelOpt, "berlaku saat PROSES HIDE");
    lblOptHint.alignment = ["right", "center"];

    // --- Footer ---
    var grpAction = w.add("group");
    grpAction.alignment = ["right", "center"];
    grpAction.spacing = 8;
    var btnProses = grpAction.add("button", undefined, "PROSES HIDE", { name: "ok" });
    btnProses.preferredSize = [124, 28];
    btnProses.helpTip = "Terapkan centangan ke dokumen yang aktif (atau semua dokumen kalau Batch).";
    var btnCancel = grpAction.add("button", undefined, "Cancel");
    btnCancel.preferredSize = [92, 28];

    function layoutAll() {
        colItemsA.layout.layout(true);
        colItemsB.layout.layout(true);
        colBtnsA.layout.layout(true);
        colBtnsB.layout.layout(true);
        rowItems.layout.layout(true);
        rowBtns.layout.layout(true);
        panelCb.layout.layout(true);
        panelBtn.layout.layout(true);
        panelOpt.layout.layout(true);
        grpAction.layout.layout(true);
        w.layout.layout(true);
        w.update();
    }

    // Baris item: [ceklis lebar tetap] [X] -> 2 kolom sejajar.
    function renderItems() {
        readChecks();
        clearKids(colItemsA);
        clearKids(colItemsB);
        boxes = [];
        for (var i = 0; i < cfg.items.length; i++) {
            var cell = (i % 2 === 0 ? colItemsA : colItemsB).add("group");
            cell.orientation = "row";
            cell.alignChildren = ["left", "center"];
            cell.spacing = 2;
            var cb = cell.add("checkbox", undefined, cfg.items[i].label);
            cb.preferredSize = [COL_ITEM, H_ROW];
            cb.helpTip = "Ceklis = hide: " + cfg.items[i].hide.join(", ");
            boxes.push({ label: cfg.items[i].label, cb: cb });
            var x = cell.add("button", undefined, "X");
            x.preferredSize = [W_SMALL, H_ROW];
            x.idx = i;
            x.helpTip = "Hapus '" + cfg.items[i].label + "' dari daftar (layer di dokumen tidak diubah).";
            x.onClick = function () {
                var it = cfg.items[this.idx];
                if (!confirm("Hapus '" + it.label + "' dari daftar ceklis?")) return;
                cfg.items.splice(this.idx, 1);
                if (!saSaveCfg(cfg)) { alert("Gagal menyimpan daftar."); return; }
                renderItems();
                layoutAll();
            };
        }
        if (!cfg.items.length) {
            colItemsA.add("statictext", undefined, "Belum ada layer di daftar.");
            hint(colItemsB, "Klik TAMBAH LAYER/GROUP.");
        }
        restoreChecks();
    }

    function btnTip(b) {
        return "Klik = pakai tombol ini. Hide: " + (b.on.length ? b.on.join(", ") : "(kosong)") +
            (b.ortu ? " + logika Ortu" : "");
    }

    function applyButton(b) {
        for (var i = 0; i < boxes.length; i++) boxes[i].cb.value = saHas(b.on, boxes[i].label);
        cbOrtuLogic.value = !!b.ortu;
        w.update();
    }

    // Baris tombol: [nama lebar tetap] [E] [X] -> 2 kolom sejajar.
    function renderButtons() {
        clearKids(colBtnsA);
        clearKids(colBtnsB);
        for (var i = 0; i < cfg.buttons.length; i++) {
            var cell = (i % 2 === 0 ? colBtnsA : colBtnsB).add("group");
            cell.orientation = "row";
            cell.alignChildren = ["left", "center"];
            cell.spacing = 2;
            var b = cell.add("button", undefined, cfg.buttons[i].name);
            b.preferredSize = [COL_BTN, 26];
            b.idx = i;
            b.helpTip = btnTip(cfg.buttons[i]);
            b.onClick = function () { applyButton(cfg.buttons[this.idx]); };
            var e = cell.add("button", undefined, "E");
            e.preferredSize = [W_SMALL, 26];
            e.idx = i;
            e.helpTip = "Ubah tombol ini: nama, isi centangan, logika Ortu.";
            e.onClick = function () { editButton(this.idx); };
            var x = cell.add("button", undefined, "X");
            x.preferredSize = [W_SMALL, 26];
            x.idx = i;
            x.helpTip = "Hapus tombol ini.";
            x.onClick = function () {
                var idx = this.idx;
                if (!confirm("Hapus tombol '" + cfg.buttons[idx].name + "'?")) return;
                cfg.buttons.splice(idx, 1);
                if (!saSaveCfg(cfg)) { alert("Gagal menghapus tombol."); return; }
                renderButtons();
                layoutAll();
            };
        }
        if (!cfg.buttons.length) {
            colBtnsA.add("statictext", undefined, "Belum ada tombol custom.");
            hint(colBtnsB, "Centang layer lalu SIMPAN DARI CENTANGAN.");
        }
    }

    // Dialog nama/isi tombol. isNew -> default ambil centangan yang aktif sekarang.
    function buttonDialog(title, initial, isNew) {
        var d = new Window("dialog", title);
        d.orientation = "column";
        d.alignChildren = ["fill", "top"];
        d.spacing = 9;
        d.margins = 14;

        var r1 = d.add("group");
        r1.alignChildren = ["left", "center"];
        r1.add("statictext", undefined, "Nama tombol:").preferredSize = [104, H_ROW];
        var nameEt = r1.add("edittext", undefined, initial.name);
        nameEt.preferredSize = [250, 24];

        var r2 = d.add("group");
        r2.alignChildren = ["left", "center"];
        r2.spacing = 18;
        var takeNow = r2.add("checkbox", undefined, "Ambil centangan di jendela utama");
        takeNow.value = !!isNew;
        takeNow.helpTip = "Dicatat: isi tombol = centangan yang sedang aktif sekarang.";
        var ortuCb = r2.add("checkbox", undefined, "Logika Ortu");
        ortuCb.value = !!initial.ortu;

        var pnl = d.add("panel", undefined, "Isi tombol");
        pnl.orientation = "column";
        pnl.alignChildren = ["left", "top"];
        pnl.margins = 10;
        var info = pnl.add("statictext", undefined, "");

        function refreshInfo() {
            var on = takeNow.value ? currentChecked() : initial.on;
            info.text = "Hide: " + (on.length ? on.join(", ") : "(kosong - minimal 1 layer)");
        }
        takeNow.onClick = refreshInfo;
        refreshInfo();

        var btns = d.add("group");
        btns.alignment = ["right", "center"];
        btns.spacing = 8;
        var ok = btns.add("button", undefined, "Simpan", { name: "ok" });
        ok.preferredSize = [92, 26];
        var cancel = btns.add("button", undefined, "Batal");
        cancel.preferredSize = [80, 26];
        var result = null;
        ok.onClick = function () {
            var nm = trimStr(nameEt.text);
            if (!nm) { alert("Isi nama tombol."); return; }
            var on = takeNow.value ? currentChecked() : initial.on;
            if (!on.length) { alert("Minimal satu layer harus masuk isi tombol."); return; }
            result = { name: nm, on: on, ortu: !!ortuCb.value };
            d.close(1);
        };
        cancel.onClick = function () { d.close(0); };
        if (d.show() != 1) return null;
        return result;
    }

    function editButton(idx) {
        var b = cfg.buttons[idx];
        var res = buttonDialog("Ubah Tombol", { name: b.name, on: b.on, ortu: b.ortu }, false);
        if (!res) return;
        for (var i = 0; i < cfg.buttons.length; i++) {
            if (i !== idx && cfg.buttons[i].name === res.name) {
                alert("Nama '" + res.name + "' sudah dipakai tombol lain.");
                return;
            }
        }
        cfg.buttons[idx] = res;
        if (!saSaveCfg(cfg)) { alert("Gagal menyimpan tombol."); return; }
        renderButtons();
        layoutAll();
    }

    // Dialog tambah layer/group.
    function addItemDialog() {
        var names = docLayerNames(app.activeDocument);
        var d = new Window("dialog", "Tambah Layer / Group");
        d.orientation = "column";
        d.alignChildren = ["fill", "top"];
        d.spacing = 9;
        d.margins = 14;

        var r1 = d.add("group");
        r1.alignChildren = ["left", "center"];
        r1.add("statictext", undefined, "Nama layer/group:").preferredSize = [130, H_ROW];
        var nameEt = r1.add("edittext", undefined, "");
        nameEt.preferredSize = [252, 24];
        try { if (app.activeDocument.activeLayer) nameEt.text = app.activeDocument.activeLayer.name; } catch (e) { }

        var r2 = d.add("group");
        r2.alignChildren = ["left", "center"];
        r2.add("statictext", undefined, "Alias (opsional, koma):").preferredSize = [130, H_ROW];
        var aliasEt = r2.add("edittext", undefined, "");
        aliasEt.preferredSize = [252, 24];
        aliasEt.helpTip = "Nama lain yang ikut di-hide, mis. versi huruf kecil: karpet, KARPET baru";

        var pnl = d.add("panel", undefined, "Ambil dari dokumen (klik untuk isi nama)");
        pnl.orientation = "column";
        pnl.alignChildren = ["fill", "top"];
        pnl.spacing = 4;
        pnl.margins = 10;
        if (names.length) {
            var items = [];
            for (var i = 0; i < names.length; i++) items.push(names[i].label);
            var dd = pnl.add("dropdownlist", undefined, items);
            dd.preferredSize.width = 382;
            dd.onChange = function () { if (this.selection) nameEt.text = names[this.selection.index].name; };
        } else {
            hint(pnl, "(tidak ada layer yang terbaca)");
        }
        hint(pnl, "Group ditandai [G]. Hide group = semua isinya ikut tersembunyi.");

        var btns = d.add("group");
        btns.alignment = ["right", "center"];
        btns.spacing = 8;
        var ok = btns.add("button", undefined, "Simpan", { name: "ok" });
        ok.preferredSize = [92, 26];
        var cancel = btns.add("button", undefined, "Batal");
        cancel.preferredSize = [80, 26];
        var result = null;
        ok.onClick = function () {
            var n = trimStr(nameEt.text);
            if (!n) { alert("Isi nama layer/group."); return; }
            var hide = [n];
            var parts = aliasEt.text.split(",");
            for (var j = 0; j < parts.length; j++) {
                var s = trimStr(parts[j]);
                if (s && !saHas(hide, s)) hide.push(s);
            }
            result = { label: n, hide: hide };
            d.close(1);
        };
        cancel.onClick = function () { d.close(0); };
        if (d.show() != 1) return null;
        return result;
    }

    btnAdd.onClick = function () {
        var res = addItemDialog();
        if (!res) return;
        if (saItem(cfg, res.label)) { alert("'" + res.label + "' sudah ada di daftar."); return; }
        cfg.items.push(res);
        if (!saSaveCfg(cfg)) { alert("Gagal menyimpan daftar."); return; }
        renderItems();
        setCheck(res.label, true);
        layoutAll();
    };

    btnReset.onClick = function () {
        var added = saReseedDefaults(cfg);
        if (!added) { alert("Semua item + tombol bawaan sudah ada."); return; }
        if (!saSaveCfg(cfg)) { alert("Gagal menyimpan."); return; }
        renderItems();
        renderButtons();
        layoutAll();
    };

    btnSaveNew.onClick = function () {
        var res = buttonDialog("Simpan Tombol", { name: "", on: [], ortu: cbOrtuLogic.value }, true);
        if (!res) return;
        var old = saButton(cfg, res.name);
        if (old) {
            if (!confirm("Tombol '" + res.name + "' sudah ada. Timpa isinya?")) return;
            old.on = res.on;
            old.ortu = res.ortu;
        } else {
            cfg.buttons.push(res);
        }
        if (!saSaveCfg(cfg)) { alert("Gagal menyimpan tombol."); return; }
        renderButtons();
        layoutAll();
    };

    btnProses.onClick = function () {
        var list = saResolveSelection(cfg, readChecks());
        if (!list.length && !cbOrtuLogic.value) { alert("Belum ada layer yang diceklis."); return; }
        processDocument(list, cbOrtuLogic.value, cbBatch.value);
        w.close();
    };
    btnCancel.onClick = function () { w.close(); };

    renderItems();
    renderButtons();
    layoutAll();

    // Restore Position
    var savedLoc = loadWindowLocation();
    if (savedLoc) w.location = [savedLoc.x, savedLoc.y];
    else w.center();

    // Show
    var res = w.show();
    if (res != 2) {
        saveWindowLocation(w.location);
    }
})();
