using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.ComponentModel;
using BMachine.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BMachine.UI.ViewModels;

public enum ToolboxTab
{
    PsdBucin,
    MantraNama,
    MantraGanda,
    MantraData
}

/// <summary>
/// Satu kartu modul di layar depan Toolbox (launcher).
/// Menambah/mengurangi modul = ubah daftar di ToolboxViewModel.Modules; grid menyesuaikan sendiri.
/// Status proses (IsRunning / progress) hidup di kartu, sehingga kartu tetap bisa
/// memperlihatkan proses yang jalan di background walau popup modulnya sudah ditutup.
/// </summary>
public sealed partial class ToolboxModule : ObservableObject
{
    public required string Name { get; init; }
    public required ToolboxTab TargetTab { get; init; }
    private string Localized(string field, string fallback)
    {
        var key = (TargetTab, field) switch
        {
            (ToolboxTab.PsdBucin, "category") => "toolboxui.module.PsdBucin.category",
            (ToolboxTab.PsdBucin, "caption") => "toolboxui.module.PsdBucin.caption",
            (ToolboxTab.PsdBucin, "description") => "toolboxui.module.PsdBucin.description",
            (ToolboxTab.PsdBucin, "details") => "toolboxui.module.PsdBucin.details",
            (ToolboxTab.MantraNama, "category") => "toolboxui.module.MantraNama.category",
            (ToolboxTab.MantraNama, "caption") => "toolboxui.module.MantraNama.caption",
            (ToolboxTab.MantraNama, "description") => "toolboxui.module.MantraNama.description",
            (ToolboxTab.MantraNama, "details") => "toolboxui.module.MantraNama.details",
            (ToolboxTab.MantraGanda, "category") => "toolboxui.module.MantraGanda.category",
            (ToolboxTab.MantraGanda, "caption") => "toolboxui.module.MantraGanda.caption",
            (ToolboxTab.MantraGanda, "description") => "toolboxui.module.MantraGanda.description",
            (ToolboxTab.MantraGanda, "details") => "toolboxui.module.MantraGanda.details",
            (ToolboxTab.MantraData, "category") => "toolboxui.module.MantraData.category",
            (ToolboxTab.MantraData, "caption") => "toolboxui.module.MantraData.caption",
            (ToolboxTab.MantraData, "description") => "toolboxui.module.MantraData.description",
            (ToolboxTab.MantraData, "details") => "toolboxui.module.MantraData.details",
            _ => throw new ArgumentOutOfRangeException(nameof(field))
        };
        return LocalizationRuntime.Current?.GetString(key, fallback) ?? fallback;
    }

    public string Description => Localized("description", TargetTab switch
    {
        ToolboxTab.PsdBucin => "Automatically generate master PSDs from a photo folder.",
        ToolboxTab.MantraNama => "Match and rename files across master PSD panels.",
        ToolboxTab.MantraGanda => "Duplicate master PSDs into multiple files or folders.",
        _ => "Manage batch data and manifests."
    });
    public string LauncherCategory => Localized("category", TargetTab switch
    {
        ToolboxTab.PsdBucin => "PSD master",
        ToolboxTab.MantraNama => "Naming",
        ToolboxTab.MantraGanda => "Duplication",
        _ => "Batch data"
    });
    public string LauncherCaption => Localized("caption", TargetTab switch
    {
        ToolboxTab.PsdBucin => "Photo folder → PSD",
        ToolboxTab.MantraNama => "Match names",
        ToolboxTab.MantraGanda => "Master → copies",
        _ => "Tables & manifests"
    });

    /// <summary>Modul nonaktif (mis. maintenance) tetap tampil, tapi tidak bisa dibuka.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMaintenance), nameof(ShowOpenPill), nameof(ShowRunningPill), nameof(ShowLockedPill))]
    private bool _isEnabled = true;

    /// <summary>blue | teal | violet | gray - warna kotak ikon. Amber dikunci untuk status maintenance.</summary>
    public string Tint { get; init; } = "blue";

