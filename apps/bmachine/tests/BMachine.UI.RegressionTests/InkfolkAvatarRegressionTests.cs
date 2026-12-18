using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Avalonia.Headless.XUnit;
using Avalonia.Platform;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class InkfolkAvatarRegressionTests
{
    [AvaloniaFact]
    public void PickerLoadsOnlyCompleteUniqueInkfolkCollectionWithDefaultFirst()
    {
        var vm = new AvatarSelectionViewModel();
        Assert.Equal(33, vm.Presets.Count);
        Assert.Equal("preset:avatar_ink.png", vm.Presets[0].Source);
        Assert.Equal(33, vm.Presets.Select(p => p.Source).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        var hashes = new HashSet<string>();
        foreach (var preset in vm.Presets)
        {
            Assert.NotNull(preset.Image);
            using var stream = AssetLoader.Open(new Uri($"avares://BMachine.UI/Assets/Avatars/{preset.Source[7..]}"));
            Assert.True(hashes.Add(Convert.ToHexString(SHA256.HashData(stream))));
        }
    }

    [AvaloniaFact]
    public void EveryLegacyPresetStillResolvesToNewBundledInkPortrait()
    {
        for (var index = 1; index <= 20; index++)
        {
            using var stream = AssetLoader.Open(new Uri($"avares://BMachine.UI/Assets/Avatars/avatar_{index:D2}.png"));
            var header = new byte[24];
            stream.ReadExactly(header);
            Assert.Equal(512, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(16)));
            Assert.Equal(512, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(20)));
        }
    }

    [AvaloniaFact]
    public void SettingsDefaultLegacyAndNewestPresetAllLoadOffline()
    {
        var vm = (SettingsViewModel)RuntimeHelpers.GetUninitializedObject(typeof(SettingsViewModel));
        var hook = typeof(SettingsViewModel).GetMethod("OnAvatarSourceChanged", BindingFlags.NonPublic | BindingFlags.Instance)!;
        foreach (var source in new[] { "default", "", "preset:avatar_01.png", "preset:avatar_32.png" })
        {
            hook.Invoke(vm, new object[] { source });
            Assert.NotNull(vm.AvatarImage);
        }
    }

    [AvaloniaFact]
    public async Task CustomPhotoRemainsUnmodifiedAndLoadsInPickerSettingsAndDashboard()
    {
        var directory = Environment.GetEnvironmentVariable("TMPDIR") ?? Path.GetTempPath();
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"inkfolk-custom-{Guid.NewGuid():N}.png");
        using (var source = AssetLoader.Open(new Uri("avares://BMachine.UI/Assets/Avatars/avatar_ink.png")))
        using (var output = File.Create(path))
            source.CopyTo(output);
        var before = SHA256.HashData(File.ReadAllBytes(path));
        try
        {
            var picker = new AvatarSelectionViewModel { PickCustomImageFunc = () => Task.FromResult<string?>(path) };
            await picker.UploadPhotoCommand.ExecuteAsync(null);
            Assert.Equal($"custom:{path}", picker.SelectedSource);
            Assert.Null(picker.SelectedAvatar);
            Assert.NotNull(picker.PreviewImage);
            var settings = (SettingsViewModel)RuntimeHelpers.GetUninitializedObject(typeof(SettingsViewModel));
            typeof(SettingsViewModel).GetMethod("OnAvatarSourceChanged", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(settings, new object[] { picker.SelectedSource });
            Assert.NotNull(settings.AvatarImage);
            var dashboard = (DashboardViewModel)RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
            typeof(DashboardViewModel).GetMethod("LoadAvatarImage", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(dashboard, new object[] { picker.SelectedSource });
            Assert.NotNull(dashboard.UserAvatar);
            Assert.Equal(before, SHA256.HashData(File.ReadAllBytes(path)));
        }
        finally { File.Delete(path); }
    }

    [AvaloniaFact]
    public void DashboardDefaultLegacyAndNewestPresetAllLoadOffline()
    {
        var vm = (DashboardViewModel)RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        var load = typeof(DashboardViewModel).GetMethod("LoadAvatarImage", BindingFlags.NonPublic | BindingFlags.Instance)!;
        foreach (var source in new[] { "default", "", "preset:avatar_01.png", "preset:avatar_32.png" })
        {
            load.Invoke(vm, new object[] { source });
            Assert.NotNull(vm.UserAvatar);
        }
    }
}
