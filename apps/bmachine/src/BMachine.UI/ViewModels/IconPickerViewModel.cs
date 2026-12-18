using BMachine.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BMachine.UI.ViewModels;

public partial class IconPickerViewModel : ObservableObject
{
    public IReadOnlyList<IconPack> Packs { get; } = new[] { new IconPack("", "All packs") }
        .Concat(IconService.Catalog.Packs).Append(new IconPack("legacy", "Legacy / saved keys")).ToArray();
    private readonly IReadOnlyList<CatalogIcon> _icons = IconService.Catalog.Icons.Concat(IconService.LegacyIcons)
        .Select(icon => new CatalogIcon { Key = icon.Key, Pack = icon.Pack, Name = icon.Name, Path = icon.Path, IsFilled = icon.IsFilled, IsFallback = icon.IsFallback }).ToArray();
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private IconPack _selectedPack;
    public string? SelectedKey { get; private set; }
    public IReadOnlyList<CatalogIcon> FilteredIcons => _icons.Where(icon =>
        (SelectedPack.Id.Length == 0 || icon.Pack == SelectedPack.Id) &&
        (string.IsNullOrWhiteSpace(SearchText) || icon.Name.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase) ||
         icon.Key.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase) || icon.Pack.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase))).ToArray();
    public bool IsEmpty => FilteredIcons.Count == 0;
    public string ResultCount => $"{FilteredIcons.Count} icons";
    public IconPickerViewModel(string? selectedKey = null)
    {
        _selectedPack = Packs[0];
        SelectedKey = selectedKey;
        foreach (var icon in _icons) icon.IsSelected = icon.Key == selectedKey;
    }
    partial void OnSearchTextChanged(string value) => Refresh();
    partial void OnSelectedPackChanged(IconPack value) => Refresh();
    private void Refresh()
    {
        OnPropertyChanged(nameof(FilteredIcons));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(ResultCount));
    }
    public string? Select(string key)
    {
        if (!_icons.Any(icon => icon.Key == key) || IconService.Resolve(key) is null) return null;
        SelectedKey = key;
        return key;
    }
    public string Clear() { SelectedKey = ""; return ""; }
    public string? Cancel() => null;
}
