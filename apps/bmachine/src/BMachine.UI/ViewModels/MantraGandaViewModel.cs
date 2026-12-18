using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BMachine.UI.ViewModels;

public partial class MantraGandaViewModel : ObservableObject
{
    [ObservableProperty]
    private string _masterPath = string.Empty;

    [ObservableProperty]
    private string _dataFolder = string.Empty;

    [ObservableProperty]
    private int _duplicateCount = 10;

    [ObservableProperty]
    private int _startNumber = 1;

    [ObservableProperty]
    private string _separator = " ";

    [ObservableProperty]
    private string _customBaseName = string.Empty;

    [ObservableProperty]
    private string _actionButtonText = "Gandakan Sekarang";

    [ObservableProperty]
    private bool _isProcessing = false;

    private bool _isCancelled = false;

    [ObservableProperty]
    private string _statusText = "Siap untuk menggandakan";

    [ObservableProperty]
    private int _progressValue = 0;

    [ObservableProperty]
    private int _progressMaximum = 100;

    [ObservableProperty]
    private bool _isManualConfigVisible = true;

    // Di mode folder data (auto), hanya selector tipe file yang relevan.
    // Field duplikat manual disembunyikan agar panel KONFIGURASI tidak kosong.
    [ObservableProperty]
    private bool _isManualFieldsVisible = true;

    [ObservableProperty]
    private int _dataFileFormat = 0;

    // True saat folder data terisi + master terisi (dropdown tipe file selalu tampil di baris path).
    [ObservableProperty]
    private bool _isDataFormatSelectorVisible = false;

    // Items dropdown: auto-detected dari isi folder data.
    // Index -1 = semua, index >= 0 = extension ke-i di DetectedSourceExtensions.
    public ObservableCollection<string> DataFileFormatItems { get; } = new() { "Semua" };

    partial void OnDataFileFormatChanged(int value) => CheckState();
    public IReadOnlyList<string> DataFileFormatItemsList => DataFileFormatItems.ToList();

    private string[] DetectedSourceExtensions { get; set; } = Array.Empty<string>();

    private static readonly string[] AllKnownExtensions = { ".jpg", ".jpeg", ".png", ".psd", ".psb" };
    private static readonly string[] JpgExtensions = { ".jpg", ".jpeg" };

    private void DetectSourceExtensions()
    {
        if (string.IsNullOrWhiteSpace(DataFolder) || !Directory.Exists(DataFolder))
        {
            DataFileFormatItems.Clear();
            DataFileFormatItems.Add("Semua");
            DetectedSourceExtensions = Array.Empty<string>();
            DataFileFormat = 0;
            return;
        }

        // Scan file di folder data, kumpulkan extension unik yang dikenal.
        var found = new List<string>();
        foreach (var f in Directory.GetFiles(DataFolder, "*.*", SearchOption.AllDirectories))
        {
            var ext = Path.GetExtension(f)?.ToLowerInvariant();
            if (ext is null) continue;
            if (!AllKnownExtensions.Contains(ext)) continue;
            // JPG = .jpg + .jpeg (satu grup)
            if ((ext == ".jpg" || ext == ".jpeg") && !found.Contains(".jpg"))
                found.Add(".jpg");
            else if (!found.Contains(ext))
                found.Add(ext);
        }

        DetectedSourceExtensions = found.ToArray();
        DataFileFormatItems.Clear();
        DataFileFormatItems.Add("Semua");
        foreach (var ext in DetectedSourceExtensions)
        {
            var label = ext == ".jpg" ? "JPG" : ext.TrimStart('.').ToUpperInvariant();
            DataFileFormatItems.Add(label);
        }

        // Reset ke index 0 (Semua) kalau index lama keluar range.
        if (DataFileFormat >= DataFileFormatItems.Count)
            DataFileFormat = 0;
    }

    public IReadOnlyCollection<string> SelectedSourceFileExtensions
    {
        get
        {
            // Index 0 = Semua (Semua extension yang ada di folder data)
            if (DataFileFormat == 0)
                return DetectedSourceExtensions.Length > 0
                    ? DetectedSourceExtensions
                    : (IReadOnlyCollection<string>)AllKnownExtensions;

            // Index i = extension ke-(i-1) di DetectedSourceExtensions
            var idx = DataFileFormat - 1;
            if (idx >= 0 && idx < DetectedSourceExtensions.Length)
            {
                var ext = DetectedSourceExtensions[idx];
                return ext == ".jpg" ? JpgExtensions : new[] { ext };
            }
            return (IReadOnlyCollection<string>)AllKnownExtensions;
        }
    }

