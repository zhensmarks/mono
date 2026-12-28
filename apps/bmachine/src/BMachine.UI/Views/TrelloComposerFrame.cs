using System;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;

namespace BMachine.UI.Views;

// A visual frame only: commands, draft, attachments and keyboard handling stay native.
public sealed class TrelloComposerFrame : Border
{
    protected override Type StyleKeyOverride => typeof(Border);
    public TrelloComposerFrame()
    {
        Classes.Add("beamComposer");
        Styles.Add(new StyleInclude(new Uri("avares://BMachine.UI/"))
        {
            Source = new Uri("avares://BMachine.UI/Styles/TrelloComposer.axaml")
        });
    }
}
