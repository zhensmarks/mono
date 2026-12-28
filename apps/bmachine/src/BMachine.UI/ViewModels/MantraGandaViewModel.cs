using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using BMachine.UI.Services;

namespace BMachine.UI.ViewModels;

public partial class MantraGandaViewModel : ObservableObject
{
    private static string Text(string key, string fallback) => LocalizationRuntime.Current?.GetString("mantragandamsg." + key, fallback) ?? fallback;
    private static string Format(string key, string fallback, params object?[] args) => string.Format(LocalizationRuntime.Current?.CurrentLanguage ?? System.Globalization.CultureInfo.GetCultureInfo("en-US"), Text(key, fallback), args);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OutputNamePreview))]
    [NotifyPropertyChangedFor(nameof(IsMasterPathEmpty))]
    private string _masterPath = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFolderDataMode))]
    private string _dataFolder = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OutputNamePreview))]
    private int _duplicateCount = 10;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OutputNamePreview))]
    private int _startNumber = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OutputNamePreview))]
    private string _separator = " ";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OutputNamePreview))]
    private string _customBaseName = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OutputNamePreview))]
    private bool _isNumberOnly;

    public bool IsMasterPathEmpty => string.IsNullOrWhiteSpace(MasterPath);
    public bool IsFolderDataMode => !string.IsNullOrWhiteSpace(DataFolder);

    public string OutputNamePreview
    {
        get
        {
            if (string.IsNullOrWhiteSpace(MasterPath)) return Text("previewChoose", "Choose a master file to preview the output name.");
            if (DuplicateCount < 1 || StartNumber < 0) return Text("previewCount", "Check the count and starting number.");
            var first = BuildManualName(MasterPath, CustomBaseName, Separator, IsNumberOnly, StartNumber);
            if (!IsSimpleFileName(first)) return Text("previewNameInvalid", "The base name or separator is invalid.");
            if (DuplicateCount == 1) return first;
            var last = BuildManualName(MasterPath, CustomBaseName, Separator, IsNumberOnly, (long)StartNumber + DuplicateCount - 1);
            return $"{first} … {last}";
        }
    }

    private static string BuildManualName(string master, string baseName, string separator, bool numbersOnly, long number)
    {
        var prefix = string.IsNullOrWhiteSpace(baseName) ? Path.GetFileNameWithoutExtension(master) : baseName.Trim();
        return (numbersOnly ? "" : prefix + separator)
            + number.ToString(System.Globalization.CultureInfo.InvariantCulture) + Path.GetExtension(master);
    }

    private static bool IsSimpleFileName(string name) => name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    [ObservableProperty]
    private string _actionButtonText = Text("buttonDuplicate", "Duplicate now");

    [ObservableProperty]
    private bool _isProcessing = false;

    private bool _isCancelled = false;

    [ObservableProperty]
    private string _statusText = Text("readyStatus", "Ready to duplicate.");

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
            DataFileFormatItems.Add(Text("allFormats", "All"));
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
        DataFileFormatItems.Add(Text("allFormats", "All"));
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
            if (DataFileFormat == 0)
                // Index 0 represents every detected source format.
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
            StatusText = Text("chooseSource", "Choose a source file or folder first.");
            ActionButtonText = Text("buttonDuplicate", "Duplicate now");
            IsManualConfigVisible = string.IsNullOrWhiteSpace(DataFolder);
            IsManualFieldsVisible = string.IsNullOrWhiteSpace(DataFolder);
        }
        else if (!string.IsNullOrWhiteSpace(DataFolder))
        {
            var sourceFormatLabel = DataFileFormatItemsList.ElementAtOrDefault(Math.Clamp(DataFileFormat, 0, DataFileFormatItems.Count - 1)) ?? "Semua";
            StatusText = string.Format(Text("readyFolder", "Ready to duplicate from the data folder ({0})."), sourceFormatLabel);
            ActionButtonText = Text("buttonAdjust", "Adjust duplicates");
            // Tipe file sumber tetap harus bisa diubah walau folder data sudah terisi.
            // Field manual (jumlah/mulai/pemisah/nama dasar) disembunyikan.
            IsManualConfigVisible = true;
            IsManualFieldsVisible = false;
        }
        else if (DuplicateCount <= 0)
        {
            StatusText = Text("countInvalid", "The duplicate count must be greater than 0.");
            ActionButtonText = Text("buttonDuplicate", "Duplicate now");
            IsManualConfigVisible = true;
            IsManualFieldsVisible = true;
        }
        else
        {
            var formatLabel = DataFileFormatItemsList.ElementAtOrDefault(Math.Clamp(DataFileFormat, 0, DataFileFormatItems.Count - 1)) ?? "Semua";
            StatusText = string.Format(Text("readyManual", "Ready to create {0} manual copies ({1})."), DuplicateCount, formatLabel);
            ActionButtonText = Text("buttonDuplicate", "Duplicate now");
            IsManualConfigVisible = true;
            IsManualFieldsVisible = true;
        }
    }

    [RelayCommand]
    public void ClearPaths()
    {
        MasterPath = string.Empty;
        DataFolder = string.Empty;
        StatusText = Text("chooseSource", "Choose a source file or folder first.");
    }

    [RelayCommand]
    public void StopDuplicate()
    {
        _isCancelled = true;
        StatusText = Text("canceling", "Canceling…");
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
        var masterPath = MasterPath;
        if (!File.Exists(masterPath) && !Directory.Exists(masterPath)) { StatusText = Text("masterMissing", "The master file or folder could not be found."); return; }
                if (IsFolderDataMode && !Directory.Exists(DataFolder)) { StatusText = Text("dataMissing", "The data folder could not be found."); return; }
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
                                    Logs.Add(Format("logMasterMissing", "[FAIL] No master PSD found for {0}", relPath));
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
                                    Logs.Add(Format("logCreatedFromData", "[OK] Created: {0} → {1}", relPath, Path.GetFileName(targetPath)));
                                    ProgressValue = i + 1;
                                });
                            }
                            else
                            {
                                Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
                                {
                                    Logs.Add(Format("logExistsInMaster", "[SKIP] {0} already exists in the master folder", relPath));
                                    ProgressValue = i + 1;
                                });
                            }
                        }

                        if (usedParentMatch)
                            Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                                Logs.Add(Text("logParentMaster", "[INFO] Some master PSDs were found in parent folders because the data is nested deeper.")));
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
                                    Logs.Add(Format("logCreated", "[OK] Created: {0}", relPath));
                                    ProgressValue = i + 1;
                                });
                            }
                            else
                            {
                                Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                                {
                                    Logs.Add(Format("logAlreadyExists", "[SKIP] {0} already exists", relPath));
                                    ProgressValue = i + 1;
                                });
                            }
                        }
                    }

                    Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => StatusText = string.Format(Text("folderDone", "Done. Processed {0} files from the data folder."), dataFiles.Length));
                }
                else
                {
                    if (isMasterDir)
                    {
                        Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => StatusText = Text("manualNeedsFile", "Manual duplication requires a single master file, not a folder."));
                        return;
                    }
                    
                    var directory = Path.GetDirectoryName(masterPath) ?? "";
                    var prefix = CustomBaseName;
                    var separator = Separator;
                    var numbersOnly = IsNumberOnly;
                    var firstNumber = StartNumber;
                    var count = DuplicateCount;
                    if (firstNumber < 0 || !IsSimpleFileName(BuildManualName(masterPath, prefix, separator, numbersOnly, firstNumber)))
                    {
                        Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => StatusText = Text("nameInvalid", "The base name, separator, or starting number is invalid."));
                        return;
                    }
                    Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => ProgressMaximum = count);
                    var processed = 0;
                    for (int i = 0; i < count; i++)
                    {
                        if (_isCancelled) break;
                        var newFileName = BuildManualName(masterPath, prefix, separator, numbersOnly, (long)firstNumber + i);
                        var newPath = Path.Combine(directory, newFileName);

                        if (!File.Exists(newPath))
                        {
                            File.Copy(masterPath, newPath);
                            Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
                            {
                                Logs.Add(Format("logCreated", "[OK] Created: {0}", newFileName));
                                ProgressValue = i + 1;
                            });
                        }
                        else
                        {
                            Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
                            {
                                Logs.Add(Format("logAlreadyExists", "[SKIP] {0} already exists", newFileName));
                                ProgressValue = i + 1;
                            });
                        }
                        processed++;
                    }
                    Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => StatusText = _isCancelled
                        ? string.Format(Text("manualStopped", "Stopped. Processed {0} of {1} files."), processed, count)
                        : string.Format(Text("manualDone", "Done. Processed {0} manual copies."), processed));
                }
            }
            catch (Exception ex)
            {
                Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => StatusText = string.Format(Text("error", "Error: {0}"), ex.Message));
            }
        });

        IsProcessing = false;
    }
}