    public bool SourceFileMatches(string path) =>
        SelectedSourceFileExtensions.Any(ext => path.EndsWith(ext, StringComparison.OrdinalIgnoreCase));

    public bool SourceExtensionMatches(string path) =>
        SelectedSourceFileExtensions.Any(ext =>
            string.Equals(Path.GetExtension(path), ext, StringComparison.OrdinalIgnoreCase));

    public ObservableCollection<string> Logs { get; } = new();

    partial void OnMasterPathChanged(string value) => CheckState();
    partial void OnDataFolderChanged(string value)
    {
        DetectSourceExtensions();
        CheckState();
    }
    partial void OnDuplicateCountChanged(int value) => CheckState();

    private void CheckState()
    {
        // Dropdown tipe file di baris path FOLDER DATA: selalu tampil
        // saat master terisi + folder data terisi, tidak peduli mode manual/auto.
        IsDataFormatSelectorVisible =
            !string.IsNullOrWhiteSpace(MasterPath) &&
            !string.IsNullOrWhiteSpace(DataFolder);

        if (string.IsNullOrWhiteSpace(MasterPath))
        {
            StatusText = "Pilih file/folder sumber terlebih dahulu";
            ActionButtonText = "Gandakan Sekarang";
            IsManualConfigVisible = string.IsNullOrWhiteSpace(DataFolder);
            IsManualFieldsVisible = string.IsNullOrWhiteSpace(DataFolder);
        }
        else if (!string.IsNullOrWhiteSpace(DataFolder))
        {
            var sourceFormatLabel = DataFileFormatItemsList.ElementAtOrDefault(Math.Clamp(DataFileFormat, 0, DataFileFormatItems.Count - 1)) ?? "Semua";
            StatusText = $"Siap menggandakan berdasarkan folder data ({sourceFormatLabel})";
            ActionButtonText = "Sesuaikan Ganda";
            // Tipe file sumber tetap harus bisa diubah walau folder data sudah terisi.
            // Field manual (jumlah/mulai/pemisah/nama dasar) disembunyikan.
            IsManualConfigVisible = true;
            IsManualFieldsVisible = false;
        }
        else if (DuplicateCount <= 0)
        {
            StatusText = "Jumlah duplikat harus lebih dari 0";
            ActionButtonText = "Gandakan Sekarang";
            IsManualConfigVisible = true;
            IsManualFieldsVisible = true;
        }
        else
        {
            var formatLabel = DataFileFormatItemsList.ElementAtOrDefault(Math.Clamp(DataFileFormat, 0, DataFileFormatItems.Count - 1)) ?? "Semua";
            StatusText = $"Siap membuat {DuplicateCount} duplikat manual ({formatLabel})";
            ActionButtonText = "Gandakan Sekarang";
            IsManualConfigVisible = true;
            IsManualFieldsVisible = true;
        }
    }

    [RelayCommand]
    public void ClearPaths()
    {
        MasterPath = string.Empty;
        DataFolder = string.Empty;
        StatusText = "Pilih file/folder sumber terlebih dahulu";
    }

    [RelayCommand]
    public void StopDuplicate()
    {
        _isCancelled = true;
        StatusText = "Membatalkan...";
    }

    private static readonly Regex OnlyParen = new Regex(@"^\(\s*(\d+)\s*\)$", RegexOptions.Compiled);
    private static readonly Regex SpaceForm = new Regex(@"^(\d+)\s*\(\s*\d+\s*\)(?:\b.*)?$", RegexOptions.Compiled);
    private static readonly Regex TightForm = new Regex(@"^\d+\(\s*(\d+)\s*\)$", RegexOptions.Compiled);

    private string ComputeTargetName(string name)
    {
        name = name.Trim();
        var m = OnlyParen.Match(name);
        if (m.Success) return m.Groups[1].Value;
        m = SpaceForm.Match(name);
        if (m.Success) return m.Groups[1].Value;
        m = TightForm.Match(name);
        if (m.Success) return m.Groups[1].Value;
        return name;
    }

