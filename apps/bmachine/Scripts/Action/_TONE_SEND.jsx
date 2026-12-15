#target photoshop
/*
 * _TONE_SEND.jsx - SEND TONE
 *
 * Mengirim ulang layer yang direkam PASTE TONE ke dokumen AKTIF di Photoshop:
 * jumlah, urutan, dan isi setingan sama seperti saat direkam. Berlaku untuk
 * semua jenis layer (biasa, teks, shape, smart object, fill, adjustment).
 *
 * Sumber: %APPDATA%\BMachine.v2\tone_cache.psd (cache internal, bukan aset
 * kerja). Layer disalin dengan executeAction "Dplc" supaya Photoshop sendiri
 * yang memindahkan isinya -- satu-satunya cara presisi untuk layer lama.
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

    if (app.documents.length === 0) {
        writeResult("no-document", "", 0, 0);
        return;
    }
    if (!cacheFile.exists) {
        writeResult("no-cache", "", 0, 0);
        return;
    }

    var target = app.activeDocument;

    var cacheDoc = null;
    try {
        cacheDoc = app.open(cacheFile);
    } catch (e) {
        writeResult("cache-open-failed: " + e.message, target.name, 0, 0);
        return;
    }

    // --- Kumpulkan semua layer isi cache (urutan visual: atas -> bawah) ---
    var ids = [];
    try {
        app.activeDocument = cacheDoc;
        for (var i = 0; i < cacheDoc.layers.length; i++) {
            var lyr = cacheDoc.layers[i];
            if (lyr.typename === "LayerSet") continue;
            ids.push(lyr.id);
        }
    } catch (e) {
        try { cacheDoc.close(SaveOptions.DONOTSAVECHANGES); } catch (e2) { }
        try { app.activeDocument = target; } catch (e2) { }
        writeResult("cache-read-failed: " + e.message, target.name, 0, 0);
        return;
    }

    if (ids.length === 0) {
        try { cacheDoc.close(SaveOptions.DONOTSAVECHANGES); } catch (e) { }
        try { app.activeDocument = target; } catch (e) { }
        writeResult("cache-empty", target.name, 0, 0);
        return;
    }

    // --- Salin dari bawah ke atas ke dokumen target ---
    var applied = 0;
    var lastError = "";
    for (var k = ids.length - 1; k >= 0; k--) {
        try {
            app.activeDocument = cacheDoc;
            var dsc = new ActionDescriptor();
            var rNull = new ActionReference();
            rNull.putIdentifier(charIDToTypeID("Lyr "), ids[k]);
            dsc.putReference(charIDToTypeID("null"), rNull);
            var rTo = new ActionReference();
            rTo.putName(charIDToTypeID("Dcmn"), target.name);
            dsc.putReference(charIDToTypeID("T   "), rTo);
            dsc.putBoolean(charIDToTypeID("Mrgd"), false);
            executeAction(charIDToTypeID("Dplc"), dsc, DialogModes.NO);
            applied++;
        } catch (e) {
            lastError = e.message;
        }
    }

    try { cacheDoc.close(SaveOptions.DONOTSAVECHANGES); } catch (e) { }
    try { app.activeDocument = target; } catch (e) { }

    if (applied === 0 && lastError !== "") {
        writeResult("apply-failed: " + lastError, target.name, 0, ids.length);
        return;
    }

    writeResult("", target.name, applied, ids.length);
})();
