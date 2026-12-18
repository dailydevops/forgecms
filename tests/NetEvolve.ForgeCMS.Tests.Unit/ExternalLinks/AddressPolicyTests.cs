namespace NetEvolve.ForgeCMS.Tests.Unit.ExternalLinks;

using System.Net;
using NetEvolve.ForgeCMS.ExternalLinks;

public class AddressPolicyTests
{
    // One row per blocked IPv4 range: its first and its last address.
    [Test]
    [Arguments("0.0.0.0", "0.255.255.255")]
    [Arguments("10.0.0.0", "10.255.255.255")]
    [Arguments("100.64.0.0", "100.127.255.255")]
    [Arguments("127.0.0.0", "127.255.255.255")]
    [Arguments("169.254.0.0", "169.254.255.255")]
    [Arguments("172.16.0.0", "172.31.255.255")]
    [Arguments("192.0.0.0", "192.0.0.255")]
    [Arguments("192.0.2.0", "192.0.2.255")]
    [Arguments("192.88.99.0", "192.88.99.255")]
    [Arguments("192.168.0.0", "192.168.255.255")]
    [Arguments("198.18.0.0", "198.19.255.255")]
    [Arguments("198.51.100.0", "198.51.100.255")]
    [Arguments("203.0.113.0", "203.0.113.255")]
    [Arguments("224.0.0.0", "239.255.255.255")]
    [Arguments("240.0.0.0", "255.255.255.255")]
    [Arguments("168.63.129.16", "168.63.129.16")]
    public async Task BlockedIPv4Range_IsRefused_FromFirstToLastAddress(string first, string last)
    {
        _ = await Assert.That(AddressPolicy.IsPublic(IPAddress.Parse(first))).IsFalse();
        _ = await Assert.That(AddressPolicy.IsPublic(IPAddress.Parse(last))).IsFalse();
    }

    // The addresses right outside the blocked ranges are public.
    [Test]
    [Arguments("1.1.1.1")]
    [Arguments("8.8.8.8")]
    [Arguments("9.255.255.255")]
    [Arguments("11.0.0.0")]
    [Arguments("100.63.255.255")]
    [Arguments("100.128.0.0")]
    [Arguments("126.255.255.255")]
    [Arguments("128.0.0.0")]
    [Arguments("169.253.255.255")]
    [Arguments("169.255.0.0")]
    [Arguments("172.15.255.255")]
    [Arguments("172.32.0.0")]
    [Arguments("192.0.1.0")]
    [Arguments("192.88.98.255")]
    [Arguments("192.88.100.0")]
    [Arguments("192.167.255.255")]
    [Arguments("192.169.0.0")]
    [Arguments("198.17.255.255")]
    [Arguments("198.20.0.0")]
    [Arguments("198.51.99.255")]
    [Arguments("198.51.101.0")]
    [Arguments("203.0.112.255")]
    [Arguments("203.0.114.0")]
    [Arguments("223.255.255.255")]
    [Arguments("168.63.129.15")]
    [Arguments("168.63.129.17")]
    public async Task PublicIPv4_IsAllowed(string address) =>
        await Assert.That(AddressPolicy.IsPublic(IPAddress.Parse(address))).IsTrue();

    [Test]
    [Arguments("::")]
    [Arguments("::1")]
    [Arguments("fe80::1")]
    [Arguments("fc00::1")]
    [Arguments("fd12:3456::1")]
    [Arguments("ff02::1")]
    [Arguments("1fff::1")]
    [Arguments("4000::1")]
    [Arguments("64:ff9b::808:808")]
    [Arguments("2001::1")]
    [Arguments("2001:1ff:ffff::1")]
    [Arguments("2001:db8::1")]
    [Arguments("2001:db8:ffff::1")]
    [Arguments("2002::1")]
    [Arguments("2002:7f00:1::1")]
    [Arguments("3fff::1")]
    [Arguments("3fff:fff:ffff::1")]
    public async Task NonPublicIPv6_IsRefused(string address) =>
        await Assert.That(AddressPolicy.IsPublic(IPAddress.Parse(address))).IsFalse();

    [Test]
    [Arguments("2606:4700:4700::1111")]
    [Arguments("2a00:1450::1")]
    [Arguments("2000::1")]
    [Arguments("2001:200::1")]
    [Arguments("2001:db9::1")]
    [Arguments("2003::1")]
    [Arguments("3ffe::1")]
    [Arguments("3fff:1000::1")]
    public async Task PublicIPv6_InsideTheGlobalRange_IsAllowed(string address) =>
        await Assert.That(AddressPolicy.IsPublic(IPAddress.Parse(address))).IsTrue();

    [Test]
    [Arguments("::ffff:127.0.0.1")]
    [Arguments("::ffff:10.0.0.1")]
    [Arguments("::ffff:169.254.169.254")]
    [Arguments("::ffff:168.63.129.16")]
    [Arguments("::ffff:192.168.1.1")]
    public async Task IPv4MappedIPv6_IsJudgedAsIPv4_AndRefused(string address) =>
        await Assert.That(AddressPolicy.IsPublic(IPAddress.Parse(address))).IsFalse();

    [Test]
    public async Task IPv4MappedIPv6_OfAPublicAddress_IsAllowed() =>
        await Assert.That(AddressPolicy.IsPublic(IPAddress.Parse("::ffff:8.8.8.8"))).IsTrue();
}