    [RelayCommand]
    public async Task ExecuteDuplicateAsync()
    {
        if (string.IsNullOrWhiteSpace(MasterPath) || IsProcessing) return;
        // Di mode folder data, jumlah duplikat manual tidak relevan — pakai panjang dataFiles.
        // Tanpa data folder, jumlah duplikat harus > 0.
        if (string.IsNullOrWhiteSpace(DataFolder) && DuplicateCount <= 0) return;

        IsProcessing = true;
        _isCancelled = false;
        Logs.Clear();
        ProgressMaximum = DuplicateCount;
        ProgressValue = 0;

        await Task.Run(() =>
        {
            try
            {
                bool isMasterDir = Directory.Exists(MasterPath);
                
                if (!string.IsNullOrWhiteSpace(DataFolder) && Directory.Exists(DataFolder))
                {
                    var sourceExtensions = SelectedSourceFileExtensions;
                    var dataFiles = Directory.GetFiles(DataFolder, "*.*", SearchOption.AllDirectories)
                                             .Where(f => sourceExtensions.Any(ext => f.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
                                             .ToArray();
                    
                    Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => ProgressMaximum = dataFiles.Length);

                    if (isMasterDir)
                    {
                        // Cari PSD/PSB di master (source of truth) + gambar jika format gambar dipilih.
                        // DataFileFormat menentukan format file DATA, bukan format MASTER.
                        // Master tetap PSD agar layer tersimpan.
                        var masterExtensions = new[] { ".psd", ".psb", ".jpg", ".jpeg", ".png" };
                        var masterFiles = Directory.GetFiles(MasterPath, "*.*", SearchOption.AllDirectories)
                                                   .Where(f => masterExtensions.Any(ext => f.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
                                                   .ToArray();
                                                   
                        var psdMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        // PSD/PSB di-prefer untuk master; fallback ke gambar.
                        var psdFiles = masterFiles
                            .Where(f => f.EndsWith(".psd", StringComparison.OrdinalIgnoreCase) ||
                                        f.EndsWith(".psb", StringComparison.OrdinalIgnoreCase))
                            .ToArray();
                        foreach (var mf in psdFiles)
                        {
                            var relDir = Path.GetDirectoryName(Path.GetRelativePath(MasterPath, mf))?.Replace('\\', '/').Trim() ?? "";
                            if (!psdMap.ContainsKey(relDir))
                                psdMap[relDir] = mf;
                        }
                        // Jika tidak ada PSD, pakai gambar sebagai fallback map
                        if (psdMap.Count == 0)
                        {
                            foreach (var mf in masterFiles)
                            {
                                var relDir = Path.GetDirectoryName(Path.GetRelativePath(MasterPath, mf))?.Replace('\\', '/').Trim() ?? "";
                                if (!psdMap.ContainsKey(relDir))
                                    psdMap[relDir] = mf;
                            }
                        }
                        
                        string? fallbackPsd = psdFiles.FirstOrDefault() ?? masterFiles.FirstOrDefault();

                        bool usedParentMatch = false;

                        for (int i = 0; i < dataFiles.Length; i++)
                        {
                            if (_isCancelled) break;

                            var df = dataFiles[i];
                            var relPath = Path.GetRelativePath(DataFolder, df);
                            var relDir = Path.GetDirectoryName(relPath)?.Replace('\\', '/').Trim() ?? "";

                            // Master dicari di folder yang sama dulu; kalau tidak ada, naik ke folder induk
                            // (mis. data di "KELAS B1/LAYER KE 1", master di "KELAS B1").
                            string? selectedMaster = null;
                            var probe = relDir;
                            while (true)
                            {
                                if (psdMap.TryGetValue(probe, out var mapped))
                                {
                                    selectedMaster = mapped;
                                    if (!string.Equals(probe, relDir, StringComparison.OrdinalIgnoreCase)) usedParentMatch = true;
                                    break;
                                }
                                if (probe.Length == 0) break;
                                probe = Path.GetDirectoryName(probe)?.Replace('\\', '/').Trim() ?? "";
                            }
                            selectedMaster ??= fallbackPsd;

                            if (selectedMaster == null)
                            {
                                Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
                                {
                                    Logs.Add($"[FAIL] Master PSD tidak ditemukan untuk {relPath}");
                                    ProgressValue = i + 1;
                                });
                                continue;
                            }
                    
                            var dataName = Path.GetFileNameWithoutExtension(df);
                            var targetName = ComputeTargetName(dataName);
                            var masterExt = Path.GetExtension(selectedMaster);
                            var targetDir = string.IsNullOrEmpty(relDir)
                                ? MasterPath
                                : Path.Combine(MasterPath, relDir.Replace('/', Path.DirectorySeparatorChar));
                    
                            Directory.CreateDirectory(targetDir);
                            var targetPath = Path.Combine(targetDir, $"{targetName}{masterExt}");

                            if (!File.Exists(targetPath))
                            {
                                File.Copy(selectedMaster, targetPath);
                                Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
                                {
                                    Logs.Add($"[OK] Dibuat: {relPath} -> {Path.GetFileName(targetPath)}");
                                    ProgressValue = i + 1;
                                });
                            }
                            else
                            {
                                Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
                                {
                                    Logs.Add($"[SKIP] {relPath} sudah ada di master");
                                    ProgressValue = i + 1;
                                });
                            }
                        }

                        if (usedParentMatch)
                            Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                                Logs.Add("[INFO] Sebagian master PSD diambil dari folder induk (data lebih dalam dari master)"));
                    }
                    else
                    {
                        // Single master file: salinan dibuat di struktur subfolder yang
                        // sama dengan folder data, bukan semuanya menumpuk di root.
                        var masterDir = Path.GetDirectoryName(MasterPath) ?? "";
                        var masterFileName = Path.GetFileName(MasterPath);

                        for (int i = 0; i < dataFiles.Length; i++)
                        {
                            if (_isCancelled) break;

                            var df = dataFiles[i];
                            var relPath = Path.GetRelativePath(DataFolder, df);
                            var relDir = Path.GetDirectoryName(relPath)?.Replace('\\', '/')?.Trim() ?? "";

                            var targetDir = string.IsNullOrEmpty(relDir)
                                ? masterDir
                                : Path.Combine(masterDir, relDir.Replace('/', Path.DirectorySeparatorChar));
                            Directory.CreateDirectory(targetDir);

                            var dataName = Path.GetFileNameWithoutExtension(df);
                            var targetName = ComputeTargetName(dataName);
                            var masterExt = Path.GetExtension(MasterPath);
                            var newPath = Path.Combine(targetDir, $"{targetName}{masterExt}");

                            if (!File.Exists(newPath))
                            {
                                File.Copy(MasterPath, newPath);
                                Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                                {
                                    Logs.Add($"[OK] Dibuat: {relPath}");
                                    ProgressValue = i + 1;
                                });
                            }
                            else
                            {
                                Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                                {
                                    Logs.Add($"[SKIP] {relPath} sudah ada");
                                    ProgressValue = i + 1;
                                });
                            }
                        }
                    }

                    Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => StatusText = $"Selesai. {dataFiles.Length} file diproses dari folder data.");
                }
                else
                {
                    if (isMasterDir)
                    {
                        Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => StatusText = "Mode duplikat manual memerlukan single master file, bukan folder.");
                        return;
                    }
                    
