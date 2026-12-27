using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class IslandPageCatalogTests
{
    [Fact]
    public void MissingSettingPreservesAllExistingPagesInCurrentOrder()
    {
        Assert.Equal(
            new[] { "home", "desk", "water", "files", "transfer", "media", "calendar", "conversation", "notifs", "settings" },
            IslandPageCatalog.NormalizePinned(null));
    }

    [Fact]
    public void OldSavedTabsGetNewDedicatedPagesOnceOnVersionUpgrade()
    {
        Assert.Equal("media,home,calendar,water,transfer", IslandPageCatalog.MigratePinned("media,home,calendar", 0));
        Assert.Equal("media,home,calendar", IslandPageCatalog.MigratePinned("media,home,calendar", IslandPageCatalog.CurrentVersion));
    }

    [Fact]
    public void SerializedOrderRoundTripsAndUnknownOrDuplicateIdsAreIgnored()
    {
        var normalized = IslandPageCatalog.NormalizePinned("media,home,media,no-such-page,calendar");

        Assert.Equal(new[] { "media", "home", "calendar" }, normalized);
        Assert.Equal("media,home,calendar", IslandPageCatalog.SerializePinned(normalized));
    }

    [Fact]
    public void CorruptOrUnusableConfigFallsBackToDefaultWithoutLosingPages()
    {
        Assert.Equal(IslandPageCatalog.DefaultPinned, IslandPageCatalog.NormalizePinned(""));
        Assert.Equal(IslandPageCatalog.DefaultPinned, IslandPageCatalog.NormalizePinned("garbage"));
    }

    [Fact]
    public void MovePinnedPageChangesOnlyRequestedOrder()
    {
        var current = IslandPageCatalog.DefaultPinned;

        var moved = IslandPageCatalog.MovePinned(current, "calendar", 0);

        Assert.Equal("calendar", moved[0]);
        var vm = new DynamicIslandViewModel();
        vm.ApplyPinnedPages(string.Join(',', current));
        vm.MovePinnedPage("calendar", 0);
        Assert.Equal("calendar", vm.PageChoiceList[0].Id);
        Assert.Equal(current.Length, moved.Length);
        Assert.Equal(current.Except(new[] { "calendar" }).OrderBy(x => x), moved.Skip(1).OrderBy(x => x));
    }

    [Fact]
    public void ViewModelPinChoicesStayNonEmptyAndPersistOnlyAfterChange()
    {
        var vm = new DynamicIslandViewModel();
        string? stored = null;
        vm.PageSelectionChanged += value => stored = value;
        vm.ApplyPinnedPages(null);

        vm.PageChoices.Single(page => page.Id == "files").IsPinned = false;

        Assert.Equal("home,desk,water,transfer,media,calendar,conversation,notifs,settings", stored);
        Assert.DoesNotContain(vm.PinnedPages, page => page.Id == "files");
        Assert.Contains(vm.AvailablePages, page => page.Id == "files");

        foreach (var page in vm.PinnedPages.ToArray()) page.IsPinned = false;
        Assert.Single(vm.PinnedPages);
    }

    [Fact]
    public void LegacyRouteKeysRemainStableAndHomeHasExplicitId()
    {
        Assert.Equal("", IslandPageCatalog.GetRoute("home"));
        Assert.Equal("desk", IslandPageCatalog.GetRoute("desk"));
        Assert.Equal("water", IslandPageCatalog.GetRoute("water"));
        Assert.Equal("files", IslandPageCatalog.GetRoute("files"));
        Assert.Equal("transfer", IslandPageCatalog.GetRoute("transfer"));
        Assert.Equal("media", IslandPageCatalog.GetRoute("media"));
        Assert.Equal("calendar", IslandPageCatalog.GetRoute("calendar"));
        Assert.Equal("conversation", IslandPageCatalog.GetRoute("conversation"));
        Assert.Equal("notifs", IslandPageCatalog.GetRoute("notifs"));
        Assert.Equal("settings", IslandPageCatalog.GetRoute("settings"));
        Assert.Equal("IconHome", IslandPageCatalog.Find("home")!.IconKey);
        Assert.Null(IslandPageCatalog.GetRoute("unknown"));
    }
}
