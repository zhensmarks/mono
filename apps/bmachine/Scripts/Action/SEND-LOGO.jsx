#target photoshop

/*
    SEND-LOGO.jsx
    Menempatkan logo utama & alternatif dari doc_info.json ke dokumen aktif
    di Photoshop, atau membukanya sebagai dokumen baru jika tidak ada dokumen
    yang terbuka.

    Penempatan tidak dikerjakan di sini lagi. Script ini menulis path logo ke
    file temp %TEMP%\bmachine_place_target.txt (protokol yang dipakai tombol
    "Kirim ke Photoshop" di aplikasi BMachine), lalu menjalankan
    _place_on_layer.jsx — script yang sama yang dipakai aplikasi. Dengan begitu
    cara menyalin logo, posisi, dan nama layer di radial menu otomatis sama
    dengan app, meskipun app kemudian diupdate.
*/

(function () {
    var APP_DATA_FOLDER = "BMachine.v2";
    var TEMP_TARGET = "bmachine_place_target.txt";
    var HELPER_NAME = "_place_on_layer.jsx";

    function readDocInfo() {
        var jsonFile = new File(Folder.userData + "/" + APP_DATA_FOLDER + "/doc_info.json");

        if (!jsonFile.exists) {
            alert("File Data DOC belum ada.\nPastikan Anda telah mengisi tab DOC di BMachine dan menjalankan aplikasinya!");
            return null;
        }

        jsonFile.open("r");
        var content = jsonFile.read();
        jsonFile.close();

        var docLogo = "";
        var docLogo2 = "";
        try {
            var logoMatch = content.match(/"logo":\s*"([^"]*)"/);
            var logo2Match = content.match(/"logo2":\s*"([^"]*)"/);

            if (logoMatch) docLogo = logoMatch[1].replace(/\\\\/g, "\\");
            if (logo2Match) docLogo2 = logo2Match[1].replace(/\\\\/g, "\\");
        } catch (e) {
            alert("Gagal membaca data DOC: " + e);
            return null;
        }

        return { logo: docLogo, logo2: docLogo2 };
    }

    // Folder script ini. Photoshop mengisi $.fileName dengan path penuh
    // ketika script dijalankan lewat "Run Script"/Photoshop -r (app maupun
    // double-click), sehingga helper ditemukan di folder yang sama.
    function scriptFolder() {
        var self = $.fileName;
        if (!self) return "";

        var slash = self.lastIndexOf("/");
        var backslash = self.lastIndexOf("\\");
        var cut = Math.max(slash, backslash);
        return cut >= 0 ? self.substring(0, cut) : "";
    }

    function findHelper() {
        var folder = scriptFolder();
        if (!folder) return null;

        var helper = new File(folder + "/" + HELPER_NAME);
        return helper.exists ? helper : null;
    }

    function sendOne(helper, logoPath) {
        // Tulis path logo ke file temp yang sama dengan app. Jangan tambahkan
        // newline/encoding lain: helper membaca file ini apa adanya.
        var target = new File(Folder.temp + "/" + TEMP_TARGET);
        target.encoding = "UTF-8";
        target.open("w");
        target.write(logoPath);
        target.close();

        // Jalankan helper persis seperti app: placement, posisi, dan nama
        // layer ("logo") didefinisikan di satu tempat saja.
        $.evalFile(helper.fsName);
    }

    var data = readDocInfo();
    if (!data) return;

    var logosToProcess = [];
    if (data.logo && new File(data.logo).exists) logosToProcess.push(data.logo);
    if (data.logo2 && new File(data.logo2).exists) logosToProcess.push(data.logo2);

    if (logosToProcess.length === 0) {
        alert("Logo tidak ditemukan atau belum diatur di aplikasi BMachine!");
        return;
    }

    var helper = findHelper();
    if (!helper) {
        alert("Helper _place_on_layer.jsx tidak ditemukan di folder script ini.\nPastikan BMachine dan folder Scripts/Action terbaru.");
        return;
    }

    for (var i = 0; i < logosToProcess.length; i++) {
        sendOne(helper, logosToProcess[i]);

        // Jaga nama layer tetap "logo" meskipun helper yang terpasang versi
        // lama (sebelum perbaikan penamaan layer). Helper yang baru sudah
        // menamai sendiri; baris ini hanya pengaman.
        try {
            app.activeDocument.activeLayer.name = "logo";
        } catch (e) {
            // Jika dokumen belum siap, biarkan helper yang menangani.
        }
    }
})();
