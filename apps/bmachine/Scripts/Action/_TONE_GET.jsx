#target photoshop
/*
 * _TONE_GET.jsx - PASTE TONE
 *
 * Merekam layer dari dokumen AKTIF lalu menyimpannya sebagai cache PSD
 * internal: %APPDATA%\BMachine.v2\tone_cache.psd
 *
 * Fleksibel: bukan hanya adjustment layer. Semua jenis layer bisa direkam
 * (layer gambar biasa, teks, shape, smart object, fill layer, adjustment).
 * Yang direkam = layer yang sedang DIPILIH user di panel Layers; kalau tidak
 * ada yang dipilih, semua layer di dokumen aktif.
 *
 * Kenapa cache PSD, bukan JSON parameter:
 *   - Layer adjustment legacy (Curves/Levels/Hue-Sat/Color Balance/Selective
 *     Color/Vibrance buatan Photoshop versi lama) menyimpan setingannya sebagai
 *     "legacyContentData" (raw), bukan descriptor objek.
 *   - Rebuild dari data itu via "Mk  " (AdjL) gagal: "program error".
 *   - Satu-satunya cara mempertahankan isi layer 100% sama adalah membiarkan
 *     Photoshop sendiri yang menyalinnya (executeAction "Dplc").
 *
 * Catatan ExtendScript:
 *   - executeActionGet hanya bekerja untuk dokumen AKTIF.
 *   - "Dplc" menaruh layer hasil salin di posisi paling atas dokumen tujuan,
 *     jadi salin dari layer paling bawah ke paling atas agar urutan sama.
 */