    /// <summary>layers | type | copy | db - ikon dari Styles/TablerIcons.axaml.</summary>
    public string Icon { get; init; } = "layers";

    /// <summary>Modul ini punya progress numerik (Mantra Nama tidak).</summary>
    public bool HasNumericProgress { get; init; } = true;

    public string Details => Localized("details", TargetTab switch
    {
        ToolboxTab.PsdBucin => "MASTER & OUTPUT · PHOTO INPUT\nMANUAL VIEWER · PHOTO FILE PROCESSING",
        ToolboxTab.MantraNama => "MATCH & RENAME · ADVANCED MODE\nLIST · THUMBNAILS · PAIR SUGGESTIONS",
        ToolboxTab.MantraGanda => "COPY COUNT · START NUMBER\nSEPARATOR · RESULT PREVIEW",
        _ => "BATCH · MANIFEST · EXPORT"
    });

    internal void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(LauncherCategory));
        OnPropertyChanged(nameof(LauncherCaption));
        OnPropertyChanged(nameof(Details));
    }

    public bool IsMaintenance => !IsEnabled;

    // -- Status proses (disinkronkan dari ViewModel modul) --

    [ObservableProperty]
    private bool _isRunning;

    [ObservableProperty]
    private int _progressValue;

    [ObservableProperty]
    private int _progressMax = 1;

    /// <summary>Tombol kartu: OPEN saat idle, LIHAT saat prosesnya jalan di background.</summary>
    public bool ShowOpenPill => IsEnabled && !IsRunning;
    public bool ShowRunningPill => IsEnabled && IsRunning;
    public bool ShowLockedPill => IsMaintenance;

    public bool IsBlue => Tint == "blue";
    public bool IsTeal => Tint == "teal";
    public bool IsViolet => Tint == "violet";
    public bool IsGray => Tint == "gray";

    public bool IsIconLayers => Icon == "layers";
    public bool IsIconType => Icon == "type";
    public bool IsIconCopy => Icon == "copy";
    public bool IsIconDatabase => Icon == "db";

    partial void OnIsRunningChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowOpenPill));
        OnPropertyChanged(nameof(ShowRunningPill));
    }

    partial void OnProgressValueChanged(int value) => OnPropertyChanged(nameof(ShowRunningPill));
    partial void OnProgressMaxChanged(int value) => OnPropertyChanged(nameof(ShowRunningPill));
}

public partial class ToolboxViewModel : ObservableObject
{
    [ObservableProperty]
    private ToolboxTab _currentTab = ToolboxTab.PsdBucin;

    /// <summary>Layar depan (launcher) aktif.</summary>
    [ObservableProperty]
    private bool _isHomeVisible = true;

    /// <summary>
    /// Popup modul sedang terbuka di atas launcher.
    /// false = popup tertutup, TAPI proses yang sudah jalan tetap lanjut di background.
    /// </summary>
    [ObservableProperty]
    private bool _isOverlayOpen = false;

    /// <summary>Kartu modul launcher; satu sumber data untuk seluruh tampilan depan Toolbox.</summary>
    public ObservableCollection<ToolboxModule> Modules { get; } = new();

    public PsdBucinViewModel PsdBucinVM { get; } = new();
    public MantraNamaViewModel MantraNamaVM { get; } = new();
    public MantraGandaViewModel MantraGandaVM { get; } = new();
    public MantraDataViewModel MantraDataVM { get; }

    private readonly ToolboxModule _bucinCard;
    private readonly ToolboxModule _namaCard;
    private readonly ToolboxModule _gandaCard;
    private LanguageService? _language;

