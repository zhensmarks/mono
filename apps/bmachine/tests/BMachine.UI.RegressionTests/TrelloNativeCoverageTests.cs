using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using BMachine.UI.Models;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class TrelloNativeCoverageTests
{
    [AvaloniaTheory]
    [InlineData("Editing")][InlineData("Revision")][InlineData("Late")]
    public async Task ProductionCardsHaveSilentLockSeamsAndRealContextMenu(string kind)
    {
        var db=new FakeDatabase(); var theme=await TestLicensedSakuga.CreateThemeAsync(db);
        await theme.SetApplicationStyleAsync("Sakuga",false);
        Application.Current!.Resources["SakugaMotion"]="Off";
        Application.Current.Resources["BoolToColorConverter"]=new BMachine.UI.Converters.BoolToColorConverter();
        BaseTrelloListViewModel vm=kind switch {"Revision"=>new RevisionCardListViewModel(db),"Late"=>new LateCardListViewModel(db),_=>new EditingCardListViewModel(db)};
        Control view=kind switch {"Revision"=>new RevisionCardListView(),"Late"=>new LateCardListView(),_=>new EditingCardListView()};
        var card=new TrelloCard {Id="synthetic-card",Name="Synthetic gyp ÅÉ card",Pos=1000}; vm.Cards.Add(card); view.DataContext=vm;
        var w=new Window {Content=view,Width=420,Height=300};
        w.Styles.Add(new StyleInclude(new Uri("avares://BMachine.UI/")){Source=new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml")});
        try {
            w.Show(); SettingsSidebarResizeTests.Flush(w);
            var surface=Assert.Single(view.GetVisualDescendants().OfType<Border>(),b=>b.Name=="CardContainer");
            var seam=Assert.Single(surface.GetVisualDescendants().OfType<Control>(),c=>c.Name=="Part_LockSeams");
            Assert.True(seam.IsVisible); Assert.False(seam.IsHitTestVisible);
            Assert.True(seam.Bounds.Width>100, $"seam {seam.Bounds}; view {view.Bounds}; main {view.FindControl<Grid>("Part_MainContent")?.Bounds}; panels {string.Join(";",view.GetVisualDescendants().OfType<Border>().Where(b=>b.Name?.StartsWith("Part_")==true).Select(b=>$"{b.Name}: visible={b.IsVisible}, {b.Bounds}, width={b.Width}"))}");
            Assert.Empty(AdornerLayer.GetAdornerLayer(surface)!.Children.OfType<SakugaFxHost>());
            var menu=Assert.IsType<ContextMenu>(typeof(UnifiedTrelloView).Assembly.GetType("BMachine.UI.Views.CardContextMenuHelper")!
                .GetMethod("OpenForCard",BindingFlags.Public|BindingFlags.Static)!.Invoke(null,new object[]{vm,card,surface}));
            SettingsSidebarResizeTests.Flush(w);
            Assert.True(menu.IsOpen);
            Assert.Equal(6,menu.Items.Count);
            Assert.IsType<Avalonia.Media.DrawingBrush>(menu.Background);
            menu.Close();
            await theme.SetApplicationStyleAsync("Default",false); Dispatcher.UIThread.RunJobs();
            Assert.False(seam.IsVisible); Assert.Same(card,vm.Cards[0]); Assert.Equal(1000,card.Pos);
        } finally {w.Close(); await theme.SetApplicationStyleAsync("Default",false);}
    }
}
