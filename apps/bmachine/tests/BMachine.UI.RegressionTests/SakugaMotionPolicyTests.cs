using Avalonia;
using BMachine.UI.Services;
using Xunit;

namespace BMachine.UI.RegressionTests;
public class SakugaMotionPolicyTests
{
    [Theory]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, null, true)]
    public void ExplicitOrOperatingSystemReductionWins(bool explicitReduction, bool? animationsEnabled, bool expected)
        => Assert.Equal(expected, SakugaMotionPolicy.IsReduced(explicitReduction, () => animationsEnabled));

    [Fact]
    public void UnavailableNativeApiFailsSafe()
        => Assert.True(SakugaMotionPolicy.IsReduced(false, () => throw new EntryPointNotFoundException()));

    [Fact]
    public void ExplicitReductionDoesNotQueryNativeApi()
        => Assert.True(SakugaMotionPolicy.IsReduced(true, () => throw new InvalidOperationException("must not query")));

    [Fact]
    public void NativeWindowsQueryIsSafeAndReturnsPolicy()
        => Assert.IsType<bool>(SakugaMotionPolicy.IsReduced(false));
}
