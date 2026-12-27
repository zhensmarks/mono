namespace BMachine.UI.Models.MantraData;

/// <summary>
/// DATER-style pairing status for one Mantra Data row. The enum value is the
/// canonical state; the localized label/detail is derived from it by the view model.
/// </summary>
public enum PairingRowState
{
    None,
    EmptyName,       // NAMA KOSONG
    NameMismatch,    // NAMA BELUM COCOK (suggestion/manual review needed)
    MissingBoth,     // FOTO + PSD HILANG
    MissingPhoto,    // FOTO HILANG
    MissingPsd,      // PSD HILANG
    DuplicateFile,   // DUPLIKAT — PILIH FILE
    AmbiguousFormat, // PILIH FORMAT FOTO
    CountMismatch,   // JUMLAH BERBEDA
    FileMissing,     // chosen path no longer exists (TIDAK DITEMUKAN)
    Ready,           // SIAP
    Manual,          // DIPILIH MANUAL
    Skipped,         // DILEWATI
    NeedsTarget      // reserved photo revision target not selected
}
