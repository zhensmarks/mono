// @target photoshop

// Map to track unchecked artboards already exported per class folder (must be
// declared before main() is invoked below, otherwise it is undefined at runtime).
var processedUnchecked = {};

/*
    unified_save_master.jsx
    Fitur: Dialog pilihan mode untuk simpan master + export format lain.
    Update: Added Custom Folder UI & Window Persistence.
*/

function loadSettings() {
    var settingsFile = new File(Folder.userData + "/save_master_settings.json");
    if (settingsFile.exists) {
        try {
            settingsFile.open("r");
            var content = settingsFile.read();
            settingsFile.close();
            return eval("(" + content + ")");
        } catch (e) { }
    }
    return { x: -1, y: -1 };
}

function saveSettings(x, y) { var settings=loadSettings(); settings.x=x; settings.y=y; saveSettingsData(settings); }
function saveSettingsCenter(cx, cy) { var settings=loadSettings(); settings.cx=cx; settings.cy=cy; saveSettingsData(settings); }
function saveSettingsData(settings) {
    var file=new File(Folder.userData+"/save_master_settings.json");
    try { file.open("w"); file.write('{"x":'+(settings.x||-1)+',"y":'+(settings.y||-1)+',"cx":'+(settings.cx||-1)+',"cy":'+(settings.cy||-1)+',"advancedX":'+(settings.advancedX||-1)+',"advancedY":'+(settings.advancedY||-1)+',"selX":'+(settings.selX||-1)+',"selY":'+(settings.selY||-1)+'}'); file.close(); }
    catch(e) { try { file.close(); } catch(ex) {} }
}


// ==== SAVE MASTER CONFIG ====
// Pengaturan disimpan di sebelah file settings Photoshop:
// Folder.userData/save_master_config.json. Diatur dari tombol "Pengaturan" di dialog ini.
var MASTER_CFG_DEFAULT_REDAKSI = "TK DELAPAN MATA AIR\nTAAM AISYAH MIFTAHUL KHAER\nJL. BIMA NO. 10 RT. 04 RW. 04  KEL. ARJUNA KEC. CICENDO\nJl. Sari Endah No. 7A Gegerkalong Hilir Bandung\nJl. Sari Endah No.7A, Sukarasa, Kec. Sukasari Kota Bandung, Jaw";

function masterConfigFile() {
    try { return new File(Folder.userData + "/save_master_config.json"); } catch (e) { return null; }
}
function masterJsonEscape(s) {
    return String(s)
        .replace(/\\/g, "\\\\")
        .replace(/"/g, "\\\"")
        .replace(/\r/g, "")
        .replace(/\n/g, "\\n")
        .replace(/\t/g, "\\t");
}
function loadMasterConfig() {
    var f = masterConfigFile();
    if (!f || !f.exists) return null;
    try {
        f.open("r");
        var txt = f.read();
        f.close();
        var obj = eval("(" + txt + ")");
        if (obj && typeof obj === "object") return obj;
    } catch (e) { try { f.close(); } catch (x) { } }
    return null;
}
var MASTER_CFG = loadMasterConfig();

// Status langkah otomatis. Key yang tidak ada = AKTIF, supaya config lama/rusak
// tidak pernah memblokir kerja orang.
function masterStepValue(name) {
    try {
        if (!MASTER_CFG || !MASTER_CFG.steps) return true;
        var v = MASTER_CFG.steps[name];
        if (typeof v === "undefined" || v === null) return true;
        if (v === false) return false;
        var s = String(v).toLowerCase();
        return !(s === "false" || s === "0" || s === "off" || s === "no");
    } catch (e) { return true; }
}
function stepOn(name) { return masterStepValue(name); }

function masterRedaksiArray() {
    try {
        if (MASTER_CFG && MASTER_CFG.redaksi && MASTER_CFG.redaksi.constructor === Array) {
            return MASTER_CFG.redaksi;
        }
    } catch (e) { }
    return null;
}
function masterRedaksiFromConfig() {
    var lines = masterRedaksiArray();
    if (!lines || lines.length === 0) return null;
    return lines.join("\n");
}
// Tulis config (langkah + kalimat terlarang). Return objek config baru, atau null kalau gagal.
function saveMasterConfig(stepsObj, redaksiLines) {
    var f = masterConfigFile();
    if (!f) return null;
    var keys = ["antiRamijud", "redaksiCheck", "closeAfterSave"];
    var out = "{\n  \"version\": 1,\n  \"steps\": {\n";
    for (var i = 0; i < keys.length; i++) {
        out += "    \"" + keys[i] + "\": " + (stepsObj[keys[i]] === false ? "false" : "true");
        out += (i < keys.length - 1 ? "," : "") + "\n";
    }
    out += "  },\n  \"redaksi\": [";
    for (var r = 0; r < redaksiLines.length; r++) {
        out += (r === 0 ? "\n    " : ",\n    ") + "\"" + masterJsonEscape(redaksiLines[r]) + "\"";
    }
    out += (redaksiLines.length ? "\n  ]" : "]") + "\n}\n";
    try {
        f.open("w");
        f.write(out);
        f.close();
        return { version: 1, steps: stepsObj, redaksi: redaksiLines };
    } catch (e) {
        try { f.close(); } catch (x) { }
        return null;
    }
}
// ==== /SAVE MASTER CONFIG ====

