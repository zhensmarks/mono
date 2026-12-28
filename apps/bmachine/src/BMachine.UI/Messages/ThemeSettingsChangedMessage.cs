using CommunityToolkit.Mvvm.Messaging.Messages;

namespace BMachine.UI.Messages;

public class ThemeSettingsChangedMessage
{
    public string? DarkBackgroundColor { get; }
    public string? LightBackgroundColor { get; }

    public ThemeSettingsChangedMessage(string? darkBg, string? lightBg)
    {
        DarkBackgroundColor = darkBg;
        LightBackgroundColor = lightBg;
    }
}


/// <summary>Request the main application services to switch theme and persist it.</summary>
public sealed class ToggleThemeRequestMessage
{
    private readonly System.Threading.Tasks.TaskCompletionSource<bool> _completion =
        new(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
    public System.Threading.Tasks.Task Completion => _completion.Task;
    public void Complete() => _completion.TrySetResult(true);
    public void Fail(Exception error) => _completion.TrySetException(error);
}