                    var directory = Path.GetDirectoryName(MasterPath) ?? "";
                    var originalFileNameWithoutExt = Path.GetFileNameWithoutExtension(MasterPath);
                    var extension = Path.GetExtension(MasterPath);
                    
                    var baseNameToUse = string.IsNullOrWhiteSpace(CustomBaseName) ? originalFileNameWithoutExt : CustomBaseName;
                    Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => ProgressMaximum = DuplicateCount);

                    for (int i = 0; i < DuplicateCount; i++)
                    {
                        if (_isCancelled) break;

                        var currentNumber = StartNumber + i;
                        var newFileName = $"{baseNameToUse}{Separator}{currentNumber}{extension}";
                        var newPath = Path.Combine(directory, newFileName);

                        if (!File.Exists(newPath))
                        {
                            File.Copy(MasterPath, newPath);
                            Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
                            {
                                Logs.Add($"[OK] Dibuat: {newFileName}");
                                ProgressValue = i + 1;
                            });
                        }
                        else
                        {
                            Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
                            {
                                Logs.Add($"[SKIP] {newFileName} sudah ada");
                                ProgressValue = i + 1;
                            });
                        }
                    }
                    Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => StatusText = $"Selesai. {DuplicateCount} file manual diproses.");
                }
            }
            catch (Exception ex)
            {
                Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => StatusText = $"Error: {ex.Message}");
            }
        });

        IsProcessing = false;
    }
}