function loadAdvancedPresets(){var f=new File(Folder.userData+"/save_master_presets.json");if(!f.exists)return[];try{f.open("r");var d=eval("("+f.read()+")");f.close();return d&&d.presets&&d.presets.constructor===Array?d.presets:[];}catch(e){try{f.close();}catch(x){}return[];}}
function saveAdvancedPresets(p){var f=new File(Folder.userData+"/save_master_presets.json");try{f.open("w");f.write(({presets:p}).toSource());f.close();return true;}catch(e){try{f.close();}catch(x){}return false;}}
function isBatchEnabled(value){return value==="all"||value===true||String(value).toLowerCase()==="true"||String(value)==="1"||String(value).toLowerCase()==="on";}
function hasAdvancedOutput(c){return !!(c.saveMaster||c.exportJpg||c.exportPng||c.crop2x3||c.crop4x6||c.saveToBahan);}
function advancedRunOptions(c){
 return {saveMaster:!!c.saveMaster,exportJpg:!!c.exportJpg,exportPng:!!c.exportPng,processAction:!!c.processAction,keepOpen:!!c.keepOpen,batch:isBatchEnabled(c.batch),path:"",crop2x3:!!c.crop2x3,crop4x6:!!c.crop4x6,saveToBahan:!!c.saveToBahan};
}
// Build tooltip for a preset button: keterangan user + ringkasan centangan
function buildPresetTip(c, selectedScope){
 var lines=[];
 if(c.desc&&String(c.desc).replace(/^\s+|\s+$/g,"")){
  lines.push("["+String(c.desc).replace(/^\s+|\s+$/g,"")+"]");
 }
 var ctrl=[];
 if(c.saveMaster)ctrl.push("PSD");
 if(c.exportJpg)ctrl.push("JPG");
 if(c.exportPng)ctrl.push("PNG");
 if(c.crop2x3)ctrl.push("crop 2x3");
 if(c.crop4x6)ctrl.push("crop 4x6");
 if(c.saveToBahan)ctrl.push("BAHAN"+(c.exportPng?" #BAHAN PNG":"")+(c.exportJpg?" #BAHAN JPG":""));
 if(c.processAction)ctrl.push("anti ramijud");
 if(selectedScope)ctrl.push("dokumen terpilih saja");
 else if(c.batch)ctrl.push("BATCH");
 if(!c.keepOpen)ctrl.push("tutup dokumen");
 if(ctrl.length){
  lines.push("Kontrol: "+ctrl.join(", "));
 }else{
  lines.push("(tidak ada kontrol dicentang)");
 }
 return lines.join("\n");
}
function showAdvancedMode(){
 var presets=loadAdvancedPresets(),pos=loadSettings(),dlg=new Window("dialog","Save Master - Advanced");dlg.orientation="column";dlg.alignChildren=["fill","top"];dlg.spacing=7;dlg.margins=12;
 var panel=dlg.add("panel",undefined,"Saved presets - click to run | E = edit | X = hapus");panel.orientation="column";panel.alignChildren=["fill","top"];panel.preferredSize=[430,150];var area=panel.add("group");area.orientation="column";area.alignChildren=["fill","top"];
 var rowName=dlg.add("group");rowName.orientation="row";rowName.spacing=6;
 rowName.add("statictext",undefined,"Nama preset:").preferredSize=[80,20];
 var name=rowName.add("edittext",undefined,"");name.preferredSize=[260,22];
 name.helpTip="Nama preset (untuk Simpan/Run di bawah). Kosongkan untuk Run Current tanpa nama."
 var rowDesc=dlg.add("group");rowDesc.orientation="row";rowDesc.spacing=6;
 rowDesc.add("statictext",undefined,"Keterangan:").preferredSize=[80,20];
 var desc=rowDesc.add("edittext",undefined,"");desc.preferredSize=[260,22];
 desc.helpTip="Keterangan bebas: jelaskan preset ini untuk apa. Muncul di tooltip tombol preset saat hover."
 var showInSelected=dlg.add("checkbox",undefined,"Tampilkan di Terpilih");
 showInSelected.value=false;
 showInSelected.helpTip="Simpan preset agar muncul di dropdown Preset Advanced pada mode Terpilih. Mode Terpilih memakai daftar pilihan dokumen, bukan opsi Batch preset.";
 var row1=dlg.add("group");row1.orientation="row";
 var master=row1.add("checkbox",undefined,"Save PSD");master.value=true;
 master.helpTip="Simpan master PSD (ukuran asli, tanpa crop) ke folder tujuan. Sumber raster (JPG/PNG) otomatis dikonversi ke PSD."
 var jpg=row1.add("checkbox",undefined,"JPG");
 jpg.helpTip="Export JPG kualitas 12 (flatten + tambah layer putih sebelum flatten). Jika BAHAN ON, hasil ke folder #BAHAN JPG di folder INDUK (samping folder kelas), dengan subfolder nama folder PSD."
 var row2=dlg.add("group");row2.orientation="row";
 var png=row2.add("checkbox",undefined,"PNG");
 png.helpTip="Export PNG transparan (mergeVisible, tanpa flatten supaya alpha terjaga). Jika BAHAN ON, hasil ke folder #BAHAN PNG di folder INDUK (samping folder kelas), dengan subfolder nama folder PSD."
 var action=row2.add("checkbox",undefined,"Run anti ramijud action");action.value=true;
 action.helpTip="Jalankan action \"anti ramijud\" dari set \"starter pack\" pada duplicate sebelum export. Kalau BAHAN ON, ditambah UnsharpMask(50,2,0) identik NOISEWARE."
 var row3=dlg.add("group");row3.orientation="row";
 var keep=row3.add("checkbox",undefined,"Keep source open");keep.value=true;
 keep.helpTip="Kalau dicentang: dokumen sumber tetap terbuka setelah selesai. Kalau kosong: dokumen ditutup otomatis (DONOTSAVECHANGES)."
 var batch=row3.add("checkbox",undefined,"Batch: all open documents");batch.value=false;
 batch.helpTip="Kalau dicentang: semua dokumen terbuka diproses berurutan. Kalau kosong: hanya dokumen aktif."
 var cropRow=dlg.add("group");cropRow.orientation="row";
 cropRow.add("statictext",undefined,"Pas Foto (JPG):");
 var c23=cropRow.add("checkbox",undefined,"Crop 2x3");
 var c46=cropRow.add("checkbox",undefined,"Crop 4x6");
 c23.helpTip="Simpan juga versi crop 2x3 ke subfolder 2x3 (seperti tombol PAS FOTO 2x3). JPG ukuran asli 3x4 tidak ikut dibuat kecuali checkbox JPG dicentang.";
 c46.helpTip="Simpan juga versi crop 4x6 ke subfolder 4x6 (seperti tombol PAS FOTO 4x6). JPG ukuran asli 3x4 tidak ikut dibuat kecuali checkbox JPG dicentang.";
 cropRow.add("statictext",undefined,"(crop saja, tanpa 3x4)");
 var pBahan=dlg.add("panel",undefined,"Save to Bahan");
 pBahan.orientation="column";pBahan.alignChildren=["left","top"];pBahan.spacing=3;pBahan.margins=10;
 var bBahan=pBahan.add("checkbox",undefined,"Simpan hasil ke #BAHAN PNG / #BAHAN JPG");
 bBahan.helpTip="Simpan hasil export ke folder #BAHAN PNG / #BAHAN JPG yang dibuat di folder INDUK dari folder PSD (satu level di luar folder kelas/sesi), bukan di dalamnya. Isi: subfolder bernama folder PSD (mis. KELAS B5). Dokumen WAJIB sudah punya path.";
 var lblBahan=pBahan.add("statictext",undefined,"PNG -> #BAHAN PNG   JPG -> #BAHAN JPG   (folder terpisah, subfolder = nama folder PSD)");
 lblBahan.enabled=false;
 var buttons=dlg.add("group");buttons.orientation="row";buttons.alignment="center";
 var save=buttons.add("button",undefined,"Save / Edit");
 save.helpTip="Simpan (atau perbarui) preset dengan nama di atas ke save_master_presets.json. Kalau nama sudah ada, preset lama ditimpa. Saat mengedit (tombol E), nama boleh diubah: entry lama diganti, bukan diduplikat."
 var run=buttons.add("button",undefined,"Run Current");
 run.helpTip="Jalankan langsung semua centang di atas (PSD/JPG/PNG/crop/BAHAN/anti ramijud) tanpa disimpan jadi preset."
 var cancel=buttons.add("button",undefined,"Cancel");
 cancel.helpTip="Batal tanpa eksekusi, kembali ke dialog Save Master."
 function conf(){return{name:name.text,desc:desc.text,showInSelected:showInSelected.value,saveMaster:master.value,exportJpg:jpg.value,exportPng:png.value,processAction:action.value,keepOpen:keep.value,batch:batch.value,crop2x3:c23.value,crop4x6:c46.value,saveToBahan:bBahan.value};}
 function execute(c){if(!hasAdvancedOutput(c)){alert("Aktifkan minimal satu proses.");return;}dlg.close(1);runAdvancedMode(advancedRunOptions(c));}
 // Indeks preset yang sedang diedit (-1 = mode baru). Saat diisi, Simpan
 // MENGGANTI entry ini (boleh ganti nama) alih-alih menambah entry baru.
 var editingIdx=-1;
 function setPresetFields(c){
  name.text=c.name||"";
  desc.text=c.desc||"";
  showInSelected.value=c.showInSelected===true;
  master.value=!!c.saveMaster;
  jpg.value=!!c.exportJpg;
  png.value=!!c.exportPng;
  action.value=!!c.processAction;
  keep.value=!!c.keepOpen;
  batch.value=isBatchEnabled(c.batch);
  c23.value=!!c.crop2x3;
  c46.value=!!c.crop4x6;
  bBahan.value=!!c.saveToBahan;
 }
 function loadPresetForEdit(idx){
  if(idx<0||idx>=presets.length)return;
  setPresetFields(presets[idx]);
  editingIdx=idx;
  save.text="Simpan Perubahan";
  save.helpTip="Simpan perubahan ke preset '"+presets[idx].name+"'. Nama boleh diubah: entry lama diganti, tidak diduplikat.";
  populate();dlg.layout.layout(true);dlg.update();
 }
 function clearEditing(){
  editingIdx=-1;
  save.text="Save / Edit";
  save.helpTip="Simpan (atau perbarui) preset dengan nama di atas ke save_master_presets.json. Kalau nama sudah ada, preset lama ditimpa. Saat mengedit (tombol E), nama boleh diubah: entry lama diganti, bukan diduplikat.";
 }
 function populate(){while(area.children.length)area.remove(area.children[0]);var r=null;for(var i=0;i<presets.length;i++){if(i%3===0){r=area.add("group");r.orientation="row";}var item=r.add("group");item.orientation="row";item.spacing=1;var b=item.add("button",undefined,presets[i].name);b.preferredSize=[78,25];b.idx=i;
 b.helpTip=buildPresetTip(presets[i]);b.onClick=function(){var c=presets[this.idx];if(typeof c.batch==="undefined")c.batch=false;if(typeof c.crop2x3==="undefined")c.crop2x3=false;if(typeof c.crop4x6==="undefined")c.crop4x6=false;if(typeof c.saveToBahan==="undefined")c.saveToBahan=false;execute(c);};var e=item.add("button",undefined,"E");e.preferredSize=[18,25];e.idx=i;e.helpTip="Edit preset ini: isi nama/keterangan/centangan ke form di atas, lalu ubah dan Simpan.";e.onClick=function(){loadPresetForEdit(this.idx);};var x=item.add("button",undefined,"X");x.preferredSize=[18,25];x.idx=i;x.helpTip="Hapus preset";x.onClick=function(){var idx=this.idx;if(!confirm("Hapus preset '"+presets[idx].name+"'?"))return;presets.splice(idx,1);if(!saveAdvancedPresets(presets)){alert("Gagal menghapus preset.");return;}if(editingIdx===idx)clearEditing();else if(editingIdx>idx)editingIdx--;populate();};}if(!presets.length)area.add("statictext",undefined,"Belum ada preset tersimpan.");area.layout.layout(true);panel.layout.layout(true);dlg.layout.layout(true);dlg.update();}
 populate();
 function savePreset(){
  var c=conf(),n=c.name.replace(/^\s+|\s+$/g,"");
  if(!n){alert("Isi nama preset.");return;}
  c.name=n;
  if(editingIdx>=0&&editingIdx<presets.length){
  // Mode edit: ganti entry yang sama (tetap di posisinya), nama boleh berubah.
  var dup=-1;
  for(var dj=0;dj<presets.length;dj++)if(dj!==editingIdx&&presets[dj].name===n)dup=dj;
  if(dup>=0){alert("Nama '"+n+"' sudah dipakai preset lain. Pakai nama berbeda atau edit preset itu.");return;}
  presets[editingIdx]=c;
  }else{
  var i=-1;
  for(var j=0;j<presets.length;j++)if(presets[j].name===n)i=j;
  if(i<0)presets.push(c);else presets[i]=c;
  }
  if(!saveAdvancedPresets(presets)){alert("Gagal menyimpan preset.");return;}
  clearEditing();
  populate();area.layout.layout(true);panel.layout.layout(true);dlg.layout.layout(true);dlg.layout.resize();dlg.update();
 }
 save.onClick=savePreset;
 run.onClick=function(){execute(conf());};
 cancel.onClick=function(){dlg.close(0);};
 dlg.onClose=function(){var s=loadSettings();s.advancedX=dlg.location.x;s.advancedY=dlg.location.y;saveSettingsData(s);return true;};
 if(pos.advancedX>0&&pos.advancedY>0)dlg.location=[pos.advancedX,pos.advancedY];else dlg.center();
 var _advResult=dlg.show();
 return _advResult;
}
function runAdvancedMode(c, selectedDocs){
 var selectedScope=typeof selectedDocs!=="undefined";
 var docsList=[];var batchMode=!selectedScope&&isBatchEnabled(c.batch);
 // Crop PAS FOTO dari Advanced: hasilnya ke subfolder 2x3 / 4x6, persis tombol di
 // dialog utama. TIDAK otomatis membuat <base>.jpg ukuran asli (3x4) — itu hanya
 // dibuat kalau checkbox JPG dicentang (Advanced bersifat custom).
 var crop2x3=isBatchEnabled(c.crop2x3),crop4x6=isBatchEnabled(c.crop4x6);
 if(selectedScope){docsList=selectedDocs;}
 else if(batchMode){for(var i=0;i<app.documents.length;i++){docsList.push(app.documents[i]);}}
 else if(app.activeDocument){docsList.push(app.activeDocument);}
 var ok=[],fail=[],stop=false,requested=false;
 if(!docsList.length){alert("Tidak ada dokumen untuk diproses.");return;}
 var w=new Window("palette","Advanced Save Progress");w.orientation="column";w.alignChildren=["fill","top"];w.margins=10;
 var status=w.add("statictext",undefined,(selectedScope?"TERPILIH - ":batchMode?"BATCH ON - ":"DOKUMEN AKTIF - ")+docsList.length+" dokumen");
 var cancel=w.add("button",undefined,"Batal setelah langkah berjalan");
 cancel.onClick=function(){requested=true;status.text="Pembatalan diminta; menunggu langkah aktif selesai...";w.update();};
 w.show();

 // Folder tujuan export — logika SAMAA seperti save standar (JPG/PNG/PSD):
 //  - export folder KOSONG  -> folder sumber (sesamping PSD), persis save standar
 //  - export folder diisi   -> folder custom; nama folder sumber jadi subfolder
 //    (mirroring, sesuai logika custom-folder save standar)
 // Saat batch, tiap dokumen ditarget sesuai folder sumbernya sendiri, sehingga
 // SEMUA dokumen tersimpan (bukan hanya yang pertama).
 function resolveAdvTarget(pathInput,srcFolder){
  if(c.saveToBahan){
   if(!srcFolder)throw new Error("BAHAN: dokumen belum pernah disimpan, tidak bisa menentukan folder BAHAN. Simpan dulu dokumennya.");
   // Folder bahan SELALU satu level DI LUAR folder PSD (folder induk) — bukan di dalam
   // folder kelas/sesi. Isi folder bahan = subfolder bernama folder PSD itu sendiri.
   //   .../1. FOTO 10RP OB PROFESI GRADASI/KELAS B5/4.psd
   //     -> .../1. FOTO 10RP OB PROFESI GRADASI/#BAHAN PNG/KELAS B5/4.png
   //   .../#OKE ABENG/1.FOTO10RP_WISUDA_GRADASI/1.psd
   //     -> .../#OKE ABENG/#BAHAN PNG/1.FOTO10RP_WISUDA_GRADASI/1.png
   var bahanRoot=resolveBahanRoot(srcFolder);
   var subFolderName=resolveBahanSubName(srcFolder,bahanRoot);
   var subJpg=null,subPng=null;
   if(c.exportPng)subPng=ensureBahanFolder(bahanRoot,"PNG",subFolderName);
   if(c.exportJpg||c.crop2x3||c.crop4x6)subJpg=ensureBahanFolder(bahanRoot,"JPG",subFolderName);
   return {jpg:subJpg,png:subPng,psd:bahanRoot.fsName};
  }
  if(!pathInput||pathInput.length===0)return srcFolder?srcFolder.fsName:null;
  var target=new Folder(pathInput);
  if(srcFolder){
   var sub=new Folder(target.fsName+"/"+srcFolder.name);
   if(!sub.exists){try{sub.create();}catch(eCreate){}}
   return sub.fsName;
  }
  if(!target.exists){try{target.create();}catch(eCreate2){}}
  return target.fsName;
 }

 try{
  for(var n=0;n<docsList.length;n++){
   if(requested){stop=true;break;}
   var docRef=docsList[n],docName="",base="",dup=null;
   try{ if(docRef&&docRef.name)docName=docRef.name; }catch(eName){}
   base=String(docName).replace(/\.[^.]+$/,"");
   status.text="Memproses "+(n+1)+"/"+docsList.length+": "+docName;w.update();
   try{
    // Pakai referensi dokumen yang dikumpulkan di awal — JANGAN cari ulang dengan
    // app.documents[k].name===docName. Dua dokumen boleh bernama SAMA ("1.psd" di
    // folder kelas berbeda); pencarian berbasis nama selalu mengembalikan yang
    // PERTAMA, jadi dokumen lain tidak pernah tersimpan dan hasilnya cuma muncul
    // di satu folder (gejala user: batch 2 PSD beda folder, JPG hanya di SUSULAN).
    var d=docRef,masihAda=false;
    for(var k=0;k<app.documents.length;k++){if(app.documents[k]===docRef){masihAda=true;break;}}
    if(!d||!masihAda){fail.push(docName+" (dokumen tidak ditemukan/sudah ditutup)");continue;}
    app.activeDocument=d;
    var m=docName.match(/\.([^.]+)$/),ext=m?m[1].toLowerCase():"";

    // Path folder sumber. Dokumen yang belum pernah disimpan tidak punya path,
    // jadi akses d.path harus dibungkus (kalau tidak, seluruh proses gagal).
    var srcFolder=null;
    try{ if(d.path)srcFolder=d.path; }catch(ePath){}

    // Folder tujuan export (PSD + JPG/PNG) — logika SAMAA seperti save standar:
    // kosong = sesamping PSD (folder sumber); diisi = folder custom +mirroring
    // nama folder sumber. Di-batch tiap dokumen punya tujuan sendiri, jadi
    // semua dokumen tetap tersimpan (bukan hanya yang pertama).
    var docPath=null,docPathJpg=null,docPathPng=null,docPathPsd=null;
    if(c.saveToBahan){
     // BAHAN mode: #BAHAN PNG / #BAHAN JPG di folder INDUK, isi = subfolder nama folder PSD.
     // Master PSD sendiri tetap disimpan di lokasi aslinya (folder kelas/sesi).
     var bahanTargets=resolveAdvTarget(c.path,srcFolder);
     docPathJpg=bahanTargets.jpg;
     docPathPng=bahanTargets.png;
     docPathPsd=bahanTargets.psd;
     docPath=docPathPng||docPathJpg||(srcFolder?srcFolder.fsName:null);
    }else{
     if(c.saveMaster||c.exportJpg||c.exportPng||crop2x3||crop4x6){
      docPath=resolveAdvTarget(c.path,srcFolder);
      if(!docPath)throw new Error("Folder tujuan tidak tersedia: dokumen belum pernah disimpan dan export folder kosong. Simpan PSD dulu, atau isi export folder.");
     }
    }

    // Mode BAHAN: master PSD tetap di LOKASI ASLINYA (folder kelas/sesi).
    if(c.saveMaster){
     if(c.saveToBahan){
      var fb=new File(srcFolder.fsName+"/"+base+".psd"),ob=new PhotoshopSaveOptions();
      ob.embedColorProfile=true;ob.layers=true;ob.maximizeCompatibility=true;
      d.saveAs(fb,ob,true,Extension.LOWERCASE);
     }else if(ext==="jpg"||ext==="jpeg"||ext==="png"){
      var f=new File(docPath+"/"+base+".psd"),o=new PhotoshopSaveOptions();
      o.embedColorProfile=true;o.layers=true;o.maximizeCompatibility=true;
      d.saveAs(f,o,true,Extension.LOWERCASE);
     }else if(!srcFolder){
      var sf=File.saveDialog("Simpan master PSD","Photoshop:*.psd");
      if(!sf)throw new Error("Save dibatalkan");
      if(!/\.psd$/i.test(sf.name))sf=new File(sf.fsName+".psd");
      var so=new PhotoshopSaveOptions();so.embedColorProfile=true;so.layers=true;so.maximizeCompatibility=true;
      d.saveAs(sf,so,true,Extension.LOWERCASE);
     }else if(c.path&&docPath!==srcFolder.fsName){
      var pf=new File(docPath+"/"+base+".psd"),po=new PhotoshopSaveOptions();
      po.embedColorProfile=true;po.layers=true;po.maximizeCompatibility=true;
      d.saveAs(pf,po,true,Extension.LOWERCASE);
     }else{
      d.save();
     }
    }

    // --- EXPORT JPG/PNG ---
    if(c.exportJpg||c.exportPng){
     var jpgTarget=c.saveToBahan?docPathJpg:docPath;
     var pngTarget=c.saveToBahan?docPathPng:docPath;

     if(!c.saveToBahan&&!docPath){
      var picked=Folder.selectDialog("Pilih folder export untuk: "+docName);
      if(!picked)throw new Error("Folder export tidak dipilih (dibatalkan)");
      docPath=picked.fsName;
      jpgTarget=pngTarget=docPath;
     }

     if(c.exportPng){
      if(c.saveToBahan){
       savePngBahan(d,base,pngTarget,c.processAction);
      }else{
       dup=d.duplicate(base+"_advanced_png");app.activeDocument=dup;
       preparePngComposite(dup);
       if(!requested&&c.processAction)try{app.doAction("anti ramijud","starter pack");}catch(ex){}
       if(!requested)savePNG(dup,docPath+"/"+base+".png");
       dup.close(SaveOptions.DONOTSAVECHANGES);dup=null;app.activeDocument=d;
      }
     }

     if(c.exportJpg){
      if(c.saveToBahan){
       saveJPGBahan(d,base,jpgTarget,c.processAction);
      }else{
       dup=d.duplicate(base+"_advanced_jpg");app.activeDocument=dup;
       try{dup.artLayers.add();}catch(exAdd2){}
       dup.flatten();
       if(!requested&&c.processAction)try{app.doAction("anti ramijud","starter pack");}catch(ex){}
       if(!requested)saveJPG(dup,docPath+"/"+base+".jpg",12);
       dup.close(SaveOptions.DONOTSAVECHANGES);dup=null;app.activeDocument=d;
      }
     }

    }

    // --- PAS FOTO (Advanced, custom): crop 2x3 / 4x6 ---
    var cropBase=c.saveToBahan?docPathJpg:docPath;
    if(crop2x3||crop4x6){
     if(crop2x3&&!requested&&cropBase){
      var folderCrop2x3=createFolderIfNotExist(cropBase+"/2x3");
      createCroppedVersion(d,folderCrop2x3.fsName,2,3,12,(c.processAction&&!requested));
      try{app.activeDocument=d;}catch(exBack23){}
     }
     if(crop4x6&&!requested&&cropBase){
      var folderCrop4x6=createFolderIfNotExist(cropBase+"/4x6");
      createCroppedVersion(d,folderCrop4x6.fsName,4,6,12,(c.processAction&&!requested));
      try{app.activeDocument=d;}catch(exBack46){}
     }
     }

    if(requested){stop=true;break;}
    if(!c.keepOpen){d.close(SaveOptions.DONOTSAVECHANGES);}
    ok.push(docName+" -> "+docPath+((crop2x3||crop4x6)?(" [crop "+(crop2x3?"2x3":"")+((crop2x3&&crop4x6)?"+":"")+(crop4x6?"4x6":"")+", tanpa 3x4]"):""));
   }catch(e){
    if(e.number===8007||(e.message&&e.message.toLowerCase().indexOf("cancel")>=0)){stop=true;break;}
    fail.push(docName+" ("+e.message+")");
   }finally{
    if(dup)try{dup.close(SaveOptions.DONOTSAVECHANGES);}catch(ex2){}
   }
  }
 }finally{try{w.close();}catch(ex4){}}
 var msg="Sukses: "+ok.length+"\n"+ok.join("\n")+"\n\nGagal: "+fail.length+"\n"+fail.join("\n");
 if(stop||requested)msg+="\n\n--- DIBATALKAN; HASIL PARSIAL ---";
 showScrollableAlert("Laporan Advanced Save",msg);
}

