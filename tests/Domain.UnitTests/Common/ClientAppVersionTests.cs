using K7.Server.Domain.Common;
using K7.Server.Domain.Enums;

namespace K7.Server.Domain.UnitTests.Common;

[TestFixture]
public class ClientAppVersionTests
{
    [TestCase(null, "1.18.0", true)]
    [TestCase("", "1.18.0", true)]
    [TestCase("1.17.9", "1.18.0", true)]
    [TestCase("1.9.0", "1.18.0", true)]
    [TestCase("1.17.0+abc", "1.18.0+def", true)]
    [TestCase("1.18.0", "1.18.0", false)]
    [TestCase("1.18", "1.18.0", false)]
    [TestCase("1.19.0", "1.18.0", false)]
    [TestCase("local", "1.18.0", false)]
    [TestCase("1.17.0", null, false)]
    public void IsOutdated_ShouldCompareWithTheServer_WhenVersionIsKnown(string? app, string? server, bool expected) =>
        ClientAppVersion.IsOutdated(app, server).Should().Be(expected);

    [TestCase("com.android.vending", DeviceInstallSource.GooglePlay)]
    [TestCase("com.amazon.venezia", DeviceInstallSource.AmazonAppstore)]
    [TestCase("com.google.android.packageinstaller", DeviceInstallSource.Sideload)]
    [TestCase("flatpak", DeviceInstallSource.Flatpak)]
    [TestCase("dev.imranr.obtainium", DeviceInstallSource.Other)]
    [TestCase(null, DeviceInstallSource.Unknown)]
    public void Classify_ShouldNameTheSource_WhenInstallerIsSent(string? raw, DeviceInstallSource expected) =>
        AppInstallSources.Classify(raw).Should().Be(expected);
}
