#target photoshop
/*
 * _TONE_SEND.jsx - SEND TONE
 *
 * Mengirim ulang layer yang direkam PASTE TONE ke dokumen AKTIF di Photoshop.
 *
 * Alur (sama seperti user mengerjakan tone dengan tangan):
 *   1. User memblok layer tone LAMA di dokumen target.
 *   2. Layer yang diblok dihapus.
 *   3. Layer dari cache ditempel tepat di posisi tumpukan tone lama
 *      (di atas grup yang tadinya berada di bawah tone lama).
 *   4. Tiap layer hasil tempel dijadikan clipping mask ke grup di bawahnya.
 *
 * Urutan, visibility, dan opacity sama seperti di cache (Dplc menyalin utuh).
 * Layer yang di-X di tab TONE (tone_keep.json) tidak ikut dikirim.
 *
 * Sumber: %APPDATA%\BMachine.v2\tone_cache.psd (cache internal).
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

    // Cari layer berdasarkan id di seluruh dokumen (termasuk dalam grup).
    function findLayerById(container, id) {
        for (var i = 0; i < container.layers.length; i++) {
            var l = container.layers[i];
            if (l.id === id) return l;
            if (l.typename === "LayerSet") {
                var hit = findLayerById(l, id);
                if (hit) return hit;
            }
        }
        return null;
    }

    // Posisi layer di dalam induknya (LayerSet atau Document).
    function indexInParent(layer) {
        try {
            var p = layer.parent;
            for (var i = 0; i < p.layers.length; i++) {
                if (p.layers[i].id === layer.id) return i;
            }
        } catch (e) { }
        return -1;
    }

    // Daftar layer terpilih (id) dari descriptor dokumen target.
    // INDEX dihitung 1-based dari paling bawah, 0 = background:
    //   posisi = (doc.layers.length - 1) - idx
    function readSelectedIds(doc) {
        var ids = [];
        try {
            var dref = new ActionReference();
            dref.putEnumerated(charIDToTypeID("Dcmn"), charIDToTypeID("Ordn"), charIDToTypeID("Trgt"));
            var ddesc = executeActionGet(dref);
            var kTargets = stringIDToTypeID("targetLayers");
            if (!ddesc.hasKey(kTargets)) return ids;
            var tlist = ddesc.getList(kTargets);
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
                if (layerId > 0) ids.push(layerId);
            }
        } catch (e) { }
        return ids;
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

    // --- Kumpulkan isi cache, urut dari bawah ke atas ---
    var picked = [];
    try {
        app.activeDocument = cacheDoc;
        var stackCount = cacheDoc.layers.length;
        for (var i = 0; i < stackCount; i++) {
            var lyr = cacheDoc.layers[i];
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

    // --- 1. Baca layer tone LAMA yang diblok user di dokumen target ---
    app.activeDocument = target;
    var selectedIds = readSelectedIds(target);
    var selMap = {};
    for (var s = 0; s < selectedIds.length; s++) selMap[selectedIds[s]] = true;

    // Susun urutan visual seluruh layer (atas -> bawah, termasuk isi grup)
    var ordered = [];
    function collect(container) {
        for (var ci = 0; ci < container.layers.length; ci++) {
            var cl = container.layers[ci];
            ordered.push(cl);
            if (cl.typename === "LayerSet") collect(cl);
        }
    }
    try { collect(target); } catch (e) { }

    // Cari layer terpilih yang paling bawah -> jangkar = kerabat tepat di
    // bawahnya (grup/layer yang akan jadi dasar clipping mask).
    var pickedOld = [];
    for (var oi = 0; oi < ordered.length; oi++) {
        if (selMap[ordered[oi].id]) pickedOld.push(ordered[oi]);
    }

    var anchorId = -1;
    var parentId = -1;
    if (pickedOld.length > 0) {
        var lowest = pickedOld[pickedOld.length - 1];
        try {
            var p = lowest.parent;
            var pi = indexInParent(lowest);
            if (p.typename !== "Document") parentId = p.id;
            if (pi >= 0 && pi + 1 < p.layers.length) anchorId = p.layers[pi + 1].id;
        } catch (e) { }
    }

    // --- 2. Hapus layer tone lama yang diblok ---
    var removed = 0;
    for (var d = pickedOld.length - 1; d >= 0; d--) {
        try {
            pickedOld[d].remove();
            removed++;
        } catch (e) { }
    }

    // --- 3. Tempel layer cache + posisikan + jadikan clipping mask ---
    app.activeDocument = target;
    var anchorLayer = (anchorId > 0) ? findLayerById(target, anchorId) : null;
    var accent = null;
    if (parentId > 0) accent = findLayerById(target, parentId);

    // Kumpulkan semua id layer yang ada sekarang (untuk mendeteksi layer baru
    // hasil salinan tanpa bergantung pada activeLayer).
    function snapshotIds(container, map) {
        for (var si = 0; si < container.layers.length; si++) {
            var sl = container.layers[si];
            map[sl.id] = true;
            if (sl.typename === "LayerSet") snapshotIds(sl, map);
        }
        return map;
    }
    function findNewLayer(container, before) {
        for (var fi = 0; fi < container.layers.length; fi++) {
            var fl = container.layers[fi];
            if (!before[fl.id]) return fl;
            if (fl.typename === "LayerSet") {
                var inner = findNewLayer(fl, before);
                if (inner) return inner;
            }
        }
        return null;
    }

    var applied = 0;
    var lastError = "";
    // Iterasi dari ATAS ke BAWAH cache: tiap PLACEBEFORE jangkar menaruh layer
    // baru tepat di atas jangkar, sehingga urutan akhir sama seperti cache.
    for (var q = picked.length - 1; q >= 0; q--) {
        try {
            app.activeDocument = target;
            var beforeIds = snapshotIds(target, {});
            app.activeDocument = cacheDoc;
            var dsc = new ActionDescriptor();
            var rNull = new ActionReference();
            rNull.putIdentifier(charIDToTypeID("Lyr "), picked[q].id);
            dsc.putReference(charIDToTypeID("null"), rNull);
            var rTo = new ActionReference();
            rTo.putName(charIDToTypeID("Dcmn"), target.name);
            dsc.putReference(charIDToTypeID("T   "), rTo);
            dsc.putBoolean(charIDToTypeID("Mrgd"), false);
            executeAction(charIDToTypeID("Dplc"), dsc, DialogModes.NO);

            app.activeDocument = target;
            var fresh = findNewLayer(target, beforeIds);
            if (!fresh) fresh = target.activeLayer;

            // Pindahkan ke posisi tumpukan tone lama
            try {
                if (anchorLayer) {
                    fresh.move(anchorLayer, ElementPlacement.PLACEBEFORE);
                } else {
                    var cont = accent ? accent : target;
                    var kids = cont.layers;
                    if (kids.length > 0) fresh.move(kids[kids.length - 1], ElementPlacement.PLACEAFTER);
                    else fresh.move(cont, ElementPlacement.INSIDE);
                }
            } catch (eMove) { }

            // Clipping mask ke grup di bawahnya
            try { fresh.grouped = true; } catch (eClip) { }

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
