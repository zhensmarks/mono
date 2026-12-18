#target photoshop
/*
 * _TONE_SEND.jsx - SEND TONE
 *
 * Logika sama dengan TEMPEL TONE (Shift+F4) di jendela INSTAN TONE:
 *   1. User memblok tone LAMA di dokumen target.
 *   2. Layer yang diblok dihapus (Delete).
 *   3. Isi slot ditempel di tempat yang sama (Paste In Place).
 *   4. Hasil tempelan dijadikan clipping mask ke grup di bawahnya.
 *
 * Tidak ada perhitungan urutan/id layer: Photoshop yang mengerjakan Delete,
 * Paste In Place, dan clipping mask, persis seperti action manual.
 * Layer yang di-X di tab TONE (tone_keep.json) tidak ikut dikirim.
 */

(function () {
    var appData = Folder.userData;
    var cacheFile = new File(appData + "/BMachine.v2/tone_cache.psd");
    var resultFile = new File(appData + "/BMachine.v2/tone_send.json");

    function escapeJson(s) {
        s = String(s == null ? "" : s);
        s = s.replace(/\\/g, "\\\\");
        s = s.replace(/"/g, "\\\"");
        s = s.replace(/[\r\n\t]/g, " ");
        return s;
    }

    function writeResult(errorText, targetName, applied, total) {
        var json = "{\n";
        json += "  \"error\": \"" + escapeJson(errorText) + "\",\n";
        json += "  \"target\": \"" + escapeJson(targetName) + "\",\n";
        json += "  \"applied\": " + applied + ",\n";
        json += "  \"total\": " + total + "\n";
        json += "}\n";
        resultFile.encoding = "UTF-8";
        resultFile.open("w");
        resultFile.write(json);
        resultFile.close();
    }

    function snapshotIds(container, map) {
        for (var i = 0; i < container.layers.length; i++) {
            var l = container.layers[i];
            map[l.id] = true;
            if (l.typename === "LayerSet") snapshotIds(l, map);
        }
        return map;
    }

    function collectNew(container, before, out) {
        for (var i = 0; i < container.layers.length; i++) {
            var l = container.layers[i];
            if (!before[l.id]) out.push(l);
            if (l.typename === "LayerSet") collectNew(l, before, out);
        }
        return out;
    }

    if (app.documents.length === 0) {
        writeResult("no-document", "", 0, 0);
        return;
    }
    if (!cacheFile.exists) {
        writeResult("no-cache", "", 0, 0);
        return;
    }

    var target = app.activeDocument;

    // --- 1. Siapkan isi slot di clipboard: buka slot, saring yang di-X, copy ---
    var keepFile = new File(appData + "/BMachine.v2/tone_keep.json");
    var keepSet = null;
    if (keepFile.exists) {
        try {
            keepFile.encoding = "UTF-8";
            keepFile.open("r");
            var keepText = keepFile.read();
            keepFile.close();
            var nums = keepText.match(/\d+/g);
            if (nums && nums.length > 0) {
                keepSet = {};
                for (var n = 0; n < nums.length; n++) keepSet[parseInt(nums[n], 10)] = true;
            } else if (keepText.indexOf("indices") >= 0) {
                keepSet = {};
            }
        } catch (eKeep) { keepSet = null; }
    }

    var cacheDoc = null;
    try {
        cacheDoc = app.open(cacheFile);
    } catch (e) {
        writeResult("cache-open-failed: " + e.message, target.name, 0, 0);
        return;
    }

    var total = 0;
    var applied = 0;
    try {
        app.activeDocument = cacheDoc;
        var stackCount = cacheDoc.layers.length;
        total = stackCount;

        // Buang layer yang di-X (hanya di memori; file cache tidak diubah)
        if (keepSet) {
            for (var i = stackCount - 1; i >= 0; i--) {
                var cacheIndex = stackCount - 1 - i;
                if (!keepSet[cacheIndex]) {
                    try { cacheDoc.layers[i].remove(); } catch (eRm) { }
                }
            }
        }

        if (cacheDoc.layers.length === 0) {
            try { cacheDoc.close(SaveOptions.DONOTSAVECHANGES); } catch (e) { }
            try { app.activeDocument = target; } catch (e) { }
            writeResult("keep-empty", target.name, 0, total);
            return;
        }

        // Copy semua layer yang tersisa (seperti Ctrl+A di panel Layers lalu Ctrl+C)
        try { executeAction(stringIDToTypeID("selectAllLayers"), undefined, DialogModes.NO); } catch (eSel) { }
        executeAction(charIDToTypeID("copy"), undefined, DialogModes.NO);
        total = cacheDoc.layers.length;
    } catch (eCopy) {
        try { cacheDoc.close(SaveOptions.DONOTSAVECHANGES); } catch (e2) { }
        try { app.activeDocument = target; } catch (e2) { }
        writeResult("cache-read-failed: " + eCopy.message, target.name, 0, total);
        return;
    }

    try { cacheDoc.close(SaveOptions.DONOTSAVECHANGES); } catch (e) { }
    app.activeDocument = target;

    // --- 2. Hapus tone lama yang diblok (Delete), lalu Paste In Place ---
    var beforeIds = snapshotIds(target, {});
    var deleted = 0;
    try {
        var dDel = new ActionDescriptor();
        var rDel = new ActionReference();
        rDel.putEnumerated(charIDToTypeID("Lyr "), charIDToTypeID("Ordn"), charIDToTypeID("Trgt"));
        dDel.putReference(charIDToTypeID("null"), rDel);
        dDel.putBoolean(charIDToTypeID("MkVs"), false);
        executeAction(charIDToTypeID("Dlt "), dDel, DialogModes.NO);
        deleted = 1;
    } catch (eDel) {
        // tidak ada yang diblok: lanjut tempel saja
    }

    var pasted = false;
    try {
        executeAction(stringIDToTypeID("pasteInPlace"), undefined, DialogModes.NO);
        pasted = true;
    } catch (ePip) {
        try {
            executeAction(charIDToTypeID("past"), undefined, DialogModes.NO);
            pasted = true;
        } catch (eP) {
            writeResult("apply-failed: " + eP.message, target.name, 0, total);
            return;
        }
    }

    // --- 3. Clipping mask ke grup di bawahnya ---
    // WAJIB urut BAWAH -> ATAS. Kalau dari atas, Photoshop melepas lagi
    // clipped layer di bawahnya (hasil: semua grouped=false).
    var fresh = [];
    try { collectNew(target, beforeIds, fresh); } catch (e) { }
    for (var f = fresh.length - 1; f >= 0; f--) {
        try { fresh[f].grouped = true; applied++; } catch (eClip) { }
    }
    if (fresh.length === 0) applied = deleted;

    writeResult("", target.name, applied, total);
})();
