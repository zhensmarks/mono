#target photoshop

/*
    _TONE_GET.jsx
    Menangkap SEMUA adjustment layer dari dokumen aktif Photoshop
    (urutan atas -> bawah, berapa pun jumlahnya) lalu menuliskannya ke
    %APPDATA%\BMachine.v2\tone_capture.json untuk dibaca tab TONE di BMachine.

    Tiap layer disimpan:
      - nameHex   : nama layer, hex UTF-8 (aman dari karakter aneh)
      - typeChar  : charID jenis adjustment (Crvs, Lvls, HStr, ...)
      - typeStr   : stringID jenis adjustment (curves, levels, ...)
      - visible / opacity / modeChar / modeStr / grouped (clipping)
      - settings  : hex dari ActionDescriptor.toStream() = parameter LENGKAP
                    (kurva, level, hue/sat, color balance, dst) sehingga
                    bisa dibuat ulang persis oleh _TONE_SEND.jsx

    File selalu ditulis (juga saat gagal) supaya BMachine tidak menunggu
    timeout: field "error" berisi alasan.
*/

(function () {
    var appData = Folder.userData;
    var outFolder = new File(appData + "/BMachine.v2");
    if (!outFolder.exists) outFolder.create();
    var outFile = new File(appData + "/BMachine.v2/tone_capture.json");

    function writeResult(errorText, sourceName, layerJsonParts) {
        var json = "{\n";
        json += "  \"version\": 1,\n";
        json += "  \"error\": \"" + escapeJson(errorText) + "\",\n";
        json += "  \"source\": \"" + escapeJson(sourceName) + "\",\n";
        json += "  \"layers\": [\n" + layerJsonParts.join(",\n") + "\n  ]\n";
        json += "}\n";
        outFile.encoding = "UTF-8";
        outFile.open("w");
        outFile.write(json);
        outFile.close();
    }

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

    function typeToChar(t) {
        try { return typeIDToCharID(t); } catch (e) { return ""; }
    }

    function typeToStr(t) {
        try { return typeIDToStringID(t); } catch (e) { return ""; }
    }

    // Label ramah untuk daftar di tab TONE.
    function kindLabel(charId, strId) {
        var map = {
            "Crvs": "Curves", "Lvls": "Levels", "HStr": "Hue/Saturation",
            "ClrB": "Color Balance", "BrgC": "Brightness/Contrast",
            "SlcC": "Selective Color", "ChnM": "Channel Mixer",
            "GdMp": "Gradient Map", "PhFl": "Photo Filter", "Exps": "Exposure",
            "Vbrc": "Vibrance", "Inv ": "Invert", "Thrs": "Threshold",
            "Pstr": "Posterize", "B&W ": "Black & White", "ClrL": "Color Lookup",
            "Crv2": "Curves"
        };
        if (charId && map[charId]) return map[charId];
        if (strId) return strId;
        if (charId) return charId;
        return "Adjustment";
    }

    if (app.documents.length === 0) {
        writeResult("no-document", "", []);
        return;
    }

    var doc = app.activeDocument;
    var parts = [];
    var skippedGroups = 0;

    function walk(container, depth) {
        for (var i = 0; i < container.length; i++) {
            var lyr = container[i];

            if (lyr.typename === "LayerSet") {
                // Adjustment layer di dalam grup ikut diambil (depth dicatat),
                // tapi saat dikirim ulang semua dibuat di level atas.
                walk(lyr.layers, depth + 1);
                continue;
            }

            var desc = null;
            try {
                var ref = new ActionReference();
                ref.putIdentifier(charIDToTypeID("Lyr "), lyr.id);
                desc = executeActionGet(ref);
            } catch (e) {
                desc = null;
            }
            if (!desc) continue;

            var hasAdj = false;
            try { hasAdj = desc.hasKey(charIDToTypeID("Adj ")); } catch (e) { hasAdj = false; }
            if (!hasAdj) continue;

            var typeChar = "", typeStr = "", settingsHex = "";
            try {
                var adjType = desc.getObjectType(charIDToTypeID("Adj "));
                typeChar = typeToChar(adjType);
                typeStr = typeToStr(adjType);
            } catch (e) { }
            try {
                var settings = desc.getObjectValue(charIDToTypeID("Adj "));
                settingsHex = hexEncode(settings.toStream());
            } catch (e) { settingsHex = ""; }

            var opacity = 100, visible = true, modeChar = "Nrml", modeStr = "normal";
            try { opacity = desc.getUnitDoubleValue(charIDToTypeID("Opct")); } catch (e) { }
            try { visible = desc.getBoolean(charIDToTypeID("Vsbl")); } catch (e) { }
            try {
                var modeId = desc.getEnumerationValue(charIDToTypeID("Md  "));
                modeChar = typeToChar(modeId);
                modeStr = typeToStr(modeId);
            } catch (e) { }

            var grouped = false;
            try { grouped = lyr.grouped; } catch (e) { grouped = false; }

            var name = "";
            try { name = lyr.name; } catch (e) { name = ""; }

            if (depth > 0) skippedGroups++;

            var o = "    {";
            o += "\"nameHex\": \"" + hexEncode(String(name)) + "\"";
            o += ", \"typeChar\": \"" + escapeJson(typeChar) + "\"";
            o += ", \"typeStr\": \"" + escapeJson(typeStr) + "\"";
            o += ", \"kind\": \"" + escapeJson(kindLabel(typeChar, typeStr)) + "\"";
            o += ", \"visible\": " + (visible ? "true" : "false");
            o += ", \"opacity\": " + Math.round(opacity * 100) / 100;
            o += ", \"modeChar\": \"" + escapeJson(modeChar) + "\"";
            o += ", \"modeStr\": \"" + escapeJson(modeStr) + "\"";
            o += ", \"grouped\": " + (grouped ? "true" : "false");
            o += ", \"depth\": " + depth;
            o += ", \"settings\": \"" + settingsHex + "\"";
            o += "}";
            parts.push(o);
        }
    }

    try {
        walk(doc.layers, 0);
    } catch (e) {
        writeResult("walk-failed: " + e.message, doc.name, parts);
        return;
    }

    writeResult("", doc.name, parts);
})();