function main() {
    // === KONFIGURASI ===
    var JPG_QUALITY = 12;

    // Guard: cegah infinite recursion (advanced cancel → main() → ...)
    if (!main._reentry) main._reentry = 0;
    if (main._reentry >= 3) {
        alert("Terlalu banyak peralihan dialog. Coba lagi.");
        return;
    }
    main._reentry++;

    // === MAIN LOGIC ===
    if (app.documents.length == 0) {
        alert("Tidak ada dokumen terbuka di Photoshop.");
        main._reentry--;
        return;
    }

    var settings = loadSettings();

    // ========== Daftar Kalimat Terlarang (Redaksi) ==========
    // Sumber utama: save_master_config.json dari BMachine -> SAVE MASTER.
    // File lama bmachine_fendi_redaksi.txt tetap dipakai kalau config belum punya daftar.
    var settingFile = new File(Folder.userData + "/bmachine_fendi_redaksi.txt");
    var defaultText = MASTER_CFG_DEFAULT_REDAKSI;
    var configRedaksi = masterRedaksiFromConfig();
    var currentRedaksi = configRedaksi !== null ? configRedaksi : defaultText;
    if (configRedaksi === null) {
        if (settingFile.exists) {
            try {
                settingFile.open("r");
                currentRedaksi = settingFile.read();
                settingFile.close();
            } catch(e){}
        } else {
            try {
                settingFile.open("w");
                settingFile.write(defaultText);
                settingFile.close();
            } catch(e){}
        }
    }

    // === DIALOG UTAMA ===
    var dlg = new Window("dialog", "Save Master Options", undefined, { borderless: true }); // Borderless removed white title bar
    dlg.orientation = "column";
    dlg.alignChildren = ["fill", "top"];
    dlg.spacing = 15;
    dlg.margins = 20;

    // --- PANEL: STANDARD OUTPUT (3 Columns) ---
    var pnlStd = dlg.add("panel", undefined, "Standard Output (Same Folder)");
    pnlStd.orientation = "row";
    pnlStd.alignChildren = ["fill", "top"];
    pnlStd.spacing = 20;
    pnlStd.margins = 15;

    // Col 1: JPG
    var col1 = pnlStd.add("group");
    col1.orientation = "column";
    col1.add("statictext", undefined, "--- JPG & PNG ---");
    var btnJpg = col1.add("button", undefined, "JPG");
    btnJpg.preferredSize.width = 140;

    // PNG menggantikan tombol "JPG - TETAP" (tutup/keep-open sekarang diatur di Pengaturan)
    var btnPng = col1.add("button", undefined, "PNG");
    btnPng.preferredSize.width = 140;

    var btnSelectedJpg = col1.add("button", undefined, "TERPILIH");
    btnSelectedJpg.preferredSize.width = 140;

    // Separator small
    var sepJpg = col1.add("panel");
    sepJpg.alignment = "fill";
    sepJpg.preferredSize.height = 1;

    // --- SMART SAVE BUTTON ---
    var btnSmartSave = col1.add("button", undefined, "SAVE ORIGINAL (AUTO)");
    btnSmartSave.preferredSize.width = 140;
    btnSmartSave.helpTip = "Otomatis update JPG/PNG yang sudah ada. Jika tidak ada, hanya Save PSD.";

    // Col 2: PNG & PAS FOTO (Merged)
    var col2 = pnlStd.add("group");
    col2.orientation = "column";
    col2.add("statictext", undefined, "--- PAS FOTO ---");

    // Pas Foto
    var btnPas2x3 = col2.add("button", undefined, "PAS FOTO (2x3)");
    btnPas2x3.preferredSize.width = 140;
    var btnPas4x6 = col2.add("button", undefined, "PAS FOTO (4x6)");
    btnPas4x6.preferredSize.width = 140;
    var btnPasKombi = col2.add("button", undefined, "PAS FOTO (KOMBI)");
    btnPasKombi.preferredSize.width = 140;

    // Separator small
    var sep = col2.add("panel");
    sep.alignment = "fill";
    sep.preferredSize.height = 1;

    // Advanced (dulu tombol "PNG Standard", sekarang ikut kolom biar baris bawah ringkas)
    var btnAdvanced = col2.add("button", undefined, "Advanced");
    btnAdvanced.preferredSize.width = 140;

    var artboardsInfoCurrent = getArtboardsData();
    var artboardCheckboxes = [];
    var btnArtJpg; // Deklarasikan di luar scope agar bisa dicek di event

    if (artboardsInfoCurrent.length > 0) {
        // Col 3: ARTBOARD
        var col3 = pnlStd.add("group");
        col3.orientation = "column";
        col3.add("statictext", undefined, "--- ARTBOARD ---");

        for (var i = 0; i < artboardsInfoCurrent.length; i++) {
            var abName = artboardsInfoCurrent[i].name;
            var chk = col3.add("checkbox", undefined, abName);
            chk.value = false; // Tidak ada yang dicentang secara default
            chk.alignment = "left"; // Meratakan kotak ceklis ke kiri
            artboardCheckboxes.push({ name: abName, checkbox: chk });
        }

        btnArtJpg = col3.add("button", undefined, "PROSES ART");
        btnArtJpg.preferredSize.width = 140;
        btnArtJpg.helpTip = "Export Artboard ke JPG untuk semua file (Batch)";
    }

    // --- INFO: langkah yang dimatikan lewat Pengaturan (Advanced punya pengaturannya sendiri) ---
    var masterOffLabels = [];
    if (!stepOn("antiRamijud")) masterOffLabels.push("Anti Ramijud");
    if (!stepOn("redaksiCheck")) masterOffLabels.push("Polisi Redaksi");
    if (!stepOn("closeAfterSave")) masterOffLabels.push("Tutup Dokumen setelah Save");
    if (masterOffLabels.length > 0) {
        var lblOff = dlg.add("statictext", undefined, "Nonaktif di Pengaturan: " + masterOffLabels.join(", "));
        lblOff.alignment = "center";
    }

    // --- BOTTOM ---
    var grpBottom = dlg.add("group");
    grpBottom.orientation = "row";
    grpBottom.alignChildren = ["center", "center"];
    grpBottom.alignment = "center";
    
    var btnSetting = grpBottom.add("button", undefined, "Pengaturan");
    var btnCancel = grpBottom.add("button", undefined, "Cancel");

    // ========== PENGATURAN (langkah otomatis + kalimat terlarang) ==========
    btnSetting.onClick = function() {
        var settingDlg = new Window("dialog", "Pengaturan Save Master");
        settingDlg.orientation = "column";
        settingDlg.alignChildren = ["fill", "top"];
        settingDlg.spacing = 10;
        settingDlg.margins = 15;

        var pnlSteps = settingDlg.add("panel", undefined, "Langkah otomatis saat save");
        pnlSteps.orientation = "column";
        pnlSteps.alignChildren = ["left", "top"];
        pnlSteps.margins = 12;
        pnlSteps.spacing = 3;

        var cbAction = pnlSteps.add("checkbox", undefined, "Anti Ramijud");
        var cbRedaksi = pnlSteps.add("checkbox", undefined, "Polisi Redaksi");
        var cbClose = pnlSteps.add("checkbox", undefined, "Tutup Dokumen setelah Save");

        cbAction.value = masterStepValue("antiRamijud");
        cbRedaksi.value = masterStepValue("redaksiCheck");
        cbClose.value = masterStepValue("closeAfterSave");

        var lblAdvNote = settingDlg.add("statictext", undefined, "Tombol Advanced punya pengaturannya sendiri (Save PSD / JPG / PNG / Action / Keep open / Batch).");
        lblAdvNote.enabled = false;

        var pnlRedaksi = settingDlg.add("panel", undefined, "Kalimat terlarang (satu kalimat per baris)");
        pnlRedaksi.orientation = "column";
        pnlRedaksi.alignChildren = ["fill", "top"];
        pnlRedaksi.margins = 12;
        pnlRedaksi.spacing = 6;
        pnlRedaksi.add("statictext", undefined, "Layer TEKS yang isinya sama persis akan ditandai merah dan save dibatalkan.");
        var wordsEdit = pnlRedaksi.add("edittext", [0,0,420,140], currentRedaksi, {multiline:true, wantReturn:true});

        var grpSettingBtn = settingDlg.add("group");
        grpSettingBtn.alignment = "center";
        var btnSaveSetting = grpSettingBtn.add("button", undefined, "Simpan");
        var btnDefaultSetting = grpSettingBtn.add("button", undefined, "Kembalikan Bawaan");
        var btnCloseSetting = grpSettingBtn.add("button", undefined, "Batal");

        btnDefaultSetting.onClick = function() {
            wordsEdit.text = MASTER_CFG_DEFAULT_REDAKSI;
        };

        btnSaveSetting.onClick = function() {
            var rawLines = String(wordsEdit.text).split("\n");
            var lines = [];
            for (var i = 0; i < rawLines.length; i++) {
                var s = rawLines[i].replace(/\r/g, "").replace(/^\s+|\s+$/g, "");
                if (s) lines.push(s);
            }
            if (cbRedaksi.value && lines.length === 0) {
                alert("Cek redaksi aktif tapi daftar kalimat terlarang kosong.\nIsi minimal satu kalimat atau matikan cek redaksi.");
                return;
            }
            var steps = {
                antiRamijud: cbAction.value,
                redaksiCheck: cbRedaksi.value,
                closeAfterSave: cbClose.value
            };
            var saved = saveMasterConfig(steps, lines);
            if (!saved) {
                alert("Gagal menyimpan pengaturan.\nCek izin tulis di: " + Folder.userData);
                return;
            }
            MASTER_CFG = saved;                       // langsung berlaku di sesi ini
            currentRedaksi = lines.join("\n");
            try {                                     // file lama tetap diisi (kompatibilitas)
                settingFile.open("w");
                settingFile.write(currentRedaksi);
                settingFile.close();
            } catch(eWrite) { }
            alert("Pengaturan disimpan.");
            settingDlg.close();
        };
        btnCloseSetting.onClick = function() { settingDlg.close(); };
        settingDlg.show();
    };

    // --- EVENTS ---
    btnJpg.onClick = function () { dlg.close(1); };
    btnSelectedJpg.onClick = function () { dlg.close(100); }; // Code 100 for Selected JPG
    btnPng.onClick = function () { dlg.close(2); };

    // Pas Foto (Kode 301 dihapus karena redundant dengan JPG Biasa)
    btnPas2x3.onClick = function () { dlg.close(302); };
    btnPas4x6.onClick = function () { dlg.close(303); };
    btnPasKombi.onClick = function () { dlg.close(304); };
    
    if (btnArtJpg) {
        btnArtJpg.onClick = function () { dlg.close(401); };
    }

    btnSmartSave.onClick = function () { dlg.close(99); }; // Code 99 for Smart Save

    btnAdvanced.onClick = function () { dlg.close(-1); };

    btnCancel.onClick = function () { dlg.close(0); };

    // Restore Location - anchored to the dialog CENTER so it opens at the same spot
    // whether or not the ARTBOARD column is present. That column makes the dialog
    // wider, and a left-anchored position used to push it off to the right.
    // NOTE: Window.bounds is undefined before show() in ScriptUI - probe preferredSize
    // as a fallback and re-center inside onShow where the real size is known.
    function probeSize(target) {
        var w = 0, h = 0;
        try { var b = target.bounds; if (b && b.width > 0 && b.height > 0) { w = b.width; h = b.height; } } catch (eB) {}
        if (w <= 0 || h <= 0) {
            try { var p = target.preferredSize; if (p && p.width > 0 && p.height > 0) { w = p.width; h = p.height; } } catch (eP) {}
        }
        return { width: w, height: h };
    }

    function centerFromSaved(size) {
        if (!(settings.cx > 0 && settings.cy > 0) || size.width <= 0 || size.height <= 0) return null;
        var nx = Math.round(settings.cx - size.width / 2);
        var ny = Math.round(settings.cy - size.height / 2);
        var scr = ($.screens && $.screens.length) ? $.screens[0] : null;
        if (scr) {
            nx = Math.max(scr.left, Math.min(nx, scr.right - size.width));
            ny = Math.max(scr.top, Math.min(ny, scr.bottom - size.height));
        }
        return [nx, ny];
    }

    dlg.layout.layout(true); // finalize size (includes the ARTBOARD column when present)
    var preSize = probeSize(dlg);
    var prePos = centerFromSaved(preSize);
    if (prePos) {
        dlg.location = prePos;
    } else if (settings.x > 0 && settings.y > 0) {
        dlg.location = [settings.x, settings.y]; // legacy top-left, migrates on close
    } else {
        dlg.center();
    }

    dlg.onShow = function () {
        // Real size is only known now: re-center so a width change (ARTBOARD column)
        // cannot push the dialog off to one side.
        var shown = centerFromSaved(probeSize(this));
        if (shown) this.location = shown;
    };

    var choice = dlg.show();

    // Save Location - store the CENTER so the next open stays centered even when the
    // dialog width changes (artboard column on/off).
    var closedSize = probeSize(dlg);
    var cw = closedSize.width > 0 ? closedSize.width : preSize.width;
    var chh = closedSize.height > 0 ? closedSize.height : preSize.height;
    if (cw > 0 && chh > 0) {
        saveSettingsCenter(Math.round(dlg.location.x + cw / 2), Math.round(dlg.location.y + chh / 2));
    }
    saveSettings(dlg.location.x, dlg.location.y);

    if (choice == 0) return; // Cancelled
    if (choice == -1) {
        var advResult = showAdvancedMode();
        if (advResult === 0) {
            // Cancel di Advanced → kembali ke dialog Save Master
            main();
        }
        return;
    }

    // === PROCESSING LOGIC Setup ===

    // --- SPECIAL MODE: SELECTED (100) ---
    if (choice == 100) {
        function normalizeArtboardName(name) {
            return String(name || "").replace(/^\s+|\s+$/g, "").toUpperCase();
        }
        var selDlg = new Window("dialog", "Save Terpilih - Pilih Cara & Dokumen");
        selDlg.orientation = "column";
        selDlg.alignChildren = ["fill", "top"];
        selDlg.spacing = 8;
        selDlg.margins = 12;
        var selPos = loadSettings();
        selDlg.onClose = function () { var s = loadSettings(); s.selX = selDlg.location.x; s.selY = selDlg.location.y; saveSettingsData(s); return true; };
        if (selPos.selX > 0 && selPos.selY > 0) selDlg.location = [selPos.selX, selPos.selY]; else selDlg.center();

        var mainRow = selDlg.add("group");
        mainRow.orientation = "row";
        mainRow.alignChildren = ["top", "top"];
        mainRow.spacing = 12;

        // === KOLOM KIRI: TOMBOL CARA SAVE ===
        var leftCol = mainRow.add("group");
        leftCol.orientation = "column";
        leftCol.alignChildren = ["fill", "top"];
        leftCol.spacing = 5;
        leftCol.add("statictext", undefined, "--- NORMAL SAVE ---");

        var btnMethodJpg = leftCol.add("button", undefined, "JPG");
        var btnMethodPng = leftCol.add("button", undefined, "PNG");

        var sepMethod = leftCol.add("panel");
        sepMethod.alignment = "fill";
        sepMethod.preferredSize.height = 1;

        leftCol.add("statictext", undefined, "--- PAS FOTO ---");
        var btnMethodPas2x3 = leftCol.add("button", undefined, "PAS FOTO (2x3)");
        var btnMethodPas4x6 = leftCol.add("button", undefined, "PAS FOTO (4x6)");
        var btnMethodPasKombi = leftCol.add("button", undefined, "PAS FOTO (KOMBI)");

        var sepMethodArt = leftCol.add("panel");
        sepMethodArt.alignment = "fill";
        sepMethodArt.preferredSize.height = 1;

        leftCol.add("statictext", undefined, "--- ARTBOARD ---");
        // Checkbox per-artboard (nama sesuai artboard dokumen aktif).
        // Aturan: centang = root folder kelas (repeat), kosong = subfolder.
        var selArtCheckboxes = [];
        var selArtHasAny = false;
        try {
            var actDoc2 = app.activeDocument;
            if (actDoc2) {
                var ai2 = getArtboardsData();
                for (var aiIdx2 = 0; aiIdx2 < ai2.length; aiIdx2++) {
                    var chk = leftCol.add("checkbox", undefined, ai2[aiIdx2].name);
                    chk.value = false;
                    selArtCheckboxes.push({ name: ai2[aiIdx2].name, checkbox: chk });
                    selArtHasAny = true;
                }
            }
        } catch (eArtBtn) {}
        var btnMethodArtSelected = null;
        if (selArtHasAny) {
            btnMethodArtSelected = leftCol.add("button", undefined, "PROSES ART (TERPILIH)");
            btnMethodArtSelected.helpTip = "Export artboard JPG sesuai centangan di atas (centang = root kelas, kosong = subfolder)";
        }
        if (!selArtHasAny) {
            var noArt = leftCol.add("statictext", undefined, "(Tidak ada artboard)");
            noArt.enabled = false;
        }


        var leftBtnW = 150;
        btnMethodJpg.preferredSize.width = leftBtnW;
        btnMethodPng.preferredSize.width = leftBtnW;
        btnMethodPas2x3.preferredSize.width = leftBtnW;
        btnMethodPas4x6.preferredSize.width = leftBtnW;
        btnMethodPasKombi.preferredSize.width = leftBtnW;
        if (btnMethodArtSelected) {
            btnMethodArtSelected.preferredSize.width = leftBtnW;
        }
        btnMethodPas2x3.helpTip = "Simpan JPG + crop 2x3 cm ke subfolder /2x3";
        btnMethodPas4x6.helpTip = "Simpan JPG + crop 4x6 cm ke subfolder /4x6";
        btnMethodPasKombi.helpTip = "Simpan JPG + crop 2x3 dan 4x6 cm";

        // === KOLOM KANAN: LIST DOKUMEN ===
        var rightCol = mainRow.add("group");
        rightCol.orientation = "column";
        rightCol.alignChildren = ["fill", "top"];
        rightCol.spacing = 5;

        rightCol.add("statictext", undefined, "--- DOKUMEN (Ctrl untuk pilih banyak) ---");

        var lstDocs = rightCol.add("listbox", undefined, [], { multiselect: true });
        lstDocs.preferredSize = [330, 240];

        var allDocs = [];
        for (var i = 0; i < app.documents.length; i++) {
            allDocs.push(app.documents[i]);
            lstDocs.add("item", app.documents[i].name);
        }
        for (var k = 0; k < lstDocs.items.length; k++) {
            lstDocs.items[k].selected = true;
        }

        var selRow = rightCol.add("group");
        selRow.orientation = "row";
        var btnSelectAll = selRow.add("button", undefined, "Pilih Semua");
        var btnSelectNone = selRow.add("button", undefined, "Kosongkan");
        btnSelectAll.preferredSize.width = 120;
        btnSelectNone.preferredSize.width = 120;

        btnSelectAll.onClick = function () {
            for (var k = 0; k < lstDocs.items.length; k++) lstDocs.items[k].selected = true;
        };
        btnSelectNone.onClick = function () {
            for (var k = 0; k < lstDocs.items.length; k++) lstDocs.items[k].selected = false;
        };

        var SELECTED_ADVANCED_PRESET = 102;
        var presetRun = null;
        var savedPresets = loadAdvancedPresets();
        var selectedPresets = [];
        for (var pi = 0; pi < savedPresets.length; pi++) {
            var preset = savedPresets[pi];
            if (preset && preset.showInSelected === true && typeof preset.name === "string" && preset.name) {
                selectedPresets.push(preset);
            }
        }
        if (selectedPresets.length > 0) {
            var presetRow = rightCol.add("group");
            presetRow.orientation = "row";
            var presetPicker = presetRow.add("dropdownlist", undefined, ["Preset Advanced"]);
            presetPicker.preferredSize.width = 225;
            presetPicker.maximumSize.width = 225;
            for (pi = 0; pi < selectedPresets.length; pi++) {
                presetPicker.add("item", selectedPresets[pi].name);
            }
            presetPicker.selection = 0;
            var btnRunPreset = presetRow.add("button", undefined, "Jalankan");
            btnRunPreset.enabled = false;
            presetPicker.onChange = function () {
                var index = presetPicker.selection ? presetPicker.selection.index - 1 : -1;
                btnRunPreset.enabled = index >= 0;
                btnRunPreset.helpTip = index >= 0 ? buildPresetTip(selectedPresets[index], true) : "";
            };
            btnRunPreset.onClick = function () {
                var index = presetPicker.selection ? presetPicker.selection.index - 1 : -1;
                if (index < 0) return;
                var config = selectedPresets[index];
                if (!hasAdvancedOutput(config)) { alert("Preset ini belum punya proses aktif. Edit preset di Advanced."); return; }
                var docs = [];
                for (var di = 0; di < lstDocs.items.length; di++) {
                    if (lstDocs.items[di].selected) docs.push(allDocs[di]);
                }
                if (!docs.length) { alert("Pilih minimal satu dokumen."); return; }
                presetRun = { options: advancedRunOptions(config), docs: docs };
                selDlg.close(SELECTED_ADVANCED_PRESET);
            };
        }

        var btnSelCancel = selDlg.add("button", undefined, "CANCEL");
        btnSelCancel.alignment = "center";

        btnMethodJpg.onClick = function () { selDlg.close(1); };
        btnMethodPng.onClick = function () { selDlg.close(2); };
        btnMethodPas2x3.onClick = function () { selDlg.close(3); };
        btnMethodPas4x6.onClick = function () { selDlg.close(4); };
        btnMethodPasKombi.onClick = function () { selDlg.close(5); };
        if (btnMethodArtSelected) {
            btnMethodArtSelected.onClick = function () { selDlg.close(101); };
        }
        btnSelCancel.onClick = function () { selDlg.close(0); };

        var selChoice = selDlg.show();
        if (selChoice == SELECTED_ADVANCED_PRESET) {
            if (presetRun) runAdvancedMode(presetRun.options, presetRun.docs);
            return;
        }
        if (selChoice >= 1 && (selChoice <= 5 || selChoice == 101)) {
            // Kumpulkan dokumen terpilih
            var selectedIndices = [];
            for (var k = 0; k < lstDocs.items.length; k++) {
                if (lstDocs.items[k].selected) selectedIndices.push(k);
            }
            if (selectedIndices.length == 0) return;

            var docsToProcess = [];
            for (var m = 0; m < selectedIndices.length; m++) {
                docsToProcess.push(allDocs[selectedIndices[m]]);
            }

            // === CEK REDAKSI ===
            var resCheck = stepOn("redaksiCheck") ? runTextCheckOnDocs(docsToProcess, currentRedaksi) : { ok: true, hit: false };
            if (!resCheck.ok) {
                showScrollableAlert("Peringatan Cek Redaksi", resCheck.msg);
                return;
            }
            if (resCheck.hit) {
                showScrollableAlert("Peringatan Cek Redaksi", resCheck.msg + "\n\nProses Save Dibatalkan.");
                return;
            }

            var successList = [];
            var failList = [];
            var artInfoList = [];
            var artTotalSuccess = 0;
            var artTotalFail = 0;
            var isPasMode = (selChoice >= 3 && selChoice <= 5);
            var isArtMode = (selChoice == 101);
            // Map nama artboard (normalized) -> centang atau tidak dari checkbox dialog
            var selRepeatByName = {};
            for (var _cbi = 0; _cbi < selArtCheckboxes.length; _cbi++) {
                selRepeatByName[normalizeArtboardName(selArtCheckboxes[_cbi].name)] = selArtCheckboxes[_cbi].checkbox.value;
            }

            for (var d = 0; d < docsToProcess.length; d++) {
                var docName = docsToProcess[d] ? docsToProcess[d].name : "Unknown Document";
                try {
                    var doc = docsToProcess[d];
                    app.activeDocument = doc;

                    if (!doc.path) {
                        failList.push(docName + " (Belum disave/tidak ada path)");
                        continue;
                    }

                    var baseName = doc.name.replace(/\.[^\.]+$/, "");
                    var docPath = doc.path;

                    // 1. Save PSD master
                    doc.save();

                    // 2. Export artboard: SEMUA artboard ikut; centang = root kelas, kosong = subfolder
                    //    Format = JPG, sama seperti tombol PROSES ART (401) di dialog utama.
                    if (isArtMode) {
                        app.activeDocument = doc;
                        var _allSchedule = [];
                        var _aiExp = getArtboardsData();
                        for (var _si = 0; _si < _aiExp.length; _si++) _allSchedule.push(_si);
                        var resArt = exportArtboards(doc, false, JPG_QUALITY, _allSchedule, selRepeatByName);
                        artTotalSuccess += resArt.success;
                        artTotalFail += resArt.fail;
                        for (var ad = 0; ad < resArt.details.length; ad++) {
                            artInfoList.push("[" + docName + "] " + resArt.details[ad]);
                        }
                        if (resArt.cancelled) {
                            artInfoList.push("--- PROSES DIBATALKAN OLEH USER (ESC) ---");
                            break;
                        }
                    }

                    // 3. Export utama (JPG untuk mode JPG & Pas Foto, PNG untuk mode PNG)
                    if (selChoice == 1 || isPasMode) {
                        var dupDoc = doc.duplicate(baseName + "_temp");
                        app.activeDocument = dupDoc;
                        dupDoc.artLayers.add();
                        dupDoc.flatten();
                        if (stepOn("antiRamijud")) try { app.doAction("anti ramijud", "starter pack"); } catch (e) { }
                        saveJPG(dupDoc, docPath + "/" + baseName + ".jpg", JPG_QUALITY);
                        dupDoc.close(SaveOptions.DONOTSAVECHANGES);
                    } else if (selChoice == 2) {
                        var dupDoc = doc.duplicate(baseName + "_forPNG");
                        app.activeDocument = dupDoc;
                        preparePngComposite(dupDoc);
                        if (stepOn("antiRamijud")) try { app.doAction("anti ramijud", "starter pack"); } catch (e) { }
                        savePNG(dupDoc, docPath + "/" + baseName + ".png");
                        dupDoc.close(SaveOptions.DONOTSAVECHANGES);
                    }

                    // 3. Crop pas foto (2x3 / 4x6)
                    if (isPasMode) {
                        app.activeDocument = doc;
                        if (selChoice == 3 || selChoice == 5) {
                            var folder2x3 = createFolderIfNotExist(docPath + "/2x3");
                            createCroppedVersion(doc, folder2x3, 2, 3, JPG_QUALITY);
                        }
                        if (selChoice == 4 || selChoice == 5) {
                            var folder4x6 = createFolderIfNotExist(docPath + "/4x6");
                            createCroppedVersion(doc, folder4x6, 4, 6, JPG_QUALITY);
                        }
                    }

                    // 4. Tutup dokumen asli
                    app.activeDocument = doc;
                    if (stepOn("closeAfterSave")) doc.close(SaveOptions.DONOTSAVECHANGES);
                    successList.push(docName);

                } catch (e) {
                    failList.push(docName + " (Error: " + e.message + ")");
                }
            }

            var msg = "Sukses: " + successList.length + "\n";
            if (successList.length > 0) msg += successList.join("\n") + "\n\n";
            msg += "Gagal: " + failList.length + "\n";
            if (failList.length > 0) msg += failList.join("\n");

            if (isArtMode) {
                msg += "\n\nArtboard - Sukses: " + artTotalSuccess + ", Gagal: " + artTotalFail + "\n";
                if (artInfoList.length > 0) msg += artInfoList.join("\n");
            }

            showScrollableAlert("Laporan Proses Dokumen Terpilih", msg);
        }
        return; // Exit main
    }

    // === JALANKAN CEK REDAKSI OTOMATIS UNTUK SEMUA DOKUMEN (KECUALI SAVE ORIGINAL) ===
    if (choice != 99) {
        var allOpenDocs = [];
        for (var i = 0; i < app.documents.length; i++) {
            allOpenDocs.push(app.documents[i]);
        }
        
        var resCheck = stepOn("redaksiCheck") ? runTextCheckOnDocs(allOpenDocs, currentRedaksi) : { ok: true, hit: false };
        if (!resCheck.ok) {
            showScrollableAlert("Peringatan Cek Redaksi", resCheck.msg);
            return;
        }
        if (resCheck.hit) {
            showScrollableAlert("Peringatan Cek Redaksi", resCheck.msg + "\n\nProses Save Dibatalkan.");
            return;
        }
    }

    // --- SPECIAL MODE: ARTBOARD (401) ---
    if (choice == 401) {
        var isPng = false;
        
        var docs = [];
        for (var i = 0; i < app.documents.length; i++) {
            docs.push(app.documents[i]);
        }
        
        var totalSuccess = 0;
        var totalFail = 0;
        var allDetails = [];

        var repeatByName = {};
        for (var cb = 0; cb < artboardCheckboxes.length; cb++) {
            var nName = normalizeArtboardName(artboardCheckboxes[cb].name);
            repeatByName[nName] = artboardCheckboxes[cb].checkbox.value;
        }
        var exportSchedules = [];

        function normalizeArtboardName(name) {
            return String(name || "").replace(/^\s+|\s+$/g, "").toUpperCase();
        }

        // Build schedule: SEMUA artboard di setiap dokumen ikut diexport
        // (agar tiap folder kelas lengkap). Checkbox hanya menentukan
        // apakah artboard disimpan di root folder kelas (repeat) atau subfolder.
        for (var i = 0; i < docs.length; i++) {
            var schedule = [];
            var doc = docs[i];
            try {
                app.activeDocument = doc;
                var artboardsInfo = getArtboardsData();
                for (var scheduleIdx = 0; scheduleIdx < artboardsInfo.length; scheduleIdx++) {
                    schedule.push(scheduleIdx);
                }
            } catch (e) {}
            exportSchedules.push(schedule);
        }

        // Execute schedule
        for (var i = 0; i < docs.length; i++) {
            var doc = docs[i];
            var currentSchedule = exportSchedules[i];
            try {
                app.activeDocument = doc;
                
                if (!doc.path) {
                    allDetails.push(doc.name + " (Gagal: Belum disave/tidak ada path)");
                    totalFail++;
                    continue;
                }
                
                // Simpan PSD original dulu
                doc.save();
                
                var res = exportArtboards(doc, isPng, JPG_QUALITY, currentSchedule, repeatByName);
                totalSuccess += res.success;
                totalFail += res.fail;
                if (res.details.length > 0) {
                    // Beri prefix nama dokumen pada detail artboard
                    for (var d = 0; d < res.details.length; d++) {
                        allDetails.push("[" + doc.name + "] " + res.details[d]);
                    }
                }
                
                // Tutup dokumen setelah selesai diexport
                if (stepOn("closeAfterSave")) doc.close(SaveOptions.DONOTSAVECHANGES);
                
                if (res.cancelled) {
                    allDetails.push("--- PROSES DIBATALKAN OLEH USER (ESC) ---");
                    break;
                }
            } catch(e) {
                totalFail++;
                allDetails.push(doc.name + " (Error: " + e.message + ")");
                if (e.number === 8007 || (e.message && e.message.toLowerCase().indexOf('cancel') !== -1)) {
                    allDetails.push("--- PROSES DIBATALKAN OLEH USER (ESC) ---");
                    break;
                }
            }
        }
        // Bersihkan clipboard setelah semua proses artboard selesai
        try {
            var clrDoc = app.documents.add(UnitValue(1, "px"), UnitValue(1, "px"), 72, "clip_clear", NewDocumentMode.RGB);
            clrDoc.selection.selectAll();
            clrDoc.selection.copy();
            clrDoc.close(SaveOptions.DONOTSAVECHANGES);
        } catch (e) {}
        try { app.activeDocument.selection.deselect(); } catch (e) {}

        var finalMsg = "Total Sukses: " + totalSuccess + ", Total Gagal: " + totalFail + "\n\n" + allDetails.join("\n");
        showScrollableAlert("Laporan Export Artboard (Batch)", finalMsg);
        return; // Stop di sini
    }

    var pasModeSub = 0;
    if (choice >= 300) {
        pasModeSub = choice - 300;
        choice = 3;
    }

    var INIT_MODE_JPG = (choice == 1 || choice == 5 || choice == 6);
    var INIT_MODE_KEEP_OPEN = (choice == 5);
    var INIT_MODE_ONLY_JPG = (choice == 6);
    var INIT_MODE_JPG_FOLDER = (false);
    var INIT_MODE_PNG_FOLDER = (false);
    var INIT_MODE_PNG = (choice == 2);
    var INIT_MODE_PAS = (choice == 3);
    var MODE_SMART = (choice == 99);

    var customTargetFolder = null;

    // 4. Proses Dokumen
    var docs = [];
    for (var i = 0; i < app.documents.length; i++) {
        docs.push(app.documents[i]);
    }

    var successList = [];
    var failList = [];
    var success2x3 = 0;
    var success4x6 = 0;

    for (var j = 0; j < docs.length; j++) {
        var doc = null;
        try {
            var MODE_JPG = INIT_MODE_JPG;
            var MODE_KEEP_OPEN = INIT_MODE_KEEP_OPEN;
            var MODE_ONLY_JPG = INIT_MODE_ONLY_JPG;
            var MODE_JPG_FOLDER = INIT_MODE_JPG_FOLDER;
            var MODE_PNG_FOLDER = INIT_MODE_PNG_FOLDER;
            var MODE_PNG = INIT_MODE_PNG;
            var MODE_PAS = INIT_MODE_PAS;

            doc = docs[j];
            app.activeDocument = doc;

            if (!doc.path && !customTargetFolder) {
                failList.push(doc.name + " (belum pernah disave & no custom folder)");
                continue;
            }

            var docPath;
            if (customTargetFolder) {
                try {
                    // Coba ambil path dokumen asal untuk mirroring folder
                    if (doc.path) {
                        var parentFolderName = doc.path.name;
                        var subFolder = new Folder(customTargetFolder + "/" + parentFolderName);
                        if (!subFolder.exists) subFolder.create();
                        docPath = subFolder.fsName;
                    } else {
                        docPath = customTargetFolder.fsName;
                    }
                } catch (e) {
                    // Fallback jika doc.path error (misal belum disave)
                    docPath = customTargetFolder.fsName;
                }
            } else {
                docPath = doc.path;
            }
            var baseName = doc.name.replace(/\.[^\.]+$/, "");

            // --- SMART SAVE CHECK (Overrides Mode) ---
            if (MODE_SMART) {
                var has2x3 = new Folder(docPath + "/2x3").exists;
                var has4x6 = new Folder(docPath + "/4x6").exists;

                if (has2x3 || has4x6) {
                    MODE_PAS = true;
                    if (has2x3 && has4x6) {
                        pasModeSub = 4; // Kombi
                    } else if (has2x3) {
                        pasModeSub = 2; // 2x3
                    } else if (has4x6) {
                        pasModeSub = 3; // 4x6
                    }
                } else {
                    var jpgExists = new File(docPath + "/" + baseName + ".jpg").exists;
                    var pngExists = new File(docPath + "/" + baseName + ".png").exists;

                    if (jpgExists) {
                        MODE_JPG = true;
                    } else if (pngExists) {
                        MODE_PNG = true;
                    } else {
                        // Hanya Save PSD
                        doc.save();
                        if (stepOn("closeAfterSave")) doc.close(SaveOptions.DONOTSAVECHANGES);
                        successList.push(baseName + " (PSD Updated)");
                        continue; // Skip rest of loop
                    }
                }
            }


            // SAVE ORIGINAL (AUTO) + folder 2x3 / 4x6 (skema output pas foto):
            // JPG 3x4 <base>.jpg di base dibuat HANYA kalau sudah ada sebelumnya
            // (mirror isi base, mis. dulu dibuat tombol JPG / Advanced centang JPG).
            // Kalau belum ada (mis. hasil Advanced crop saja), yang dibuat hanya
            // versi crop 2x3/4x6. PSD tetap disave seperti biasa.
            var skipBaseJpg = (MODE_SMART && MODE_PAS && !new File(docPath + "/" + baseName + ".jpg").exists);

            // A. Save Master (PSD/PSB) - Skip if Only JPG/Folder mode
            if (!MODE_ONLY_JPG && !MODE_JPG_FOLDER && !MODE_PNG_FOLDER) {
                doc.save();
            }

            // B. Export Sesuai Mode
            if (MODE_JPG || MODE_PAS) {
                // JPG ukuran asli (3x4) dibuat kalau memang diminta / sudah ada
                // di base. Di skema crop SAVE ORIGINAL AUTO (folder 2x3/4x6 tanpa
                // <base>.jpg) bagian ini dilewati — yang dibuat hanya versi crop.
                if (!skipBaseJpg) {
                    // Duplicate & Flatten
                    var dupDoc = doc.duplicate(baseName + "_temp");
                    app.activeDocument = dupDoc;

                    // [FIX] Tambahkan layer baru (visible) sebelum flatten
                    dupDoc.artLayers.add();
                    dupDoc.flatten();

                    // Action 'anti ramijud' (Skip if Only JPG/Folder mode)
                    if (!MODE_ONLY_JPG && !MODE_JPG_FOLDER && !MODE_PNG_FOLDER) {
                        if (stepOn("antiRamijud")) try { app.doAction("anti ramijud", "starter pack"); } catch (e) { }
                    }

                    if (MODE_PAS) {
                        saveJPG(dupDoc, docPath + "/" + baseName + ".jpg", JPG_QUALITY);
                        successList.push(baseName + " (JPG Utama)");
                        dupDoc.close(SaveOptions.DONOTSAVECHANGES);
                        dupDoc = null;
                    } else if (MODE_JPG) {
                        saveJPG(dupDoc, docPath + "/" + baseName + ".jpg", JPG_QUALITY);
                        successList.push(baseName + (MODE_JPG_FOLDER ? " (JPG Folder)" : " (PSD+JPG)"));
                        dupDoc.close(SaveOptions.DONOTSAVECHANGES);
                    
                        app.activeDocument = doc;
                        if (choice == 9) {
                            try {
                                var scriptFile = new File(new File($.fileName).parent + "/_kembalikan_seleksi.jsx");
                                if (scriptFile.exists) {
                                    $.evalFile(scriptFile);
                                }
                            } catch (err) {}
                        }
                    }
                }

                // Crop pas foto (2x3 / 4x6) — selalu jalan di mode PAS.
                if (MODE_PAS) {
                    var baseOutputFolder = docPath;
                    if (pasModeSub == 2 || pasModeSub == 4) { // 2x3
                        var folder2x3 = createFolderIfNotExist(baseOutputFolder + "/2x3");
                        if (createCroppedVersion(doc, folder2x3, 2, 3, JPG_QUALITY)) success2x3++;
                    }
                    if (pasModeSub == 3 || pasModeSub == 4) { // 4x6
                        var folder4x6 = createFolderIfNotExist(baseOutputFolder + "/4x6");
                        if (createCroppedVersion(doc, folder4x6, 4, 6, JPG_QUALITY)) success4x6++;
                    }
                    if (skipBaseJpg) successList.push(baseName + " (Crop 2x3/4x6, tanpa 3x4)");
                    else if (pasModeSub != 1) successList.push(baseName + " (+Crops)");

                }

            } else if (MODE_PNG) {
                // Save PSD + PNG (Skip PSD if Folder mode)
                if (!MODE_PNG_FOLDER) {
                    var psdFile = new File(docPath + "/" + baseName + ".psd");
                    var psdOptions = new PhotoshopSaveOptions();
                    psdOptions.embedColorProfile = true;
                    psdOptions.layers = true;
                    psdOptions.maximizeCompatibility = true;
                    doc.saveAs(psdFile, psdOptions, true, Extension.LOWERCASE);
                }

                var dupDoc = doc.duplicate(baseName + "_forPNG");
                app.activeDocument = dupDoc;
                preparePngComposite(dupDoc);

                if (!MODE_PNG_FOLDER) {
                    if (stepOn("antiRamijud")) try { app.doAction("anti ramijud", "starter pack"); } catch (e) { }
                }

                savePNG(dupDoc, docPath + "/" + baseName + ".png");
                dupDoc.close(SaveOptions.DONOTSAVECHANGES);

                // Kembalikan Document Asli Menjadi Aktif
                app.activeDocument = doc;

                // SPECIAL LOGIC: Jika Mode PNG TETAP (choice == 10), jalankan _kembalikan_seleksi.jsx
                if (choice == 10) {
                    try {
                        var scriptFile = new File(new File($.fileName).parent + "/_kembalikan_seleksi.jsx");
                        if (scriptFile.exists) {
                            $.evalFile(scriptFile);
                        }
                    } catch (err) {
                        // Gagal eksekusi script, lewati saja
                    }
                }

                successList.push(baseName + (MODE_PNG_FOLDER ? " (PNG Folder)" : " (PSD+PNG)"));
            }

            // C. Close Original
            if (!MODE_KEEP_OPEN && stepOn("closeAfterSave")) {
                doc.close(SaveOptions.DONOTSAVECHANGES);
            }

        } catch (e) {
            failList.push((docs[j] ? docs[j].name : "Unknown") + " (Error: " + e.message + ")");
            // Jangan close PSD jika gagal, biarkan tetap terbuka
            
            // Deteksi jika user menekan ESC (User Cancelled)
            if (e.number === 8007 || (e.message && e.message.toLowerCase().indexOf('cancel') !== -1)) {
                failList.push("--- PROSES DIBATALKAN OLEH USER (ESC) ---");
                break; // Keluar dari loop dokumen
            }
        }
    }

    // 5. Laporan Final
    var msg = "Sukses: " + successList.length + "\n";
    if (successList.length > 0) msg += successList.join("\n") + "\n\n";
    msg += "Gagal: " + failList.length + "\n";
    if (failList.length > 0) msg += failList.join("\n");
    showScrollableAlert("Laporan Simpan Dokumen", msg);
}

