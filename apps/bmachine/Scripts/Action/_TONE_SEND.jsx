#target photoshop

/*
    _TONE_SEND.jsx
    Membuat ulang adjustment layer dari tab TONE BMachine ke dokumen aktif
    Photoshop: JUMLAH sama, URUTAN sama (atas -> bawah), parameter sama.

    Sumber data: %APPDATA%\BMachine.v2\tone_info.json (ditulis BMachine saat
    tombol SEND TONE ditekan). Formatnya JSON datar per layer (tanpa nested),
    jadi bisa diparse ExtendScript tanpa JSON bawaan:
        {"nameHex": "...", "typeChar": "Crvs", "typeStr": "curves",
         "visible": true, "opacity": 100, "modeChar": "Nrml",
         "modeStr": "normal", "grouped": false, "settings": "<hex stream>"}

    Cara pasang: setiap adjustment layer baru otomatis diletakkan DI ATAS
    layer aktif. Karena itu daftar dipasang dari BELAKANG (bawah dulu),
    sehingga hasil akhirnya persis urutan aslinya.
*/

(function () {
    var jsonFile = new File(Folder.userData + "/BMachine.v2/tone_info.json");
    if (!jsonFile.exists) {
        alert("Data TONE belum ada.\nPastikan Anda sudah menekan PASTE TONE di BMachine.");
        return;
    }

    jsonFile.encoding = "UTF-8";
    jsonFile.open("r");
    var content = jsonFile.read();
    jsonFile.close();

    function hexDecode(hex) {
        var s = "";
        for (var i = 0; i + 1 < hex.length; i += 2) {
            s += String.fromCharCode(parseInt(hex.substr(i, 2), 16));
        }
        return s;
    }

    function getStr(obj, key) {
        var re = new RegExp("\"" + key + "\"\\s*:\\s*\"([^\"]*)\"");
        var m = obj.match(re);
        return m ? m[1] : "";
    }

    function getBool(obj, key) {
        var re = new RegExp("\"" + key + "\"\\s*:\\s*(true|false)");
        var m = obj.match(re);
        return m ? (m[1] === "true") : false;
    }

    function getNum(obj, key, def) {
        var re = new RegExp("\"" + key + "\"\\s*:\\s*(-?[0-9.]+)");
        var m = obj.match(re);
        if (!m) return def;
        var v = parseFloat(m[1]);
        return isNaN(v) ? def : v;
    }

    // Objek dalam array "layers" semuanya datar -> aman diambil per kurung kurawal.
    var objects = content.match(/\{[^{}]*\}/g) || [];
    var items = [];
    for (var i = 0; i < objects.length; i++) {
        var o = objects[i];
        var typeChar = getStr(o, "typeChar");
        var typeStr = getStr(o, "typeStr");
        if (typeChar === "" && typeStr === "") continue; // objek luar, bukan layer
        items.push({
            name: hexDecode(getStr(o, "nameHex")),
            typeChar: typeChar,
            typeStr: typeStr,
            visible: getBool(o, "visible"),
            opacity: getNum(o, "opacity", 100),
            modeChar: getStr(o, "modeChar"),
            modeStr: getStr(o, "modeStr"),
            grouped: getBool(o, "grouped"),
            settings: getStr(o, "settings")
        });
    }

    if (items.length === 0) {
        alert("Tab TONE kosong. Tekan PASTE TONE dulu di BMachine.");
        return;
    }

    if (app.documents.length === 0) {
        alert("Tidak ada dokumen yang terbuka di Photoshop!");
        return;
    }

    var doc = app.activeDocument;

    function resolveTypeId(item) {
        if (item.typeChar && item.typeChar.length === 4) {
            try { return charIDToTypeID(item.typeChar); } catch (e) { }
        }
        if (item.typeStr) {
            try { return stringIDToTypeID(item.typeStr); } catch (e) { }
        }
        if (item.typeChar) {
            try { return charIDToTypeID(item.typeChar); } catch (e) { }
        }
        return null;
    }

    function resolveModeId(item) {
        if (item.modeChar && item.modeChar.length === 4) {
            try { return charIDToTypeID(item.modeChar); } catch (e) { }
        }
        if (item.modeStr) {
            try { return stringIDToTypeID(item.modeStr); } catch (e) { }
        }
        return charIDToTypeID("Nrml");
    }

    function makeAdjustment(item) {
        var typeId = resolveTypeId(item);
        if (typeId === null) return false;

        var settings = new ActionDescriptor();
        if (item.settings) {
            try { settings.fromStream(hexDecode(item.settings)); } catch (e) { }
        }

        var d = new ActionDescriptor();
        try { d.putString(charIDToTypeID("NmbL"), item.name); } catch (e) { }
        try {
            d.putObject(charIDToTypeID("Adj "), typeId, settings);
        } catch (e) {
            return false;
        }
        try { d.putUnitDouble(charIDToTypeID("Opct"), charIDToTypeID("#Prc"), item.opacity); } catch (e) { }
        try {
            d.putEnumerated(charIDToTypeID("Md  "), charIDToTypeID("BlnM"), resolveModeId(item));
        } catch (e) { }
        try { d.putBoolean(charIDToTypeID("Vsbl"), item.visible); } catch (e) { }

        executeAction(charIDToTypeID("Mk  "), d, DialogModes.NO);

        if (item.grouped) {
            try { doc.activeLayer.grouped = true; } catch (e) { }
        }
        return true;
    }

    // Titik jangkar: layer paling atas. Tiap Mk menaruh layer baru di atas
    // layer aktif, jadi pasang dari item terakhir (paling bawah) ke pertama.
    try {
        doc.activeLayer = doc.layers[0];
    } catch (e) { }

    var created = 0;
    var failed = [];
    for (var k = items.length - 1; k >= 0; k--) {
        var ok = false;
        try {
            ok = makeAdjustment(items[k]);
        } catch (e) {
            ok = false;
        }
        if (ok) created++;
        else failed.push(items[k].name === "" ? "(tanpa nama)" : items[k].name);
    }

    if (failed.length > 0) {
        alert("TONE dipasang: " + created + " dari " + items.length + " layer.\n" +
              "Gagal: " + failed.join(", ") + "\n\n" +
              "Kalau gagal semua, pastikan dokumen aktif mendukung adjustment layer " +
              "(bukan mode warna terindeks/bitmap).");
    }
})();
