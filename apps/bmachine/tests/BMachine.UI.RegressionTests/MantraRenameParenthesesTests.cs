using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class MantraRenameParenthesesTests
{
    [Theory]
    [InlineData("(1).jpg", "1.jpg")]
    [InlineData("Abeng (final) (2).PSD", "Abeng final 2.PSD")]
    [InlineData("((12)).jpeg", "12.jpeg")]
    public void RemoveParenthesesKeepsContentsAndExtension(string original, string expected)
    {
        var vm = new MantraNamaViewModel();
        vm.AddFiles(new[] { original });
        vm.RemoveParentheses();
        Assert.Equal(expected, Assert.Single(vm.PreviewList).NewName);
    }
}