// Global invocation
main();

// === HELPERS ===

// === BAHAN folder placement ===
// Folder #BAHAN PNG / #BAHAN JPG selalu dibuat di folder INDUK dari folder PSD,
// yaitu DI LUAR folder kelas/sesi — bukan di dalam folder kelas.
// Contoh:
//  .../#OKE ABENG/#SUSULAN/1. FOTO .../KELAS B5/4.psd
//  -> .../#OKE ABENG/#SUSULAN/1. FOTO .../#BAHAN PNG/KELAS B5/4.png
//  .../#OKE ABENG/1.FOTO10RP_WISUDA_GRADASI/1.psd
//  -> .../#OKE ABENG/#BAHAN PNG/1.FOTO10RP_WISUDA_GRADASI/1.png
function resolveBahanRoot(srcFolder) {
  // Naik satu level: BAHAN selalu dibuat di folder INDUK dari folder PSD
  // (di samping folder-folder sesi), bukan di dalam folder kelas.
  var parent = null;
  try { parent = srcFolder.parent; } catch (e) { }
  if (!parent) return srcFolder;
  return parent;
}
// Nama subfolder di dalam #BAHAN <FORMAT>: nama folder PSD itu sendiri
// (mis. "KELAS B5" atau "1.FOTO10RP_WISUDA_GRADASI").
function resolveBahanSubName(srcFolder, bahanRoot) {
  return String(srcFolder.name || "");
}
// Buat <bahanRoot>/#BAHAN <kind>/<subFolder>, kembalikan fsName.
function ensureBahanFolder(bahanRoot, kind, subFolder) {
  var root = new Folder(bahanRoot.fsName + "/#BAHAN " + kind);
  if (!root.exists) { try { root.create(); } catch (e) { } }
  var sub = new Folder(root.fsName + "/" + subFolder);
  if (!sub.exists) { try { sub.create(); } catch (e2) { } }
  return sub.fsName;
}
// === /BAHAN folder placement ===

