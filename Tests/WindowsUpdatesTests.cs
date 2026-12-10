using Xunit;

namespace ErgoWattControl.Tests;

/// <summary>The "Updates" notice when a recording starts: what counts as updating and what wins.</summary>
public class WindowsUpdatesTests
{
    [Theory]
    [InlineData(false, false, "None")]
    [InlineData(false, true, "RestartPending")]
    [InlineData(true, false, "Installing")]
    [InlineData(true, true, "Installing")] // installing disturbs the ride now
    public void Combine_InstallingWinsOverRestartPending(bool installing, bool restart, string expected) =>
        Assert.Equal(expected, WindowsUpdates.Combine(installing, restart).ToString());

    [Theory]
    [InlineData(@"C:\Program Files (x86)\Microsoft Visual Studio\Installer\setup.exe", true)]
    [InlineData(@"c:\program files (x86)\microsoft visual studio\installer\resources\app\setup.exe", true)]
    [InlineData(@"C:\Users\Rider\Downloads\setup.exe", false)]
    [InlineData(@"C:\Program Files\Microsoft Visual Studio\2022\Community\Common7\IDE\devenv.exe", false)]
    [InlineData(null, false)]
    public void OnlySetupFromTheVisualStudioInstallerFolderCounts(string? path, bool expected) =>
        Assert.Equal(expected, WindowsUpdates.IsVisualStudioInstaller(path));

    [Fact]
    public void Check_AnswersWithoutThrowing_OnThisPc() =>
        Assert.True(Enum.IsDefined(WindowsUpdates.Check()));
}
