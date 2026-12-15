#target photoshop
/*
 * _TONE_GET.jsx - PASTE TONE
 *
 * Merekam layer dari dokumen AKTIF lalu menyimpannya sebagai cache PSD
 * internal: %APPDATA%\BMachine.v2\tone_cache.psd
 *
 * Fleksibel: bukan hanya adjustment layer. Semua jenis layer bisa direkam
 * (layer gambar biasa, teks, shape, smart object, fill layer, adjustment).
 *
 * Prinsip sama dengan "copy logo ke DOC": yang disalin PERSIS aset yang
 * sedang dipilih user di panel Layers - satu layer terpilih berarti satu
 * layer itu saja, tiga layer terpilih berarti tiga layer itu.
 *
 * Cara kerja:
 *   1. Photoshop sendiri yang menyalin SELEKSI (executeAction "Dplc" dengan
 *      referensi Lyr/Ordn/Trgt). Tidak ada penerjemahan nomor index, jadi
 *      tidak ada kemungkinan salah pilih atau cuma dapat satu layer.
 *   2. Daftar layer untuk tab TONE dibaca dari ISI DOKUMEN CACHE, sehingga
 *      yang tampil di UI selalu identik dengan yang dikirim SEND.
 *
 * Kenapa cache PSD, bukan JSON parameter:
 *   - Layer adjustment legacy (Curves/Levels/Hue-Sat/Color Balance/Selective
 *     Color/Vibrance buatan Photoshop versi lama) menyimpan setingannya sebagai
 *     "legacyContentData" (raw), bukan descriptor objek.
 *   - Rebuild dari data itu via "Mk  " (AdjL) gagal: "program error".
 *   - Satu-satunya cara mempertahankan isi layer 100% sama adalah membiarkan
 *     Photoshop sendiri yang menyalinnya.
 *
 * Catatan ExtendScript:
 *   - executeActionGet hanya bekerja untuk dokumen AKTIF.
 *   - saveAs menyimpan dokumen AKTIF, jadi dokumen cache harus diaktifkan
 *     sebelum menyimpan.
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
        json += "  \"version\": 4,\n";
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

    // --- 1. Siapkan dokumen cache (timpa yang lama) ---
    for (var c = app.documents.length - 1; c >= 0; c--) {
        if (app.documents[c].name === "TONE_CACHE") {
            try { app.documents[c].close(SaveOptions.DONOTSAVECHANGES); } catch (e) { }
        }
    }

    var cacheDoc = null;
    try {
        cacheDoc = app.documents.add(200, 200, 72, "TONE_CACHE", NewDocumentMode.RGB, DocumentFill.TRANSPARENT);
    } catch (e) {
        writeResult("cache-create-failed: " + e.message, doc.name, [], "", "");
        return;
    }

    // layer default bawaan dokumen baru; dibuang setelah salinan masuk
    var defaultLayerId = -1;
    try { defaultLayerId = cacheDoc.layers[0].id; } catch (e) { defaultLayerId = -1; }


    // Salin satu layer berdasarkan id ke dokumen cache.
    function copyLayerById(layerId) {
        try {
            app.activeDocument = doc;
            var dsc = new ActionDescriptor();
            var rNull = new ActionReference();
            rNull.putIdentifier(charIDToTypeID("Lyr "), layerId);
            dsc.putReference(charIDToTypeID("null"), rNull);
            var rTo = new ActionReference();
            rTo.putName(charIDToTypeID("Dcmn"), cacheDoc.name);
            dsc.putReference(charIDToTypeID("T   "), rTo);
            dsc.putBoolean(charIDToTypeID("Mrgd"), false);
            executeAction(charIDToTypeID("Dplc"), dsc, DialogModes.NO);
            return true;
        } catch (e) {
            return false;
        }
    }

    // Terjemahkan "targetLayers" jadi daftar id layer (urutan atas -> bawah).
    // INDEX dihitung 1-based dari paling bawah, 0 = background:
    //   posisi = (doc.layers.length - 1) - idx
    // Terbukti di PS 2020: CC(0)->3, BB(1)->2, AA(2)->1, BG(3)->0.
    function resolveSelectedIds() {
        var ids = [];
        try {
            var dref = new ActionReference();
            dref.putEnumerated(charIDToTypeID("Dcmn"), charIDToTypeID("Ordn"), charIDToTypeID("Trgt"));
            var ddesc = executeActionGet(dref);
            var kTargets = stringIDToTypeID("targetLayers");
            if (!ddesc.hasKey(kTargets)) return ids;
            var tlist = ddesc.getList(kTargets);
            var seen = {};
            for (var t = 0; t < tlist.count; t++) {
                var layerId = -1;
                try {
                    var ref = tlist.getReference(t);
                    var form = ref.getForm();
                    if (form === ReferenceFormType.IDENTIFIER) {
                        layerId = ref.getIdentifier();
                    } else if (form === ReferenceFormType.INDEX) {
                        var idx = ref.getIndex();
                        if (idx >= 0 && idx <= doc.layers.length - 1) {
                            layerId = doc.layers[doc.layers.length - 1 - idx].id;
                        }
                    }
                } catch (e1) { layerId = -1; }
                if (layerId > 0 && !seen[layerId]) {
                    seen[layerId] = true;
                    ids.push(layerId);
                }
            }
        } catch (e) { }
        return ids;
    }

    // --- 2. Minta Photoshop menyalin SELEKSI (bukan seluruh dokumen) ---
    // Referensi "Lyr " + ordinal "Trgt" = semua layer yang sedang dipilih.
    // Kalau user hanya memilih satu layer, hanya layer itu yang tersalin.
    var copiedOk = false;
    try {
        app.activeDocument = doc;
        var dsc = new ActionDescriptor();
        var rNull = new ActionReference();
        rNull.putEnumerated(charIDToTypeID("Lyr "), charIDToTypeID("Ordn"), charIDToTypeID("Trgt"));
        dsc.putReference(charIDToTypeID("null"), rNull);
        var rTo = new ActionReference();
        rTo.putName(charIDToTypeID("Dcmn"), cacheDoc.name);
        dsc.putReference(charIDToTypeID("T   "), rTo);
        dsc.putBoolean(charIDToTypeID("Mrgd"), false);
        executeAction(charIDToTypeID("Dplc"), dsc, DialogModes.NO);
        copiedOk = true;
    } catch (e1) {
        copiedOk = false;
    }

    // --- 3. Buang layer default kalau sudah ada salinan ---
    app.activeDocument = cacheDoc;
    if (cacheDoc.layers.length > 1 && defaultLayerId > 0) {
        try {
            var rDel = new ActionReference();
            rDel.putIdentifier(charIDToTypeID("Lyr "), defaultLayerId);
            var dDel = new ActionDescriptor();
            dDel.putReference(charIDToTypeID("null"), rDel);
            executeAction(charIDToTypeID("Dlt "), dDel, DialogModes.NO);
        } catch (e2) { }
    }

    // --- 3b. Cadangan: kalau "Dplc" seleksi hanya menyalin satu layer,
    // salin satu per satu berdasarkan id dari targetLayers. ---
    var inCache = 0;
    for (var cc = 0; cc < cacheDoc.layers.length; cc++) {
        if (cacheDoc.layers[cc].id !== defaultLayerId) inCache++;
    }
    if (copiedOk && inCache <= 1) {
        var ids = resolveSelectedIds();
        if (ids.length > 1) {
            // kosongkan cache dulu supaya isinya persis = id terpilih
            app.activeDocument = cacheDoc;
            while (cacheDoc.layers.length > 0) {
                try { cacheDoc.layers[0].remove(); } catch (e3) { break; }
            }
            // doc.layers urut atas->bawah; salin dari bawah ke atas supaya
            // urutan di cache sama dengan urutan di dokumen sumber.
            for (var od = doc.layers.length - 1; od >= 0; od--) {
                for (var ii = 0; ii < ids.length; ii++) {
                    if (doc.layers[od].id === ids[ii]) copyLayerById(ids[ii]);
                }
            }
        }
    }

    // --- 4. Daftar layer = isi dokumen cache (urutan atas -> bawah) ---
    var found = [];
    try {
        for (var i = 0; i < cacheDoc.layers.length; i++) {
            var lyr = cacheDoc.layers[i];
            var item = { name: "", kindText: "", rawOpacity: 100, visible: true, depth: 0 };

            try { item.name = String(lyr.name); } catch (e) { item.name = ""; }
            try {
                if (lyr.typename === "LayerSet") item.kindText = "LayerKind.LAYERGROUP";
                else item.kindText = String(lyr.kind);
            } catch (e) { item.kindText = ""; }

            try {
                var ref = new ActionReference();
                ref.putIdentifier(charIDToTypeID("Lyr "), lyr.id);
                var desc = executeActionGet(ref);
                try { item.rawOpacity = desc.getUnitDoubleValue(charIDToTypeID("Opct")); } catch (e) { item.rawOpacity = 100; }
                try { item.visible = desc.getBoolean(charIDToTypeID("Vsbl")); } catch (e) { item.visible = true; }
            } catch (e) { }

            found.push(item);
        }
    } catch (eWalk) {
        writeResult("walk-failed: " + eWalk.message, doc.name, [], "", "");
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

    var mode = "selection";

    if (found.length === 0 || !copiedOk) {
        try { cacheDoc.close(SaveOptions.DONOTSAVECHANGES); } catch (e) { }
        try { app.activeDocument = doc; } catch (e) { }
        try { if (cacheFile.exists) cacheFile.remove(); } catch (e) { }
        // pakai kode lama "no-adjustment" supaya exe versi sebelumnya tetap
        // menampilkan pesan yang benar
        writeResult("no-adjustment", doc.name, [], "", mode);
        return;
    }

    // --- 5. Simpan cache PSD (timpa) lalu tutup dokumen cache ---
    var saveError = "";
    try {
        var psd = new PhotoshopSaveOptions();
        psd.layers = true;
        psd.alphaChannels = true;
        psd.embedColorProfile = false;
        // WAJIB: saveAs menyimpan dokumen AKTIF, yaitu dokumen cache.
        app.activeDocument = cacheDoc;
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

    // --- 6. Tulis metadata untuk daftar di UI ---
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