function saveJPG(doc, filePath, quality) {
    var jpgOptions = new JPEGSaveOptions();
    jpgOptions.quality = quality;
    jpgOptions.embedColorProfile = true;
    jpgOptions.formatOptions = FormatOptions.STANDARDBASELINE;
    jpgOptions.scans = 3;
    doc.saveAs(new File(filePath), jpgOptions, true, Extension.LOWERCASE);
}

// Siapkan salinan dokumen untuk export PNG transparan.
// PENTING: mergeVisible di Photoshop bergantung pada layer AKTIF.
// - Kalau layer aktif sedang di-hide, mergeVisible gagal / hanya merge area kosong
//   (gejala: PNG putih atau transparan kosong total).
// - JANGAN fallback ke flatten(): flatten mengisi latar dengan warna background (putih)
//   sehingga PNG yang seharusnya transparan jadi putih, padahal background layer di-hide.
// Simpan PNG pada dokumen ber-layer TANPA merge pun sudah mengkomposit semua layer yang
// visible (dengan alpha), jadi kalau merge gagal kita biarkan layer tetap ada.
function preparePngComposite(doc) {
    try { doc.selection.deselect(); } catch (eDesel) { }
    var visible = [];
    try {
        for (var i = 0; i < doc.layers.length; i++) {
            var ly = doc.layers[i];
            if (ly.visible) visible.push(ly);
        }
    } catch (eLayers) { }
    if (visible.length === 0) return; // semua layer hidden -> PNG transparan (bukan putih)
    // Buat layer aktif = layer terlihat teratas, supaya mergeVisible tidak tergantung
    // pada layer mana yang kebetulan terpilih di panel Layers.
    try { doc.activeLayer = visible[0]; } catch (eActive) { }
    if (visible.length < 2) return; // 1 layer visible: tak perlu merge
    try {
        executeAction(stringIDToTypeID("mergeVisible"), undefined, DialogModes.NO);
    } catch (eMerge) {
        // Biarkan ber-layer: saveAs PNG tetap mengkomposit layer visible + alpha.
    }
}

