namespace BMachine.UI.Models;

/// <summary>Only dashboard visibility is part of a workspace; never paths or credentials.</summary>
public sealed record WorkspacePreset(bool Batch, bool Locker, bool Point, bool Explorer, bool Master, bool Doc, bool Tone)
{
    public static WorkspacePreset Default { get; } = new(true, true, true, true, true, true, true);
}
