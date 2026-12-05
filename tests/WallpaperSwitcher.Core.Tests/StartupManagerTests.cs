using Microsoft.Win32;
using WallpaperSwitcher.Core;

namespace WallpaperSwitcher.Core.Tests;

public class StartupManagerTests
{
    private const string ValueName = "WallpaperSwitcher";
    private const string OldCommand = @"""D:\WallpaperSwitcher-v1.0.0\bin\WallpaperSwitcher.exe"" --minimized";
    private const string CurrentCommand = @"""D:\WallpaperSwitcher-v2.0.0\bin\WallpaperSwitcher.exe"" --minimized";

    private string _keyPath = string.Empty;

    [SetUp]
    public void SetUp()
    {
        // A throwaway key keeps these tests away from the real Windows startup entries.
        _keyPath = $@"Software\WallpaperSwitcher.Tests-{Guid.NewGuid():N}";
        Registry.CurrentUser.CreateSubKey(_keyPath).Dispose();
    }

    [TearDown]
    public void TearDown()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_keyPath, throwOnMissingSubKey: false);
    }

    [TestCase(@"C:\Program Files\WallpaperSwitcher\WallpaperSwitcher.exe", true,
        ExpectedResult = @"""C:\Program Files\WallpaperSwitcher\WallpaperSwitcher.exe"" --minimized")]
    [TestCase(@"C:\Program Files\WallpaperSwitcher\WallpaperSwitcher.exe", false,
        ExpectedResult = @"""C:\Program Files\WallpaperSwitcher\WallpaperSwitcher.exe""")]
    public string BuildStartupCommand_QuotesExecutablePathAndAddsMinimizedWhenRequested(
        string executablePath,
        bool startMinimized)
    {
        return StartupManager.BuildStartupCommand(executablePath, startMinimized);
    }

    [Test]
    public void WriteRunValueIfChanged_WhenValueIsMissing_WritesCommand()
    {
        var changed = StartupManager.WriteRunValueIfChanged(_keyPath, ValueName, CurrentCommand);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(changed, Is.True);
            Assert.That(ReadValue(ValueName), Is.EqualTo(CurrentCommand));
        }
    }

    [Test]
    public void WriteRunValueIfChanged_WhenValuePointsToOldExecutable_OverwritesCommand()
    {
        WriteValue(ValueName, OldCommand);

        var changed = StartupManager.WriteRunValueIfChanged(_keyPath, ValueName, CurrentCommand);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(changed, Is.True);
            Assert.That(ReadValue(ValueName), Is.EqualTo(CurrentCommand));
        }
    }

    [Test]
    public void WriteRunValueIfChanged_WhenValueMatchesIgnoringCase_ReportsNoChange()
    {
        var storedCommand = CurrentCommand.ToUpperInvariant();
        WriteValue(ValueName, storedCommand);

        var changed = StartupManager.WriteRunValueIfChanged(_keyPath, ValueName, CurrentCommand);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(changed, Is.False);
            Assert.That(ReadValue(ValueName), Is.EqualTo(storedCommand));
        }
    }

    [Test]
    public void WriteRunValueIfChanged_WhenKeyDoesNotExist_ThrowsInvalidOperationException()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_keyPath);

        Assert.Throws<InvalidOperationException>(() =>
            StartupManager.WriteRunValueIfChanged(_keyPath, ValueName, CurrentCommand));
    }

    [Test]
    public void DeleteRunValueIfPresent_WhenValueExists_DeletesOnlyThatValue()
    {
        WriteValue(ValueName, OldCommand);
        WriteValue("OtherApp", "other.exe");

        var changed = StartupManager.DeleteRunValueIfPresent(_keyPath, ValueName);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(changed, Is.True);
            Assert.That(ReadValue(ValueName), Is.Null);
            Assert.That(ReadValue("OtherApp"), Is.EqualTo("other.exe"));
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void DeleteRunValueIfPresent_WhenValueIsMissing_ReportsNoChange(bool keyExists)
    {
        if (!keyExists)
        {
            Registry.CurrentUser.DeleteSubKeyTree(_keyPath);
        }

        var changed = StartupManager.DeleteRunValueIfPresent(_keyPath, ValueName);

        Assert.That(changed, Is.False);
    }

    private string? ReadValue(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(_keyPath);
        return key?.GetValue(name) as string;
    }

    private void WriteValue(string name, string value)
    {
        using var key = Registry.CurrentUser.OpenSubKey(_keyPath, writable: true)!;
        key.SetValue(name, value);
    }
}