function savePNG(doc, filePath) {
    var pngOptions = new PNGSaveOptions();
    doc.saveAs(new File(filePath), pngOptions, true, Extension.LOWERCASE);
}

function createFolderIfNotExist(folderPath) {
    var folder = new Folder(folderPath);
    if (!folder.exists) folder.create();
    return folder;
}

function createCroppedVersion(sourceDoc, targetFolder, widthCm, heightCm, quality, runAction) {
    var baseName = sourceDoc.name.replace(/\.[^.]+$/, "");
    var tempDoc = sourceDoc.duplicate();
    app.activeDocument = tempDoc;

    var curW = tempDoc.width.as('px');
    var curH = tempDoc.height.as('px');
    var targetRatio = widthCm / heightCm;

    var cropW, cropH;
    if (curW / curH > targetRatio) {
        cropH = curH;
        cropW = Math.round(curH * targetRatio);
    } else {
        cropW = curW;
        cropH = Math.round(curW / targetRatio);
    }

    var left = Math.round((curW - cropW) / 2);
    var top = Math.round((curH - cropH) / 2);
    var right = left + cropW;
    var bottom = top + cropH;

    try {
        tempDoc.crop([UnitValue(left, 'px'), UnitValue(top, 'px'), UnitValue(right, 'px'), UnitValue(bottom, 'px')]);
    } catch (e) {
        try { tempDoc.crop([left, top, right, bottom]); } catch (e2) { }
    }

    tempDoc.resizeImage(UnitValue(widthCm, 'cm'), UnitValue(heightCm, 'cm'), tempDoc.resolution, ResampleMethod.BICUBIC);

    // Advanced: anti ramijud dijalankan di versi crop sebelum disimpan.
    // Hanya aktif kalau runAction true, jadi crop PAS FOTO standar tidak berubah.
    if (runAction) {
        try { tempDoc.artLayers.add(); } catch (eAddLayer) { }
        try { tempDoc.flatten(); } catch (eFlatten) { }
        try { app.doAction("anti ramijud", "starter pack"); } catch (eAction) { }
    }
    saveJPG(tempDoc, targetFolder + "/" + baseName + ".jpg", quality);
    tempDoc.close(SaveOptions.DONOTSAVECHANGES);
    return true;
}