    public ToolboxViewModel()
    {
        var db = BMachine.Core.Database.DatabaseService.Shared;
        MantraDataVM = new MantraDataViewModel(db);

        Modules.CollectionChanged += (_, e) =>
        {
            if (e.OldItems != null) foreach (ToolboxModule module in e.OldItems) module.PropertyChanged -= OnModuleChanged;
            if (e.NewItems != null) foreach (ToolboxModule module in e.NewItems) module.PropertyChanged += OnModuleChanged;
            NotifyModuleAvailability();
        };
        foreach (var module in CreateModuleCatalog()) Modules.Add(module);
        _bucinCard = Modules.Single(module => module.TargetTab == ToolboxTab.PsdBucin);
        _namaCard = Modules.Single(module => module.TargetTab == ToolboxTab.MantraNama);
        _gandaCard = Modules.Single(module => module.TargetTab == ToolboxTab.MantraGanda);
        if (LocalizationRuntime.Current is { } language)
        {
            _language = language;
            language.PropertyChanged += OnLanguageChanged;
        }

        // Propagasi IsBreadcrumbVisible saat manual mode berubah
        PsdBucinVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PsdBucinViewModel.IsManualModeActive))
            {
                OnPropertyChanged(nameof(IsBreadcrumbVisible));
                OnPropertyChanged(nameof(IsBucinManualViewerVisible));
            }
        };

        // Sinkronkan status proses ke kartu launcher (indikator background)
        PsdBucinVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PsdBucinViewModel.IsProcessing))
            {
                _bucinCard.IsRunning = PsdBucinVM.IsProcessing;
                OnPropertyChanged(nameof(IsAnyRunning));
                OnPropertyChanged(nameof(BackgroundSummary));
            }
            else if (e.PropertyName == nameof(PsdBucinViewModel.ProgressValue))
            {
                _bucinCard.ProgressValue = PsdBucinVM.ProgressValue;
                OnPropertyChanged(nameof(BackgroundSummary));
            }
            else if (e.PropertyName == nameof(PsdBucinViewModel.ProgressMaximum))
            {
                _bucinCard.ProgressMax = Math.Max(1, PsdBucinVM.ProgressMaximum);
            }
            if (e.PropertyName is nameof(PsdBucinViewModel.IsProcessing)
                or nameof(PsdBucinViewModel.ProgressValue)
                or nameof(PsdBucinViewModel.ProgressMaximum)
                or nameof(PsdBucinViewModel.StatusText)
                or nameof(PsdBucinViewModel.ProgressText))
                NotifyStandaloneStateChanged();
        };

        MantraGandaVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MantraGandaViewModel.IsProcessing))
            {
                _gandaCard.IsRunning = MantraGandaVM.IsProcessing;
                OnPropertyChanged(nameof(IsAnyRunning));
                OnPropertyChanged(nameof(BackgroundSummary));
            }
            else if (e.PropertyName == nameof(MantraGandaViewModel.ProgressValue))
            {
                _gandaCard.ProgressValue = MantraGandaVM.ProgressValue;
                OnPropertyChanged(nameof(BackgroundSummary));
            }
            else if (e.PropertyName == nameof(MantraGandaViewModel.ProgressMaximum))
            {
                _gandaCard.ProgressMax = Math.Max(1, MantraGandaVM.ProgressMaximum);
            }
            if (e.PropertyName is nameof(MantraGandaViewModel.IsProcessing)
                or nameof(MantraGandaViewModel.ProgressValue)
                or nameof(MantraGandaViewModel.ProgressMaximum)
                or nameof(MantraGandaViewModel.StatusText))
                NotifyStandaloneStateChanged();
        };

        MantraNamaVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MantraNamaViewModel.IsProcessing))
            {
                _namaCard.IsRunning = MantraNamaVM.IsProcessing;
                OnPropertyChanged(nameof(IsAnyRunning));
                OnPropertyChanged(nameof(BackgroundSummary));
            }
            if (e.PropertyName is nameof(MantraNamaViewModel.IsProcessing)
                or nameof(MantraNamaViewModel.StatusText))
                NotifyStandaloneStateChanged();
        };
    }

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LanguageService.CurrentLanguage) && !string.IsNullOrEmpty(e.PropertyName)) return;
        foreach (var module in Modules) module.RefreshLocalization();
        OnPropertyChanged(nameof(CurrentModuleTitle));
    }

    // Shared by the launcher and native radial shortcuts; each caller gets fresh items.
    internal static ToolboxModule[] CreateModuleCatalog() =>
    [
        new()
        {
            Name = "MANTRA BUCIN",
            TargetTab = ToolboxTab.PsdBucin,
            Tint = "blue",
            Icon = "layers"
        },
        new()
        {
            Name = "MANTRA NAMA",
            TargetTab = ToolboxTab.MantraNama,
            Tint = "teal",
            Icon = "type",
            HasNumericProgress = false
        },
        new()
        {
            Name = "MANTRA GANDA",
            TargetTab = ToolboxTab.MantraGanda,
            Tint = "violet",
            Icon = "copy"
        },
        // Data editor is available; live Robot dispatch retains its own safety gate.
        new()
        {
            Name = "MANTRA DATA",
            TargetTab = ToolboxTab.MantraData,
            Tint = "teal",
            Icon = "db",
            IsEnabled = true
        }
    ];

    // -- Indikator background per modul --

    public bool IsBucinRunning => _bucinCard.IsRunning;
    public bool IsGandaRunning => _gandaCard.IsRunning;
    public bool IsNamaRunning => _namaCard.IsRunning;

    /// <summary>Ada proses apa pun yang jalan di background (dipakai footer status).</summary>
    public bool IsAnyRunning => IsBucinRunning || IsGandaRunning || IsNamaRunning;

    /// <summary>Ringkasan proses background untuk footer launcher.</summary>
    public string BackgroundSummary
    {
        get
        {
            if (!IsAnyRunning) return "SIAP";

            var parts = new System.Collections.Generic.List<string>();
            if (_bucinCard.IsRunning)
                parts.Add($"BUCIN {_bucinCard.ProgressValue}/{_bucinCard.ProgressMax}");
            if (_namaCard.IsRunning)
                parts.Add("NAMA BERJALAN");
            if (_gandaCard.IsRunning)
                parts.Add($"GANDA {_gandaCard.ProgressValue}/{_gandaCard.ProgressMax}");
            return string.Join("   \u2022   ", parts);
        }
    }

    public bool IsBucinModuleEnabled => IsModuleEnabled(ToolboxTab.PsdBucin);
    public bool IsNamaModuleEnabled => IsModuleEnabled(ToolboxTab.MantraNama);
    public bool IsGandaModuleEnabled => IsModuleEnabled(ToolboxTab.MantraGanda);
    public bool IsDataModuleEnabled => IsModuleEnabled(ToolboxTab.MantraData);
    private bool IsModuleEnabled(ToolboxTab tab) => Modules.Any(m => m.TargetTab == tab && m.IsEnabled);

    private void OnModuleChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ToolboxModule.IsEnabled)) NotifyModuleAvailability();
    }

    private void NotifyModuleAvailability()
    {
        OnPropertyChanged(nameof(IsBucinModuleEnabled));
        OnPropertyChanged(nameof(IsNamaModuleEnabled));
        OnPropertyChanged(nameof(IsGandaModuleEnabled));
        OnPropertyChanged(nameof(IsDataModuleEnabled));
        if (IsOverlayOpen && !IsModuleEnabled(CurrentTab)) CloseOverlay();
    }

    // -- Navigasi --

    [RelayCommand]
    public void SwitchTab(ToolboxTab tab)
    {
        if (IsModuleEnabled(tab)) CurrentTab = tab;
    }

    /// <summary>
    /// Buka modul dari kartu launcher sebagai popup di atas launcher.
    /// Proses lama di background tidak terganggu.
    /// </summary>
    [RelayCommand]
    public void OpenModule(ToolboxModule? module)
    {
        if (module is null || !module.IsEnabled) return;
        CurrentTab = module.TargetTab;
        IsOverlayOpen = true;
    }

    /// <summary>
    /// Tutup popup - launcher grid kembali ke depan.
    /// Proses yang sedang berjalan TIDAK dihentikan; lanjut di background
    /// dan statusnya muncul di kartu modul.
    /// </summary>
    [RelayCommand]
    public void CloseOverlay()
    {
        IsOverlayOpen = false;
    }

    // -- Mode jendela modul mandiri (dibuka dari radial) --

    /// <summary>True saat window hanya menampilkan satu modul tanpa launcher/header popup.</summary>
    public bool IsStandaloneMode { get; private set; }

    /// <summary>Tab modul yang ditampilkan oleh window mandiri ini.</summary>
    public ToolboxTab? StandaloneModule { get; private set; }

    /// <summary>Launcher grid hanya tampil di mode Toolbox normal.</summary>
    public bool IsLauncherVisible => !IsStandaloneMode;

    /// <summary>Scrim + breadcrumb + tombol tutup popup hanya tampil di mode Toolbox normal.</summary>
    public bool IsStandaloneChromeVisible => !IsStandaloneMode;

    /// <summary>Konten modul tampil saat overlay aktif dan tidak sedang mengecil ke mini.</summary>
    public bool IsModuleSurfaceVisible => IsOverlayOpen && !IsMiniMode;

    /// <summary>Jendela mandiri sedang menyusut jadi mini status view.</summary>
    [ObservableProperty]
    private bool _isMiniMode;

    public bool IsStandaloneModuleBusy => StandaloneModule switch
    {
        ToolboxTab.PsdBucin => PsdBucinVM.IsProcessing,
        ToolboxTab.MantraNama => MantraNamaVM.IsProcessing,
        ToolboxTab.MantraGanda => MantraGandaVM.IsProcessing,
        _ => false
    };

    public bool StandaloneHasProgress => StandaloneModule is ToolboxTab.PsdBucin or ToolboxTab.MantraGanda;

    public int StandaloneProgressValue => StandaloneModule switch
    {
        ToolboxTab.PsdBucin => PsdBucinVM.ProgressValue,
        ToolboxTab.MantraGanda => MantraGandaVM.ProgressValue,
        _ => 0
    };

    public int StandaloneProgressMaximum => StandaloneModule switch
    {
        ToolboxTab.PsdBucin => Math.Max(1, PsdBucinVM.ProgressMaximum),
        ToolboxTab.MantraGanda => Math.Max(1, MantraGandaVM.ProgressMaximum),
        _ => 1
    };

    public string StandaloneStatusText => StandaloneModule switch
    {
        ToolboxTab.PsdBucin => PsdBucinVM.IsProcessing && !string.IsNullOrWhiteSpace(PsdBucinVM.ProgressText)
            ? PsdBucinVM.ProgressText
            : PsdBucinVM.StatusText,
        ToolboxTab.MantraNama => MantraNamaVM.StatusText,
        ToolboxTab.MantraGanda => MantraGandaVM.StatusText,
        _ => string.Empty
    };

    /// <summary>
    /// Masuk mode jendela modul mandiri: hanya tab terpilih yang tampil,
    /// tanpa launcher, nav tab, scrim, atau header popup.
    /// </summary>
    internal void EnterStandalone(ToolboxTab tab)
    {
        StandaloneModule = tab;
        IsStandaloneMode = true;
        OnPropertyChanged(nameof(IsStandaloneMode));
        OnPropertyChanged(nameof(StandaloneModule));
        OnPropertyChanged(nameof(IsLauncherVisible));
        OnPropertyChanged(nameof(IsStandaloneChromeVisible));
        CurrentTab = tab;
        IsOverlayOpen = true;
        NotifyStandaloneStateChanged();
    }

    /// <summary>
    /// Hentikan proses modul mandiri yang sedang berjalan lewat perintah stop/cancel milik modul.
    /// </summary>
    public void CancelStandaloneModule()
    {
        switch (StandaloneModule)
        {
            case ToolboxTab.PsdBucin:
                PsdBucinVM.ExitManualModeCommand.Execute(null);
                break;
            case ToolboxTab.MantraNama:
                MantraNamaVM.StopProcessingCommand.Execute(null);
                break;
            case ToolboxTab.MantraGanda:
                MantraGandaVM.StopDuplicateCommand.Execute(null);
                break;
        }
        NotifyStandaloneStateChanged();
    }

    private void NotifyStandaloneStateChanged()
    {
        OnPropertyChanged(nameof(IsStandaloneModuleBusy));
        OnPropertyChanged(nameof(StandaloneStatusText));
        OnPropertyChanged(nameof(StandaloneProgressValue));
        OnPropertyChanged(nameof(StandaloneProgressMaximum));
        OnPropertyChanged(nameof(StandaloneHasProgress));
    }

    internal void Dispose()
    {
        if (_language is not null)
        {
            _language.PropertyChanged -= OnLanguageChanged;
            _language = null;
        }
    }

    /// <summary>Judul modul yang tampil di header popup.</summary>
    public string CurrentModuleTitle => CurrentTab switch
    {
        ToolboxTab.PsdBucin => "MANTRA BUCIN",
        ToolboxTab.MantraNama => "MANTRA NAMA",
        ToolboxTab.MantraGanda => "MANTRA GANDA",
        ToolboxTab.MantraData => "MANTRA DATA",
        _ => "MODUL"
    };

    /// <summary>Breadcrumb hanya tampil di dalam popup modul, bukan di launcher dan bukan saat viewer manual.</summary>
    public bool IsBreadcrumbVisible => IsOverlayOpen && !IsBucinManualViewerVisible;

    public bool IsBucinManualViewerVisible => IsOverlayOpen && IsPsdBucinVisible && PsdBucinVM.IsManualModeActive;

    internal void OpenModuleByTab(ToolboxTab tab) => OpenModule(Modules.FirstOrDefault(module => module.TargetTab == tab));

    /// <summary>Kembali dari modul ke launcher - alias CloseOverlay.</summary>
    [RelayCommand]
    public void GoHome()
    {
        IsOverlayOpen = false;
    }

    partial void OnIsOverlayOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(IsBreadcrumbVisible));
        OnPropertyChanged(nameof(IsModuleSurfaceVisible));
        IsHomeVisible = !value;
        OnPropertyChanged(nameof(IsBucinManualViewerVisible));
    }

    partial void OnIsMiniModeChanged(bool value)
    {
        OnPropertyChanged(nameof(IsModuleSurfaceVisible));
    }

    partial void OnIsHomeVisibleChanged(bool value)
    {
        OnPropertyChanged(nameof(IsBreadcrumbVisible));
    }

    partial void OnCurrentTabChanged(ToolboxTab value)
    {
        OnPropertyChanged(nameof(CurrentModuleTitle));
        OnPropertyChanged(nameof(IsBreadcrumbVisible));
        OnPropertyChanged(nameof(IsBucinManualViewerVisible));
        OnPropertyChanged(nameof(IsPsdBucinVisible));
        OnPropertyChanged(nameof(IsMantraNamaVisible));
        OnPropertyChanged(nameof(IsMantraGandaVisible));
        OnPropertyChanged(nameof(IsMantraDataVisible));
    }

    public bool IsPsdBucinVisible
    {
        get => CurrentTab == ToolboxTab.PsdBucin;
        set { if (value) SwitchTab(ToolboxTab.PsdBucin); }
    }

    public bool IsMantraNamaVisible
    {
        get => CurrentTab == ToolboxTab.MantraNama;
        set { if (value) SwitchTab(ToolboxTab.MantraNama); }
    }

    public bool IsMantraGandaVisible
    {
        get => CurrentTab == ToolboxTab.MantraGanda;
        set { if (value) SwitchTab(ToolboxTab.MantraGanda); }
    }

    public bool IsMantraDataVisible
    {
        get => CurrentTab == ToolboxTab.MantraData;
        set { if (value) SwitchTab(ToolboxTab.MantraData); }
    }
}
