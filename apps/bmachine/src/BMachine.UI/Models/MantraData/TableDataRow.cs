using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BMachine.UI.Models.MantraData;

public enum MatchDecisionStatus
{
    Confirmed,   // pasangan dikonfirmasi pengguna / cocok persis
    Likely,      // auto, skor di atas ambang
    Ambiguous,   // dua kandidat berdekatan
    Review,      // ada kandidat tapi skor di bawah ambang
    NotFound,    // tidak ada kandidat
    Conflict     // foto dipakai oleh baris lain
}

public sealed class MatchDecision
{
    public MatchDecisionStatus Status { get; init; }
    public int Confidence { get; init; }
    public string Evidence { get; init; } = string.Empty;
    public string CandidatePath { get; init; } = string.Empty;
    public IReadOnlyList<string> Alternatives { get; init; } = System.Array.Empty<string>();
}

public partial class TableDataRow : ObservableObject
{
    [ObservableProperty]
    private int _rowNumber;

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private string _tagColor = "#00000000"; // Hex ARGB for row highlighting

    [ObservableProperty]
    private string _matchedPhoto = "-";

    [ObservableProperty]
    private int _matchScore = 0;

    [ObservableProperty]
    private bool _isPhotoMatched = false;

    [ObservableProperty]
    private string _matchStatus = "BELUM DIPERIKSA";

    [ObservableProperty]
    private string _matchNote = string.Empty;

    [ObservableProperty]
    private string _matchCandidate = string.Empty;

    // ---- DATER-style pairing state (canonical fields for PairingStateService) ----

    [ObservableProperty]
    private PairingRowState _pairingState = PairingRowState.None;

    [ObservableProperty]
    private string _pairingDetail = string.Empty;

    /// <summary>Stable key token (e.g. "ready", "fileMissing"), localized by the view model.</summary>
    [ObservableProperty]
    private string _pairingDetailKey = string.Empty;

    [ObservableProperty]
    private bool _isPhotoManual;

    [ObservableProperty]
    private bool _isPsdManual;

    [ObservableProperty]
    private bool _isPairingSkipped;

    [ObservableProperty]
    private bool _isPairingSuggested;

    [ObservableProperty]
    private string _matchedPsd = "-";

    [ObservableProperty]
    private string _matchedPsdPath = string.Empty;

    [ObservableProperty]
    private bool _photoFileExists;

    [ObservableProperty]
    private bool _psdFileExists;

    /// <summary>True only for rows the robot may process: Ready or Manual and not skipped.</summary>
    public bool IsPairingRunnable => !IsPairingSkipped && PairingState is PairingRowState.Ready or PairingRowState.Manual;

    /// <summary>
    /// One-shot notification for the pairing cell handlers (they listen to "Item[]").
    /// Call once per row after applying a scan result; never per property in a loop.
    /// </summary>
    public void NotifyPairingChanged()
    {
        OnPropertyChanged("Item[]");
        OnPropertyChanged(nameof(PairingState));
        OnPropertyChanged(nameof(PairingDetail));
        OnPropertyChanged(nameof(PairingDetailKey));
        OnPropertyChanged(nameof(IsPhotoManual));
        OnPropertyChanged(nameof(IsPsdManual));
        OnPropertyChanged(nameof(IsPairingSkipped));
        OnPropertyChanged(nameof(IsPairingSuggested));
        OnPropertyChanged(nameof(MatchedPsd));
        OnPropertyChanged(nameof(MatchedPsdPath));
        OnPropertyChanged(nameof(PhotoFileExists));
        OnPropertyChanged(nameof(PsdFileExists));
        OnPropertyChanged(nameof(IsPairingRunnable));
    }

    /// <summary>
    /// Mirrors the canonical PSD properties into the hidden payload keys used by the
    /// renderer (<c>_MATCHED_PSD_PATH</c>, <c>_MATCHED_PSD_FILE</c> = filename).
    /// Writes the dictionary directly so no extra change notifications are raised;
    /// call <see cref="NotifyPairingChanged"/> afterwards if the row is bound.
    /// </summary>
    public void SyncPairingHiddenKeys()
    {
        if (string.IsNullOrWhiteSpace(MatchedPsdPath)) return;
        Values["_MATCHED_PSD_PATH"] = MatchedPsdPath;
        var fileName = System.IO.Path.GetFileName(MatchedPsdPath);
        if (!string.IsNullOrEmpty(fileName))
            Values["_MATCHED_PSD_FILE"] = fileName;
    }

    public void NotifyPhotoPreviewChanged()
    {
        OnPropertyChanged(nameof(MatchedPhoto));
        OnPropertyChanged("Item[]");
    }

    public bool IsForced { get; set; }
    public string Status { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
    public string MatchReason { get; set; } = string.Empty;
    public int Confidence { get; set; }
    public string SourceRowId { get; set; } = string.Empty;
    public string RawName { get; set; } = string.Empty;
    public string CleanName { get; set; } = string.Empty;
    public MatchDecisionStatus Decision { get; set; } = MatchDecisionStatus.NotFound;
    public bool NeedsConfirmation { get; set; } = true;


    public Dictionary<string, string> Values { get; set; } = new();

    public string this[string columnName]
    {
        get => Values.TryGetValue(columnName, out var v) ? v : string.Empty;
        set
        {
            if (Values.TryGetValue(columnName, out var previous)
                && string.Equals(previous, value, System.StringComparison.Ordinal))
                return;
            Values[columnName] = value;
            OnPropertyChanged("Item[]");
            OnPropertyChanged(nameof(Values));
        }
    }
}
