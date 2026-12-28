using System.Collections.ObjectModel;
using BMachine.SDK;
using BMachine.UI.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;

namespace BMachine.UI.ViewModels;

public partial class RevisionCardListViewModel : BaseTrelloListViewModel, CommunityToolkit.Mvvm.Messaging.IRecipient<BMachine.UI.Messages.AppFocusChangedMessage>
{
    public RevisionCardListViewModel(IDatabase database, INotificationService? notificationService = null)
        : base(database, notificationService)
    {
         _ = LoadAccentColor();
         // Register once
         WeakReferenceMessenger.Default.RegisterAll(this);
    }

    protected override string ColorSettingKey => "Settings.Color.Revision";
    
    // Design-time constructor
    public RevisionCardListViewModel() : base()
    {
        Cards = new ObservableCollection<TrelloCard>
        {
            new TrelloCard { Name = "Revision Mockup", Description = "Sample Revision", LabelsText = "FIX", IsExpanded = true }
        };
    }

    // Timer for Auto-Refresh
    private Avalonia.Threading.DispatcherTimer? _timer;

    public void StartAutoRefresh(bool refreshNow = true)
    {
        if (refreshNow) RefreshCommand.Execute(null);
        if (_timer == null)
        {
            _timer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
            _timer.Tick += async (s, e) => {
                if (!IsRefreshing)
                {
                    var listId = await _database.GetAsync<string>("Trello.RevisionListId");
                    if (!string.IsNullOrEmpty(listId) && await CheckForUpdates(listId))
                    {
                        RefreshCommand.Execute(null);
                    }
                }
            };
        }
        _timer.Start();
    }

    public void Receive(BMachine.UI.Messages.AppFocusChangedMessage message)
    {
         if (_timer == null) return;
         if (message.Value) _timer.Start();
         else _timer.Stop();
    }

    [RelayCommand]
    private async Task Refresh()
    {
        bool isFirstLoad = Cards.Count == 0;
        
        // Always show loading indicator
        IsRefreshing = true;
        
        if (isFirstLoad) 
        {
             StatusMessage = L("trellolistmsg.loading", "Loading cards…");
        }
        else
        {
             StatusMessage = L("trellolistmsg.refreshing", "Refreshing cards…");
        }
        
        try 
        {
            var apiKey = await _database.GetAsync<string>("Trello.ApiKey");
            var token = await _database.GetAsync<string>("Trello.Token");
            var listId = await _database.GetAsync<string>("Trello.RevisionListId");

            if (string.IsNullOrEmpty(apiKey) || string.IsNullOrEmpty(token) || string.IsNullOrEmpty(listId))
            {
                StatusMessage = L("trellolistmsg.configMissing", "Trello is not fully configured. Check your settings.");
                IsRefreshing = false;
                return;
            }

            var cards = await FetchCards(listId, apiKey, token);
            UpdateCardsCollection(cards);
            
            StatusMessage = CountMessage("trellolistmsg.cardsLoaded", "{0} card loaded", "{0} cards loaded", Cards.Count, "{0} kartu dimuat");
        }
        catch (Exception ex)
        {
            StatusMessage = L("trellolistmsg.error", "Could not load cards: {0}", ex.Message);
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    public override void RequestRefresh() => RefreshCommand.Execute(null);


    private static string L(string key, string fallback, params object?[] args)
    {
        var language = global::BMachine.UI.Services.LocalizationRuntime.Current;
        return language is null
            ? string.Format(System.Globalization.CultureInfo.GetCultureInfo("en-US"), fallback, args)
            : language.Format(key, args);
    }

    private static string CountMessage(string key, string oneFallback, string otherFallback, int count, string indonesianFallback)
    {
        var language = global::BMachine.UI.Services.LocalizationRuntime.Current;
        if (language is null)
        {
            var fallback = count == 1 ? oneFallback : otherFallback;
            return string.Format(System.Globalization.CultureInfo.GetCultureInfo("en-US"), fallback, count);
        }
        var category = language.CurrentLanguage.Name == "id-ID" ? "other" : count == 1 ? "one" : "other";
        return language.Format($"{key}.{category}", count);
    }
}
