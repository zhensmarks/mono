using System.Collections.ObjectModel;
using BMachine.SDK;
using BMachine.UI.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;

namespace BMachine.UI.ViewModels;

public partial class EditingCardListViewModel : BaseTrelloListViewModel, CommunityToolkit.Mvvm.Messaging.IRecipient<BMachine.UI.Messages.AppFocusChangedMessage>
{
    public EditingCardListViewModel(IDatabase database, INotificationService? notificationService = null)
        : base(database, notificationService)
    {
         _ = LoadAccentColor();
         // Register once
         WeakReferenceMessenger.Default.RegisterAll(this);
    }

    protected override void CloseAllSidePanels()
    {
        base.CloseAllSidePanels();
        IsAddManualPanelOpen = false;
    }

    protected override string ColorSettingKey => "Settings.Color.Editing";
    
    // Design-time constructor
    public EditingCardListViewModel() : base()
    {
        Cards = new ObservableCollection<TrelloCard>
        {
            new TrelloCard { Name = "Design Mockup", Description = "Sample Description", LabelsText = "URGENT", IsExpanded = true },
            new TrelloCard { Name = "Implement API", DueDate = DateTime.Now.AddDays(1) }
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
                    // Optimization: Check for updates (Head-only) before full refresh
                    var listId = await _database.GetAsync<string>("Trello.EditingListId");
                    if (!string.IsNullOrEmpty(listId) && await CheckForUpdates(listId))
                    {
                         RefreshCommand.Execute(null);
                    }
                }
            };
        }
        _timer.Start();

        // Optimization: Pause when backgrounded
    }
    
    public void Receive(BMachine.UI.Messages.AppFocusChangedMessage message)
    {
         if (_timer == null) return;
         if (message.Value) 
         {
             _timer.Start();
         }
         else _timer.Stop();
    }

    // Cache manual cards to prevent flickering if fetch fails momentarily
    private List<TrelloCard>? _cachedManualCards;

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
            var listId = await _database.GetAsync<string>("Trello.EditingListId");

            if (string.IsNullOrEmpty(apiKey) || string.IsNullOrEmpty(token) || string.IsNullOrEmpty(listId))
            {
                StatusMessage = L("trellolistmsg.configMissing", "Trello is not fully configured. Check your settings.");
                IsRefreshing = false;
                return;
            }

            // 1. Fetch List Cards
            var listCards = await FetchCards(listId, apiKey, token);

            // 2. Fetch Manual Cards
            var manualIds = await _database.GetAsync<List<string>>("ManualCards.Editing") ?? new List<string>();
            var manualCards = new List<TrelloCard>();
            
            // Optimization: If we have cached cards, check if we really need to re-fetch all?
            // For now, always try fetch, but fallback to cache if fetch fails for specific ID?
            
            foreach (var mid in manualIds)
            {
                var mc = await FetchSingleCard(mid, apiKey, token);
                if (mc != null) 
                {
                    mc.IsManual = true;
                    manualCards.Add(mc);
                }
                else
                {
                    // Fetch failed (maybe deleted or network error).
                    // If network error, we might want to keep the old one?
                    // For now, if we have a cached version, use it but mark as 'Offline'?
                    if (_cachedManualCards != null)
                    {
                        var old = _cachedManualCards.FirstOrDefault(x => x.Id == mid);
                        if (old != null) manualCards.Add(old); // Keep existing
                    }
                }
            }
            
            _cachedManualCards = manualCards;

            // 3. Fetch ACC Cards
            var accIds = await _database.GetAsync<List<string>>("ManualCards.Acc") ?? new List<string>();
            var accCards = new List<TrelloCard>();
            
            foreach (var aid in accIds)
            {
                var ac = await FetchSingleCard(aid, apiKey, token);
                if (ac != null) 
                {
                    ac.IsAcc = true;
                    // Usually we don't set IsManual = true for ACC so it doesn't get unlink regular button
                    accCards.Add(ac);
                }
            }

            // 4. Merge
            var allCards = new List<TrelloCard>();
            // Exclude ACC cards from the main list so they don't duplicate/appear at the top 
            // when Trello API hasn't synced the move yet.
            foreach (var lc in listCards)
            {
                if (!accIds.Contains(lc.Id)) 
                {
                    allCards.Add(lc);
                }
            }
            
            // Avoid duplicates if card is already in list
            foreach(var mc in manualCards)
            {
                if (!allCards.Any(c => c.Id == mc.Id) && !accCards.Any(c => c.Id == mc.Id)) allCards.Add(mc);
            }

            // Add ACC at the bottom
            if (accCards.Any())
            {
                // Add Separator
                allCards.Add(new TrelloCard 
                { 
                    Id = "SEPARATOR", 
                    Name = "Menunggu ACC Marketing", 
                    IsSeparator = true 
                });
                
                foreach(var ac in accCards)
                {
                    if (!allCards.Any(c => c.Id == ac.Id && c.IsSeparator == false)) allCards.Add(ac);
                }
            }

            UpdateCardsCollection(allCards);
            
            StatusMessage = CountMessage("trellolistmsg.cardsLoaded", "{0} card loaded", "{0} cards loaded", Cards.Count(c => !c.IsSeparator), "{0} kartu dimuat");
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

    // --- Manual Card Logic ---

    [ObservableProperty] private bool _isAddManualPanelOpen;
    [ObservableProperty] private string _manualCardLinkInput = "";
    [ObservableProperty] private bool _isLoadingManualAdd;

    [RelayCommand]
    private void OpenAddManualPanel()
    {
        CloseAllSidePanels(); // Close check/move/comments/attachments
        IsAddManualPanelOpen = true;
        ManualCardLinkInput = "";
    }

    [RelayCommand]
    private void CloseAddManualPanel()
    {
        IsAddManualPanelOpen = false;
        ManualCardLinkInput = "";
    }

    [RelayCommand]
    private async Task ConfirmAddManualCard()
    {
        if (string.IsNullOrWhiteSpace(ManualCardLinkInput)) return;

        IsLoadingManualAdd = true;
        int addedCount = 0;
        int failedCount = 0;
        
        try
        {
            var apiKey = await _database.GetAsync<string>("Trello.ApiKey");
            var token = await _database.GetAsync<string>("Trello.Token");
            
            // Split by newlines and process each link
            var lines = ManualCardLinkInput.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var manualIds = await _database.GetAsync<List<string>>("ManualCards.Editing") ?? new List<string>();
            
            foreach (var line in lines)
            {
                var trimmedLine = line.Trim();
                if (string.IsNullOrEmpty(trimmedLine)) continue;
                
                // Parse ID from Link
                string cardId = ParseCardIdFromLink(trimmedLine);
                
                if (string.IsNullOrEmpty(cardId))
                {
                    failedCount++;
                    continue;
                }
                
                // Skip if already added
                if (manualIds.Contains(cardId)) continue;
                
                // Verify card exists
                var card = await FetchSingleCard(cardId, apiKey, token);
                if (card != null)
                {
                    manualIds.Add(card.Id);
                    addedCount++;
                }
                else
                {
                    failedCount++;
                }
            }
            
            // Save all at once
            if (addedCount > 0)
            {
                await _database.SetAsync("ManualCards.Editing", manualIds);
            }
            
            CloseAddManualPanel();
            await Refresh();
            
            if (failedCount > 0)
            {
                StatusMessage = L("trellolistmsg.manualAddedWithFailures", "Added {0} cards; {1} could not be added.", addedCount, failedCount);
            }
            else
            {
                StatusMessage = L("trellolistmsg.manualAdded", "Added {0} cards.", addedCount);
            }
        }
        catch (Exception ex)
        {
            StatusMessage = L("trellolistmsg.error", "Could not load cards: {0}", ex.Message);
        }
        finally
        {
            IsLoadingManualAdd = false;
        }
    }
    
    private string ParseCardIdFromLink(string input)
    {
        // Trello Link formats: https://trello.com/c/CARD_ID/slug?query...
        var parts = input.Split('/');
        
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i] == "c" && i + 1 < parts.Length)
            {
                return parts[i + 1];
            }
        }
        
        // Fallback: assume input IS the ID if short and alphanumeric
        if (input.Length < 30 && !input.Contains("http"))
        {
            return input;
        }
        
        return "";
    }

    [RelayCommand]
    private async Task RemoveManualCard(TrelloCard card)
    {
        if (card == null || !card.IsManual) return;
        
        try
        {
            var manualIds = await _database.GetAsync<List<string>>("ManualCards.Editing") ?? new List<string>();
            if (manualIds.Contains(card.Id))
            {
                manualIds.Remove(card.Id);
                await _database.SetAsync("ManualCards.Editing", manualIds);
                Cards.Remove(card);
                
                if (SelectedCard?.Id == card.Id)
                {
                    IsDetailPanelOpen = false;
                }
                
                StatusMessage = L("trellolistmsg.manualRemoved", "Manual card removed.");
            }
        }
        catch (Exception ex)
        {
            StatusMessage = L("trellolistmsg.removeError", "Could not remove the card: {0}", ex.Message);
        }
    }

    [RelayCommand]
    private async Task BatchUnlink()
    {
        var selectedManuals = Cards.Where(c => c.IsSelected && c.IsManual).ToList();
        if (!selectedManuals.Any()) return;

        try
        {
            var manualIds = await _database.GetAsync<List<string>>("ManualCards.Editing") ?? new List<string>();
            int removedCount = 0;

            foreach (var card in selectedManuals)
            {
                if (manualIds.Contains(card.Id))
                {
                    manualIds.Remove(card.Id);
                    Cards.Remove(card);
                    removedCount++;
                }
            }

            if (removedCount > 0)
            {
                await _database.SetAsync("ManualCards.Editing", manualIds);
                StatusMessage = L("trellolistmsg.manualUnlinked", "Unlinked {0} manual cards.", removedCount);
                // Clear selection if needed, or check if any selected remain
                HasSelectedCards = Cards.Any(c => c.IsSelected);
                HasSelectedManualCards = Cards.Any(c => c.IsSelected && c.IsManual);
            }
        }
        catch (Exception ex)
        {
            StatusMessage = L("trellolistmsg.batchUnlinkError", "Could not unlink the selected cards: {0}", ex.Message);
        }
    }

    protected override async Task BatchAcc()
    {
        var selectedRegulars = Cards.Where(c => c.IsSelected && !c.IsManual && !c.IsAcc).ToList();
        if (!selectedRegulars.Any()) return;

        try
        {
            var apiKey = await _database.GetAsync<string>("Trello.ApiKey");
            var token = await _database.GetAsync<string>("Trello.Token");
            var accBoardId = await _database.GetAsync<string>("Trello.AccBoardId");
            var accListId = await _database.GetAsync<string>("Trello.AccListId");

            if (string.IsNullOrEmpty(apiKey) || string.IsNullOrEmpty(token) || string.IsNullOrEmpty(accBoardId) || string.IsNullOrEmpty(accListId))
            {
                StatusMessage = L("trellolistmsg.accTargetMissing", "The Trello approval destination is not set up. Check your settings.");
                return;
            }

            var accIds = await _database.GetAsync<List<string>>("ManualCards.Acc") ?? new List<string>();
            int movedCount = 0;
            int failedCount = 0;

            using var client = BMachine.UI.Services.TrelloRequestSecurity.CreateApiClient(apiKey, token);

            foreach (var card in selectedRegulars)
            {
                var url = $"https://api.trello.com/1/cards/{card.Id}?idList={accListId}&idBoard={accBoardId}";
                var response = await client.PutAsync(url, null);
                
                if (response.IsSuccessStatusCode)
                {
                    if (!accIds.Contains(card.Id))
                    {
                        accIds.Add(card.Id);
                    }
                    card.IsSelected = false; // Reset checklist immediately on success
                    movedCount++;
                }
                else
                {
                    failedCount++;
                }
            }

            if (movedCount > 0)
            {
                await _database.SetAsync("ManualCards.Acc", accIds);
                StatusMessage = L("trellolistmsg.cardsSentToAcc", "Sent {0} cards to approval.", movedCount);
                await Refresh(); // Reload list to apply IsAcc
                
                // Track activity
                await LogActivity("Editing", "Batch ACC", $"{movedCount} cards sent to approval.");
            }
            if (failedCount > 0)
            {
                StatusMessage = L("trellolistmsg.cardsSentToAccWithFailures", "Sent {0} cards to approval; {1} failed.", movedCount, failedCount);
            }

            // Clear Selection
            HasSelectedCards = false;
        }
        catch (Exception ex)
        {
            StatusMessage = L("trellolistmsg.batchAccError", "Could not send cards for approval: {0}", ex.Message);
        }
    }

    private async Task<TrelloCard?> FetchSingleCard(string cardId, string apiKey, string token)
    {
        using var client = BMachine.UI.Services.TrelloRequestSecurity.CreateApiClient(apiKey, token);
        // Added cover + attachments to get cover image URL
        var url = $"https://api.trello.com/1/cards/{cardId}?fields=name,desc,due,labels,idMembers,badges,cover&checklists=all&attachments=true&attachment_fields=url,name";
        
        try 
        {
            var json = await client.GetStringAsync(url);
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var element = doc.RootElement;
            
            var card = new TrelloCard
            {
                Id = element.GetProperty("id").GetString() ?? "",
                Name = element.GetProperty("name").GetString() ?? "",
                Description = element.GetProperty("desc").GetString() ?? ""
            };
            
            if (element.TryGetProperty("due", out var dueProp) && dueProp.ValueKind != System.Text.Json.JsonValueKind.Null)
            {
                if (DateTime.TryParse(dueProp.GetString(), out var dt))
                {
                    card.DueDate = dt;
                    card.IsOverdue = dt < DateTime.Now; 
                }
            }

            // Parse Cover - Trello API: cover.idAttachment -> URL dari array attachments
            string coverAttachmentId = "";
            if (element.TryGetProperty("cover", out var coverProp))
            {
                if (coverProp.TryGetProperty("color", out var cColor) && cColor.ValueKind == System.Text.Json.JsonValueKind.String)
                {
                    string colorName = cColor.GetString() ?? "";
                    if (!string.IsNullOrEmpty(colorName))
                    {
                        card.CoverColor = colorName switch
                        {
                            "green" => "#4bce97",
                            "yellow" => "#e2b203",
                            "orange" => "#faa53d",
                            "red" => "#f87168",
                            "purple" => "#9f8fef",
                            "blue" => "#579dff",
                            "sky" => "#6cc3e0",
                            "lime" => "#94c748",
                            "pink" => "#e774bb",
                            "black" => "#8590a2",
                            _ => "#626f86"
                        };
                    }
                }
                
                // Ambil idAttachment dari cover
                if (coverProp.TryGetProperty("idAttachment", out var idAtt) && idAtt.ValueKind == System.Text.Json.JsonValueKind.String)
                {
                    coverAttachmentId = idAtt.GetString() ?? "";
                }
            }
            
            // Cari URL cover dari array attachments berdasarkan idAttachment
            if (!string.IsNullOrEmpty(coverAttachmentId) && element.TryGetProperty("attachments", out var attachments))
            {
                foreach (var att in attachments.EnumerateArray())
                {
                    if (att.TryGetProperty("id", out var attId) && attId.GetString() == coverAttachmentId)
                    {
                        if (att.TryGetProperty("url", out var attUrl) && attUrl.ValueKind == System.Text.Json.JsonValueKind.String)
                        {
                            card.CoverUrl = attUrl.GetString() ?? "";
                        }
                        if (att.TryGetProperty("name", out var attName) && attName.ValueKind == System.Text.Json.JsonValueKind.String)
                        {
                            card.CoverAttachmentName = attName.GetString() ?? "";
                        }
                        break;
                    }
                }
            }
            
            if (element.TryGetProperty("labels", out var labelsProp))
            {
                var lbls = new List<string>();
                foreach (var l in labelsProp.EnumerateArray())
                {
                        if(l.TryGetProperty("name", out var n)) lbls.Add(n.GetString() ?? "");
                }
                card.LabelsText = string.Join(", ", lbls.Where(x => !string.IsNullOrEmpty(x)));
            }

            // Checklists Parsing
            if (element.TryGetProperty("checklists", out var checklistsProp))
            {
                var names = new List<string>();
                int total = 0;
                int completed = 0;

                foreach(var cl in checklistsProp.EnumerateArray())
                {
                    if (cl.TryGetProperty("name", out var clName)) names.Add(clName.GetString() ?? "");
                    
                    if (cl.TryGetProperty("checkItems", out var items))
                    {
                        foreach(var item in items.EnumerateArray())
                        {
                            total++;
                            if (item.TryGetProperty("state", out var state) && state.GetString() == "complete")
                            {
                                completed++;
                            }
                        }
                    }
                }

            card.ChecklistNames = names;
                card.ChecklistTotal = total;
                card.ChecklistCompleted = completed;
                card.HasChecklist = names.Count > 0;
            }
            // Fallback to badges if checklists missing (shouldn't happen with checklists=all)
            else if (element.TryGetProperty("badges", out var badges))
            {
                if (badges.TryGetProperty("attachments", out var att)) card.AttachmentCount = att.GetInt32();
                if (badges.TryGetProperty("checkItems", out var checkItems) && checkItems.GetInt32() > 0) card.HasChecklist = true;
            }

            // Ensure badges attachments still parsed if outside checklists block
            if (element.TryGetProperty("badges", out var badges2))
            {
                    if (badges2.TryGetProperty("attachments", out var att)) card.AttachmentCount = att.GetInt32();
            }

            card.ChecklistOwnerName = await _database.GetAsync<string>("User.Name") ?? "USER";
            card.RefreshChecklistStatus(); // Update Tooltips
            return card;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Trello card fetch failed: {ex.GetType().Name}");
            return null; // Card not found/Error
        }
    }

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
