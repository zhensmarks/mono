using Avalonia.Controls;
using Avalonia.Controls.Templates;
using CommunityToolkit.Mvvm.ComponentModel;
using BMachine.UI.ViewModels;
using BMachine.UI.Services;
using System;

namespace BMachine.UI;

public class ViewLocator : IDataTemplate
{
    public Control? Build(object? data)
    {
        if (data is null)
            return null;

        var name = data.GetType().FullName!.Replace("ViewModel", "View");
        var type = Type.GetType(name);

        if (type != null)
        {
            return (Control)Activator.CreateInstance(type)!;
        }
        
        return new TextBlock
        {
            Text = LocalizationRuntime.Current?.FormatWithFallback("common.error.viewNotFound", "View not found: {0}", name)
                ?? $"View not found: {name}"
        };
    }

    public bool Match(object? data)
    {
        return data is ObservableObject;
    }
}
