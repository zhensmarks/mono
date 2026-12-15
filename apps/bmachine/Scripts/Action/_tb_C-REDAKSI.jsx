#target photoshop

    /*
        C-REDAKSI.jsx
        Fitur: Otomatisasi Redaksi & Seleksi Warna
        ALUR BARU: script dibuka -> daftar dokumen digroup per folder (gaya OPEN PSD.jsx).
                   Dokumen aktif sudah terpilih; KLIK NAMA FOLDER = semua file di folder itu ikut terpilih.
                   Tombol: PROSES (yang terpilih) atau PROSES SEMUA (semua dokumen terbuka).
                   Tidak ada checkbox folder/urut, tidak ada window awal REDAKSI/HIDE.

        Options:
        - MODE: REDAKSI (ganti layer REDAKSI SEKOLAH) | HIDE REDAKSI (sembunyikan layer)
        - COLORRANGE: jalankan action "COLORRANGE" set "ABENG"
        - MANASIK: tampilkan ONTA + Transform
        - PROSES SEMUA = batch: semua dokumen yang terbuka diproses, daftar diabaikan
    */

    (function () {
        if (app.documents.length === 0) {
            alert("Tidak ada dokumen yang terbuka!");
            return;
        }

        // === UTILS: Window Position Persistence ===
        function loadWindowLocation() {
            var f = new File(Folder.userData + "/bmachine_credaksi_pos.json");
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
            var f = new File(Folder.userData + "/bmachine_credaksi_pos.json");
            f.open("w");
            f.write('{"x": ' + Math.round(loc.x) + ', "y": ' + Math.round(loc.y) + '}');
            f.close();
        }

        // === ACTION MANAGER HELPERS ===
        function findLayerRecursive(root, name) {
            try { return root.layers.getByName(name); } catch (e) { }
            for (var i = 0; i < root.layers.length; i++) {
                if (root.layers[i].typename == "LayerSet") {
                    var found = findLayerRecursive(root.layers[i], name);
                    if (found) return found;
                }
            }
            return null;
        }

        function pasteInPlace() {
            try {
                var idpast = charIDToTypeID("past");
                var desc = new ActionDescriptor();
                desc.putBoolean(stringIDToTypeID("inPlace"), true);
                desc.putEnumerated(charIDToTypeID("AntA"), charIDToTypeID("Annt"), charIDToTypeID("Anno"));
                executeAction(idpast, desc, DialogModes.NO);
            } catch (e) {
                try { app.activeDocument.paste(); } catch (err) { }
            }
        }

        function playAction(actionName, setName) {
            try {
                var idPly = charIDToTypeID("Ply ");
                var desc = new ActionDescriptor();
                var ref = new ActionReference();
                ref.putName(charIDToTypeID("Actn"), actionName);
                ref.putName(charIDToTypeID("ASet"), setName);
                desc.putReference(charIDToTypeID("null"), ref);
                executeAction(idPly, desc, DialogModes.NO);
            } catch (e) {
                // Silently fail or alert if needed.
            }
        }

        // === TRANSFORM FUNCTIONS ===
        function transformOnta() {
            try {
                var idTrnf = charIDToTypeID("Trnf");
                var desc = new ActionDescriptor();
                var idnull = charIDToTypeID("null");
                var ref = new ActionReference();
                ref.putEnumerated(charIDToTypeID("Lyr "), charIDToTypeID("Ordn"), charIDToTypeID("Trgt"));
                desc.putReference(idnull, ref);
                desc.putEnumerated(charIDToTypeID("FTTr"), charIDToTypeID("FTTr"), charIDToTypeID("FTQu"));

                var descOffset = new ActionDescriptor();
                descOffset.putUnitDouble(charIDToTypeID("Hrzn"), charIDToTypeID("#Dist"), 0.66);
                descOffset.putUnitDouble(charIDToTypeID("Vrtc"), charIDToTypeID("#Dist"), -0.99);
                desc.putObject(charIDToTypeID("Offs"), charIDToTypeID("Ofst"), descOffset);

                desc.putUnitDouble(charIDToTypeID("Wdth"), charIDToTypeID("#Prc"), 113.6);
                desc.putUnitDouble(charIDToTypeID("Hght"), charIDToTypeID("#Prc"), 113.6);

                desc.putBoolean(stringIDToTypeID("linked"), true);
                desc.putEnumerated(charIDToTypeID("Intr"), charIDToTypeID("Intr"), charIDToTypeID("Bcbc"));
                executeAction(idTrnf, desc, DialogModes.NO);
            } catch (e) { }
        }

        // === PROCESS LOGIC ===
        function processAction(mode, isBatch, useColorRange, useManasik, selectedDocsIndex) {
            var i;
            if (selectedDocsIndex && selectedDocsIndex.length > 0) {
                // Proses hanya dokumen yang dipilih di daftar
                for (i = 0; i < selectedDocsIndex.length; i++) {
                    try {
                        app.activeDocument = app.documents[selectedDocsIndex[i]];
                    } catch (e) { continue; }
                    doRedaksiAction(app.activeDocument, mode, useColorRange, useManasik);
                }
            } else if (isBatch) {
                for (i = 0; i < app.documents.length; i++) {
                    app.activeDocument = app.documents[i];
                    doRedaksiAction(app.activeDocument, mode, useColorRange, useManasik);
                }
            } else {
                doRedaksiAction(app.activeDocument, mode, useColorRange, useManasik);
            }
        }

        function doRedaksiAction(doc, mode, useColorRange, useManasik) {
            try {
                // Modes:
                // 2: HIDE REDAKSI
                // 3: REDAKSI (Replace)

                // MANASIK Option: Show ONTA + Transform
                if (useManasik) {
                    var onta = findLayerRecursive(doc, "ONTA");
                    if (onta) {
                        onta.visible = true;
                        doc.activeLayer = onta;
                        transformOnta();
                    }
                }

                // Handle REDAKSI SEKOLAH layer
                var redaksi = findLayerRecursive(doc, "REDAKSI SEKOLAH");
                if (redaksi) {
                    if (mode === 2) {
                        // HIDE REDAKSI
                        redaksi.visible = false;
                    } else if (mode === 3) {
                        // REDAKSI (Replace)
                        doc.activeLayer = redaksi;
                        redaksi.remove();
                        pasteInPlace();
                    }
                }

                // Execute COLOR RANGE Action if checkbox is checked
                if (useColorRange) {
                    playAction("COLORRANGE", "ABENG");
                }

            } catch (err) { alert("Main Error: " + err); }
        }

        // === UI: satu window, daftar dokumen digroup per folder (gaya OPEN PSD.jsx) ===
        var w = new Window("dialog", "REDAKSI");
        w.orientation = "column";
        w.alignChildren = ["fill", "top"];
        w.spacing = 10;
        w.margins = 16;

        var pnlOptions = w.add("panel", undefined, "Options");
        pnlOptions.orientation = "row";
        pnlOptions.alignChildren = ["left", "center"];
        pnlOptions.spacing = 15;
        pnlOptions.margins = 15;

        pnlOptions.add("statictext", undefined, "Mode:");
        var ddMode = pnlOptions.add("dropdownlist", undefined, ["REDAKSI", "HIDE REDAKSI"]);
        ddMode.selection = 0;

        var cbColorRange = pnlOptions.add("checkbox", undefined, "COLORRANGE");
        var cbManasik = pnlOptions.add("checkbox", undefined, "MANASIK");

        var stInfo = w.add("statictext", undefined, "Dokumen terbuka:");
        var listbox = w.add("listbox", [0, 0, 430, 260], [], { multiselect: true });

        // === GROUPING: dokumen dikelompokkan per folder (sama seperti OPEN PSD.jsx) ===
        // Nama folder dari Photoshop masih URL-encoded (spasi jadi %20), jadi di-decode.
        function amanDecode(s) {
            try { return decodeURI(String(s)); } catch (e) { return String(s); }
        }

        function folderInfoOf(doc) {
            try {
                if (doc.path) return { key: doc.path.fsName, label: amanDecode(doc.path.name) };
            } catch (e) { }
            return { key: "(BELUM DISIMPAN)", label: "(Belum Disimpan)" };
        }

        function bandingAbjad(a, b) {
            var x = a.toLowerCase(), y = b.toLowerCase();
            if (x < y) return -1;
            if (x > y) return 1;
            return 0;
        }

        function collectGroups() {
            var groups = [];
            var posisi = {};
            var i;
            for (i = 0; i < app.documents.length; i++) {
                var doc = app.documents[i];
                var fi = folderInfoOf(doc);
                if (!(fi.key in posisi)) {
                    posisi[fi.key] = groups.length;
                    groups.push({ key: fi.key, label: fi.label, docs: [] });
                }
                groups[posisi[fi.key]].docs.push({ index: i, doc: doc, name: doc.name });
            }

            // Folder urut abjad, file di dalam folder urut abjad
            groups.sort(function (a, b) { return bandingAbjad(a.label, b.label); });
            for (i = 0; i < groups.length; i++) {
                groups[i].docs.sort(function (a, b) { return bandingAbjad(a.name, b.name); });
            }

            // Nama folder kembar (beda path) -> kasih nomor biar jelas
            var hitung = {};
            var j;
            for (j = 0; j < groups.length; j++) {
                var lbl = groups[j].label.toLowerCase();
                hitung[lbl] = (hitung[lbl] || 0) + 1;
            }
            var urut = {};
            for (j = 0; j < groups.length; j++) {
                var kunci = groups[j].label.toLowerCase();
                if (hitung[kunci] > 1) {
                    urut[kunci] = (urut[kunci] || 0) + 1;
                    groups[j].tampil = groups[j].label + " (" + urut[kunci] + ")";
                } else {
                    groups[j].tampil = groups[j].label;
                }
            }
            return groups;
        }

        var treeItems = [];
        var sedangSusun = false;

        function buildList() {
            sedangSusun = true;
            listbox.removeAll();
            treeItems = [];

            var groups = collectGroups();
            var g, f;
            for (g = 0; g < groups.length; g++) {
                var grp = groups[g];
                var judul = "[ " + grp.tampil + " ]   " + grp.docs.length + " file";
                var header = listbox.add("item", judul);
                header.helpTip = grp.key + "  (klik folder = pilih semua file di dalamnya)";
                header.isFolderHeader = true;

                var anak = [];
                for (f = 0; f < grp.docs.length; f++) {
                    var d = grp.docs[f];
                    var item = listbox.add("item", "     " + d.name);
                    item.originalIndex = d.index;
                    item.helpTip = d.doc.fullName;
                    anak.push(item);
                }
                header.childrenRefs = anak;
                treeItems.push({ header: header, children: anak, group: grp });
            }

            // Dokumen aktif otomatis terpilih (seperti sebelumnya)
            pilihDokumenAktif();
            sedangSusun = false;
            updateInfo();
        }

        function pilihDokumenAktif() {
            var target = null;
            var g, f;
            for (g = 0; g < treeItems.length; g++) {
                for (f = 0; f < treeItems[g].children.length; f++) {
                    var it = treeItems[g].children[f];
                    if (it.originalIndex !== undefined && app.documents[it.originalIndex] === app.activeDocument) {
                        target = it;
                        break;
                    }
                }
                if (target) break;
            }
            if (!target && treeItems.length > 0 && treeItems[0].children.length > 0) {
                target = treeItems[0].children[0];
            }
            if (target) listbox.selection = [target];
        }

        function daftarTerpilih() {
            var sel = [];
            var i;
            for (i = 0; i < listbox.items.length; i++) {
                if (listbox.items[i].selected) sel.push(listbox.items[i]);
            }
            return sel;
        }

        function totalFile() {
            var n = 0, g;
            for (g = 0; g < treeItems.length; g++) n += treeItems[g].children.length;
            return n;
        }

        function jumlahDipilih() {
            var sel = daftarTerpilih();
            var n = 0, i;
            for (i = 0; i < sel.length; i++) {
                if (sel[i].originalIndex !== undefined) n++;
            }
            return n;
        }

        function updateInfo() {
            var nDipilih = jumlahDipilih();
            stInfo.text = "Dokumen terbuka: " + totalFile() + " file di " + treeItems.length + " folder" +
                (nDipilih > 0 ? "  -  " + nDipilih + " dipilih" : "");
        }

        // Klik folder header = otomatis pilih SEMUA file di folder itu
        var sedangPilih = false;
        listbox.onChange = function () {
            if (sedangSusun || sedangPilih) return;
            sedangPilih = true;
            try {
                var sel = daftarTerpilih();
                var tambahan = [];
                var i, k;
                for (i = 0; i < sel.length; i++) {
                    if (!sel[i].isFolderHeader) continue;
                    var anak = sel[i].childrenRefs || [];
                    for (k = 0; k < anak.length; k++) {
                        if (!anak[k].selected) tambahan.push(anak[k]);
                    }
                }
                if (tambahan.length > 0) {
                    var baru = [];
                    for (i = 0; i < sel.length; i++) baru.push(sel[i]);
                    for (k = 0; k < tambahan.length; k++) baru.push(tambahan[k]);
                    listbox.selection = baru;
                }
            } catch (eSel) { }
            sedangPilih = false;
            updateInfo();
        };

        function indeksTerpilih() {
            var sel = daftarTerpilih();
            var out = [];
            var i;
            for (i = 0; i < sel.length; i++) {
                if (sel[i].originalIndex !== undefined) out.push(sel[i].originalIndex);
            }
            out.sort(function (a, b) { return a - b; });
            return out;
        }

        buildList();

        var grpBtns = w.add("group");
        grpBtns.orientation = "row";
        grpBtns.alignChildren = ["fill", "center"];
        var btnRun = grpBtns.add("button", undefined, "PROSES");
        var btnRunAll = grpBtns.add("button", undefined, "PROSES SEMUA");
        var btnCancel = grpBtns.add("button", undefined, "Batal");

        function ambilOpsi() {
            return {
                mode: (ddMode.selection && ddMode.selection.index === 1) ? 2 : 3,
                colorRange: (cbColorRange.value === true),
                manasik: (cbManasik.value === true)
            };
        }

        btnRun.onClick = function () {
            var o = ambilOpsi();
            var pilih = indeksTerpilih();
            if (pilih.length === 0) {
                alert("Pilih folder atau file dulu, atau pakai PROSES SEMUA.");
                return;
            }
            w.close();
            processAction(o.mode, false, o.colorRange, o.manasik, pilih);
        };

        // PROSES SEMUA = BATCH: semua dokumen yang terbuka, tanpa perlu pilih di daftar
        btnRunAll.onClick = function () {
            var o = ambilOpsi();
            var jumlah = app.documents.length;
            if (jumlah > 1) {
                if (!confirm("Proses SEMUA " + jumlah + " dokumen yang terbuka?")) return;
            }
            w.close();
            processAction(o.mode, true, o.colorRange, o.manasik, []);
        };

        btnCancel.onClick = function () { w.close(); };

        // Restore Position
        var savedLoc = loadWindowLocation();
        if (savedLoc) w.location = [savedLoc.x, savedLoc.y];
        else w.center();

        var res = w.show();
        if (res != 2) saveWindowLocation(w.location);
    })();
