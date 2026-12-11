using System.Net;

namespace Mnemarr.Integration.Test;

/// <summary>What a browser may keep of the application: never the page that names the scripts (a new version would show hours late), always the scripts that carry a hash.</summary>
public sealed class FrontendCacheFixture : IClassFixture<FrontendFactory>
{
    private readonly FrontendFactory _factory;

    public FrontendCacheFixture(FrontendFactory factory)
    {
        _factory = factory;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/")]
    [InlineData("/index.html")]
    [InlineData("/machines")]
    public async Task should_make_the_browser_look_at_the_page_again_each_time(string path)
    {
        var response = await _factory.CreateBrowserClient().GetAsync(path, Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoCache.Should().BeTrue();
    }

    [Fact]
    public async Task should_let_the_browser_keep_a_script_whose_name_carries_its_hash_for_good()
    {
        var response = await _factory.CreateBrowserClient().GetAsync("/assets/index-AbC123.js", Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl!.MaxAge.Should().Be(TimeSpan.FromDays(365));
        response.Headers.CacheControl.ToString().Should().Contain("immutable");
    }

    [Fact]
    public async Task should_compress_a_script_for_a_browser_that_accepts_it_and_never_an_answer_of_the_api()
    {
        using var client = _factory.CreateBrowserClient();
        using var script = new HttpRequestMessage(HttpMethod.Get, "/assets/index-AbC123.js");
        script.Headers.AcceptEncoding.ParseAdd("gzip");
        using var health = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/session");
        health.Headers.AcceptEncoding.ParseAdd("gzip");

        var compressed = await client.SendAsync(script, Token);
        var plain = await client.SendAsync(health, Token);

        compressed.Content.Headers.ContentEncoding.Should().Contain("gzip");
        plain.Content.Headers.ContentType!.MediaType.Should().Contain("json", "it is a JSON answer of the API that is not compressed");
        plain.Content.Headers.ContentEncoding.Should().BeEmpty();
    }

    [Fact]
    public async Task should_let_the_browser_keep_the_icon_of_the_page_for_a_day()
    {
        var response = await _factory.CreateBrowserClient().GetAsync("/favicon.png", Token);

        response.Headers.CacheControl!.MaxAge.Should().Be(TimeSpan.FromDays(1));
    }
}
