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

    // --- Daftar layer yang masih dipilih user di tab TONE ---
    // tone_keep.json berisi {"indices":[...]} : posisi layer di cache PSD
    // (0 = paling bawah). Layer yang di-X di tab TONE tidak ada di daftar ini,
    // jadi tidak ikut dikirim. Kalau file tidak ada -> kirim semua.
    var keepPath = appData + "/BMachine.v2/tone_keep.json";
    var keepFile = new File(keepPath);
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
                keepSet = {}; // daftar kosong = tidak ada layer dikirim
            }
        } catch (eKeep) { keepSet = null; }
    }

    // --- Kumpulkan layer isi cache, urut dari bawah ke atas ---
    var picked = [];
    try {
        app.activeDocument = cacheDoc;
        var stackCount = cacheDoc.layers.length;
        for (var i = 0; i < stackCount; i++) {
            var lyr = cacheDoc.layers[i];
            if (lyr.typename === "LayerSet") continue;
            var cacheIndex = stackCount - 1 - i; // 0 = paling bawah
            if (keepSet && !keepSet[cacheIndex]) continue;
            picked.push({ index: cacheIndex, id: lyr.id });
        }
        picked.sort(function (a, b) { return a.index - b.index; });
    } catch (e) {
        try { cacheDoc.close(SaveOptions.DONOTSAVECHANGES); } catch (e2) { }
        try { app.activeDocument = target; } catch (e2) { }
        writeResult("cache-read-failed: " + e.message, target.name, 0, 0);
        return;
    }

    if (picked.length === 0) {
        try { cacheDoc.close(SaveOptions.DONOTSAVECHANGES); } catch (e) { }
        try { app.activeDocument = target; } catch (e) { }
        writeResult(keepSet ? "keep-empty" : "cache-empty", target.name, 0, 0);
        return;
    }

    // --- Salin dari bawah ke atas ke dokumen target ---
    var applied = 0;
    var lastError = "";
    for (var k = 0; k < picked.length; k++) {
        try {
            app.activeDocument = cacheDoc;
            var dsc = new ActionDescriptor();
            var rNull = new ActionReference();
            rNull.putIdentifier(charIDToTypeID("Lyr "), picked[k].id);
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
        writeResult("apply-failed: " + lastError, target.name, 0, picked.length);
        return;
    }

    writeResult("", target.name, applied, picked.length);
})();