(function () {
    var appData = Folder.userData;
    var outFolder = new File(appData + "/BMachine.v2");
    if (!outFolder.exists) outFolder.create();

    var captureFile = new File(appData + "/BMachine.v2/tone_capture.json");
    var cacheFile = new File(appData + "/BMachine.v2/tone_cache.psd");

    function escapeJson(s) {
        s = String(s == null ? "" : s);
        s = s.replace(/\\/g, "\\\\");
        s = s.replace(/"/g, "\\\"");
        s = s.replace(/[\r\n\t]/g, " ");
        return s;
    }

    function hexEncode(str) {
        var out = "";
        for (var i = 0; i < str.length; i++) {
            var h = str.charCodeAt(i).toString(16);
            if (h.length < 2) h = "0" + h;
            out += h;
        }
        return out;
    }

    function writeResult(errorText, sourceName, layerParts, cachePath, mode) {
        var json = "{\n";
        json += "  \"version\": 3,\n";
        json += "  \"error\": \"" + escapeJson(errorText) + "\",\n";
        json += "  \"source\": \"" + escapeJson(sourceName) + "\",\n";
        json += "  \"mode\": \"" + escapeJson(mode == null ? "" : mode) + "\",\n";
        json += "  \"cache\": \"" + escapeJson(cachePath == null ? "" : cachePath) + "\",\n";
        json += "  \"layers\": [\n" + layerParts.join(",\n") + "\n  ]\n";
        json += "}\n";
        captureFile.encoding = "UTF-8";
        captureFile.open("w");
        captureFile.write(json);
        captureFile.close();
    }

    function labelFor(kindText) {
        var map = {
            "LayerKind.NORMAL": "Layer",
            "LayerKind.TEXT": "Text",
            "LayerKind.SMARTOBJECT": "Smart Object",
            "LayerKind.SOLIDFILL": "Solid Color",
            "LayerKind.GRADIENTFILL": "Gradient Fill",
            "LayerKind.PATTERNFILL": "Pattern Fill",
            "LayerKind.CURVES": "Curves",
            "LayerKind.LEVELS": "Levels",
            "LayerKind.HUESATURATION": "Hue/Saturation",
            "LayerKind.COLORBALANCE": "Color Balance",
            "LayerKind.BRIGHTNESSCONTRAST": "Brightness/Contrast",
            "LayerKind.SELECTIVECOLOR": "Selective Color",
            "LayerKind.CHANNELMIXER": "Channel Mixer",
            "LayerKind.GRADIENTMAP": "Gradient Map",
            "LayerKind.PHOTOFILTER": "Photo Filter",
            "LayerKind.EXPOSURE": "Exposure",
            "LayerKind.VIBRANCE": "Vibrance",
            "LayerKind.INVERSION": "Invert",
            "LayerKind.THRESHOLD": "Threshold",
            "LayerKind.POSTERIZE": "Posterize",
            "LayerKind.BLACKANDWHITE": "Black & White",
            "LayerKind.COLORLOOKUP": "Color Lookup",
            "LayerKind.LAYERGROUP": "Group"
        };
        return map[kindText] || "Layer";
    }

    if (app.documents.length === 0) {
        writeResult("no-document", "", [], "", "");
        return;
    }

    var doc = app.activeDocument;
    app.activeDocument = doc;

    // Membaca layer yang dipilih user di panel Layers.
    //
    // targetLayers dari descriptor dokumen menyimpan referensi ke layer yang
    // sedang dipilih. Satu referensi = hanya layer aktif (keadaan default).
    // Dua atau lebih = user multi-select via Ctrl+click.
    //
    // Setiap referensi bisa berbentuk IDENTIFIER (id layer) atau INDEX
    // (posisi). INDEX tidak selalu memetakan langsung ke doc.layers --
    // urutannya bisa berbeda. Solusi: cocokkan nama layer dari INDEX ke
    // activeLayer/activeLayers DOM (yang selalu akurat), atau fallback ke
    // doc.layers[index-1] kalau DOM tidak tersedia.
    var selectedIds = {};
    var selectionCount = 0;

    function readSelectionFromDescriptor() {
        try {
            var dref = new ActionReference();
            dref.putEnumerated(charIDToTypeID("Dcmn"), charIDToTypeID("Ordn"), charIDToTypeID("Trgt"));
            var ddesc = executeActionGet(dref);
            var kTargets = stringIDToTypeID("targetLayers");
            if (!ddesc.hasKey(kTargets)) return 0;
            var tlist = ddesc.getList(kTargets);
            var got = 0;

            // Kumpulkan nama layer yang terpilih lewat DOM (source of truth).
            var domSelected = [];
            try {
                var al = doc.activeLayers;
                if (al && al.length > 1) {
                    for (var a = 0; a < al.length; a++) domSelected.push(al[a].name);
                }
            } catch (e) { }

            // Kalau hanya 1 referensi, cek apakah itu multi-select via DOM.
            if (tlist.count === 1 && domSelected.length > 1) {
                for (var d = 0; d < domSelected.length; d++) {
                    // Cari layer dengan nama ini di doc.layers
                    for (var li = 0; li < doc.layers.length; li++) {
                        if (doc.layers[li].name === domSelected[d]) {
                            selectedIds[doc.layers[li].id] = true;
                            got++;
                            break;
                        }
                    }
                }
                return got;
            }

            // Proses tiap referensi
            for (var t = 0; t < tlist.count; t++) {
                var layerId = -1;
                try {
                    var ref = tlist.getReference(t);
                    var form = ref.getForm();
                    if (form === ReferenceFormType.IDENTIFIER) {
                        layerId = ref.getIdentifier();
                    } else if (form === ReferenceFormType.INDEX) {
                        var idx = ref.getIndex();
                        // INDEX 0 = background, 1 = layer pertama di atas BG, dst.
                        // doc.layers: 0=teratas, N-1=background.
                        // Jadi INDEX i -> doc.layers[doc.layers.length - 1 - i]
                        // (untuk i > 0). INDEX 0 -> background = doc.layers[last].
                        if (idx === 0) {
                            layerId = doc.layers[doc.layers.length - 1].id;
                        } else if (idx >= 1 && idx < doc.layers.length) {
                            layerId = doc.layers[doc.layers.length - idx].id;
                        }
                    } else {
                        layerId = doc.activeLayer ? doc.activeLayer.id : -1;
                    }
                } catch (e1) {
                    layerId = -1;
                }
                if (layerId > 0) {
                    selectedIds[layerId] = true;
                    got++;
                }
            }
            return got;
        } catch (e) {
            return 0;
        }
    }

    selectionCount = readSelectionFromDescriptor();

    // Satu referensi = hanya layer aktif (keadaan default, bukan multi-select).
    // Rekam semua layer supaya perilaku lama utuh.
    if (selectionCount <= 1) {
        selectedIds = {};
        selectionCount = 0;
    }

    // --- 1. Kumpulkan layer (urutan visual: atas -> bawah) ---
    var found = [];

    function record(lyr, depth) {
        var rawOpct = 100;
        var visible = true;
        var desc = null;
        try {
            var ref = new ActionReference();
            ref.putIdentifier(charIDToTypeID("Lyr "), lyr.id);
            desc = executeActionGet(ref);
        } catch (e) { desc = null; }
        if (desc) {
            try { rawOpct = desc.getUnitDoubleValue(charIDToTypeID("Opct")); } catch (e) { rawOpct = 100; }
            try { visible = desc.getBoolean(charIDToTypeID("Vsbl")); } catch (e) { visible = true; }
        }

        var kindText = "";
        try { kindText = String(lyr.kind); } catch (e) { kindText = ""; }

        var name = "";
        try { name = String(lyr.name); } catch (e) { name = ""; }

        found.push({
            id: lyr.id,
            name: name,
            kindText: kindText,
            rawOpacity: rawOpct,
            visible: visible,
            depth: depth
        });
    }

    function walk(container, depth, onlySelected) {
        for (var i = 0; i < container.length; i++) {
            var lyr = container[i];
            if (onlySelected && !selectedIds[lyr.id]) {
                // grup yang dipilih: turun ke isinya
                if (lyr.typename === "LayerSet" && onlySelected) {
                    walk(lyr.layers, depth + 1, onlySelected);
                }
                continue;
            }
            if (lyr.typename === "LayerSet") {
                // Grup yang dipilih: semua isinya ikut direkam (jangan difilter
                // lagi, karena targetLayers hanya menyebut id grupnya).
                walk(lyr.layers, depth + 1, false);
                continue;
            }
            record(lyr, depth);
        }
    }

    try {
        walk(doc.layers, 0, selectionCount > 0);
    } catch (e) {
        writeResult("walk-failed: " + e.message, doc.name, [], "", "");
        return;
    }

    // Opct kadang berskala 0-255 (255 = 100%). Kalau ada nilai > 100 berarti
    // seluruh dokumen memakai skala itu; kalau tidak, nilainya sudah persen.
    var maxRaw = 0;
    for (var mr = 0; mr < found.length; mr++) {
        if (found[mr].rawOpacity > maxRaw) maxRaw = found[mr].rawOpacity;
    }
    for (var ms = 0; ms < found.length; ms++) {
        var pct = maxRaw > 100 ? (found[ms].rawOpacity * 100 / 255) : found[ms].rawOpacity;
        found[ms].opacity = Math.round(pct * 100) / 100;
    }

    var mode = selectionCount > 0 ? "selection" : "all";

    if (found.length === 0) {
        try { if (cacheFile.exists) cacheFile.remove(); } catch (e) { }
        // pakai kode lama "no-adjustment" supaya exe versi sebelumnya tetap
        // menampilkan pesan yang benar
        writeResult("no-adjustment", doc.name, [], "", mode);
        return;
    }

    // --- 2. Siapkan dokumen cache (timpa yang lama) ---
    for (var c = app.documents.length - 1; c >= 0; c--) {
        if (app.documents[c].name === "TONE_CACHE") {
            try { app.documents[c].close(SaveOptions.DONOTSAVECHANGES); } catch (e) { }
        }
    }

    var cacheDoc = null;
    try {
        cacheDoc = app.documents.add(200, 200, 72, "TONE_CACHE", NewDocumentMode.RGB, DocumentFill.TRANSPARENT);
    } catch (e) {
        writeResult("cache-create-failed: " + e.message, doc.name, [], "", mode);
        return;
    }

    // --- 3. Salin layer dari bawah ke atas supaya urutan akhir sama ---
    var copied = 0;
    for (var k = found.length - 1; k >= 0; k--) {
        try {
            app.activeDocument = doc;
            var dsc = new ActionDescriptor();
            var rNull = new ActionReference();
            rNull.putIdentifier(charIDToTypeID("Lyr "), found[k].id);
            dsc.putReference(charIDToTypeID("null"), rNull);
            var rTo = new ActionReference();
            rTo.putName(charIDToTypeID("Dcmn"), cacheDoc.name);
            dsc.putReference(charIDToTypeID("T   "), rTo);
            dsc.putBoolean(charIDToTypeID("Mrgd"), false);
            executeAction(charIDToTypeID("Dplc"), dsc, DialogModes.NO);
            copied++;
        } catch (e) {
            // satu layer gagal tidak membatalkan sisanya
        }
    }

    // --- 4. Simpan cache PSD (timpa) lalu tutup dokumen cache ---
    var saveError = "";
    try {
        var psd = new PhotoshopSaveOptions();
        psd.layers = true;
        psd.alphaChannels = true;
        psd.embedColorProfile = false;
        cacheDoc.saveAs(cacheFile, psd, true, Extension.LOWERCASE);
    } catch (e) {
        saveError = "cache-save-failed: " + e.message;
    }

    try { cacheDoc.close(SaveOptions.DONOTSAVECHANGES); } catch (e) { }
    try { app.activeDocument = doc; } catch (e) { }

    if (saveError) {
        writeResult(saveError, doc.name, [], "", mode);
        return;
    }

    // --- 5. Tulis metadata untuk daftar di UI ---
    var parts = [];
    for (var p = 0; p < found.length; p++) {
        var f = found[p];
        var o = "    {";
        o += "\"nameHex\": \"" + hexEncode(f.name) + "\"";
        o += ", \"kind\": \"" + escapeJson(labelFor(f.kindText)) + "\"";
        o += ", \"typeChar\": \"\"";
        o += ", \"typeStr\": \"" + escapeJson(f.kindText) + "\"";
        o += ", \"visible\": " + (f.visible ? "true" : "false");
        o += ", \"opacity\": " + f.opacity;
        o += ", \"modeChar\": \"Nrml\"";
        o += ", \"modeStr\": \"normal\"";
        o += ", \"grouped\": false";
        o += ", \"depth\": " + f.depth;
        // posisi layer di dalam cache PSD (0 = paling bawah) supaya SEND bisa
        // mengirim hanya layer yang masih ada di daftar tab TONE
        o += ", \"cacheIndex\": " + (found.length - 1 - p);
        o += "}";
        parts.push(o);
    }

    writeResult("", doc.name, parts, cacheFile.fsName, mode);
})();