// === BAHAN helpers (identik dengan "NOISEWARE" di 2.SAVE FORMAT.jsx) ===
function saveJPGBahan(doc, baseName, targetFolder, runAction) {
    createFolderIfNotExist(targetFolder);
    var tempDoc = doc.duplicate();
    app.activeDocument = tempDoc;
    try { tempDoc.artLayers.add(); } catch (eAdd) { }
    tempDoc.flatten();
    if (runAction) {
        try { app.doAction("anti ramijud", "starter pack"); } catch (eAct) { }
        try { tempDoc.activeLayer.applyUnSharpMask(50, 2, 0); } catch (eUSM) { }
    }
    saveJPG(tempDoc, targetFolder + "/" + baseName + ".jpg", 12);
    tempDoc.close(SaveOptions.DONOTSAVECHANGES);
    app.activeDocument = doc;
}

function savePngBahan(doc, baseName, targetFolder, runAction) {
    createFolderIfNotExist(targetFolder);
    var tempDoc = doc.duplicate();
    app.activeDocument = tempDoc;
    preparePngComposite(tempDoc);
    if (runAction) {
        try { app.doAction("anti ramijud", "starter pack"); } catch (eAct) { }
    }
    savePNG(tempDoc, targetFolder + "/" + baseName + ".png");
    tempDoc.close(SaveOptions.DONOTSAVECHANGES);
    app.activeDocument = doc;
}


