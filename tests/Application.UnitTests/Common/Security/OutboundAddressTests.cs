using System.Net;
using K7.Server.Application.Common.Security;

namespace K7.Server.Application.UnitTests.Common.Security;

[TestFixture]
public class OutboundAddressTests
{
    [TestCase("8.8.8.8", OutboundAddressClass.Public)]
    [TestCase("172.32.0.1", OutboundAddressClass.Public)]
    [TestCase("100.128.0.1", OutboundAddressClass.Public)]
    [TestCase("2606:4700::1111", OutboundAddressClass.Public)]
    [TestCase("::ffff:8.8.8.8", OutboundAddressClass.Public)]
    [TestCase("64:ff9b::808:808", OutboundAddressClass.Public)]
    [TestCase("127.0.0.1", OutboundAddressClass.Local)]
    [TestCase("127.9.9.9", OutboundAddressClass.Local)]
    [TestCase("10.0.0.1", OutboundAddressClass.Local)]
    [TestCase("172.18.0.4", OutboundAddressClass.Local)]
    [TestCase("192.168.1.20", OutboundAddressClass.Local)]
    [TestCase("100.64.0.1", OutboundAddressClass.Local)]
    [TestCase("::1", OutboundAddressClass.Local)]
    [TestCase("fd12:3456::1", OutboundAddressClass.Local)]
    [TestCase("::ffff:127.0.0.1", OutboundAddressClass.Local)]
    [TestCase("64:ff9b::a00:1", OutboundAddressClass.Local)]
    [TestCase("2002:c0a8:0101::1", OutboundAddressClass.Local)]
    [TestCase("0.0.0.0", OutboundAddressClass.Blocked)]
    [TestCase("169.254.169.254", OutboundAddressClass.Blocked)]
    [TestCase("::ffff:169.254.169.254", OutboundAddressClass.Blocked)]
    [TestCase("64:ff9b::a9fe:a9fe", OutboundAddressClass.Blocked)]
    [TestCase("100.100.100.200", OutboundAddressClass.Blocked)]
    [TestCase("168.63.129.16", OutboundAddressClass.Blocked)]
    [TestCase("fd00:ec2::254", OutboundAddressClass.Blocked)]
    [TestCase("fe80::1", OutboundAddressClass.Blocked)]
    [TestCase("fe80::1%3", OutboundAddressClass.Blocked)]
    [TestCase("224.0.0.1", OutboundAddressClass.Blocked)]
    [TestCase("255.255.255.255", OutboundAddressClass.Blocked)]
    [TestCase("::", OutboundAddressClass.Blocked)]
    [TestCase("::7f00:1", OutboundAddressClass.Blocked)]
    [TestCase("ff02::1", OutboundAddressClass.Blocked)]
    public void Classify_ShouldSortAddress(string address, OutboundAddressClass expected) =>
        OutboundAddress.Classify(IPAddress.Parse(address)).Should().Be(expected);

    [TestCase("8.8.8.8", false, true)]
    [TestCase("192.168.1.20", false, false)]
    [TestCase("192.168.1.20", true, true)]
    [TestCase("169.254.169.254", true, false)]
    public void IsAllowed_ShouldOpenOnlyTheLocalNetwork_WhenAsked(string address, bool allowLocal, bool expected) =>
        OutboundAddress.IsAllowed(IPAddress.Parse(address), allowLocal).Should().Be(expected);
}
