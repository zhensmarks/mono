#target photoshop
/*
 * _TONE_GET.jsx - PASTE TONE
 *
 * Logika sama dengan jendela INSTAN TONE (master_creator):
 *   SIMPAN TONE = salin layer yang DIBLOK user (Ctrl+C / copy) lalu paste ke
 *   slot PSD (tone_cache.psd). Layer master tidak disentuh.
 *
 * Photoshop sendiri yang menentukan apa yang tersalin (copy native), jadi
 * tidak ada penerjemahan nomor index / id layer yang bisa salah.
 *
 * Kenapa slot PSD: layer adjustment lama (Curves/Levels/Hue-Sat/...) menyimpan
 * setingan sebagai legacyContentData; hanya Dplc/paste yang bisa mempertahankan
 * isinya 100%. Ukuran kanvas slot dibuat sama dengan dokumen sumber supaya
 * posisi layer (paste in place) tetap pas saat dikirim balik.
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
        json += "  \"version\": 5,\n";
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

    // --- 1. Salin layer yang diblok user (sama seperti Ctrl+C) ---
    var copied = false;
    try {
        app.activeDocument = doc;
        executeAction(charIDToTypeID("copy"), undefined, DialogModes.NO);
        copied = true;
    } catch (eCopy) {
        copied = false;
    }
    if (!copied) {
        try { if (cacheFile.exists) cacheFile.remove(); } catch (e) { }
        writeResult("no-adjustment", doc.name, [], "", "selection");
        return;
    }

    // --- 2. Dokumen slot baru, ukuran kanvas = dokumen sumber ---
    for (var c = app.documents.length - 1; c >= 0; c--) {
        if (app.documents[c].name === "TONE_CACHE") {
            try { app.documents[c].close(SaveOptions.DONOTSAVECHANGES); } catch (e) { }
        }
    }

    var cacheDoc = null;
    try {
        cacheDoc = app.documents.add(doc.width, doc.height, doc.resolution,
            "TONE_CACHE", NewDocumentMode.RGB, DocumentFill.TRANSPARENT);
    } catch (e) {
        writeResult("cache-create-failed: " + e.message, doc.name, [], "", "selection");
        return;
    }

    var defaultLayerId = -1;
    try { defaultLayerId = cacheDoc.layers[0].id; } catch (e) { defaultLayerId = -1; }

    // --- 3. Paste isi clipboard ke slot (sama seperti SIMPAN TONE) ---
    var pasted = false;
    try {
        app.activeDocument = cacheDoc;
        executeAction(charIDToTypeID("past"), undefined, DialogModes.NO);
        pasted = true;
    } catch (ePast) {
        pasted = false;
    }

    // buang layer default kalau sudah ada hasil paste
    if (pasted) {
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
    }

    // --- 4. Daftar layer untuk tab TONE = isi slot ---
    var found = [];
    try {
        app.activeDocument = cacheDoc;
        for (var i = 0; i < cacheDoc.layers.length; i++) {
            var lyr = cacheDoc.layers[i];
            var item = { name: "", kindText: "", rawOpacity: 100, visible: true };
            try { item.name = String(lyr.name); } catch (e) { }
            try {
                if (lyr.typename === "LayerSet") item.kindText = "LayerKind.LAYERGROUP";
                else item.kindText = String(lyr.kind);
            } catch (e) { }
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
        try { cacheDoc.close(SaveOptions.DONOTSAVECHANGES); } catch (e) { }
        try { app.activeDocument = doc; } catch (e) { }
        writeResult("walk-failed: " + eWalk.message, doc.name, [], "", "selection");
        return;
    }

    // Opct kadang 0-255 (255 = 100%)
    var maxRaw = 0;
    for (var mr = 0; mr < found.length; mr++) {
        if (found[mr].rawOpacity > maxRaw) maxRaw = found[mr].rawOpacity;
    }
    for (var ms = 0; ms < found.length; ms++) {
        var pct = maxRaw > 100 ? (found[ms].rawOpacity * 100 / 255) : found[ms].rawOpacity;
        found[ms].opacity = Math.round(pct * 100) / 100;
    }

    if (!pasted || found.length === 0) {
        try { cacheDoc.close(SaveOptions.DONOTSAVECHANGES); } catch (e) { }
        try { app.activeDocument = doc; } catch (e) { }
        try { if (cacheFile.exists) cacheFile.remove(); } catch (e) { }
        writeResult("no-adjustment", doc.name, [], "", "selection");
        return;
    }

    // --- 5. Simpan slot PSD (timpa yang lama) ---
    var saveError = "";
    try {
        var psd = new PhotoshopSaveOptions();
        psd.layers = true;
        psd.alphaChannels = true;
        psd.embedColorProfile = false;
        app.activeDocument = cacheDoc;
        cacheDoc.saveAs(cacheFile, psd, true, Extension.LOWERCASE);
    } catch (e) {
        saveError = "cache-save-failed: " + e.message;
    }

    try { cacheDoc.close(SaveOptions.DONOTSAVECHANGES); } catch (e) { }
    try { app.activeDocument = doc; } catch (e) { }

    if (saveError) {
        writeResult(saveError, doc.name, [], "", "selection");
        return;
    }

    // --- 6. Metadata tab TONE ---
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
        o += ", \"depth\": 0";
        o += ", \"cacheIndex\": " + (found.length - 1 - p);
        o += "}";
        parts.push(o);
    }

    writeResult("", doc.name, parts, cacheFile.fsName, "selection");
})();