function showScrollableAlert(title, message) {
    var dialog = new Window("dialog", title);
    dialog.orientation = "column";
    dialog.alignChildren = ["fill", "fill"];
    dialog.preferredSize = [400, 300];

    var edittext = dialog.add("edittext", undefined, message, { multiline: true, scrolling: true, readonly: true });
    edittext.preferredSize = [380, 250];

    var btnOk = dialog.add("button", undefined, "OK");
    btnOk.alignment = "center";
    btnOk.onClick = function () { dialog.close(); };

    dialog.show();
}

function exportArtboards(sourceDoc, isPng, quality, schedule, repeatByName) {
    // Ensure the map exists even if this function is called before the top-level init.
    if (!processedUnchecked) processedUnchecked = {};
    // Revised export logic:
    // - Checked artboards (repeatByName[normalizedName] === true) are exported directly to the document's folder.
    // - Unchecked artboards are exported once per class folder into a sub‑folder named after the artboard.
    //   Subsequent exports for the same unchecked artboard will be skipped if the file already exists.
    var successCount = 0;
    var failCount = 0;
    var details = [];
    var basePath = sourceDoc.path.fsName;
    var baseName = sourceDoc.name.replace(/\.[^\.]+$/, "");
    var cancelled = false;

    var artboardsInfo = getArtboardsData();
    if (artboardsInfo.length === 0) {
        details.push("Tidak ada Artboard yang ditemukan.");
        return { success: 0, fail: 1, details: details, cancelled: cancelled };
    }

    var listToProcess = [];
    if (schedule !== undefined && schedule !== null) {
        for (var s = 0; s < schedule.length; s++) {
            listToProcess.push(artboardsInfo[schedule[s]]);
        }
    } else {
        listToProcess = artboardsInfo;
    }

    for (var i = 0; i < listToProcess.length; i++) {
        var ab = listToProcess[i];
        var abName = ab.name;
        try {
            var abBounds = ab.bounds;
            // 1. Create selection of the artboard area
            var region = [
                [abBounds[0], abBounds[1]], // left, top
                [abBounds[2], abBounds[1]], // right, top
                [abBounds[2], abBounds[3]], // right, bottom
                [abBounds[0], abBounds[3]]  // left, bottom
            ];
            app.activeDocument = sourceDoc;
            sourceDoc.selection.select(region);
            // 2. Copy merged pixels
            try {
                sourceDoc.selection.copy(true);
            } catch (e) {
                throw new Error("Area artboard kosong atau tidak bisa di-copy.");
            }
            sourceDoc.selection.deselect();
            // 3. Create a new document with the exact artboard size
            var w = abBounds[2] - abBounds[0];
            var h = abBounds[3] - abBounds[1];
            var newDoc = app.documents.add(UnitValue(w, "px"), UnitValue(h, "px"), sourceDoc.resolution, abName, NewDocumentMode.RGB);
            app.activeDocument = newDoc;
            // 4. Paste the copied pixels
            newDoc.paste();
            newDoc.flatten();
            if (stepOn("antiRamijud")) try { app.doAction("anti ramijud", "starter pack"); } catch (e) {}
            var safeName = abName.replace(new RegExp('[\\\\/:*?"<>|]', 'g'), "_");
            // Determine if this artboard is marked as repeat (checked)
            var isRepeat = false;
            if (repeatByName) {
                var normAb = String(abName || "").replace(/^\s+|\s+$/g, "").toUpperCase();
                if (repeatByName.hasOwnProperty(normAb) && repeatByName[normAb]) {
                    isRepeat = true;
                }
            }
            var targetFolderPath;
            if (isRepeat) {
                // Checked artboards: export to the same folder as the PSD
                targetFolderPath = basePath;
            } else {
                // Unchecked artboards: export to a shared class folder (parent of the PSD folder)
                var classFolderPath = basePath;
                targetFolderPath = classFolderPath + "/" + safeName;
                var artboardFolder = new Folder(targetFolderPath);
                if (!artboardFolder.exists) artboardFolder.create();

                // Guard against duplicate export of unchecked artboards across PSDs in the same class
                var guardKey = classFolderPath + "|" + safeName;
                if (processedUnchecked.hasOwnProperty(guardKey)) {
                    details.push(abName + " (Skipped, already processed for this class)");
                    newDoc.close(SaveOptions.DONOTSAVECHANGES);
                    app.activeDocument = sourceDoc;
                    continue;
                }
                // Mark as processed
                processedUnchecked[guardKey] = true;
            }
            // File name: include PSD base name for checked artboards; for unchecked use just safeName
            var outName = baseName + "_" + safeName;

            var targetFile = new File(targetFolderPath + "/" + outName + (isPng ? ".png" : ".jpg"));
            // Skip export if the file already exists for non‑repeat artboards
            if (!isRepeat && targetFile.exists) {
                details.push(abName + " (Skipped, already exists)");
                newDoc.close(SaveOptions.DONOTSAVECHANGES);
                app.activeDocument = sourceDoc;
                continue;
            }
            // Save the file
            if (isPng) {
                savePNG(newDoc, targetFile.fsName);
            } else {
                saveJPG(newDoc, targetFile.fsName, quality);
            }
            newDoc.close(SaveOptions.DONOTSAVECHANGES);
            app.activeDocument = sourceDoc;
            successCount++;
            details.push(abName + " (Berhasil)");
        } catch (e) {
            failCount++;
            details.push(abName + " (Gagal: " + e.message + ")");
            if (app.activeDocument !== sourceDoc) {
                try { app.activeDocument.close(SaveOptions.DONOTSAVECHANGES); } catch (ex) {}
                app.activeDocument = sourceDoc;
            }
            if (e.number === 8007 || (e.message && e.message.toLowerCase().indexOf('cancel') !== -1)) {
                cancelled = true;
                break;
            }
        }
    }
    return { success: successCount, fail: failCount, details: details, cancelled: cancelled };
}

function selectLayerById(id) {
    var desc = new ActionDescriptor();
    var ref = new ActionReference();
    ref.putIdentifier(charIDToTypeID("Lyr "), id);
    desc.putReference(charIDToTypeID("null"), ref);
    desc.putBoolean(charIDToTypeID("MkVs"), false);
    executeAction(charIDToTypeID("slct"), desc, DialogModes.NO);
}

function getArtboardsData() {
    var artboards = [];
    var doc = app.activeDocument;
    
    // Hanya iterasi layer di tingkat paling atas (root) untuk menghindari child layers
    for (var i = 0; i < doc.layers.length; i++) {
        var lyr = doc.layers[i];
        
        // Artboard di Photoshop DOM dibaca sebagai LayerSet (Group)
        if (lyr.typename === "LayerSet") {
            var isArtboard = false;
            var abBounds = [];
            try {
                var ref = new ActionReference();
                ref.putIdentifier(charIDToTypeID("Lyr "), lyr.id);
                var desc = executeActionGet(ref);
                
                // Cek secara ketat: artboardEnabled harus ada dan bernilai true
                if (desc.hasKey(stringIDToTypeID("artboardEnabled")) && desc.getBoolean(stringIDToTypeID("artboardEnabled"))) {
                    if (desc.hasKey(stringIDToTypeID("artboard"))) {
                        var abDesc = desc.getObjectValue(stringIDToTypeID("artboard"));
                        var rect = abDesc.getObjectValue(stringIDToTypeID("artboardRect"));
                        var top = rect.getDouble(stringIDToTypeID("top"));
                        var left = rect.getDouble(stringIDToTypeID("left"));
                        var bottom = rect.getDouble(stringIDToTypeID("bottom"));
                        var right = rect.getDouble(stringIDToTypeID("right"));
                        
                        abBounds = [left, top, right, bottom];
                        isArtboard = true;
                    } else {
                        var b = lyr.bounds;
                        abBounds = [b[0].as("px"), b[1].as("px"), b[2].as("px"), b[3].as("px")];
                        isArtboard = true;
                    }
                }
            } catch(e) {}
            
            if (isArtboard) {
                artboards.push({ name: lyr.name, id: lyr.id, bounds: abBounds });
            }
        }
    }
    return artboards;
}


function buildRegex(wordsStr) {
    var tmp = String(wordsStr||"").replace(/\r/g,"\n").split(/[,|\n]/);
    var words = [];
    for (var i=0;i<tmp.length;i++){
        var s = tmp[i].replace(/^\s+|\s+$/g,"");
        if (s.length>0) words.push(s);
    }
    return words.length === 0 ? null : words;
}

function fullLayerPath(layer) {
    var parts = [layer.name];
    var p = layer.parent;
    while (p && p.typename === "LayerSet") { parts.unshift(p.name); p = p.parent; }
    return parts.join(">");
}

function layerContainsBlacklist(text, wordsArray) {
    if (!text || !wordsArray) return false;
    var cleanText = text.replace(/^\s+|\s+$/g,"").toLowerCase();
    for (var i = 0; i < wordsArray.length; i++) {
        if (cleanText === wordsArray[i].toLowerCase()) return true; // EXACT MATCH 100%
    }
    return false;
}

function scanContainer(container, docName, wordsArray, results) {
    var layers = container.layers;
    for (var i=0;i<layers.length;i++){
        var L = layers[i];
        if (!L.visible) continue; // Abaikan layer atau grup yang disembunyikan (hide)
        
        if (L.typename === "ArtLayer" && L.kind === LayerKind.TEXT) {
            var isi = ""; try { isi = L.textItem.contents; } catch(e){}
            if (layerContainsBlacklist(isi, wordsArray)) {
                try { L.color = LayerColor.RED; } catch(e){}
                results.push(docName + " > " + fullLayerPath(L));
            }
        } else if (L.typename === "LayerSet") {
            scanContainer(L, docName, wordsArray, results);
        }
    }
}

function runTextCheckOnDocs(docs, wordsStr) {
    var wArray = buildRegex(wordsStr);
    if (!wArray) return { ok:false, hit:false, msg: "Daftar kalimat terlarang kosong." };

    var hasil = [];
    var originalDoc = app.activeDocument;
    for (var d=0; d<docs.length; d++){
        app.activeDocument = docs[d];
        scanContainer(docs[d], docs[d].name, wArray, hasil);
    }
    try { app.activeDocument = originalDoc; } catch(e){}

    if (hasil.length===0) return { ok:true, hit:false };
    return { ok:true, hit:true, msg:"Layer terdeteksi kalimat terlarang (Sama Persis):\n\n" + hasil.join("\n") + "\n\nTotal: " + hasil.length + " layer" };
}
