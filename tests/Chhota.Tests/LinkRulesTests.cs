using Chhota.Links;

namespace Chhota.Tests;

public class LinkRulesTests
{
    [Theory]
    [InlineData("https://example.com/a?b=c")]
    [InlineData("  http://example.com  ")]
    public void Accepts_web_links(string url) =>
        Assert.Null(LinkRules.CheckUrl(url, "chhota.test", out _));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("example.com")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///etc/passwd")]
    [InlineData("https://bank.com@evil.com/")]
    [InlineData("https://CHHOTA.test/abc")]
    public void Rejects_unsafe_or_incomplete_links(string? url) =>
        Assert.NotNull(LinkRules.CheckUrl(url, "chhota.test", out _));

    [Fact]
    public void Rejects_links_over_the_limit() =>
        Assert.NotNull(LinkRules.CheckUrl("https://example.com/" + new string('a', 2048), "chhota.test", out _));

    [Theory]
    [InlineData("cv")]
    [InlineData("has space")]
    [InlineData("has.dot")]
    [InlineData("API")]
    [InlineData("abcdefg")] // would share the space of generated codes
    [InlineData("name\n")]
    public void Rejects_bad_aliases(string alias) => Assert.NotNull(LinkRules.CheckAlias(alias));

    [Theory]
    [InlineData("resume")]
    [InlineData("my-link")]
    [InlineData("portfolio_2026")]
    public void Accepts_good_aliases(string alias) => Assert.Null(LinkRules.CheckAlias(alias));
}
