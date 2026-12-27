using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BMachine.UI.ViewModels;

/// <summary>Status live AI Agent dan toast singkat di pill idle Dynamic Island.</summary>
public partial class DynamicIslandViewModel
{
    [ObservableProperty] private bool _agentActive;
    [ObservableProperty] private string _agentTitle = "";
    [ObservableProperty] private string _agentDetail = "";
    [ObservableProperty] private int _agentProgress = -1;
    [ObservableProperty] private string _agentToastTitle = "";
    [ObservableProperty] private string _agentToastBody = "";
    private CancellationTokenSource? _agentToastCts;

    public bool HasAgentActivity => AgentActive && !string.IsNullOrWhiteSpace(AgentTitle);
    public bool HasAgentToast => !string.IsNullOrWhiteSpace(AgentToastTitle) || !string.IsNullOrWhiteSpace(AgentToastBody);

    public string AgentSubtitle
    {
        get
        {
            var parts = new List<string>(2);
            if (!string.IsNullOrWhiteSpace(AgentDetail)) parts.Add(AgentDetail.Trim());
            if (AgentProgress >= 0) parts.Add($"{Math.Clamp(AgentProgress, 0, 100)}%");
            return string.Join(" · ", parts);
        }
    }

    public string PillPrimaryText => HasAgentToast ? AgentToastTitle : HasAgentActivity ? AgentTitle : ClockText;
    public string PillSecondaryText => HasAgentToast ? AgentToastBody : HasAgentActivity ? AgentSubtitle : DateText;

    partial void OnAgentActiveChanged(bool value) => NotifyAgentPillChanged();
    partial void OnAgentTitleChanged(string value) => NotifyAgentPillChanged();
    partial void OnAgentDetailChanged(string value) => NotifyAgentPillChanged();
    partial void OnAgentProgressChanged(int value) => NotifyAgentPillChanged();
    partial void OnAgentToastTitleChanged(string value) => NotifyAgentPillChanged();
    partial void OnAgentToastBodyChanged(string value) => NotifyAgentPillChanged();
    partial void OnClockTextChanged(string value) => NotifyAgentPillChanged();
    partial void OnDateTextChanged(string value) => NotifyAgentPillChanged();

    private void NotifyAgentPillChanged()
    {
        OnPropertyChanged(nameof(HasAgentActivity));
        OnPropertyChanged(nameof(AgentSubtitle));
        OnPropertyChanged(nameof(PillPrimaryText));
        OnPropertyChanged(nameof(PillSecondaryText));
    }

    public void SetAgentActivity(string title, string? detail = null, int? progress = null)
    {
        if (string.IsNullOrWhiteSpace(title)) return;
        AgentTitle = title.Trim();
        AgentDetail = detail?.Trim() ?? "";
        AgentProgress = progress.HasValue ? Math.Clamp(progress.Value, 0, 100) : -1;
        AgentActive = true;
        if (IsLine) IsLine = false;
    }

    public void ClearAgentActivity()
    {
        AgentActive = false;
        AgentTitle = "";
        AgentDetail = "";
        AgentProgress = -1;
    }

    public void ShowAgentToast(string title, string body, int durationMs = 4000)
    {
        var cleanTitle = string.IsNullOrWhiteSpace(title) ? "AI Agent" : title.Trim();
        var cleanBody = body?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(cleanBody)) return;
        AgentToastTitle = cleanTitle;
        AgentToastBody = cleanBody;
        if (IsLine) IsLine = false;

        _agentToastCts?.Cancel();
        var cts = new CancellationTokenSource();
        _agentToastCts = cts;
        _ = ClearAgentToastLaterAsync(cts, Math.Max(500, durationMs));
    }

    private async Task ClearAgentToastLaterAsync(CancellationTokenSource cts, int durationMs)
    {
        try
        {
            await Task.Delay(durationMs, cts.Token).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                if (!ReferenceEquals(_agentToastCts, cts)) return;
                AgentToastTitle = "";
                AgentToastBody = "";
            });
        }
        catch (OperationCanceledException) { /* Replaced by a newer toast. */ }
    }

    public void AddQuickNote(string text)
    {
        var clean = text?.Trim();
        if (!string.IsNullOrEmpty(clean)) QuickNotes.Add(clean);
    }
}
