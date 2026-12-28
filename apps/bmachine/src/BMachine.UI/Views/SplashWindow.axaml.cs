using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace BMachine.UI.Views;

public partial class SplashWindow : Window
{
    public SplashWindow()
    {
        InitializeComponent();
        bool sakuga = Avalonia.Application.Current?.Resources["SakugaEnabled"] is true;
        this.FindControl<Border>("StandardSplash")!.IsVisible = !sakuga;
        this.FindControl<Border>("SakugaSplash")!.IsVisible = sakuga;
    }
}
