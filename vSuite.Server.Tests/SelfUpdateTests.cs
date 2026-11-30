using System.Net;
using vSuite.Server;

namespace vSuite.Server.Tests;

/// <summary>SelfUpdate's check against a pretend update site (a new app has only pre/ - vEncode 2026-11-30 couldn't update).</summary>
public class SelfUpdateTests
{
    sealed class Site : HttpMessageHandler
    {
        public readonly Dictionary<string, string> Files = new();
        public HttpStatusCode Broken = HttpStatusCode.OK;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (Broken != HttpStatusCode.OK) return Task.FromResult(new HttpResponseMessage(Broken));
            string path = request.RequestUri!.AbsolutePath;
            return Task.FromResult(Files.TryGetValue(path, out var body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    sealed class Settings : ISelfUpdateSettings { public bool UpdatePre { get; set; } public string UpdateTold { get; set; } }

    static string Latest(string v) => "{\"app\":\"vTest\",\"version\":\"" + v + "\",\"files\":{}}";

    static SelfUpdate Make(Site site, bool pre) => new(() => new Settings { UpdatePre = pre }, new HttpClient(site), "https://site.test/vtest/");

    [Fact]
    public async Task Only_a_pre_release_on_the_site_is_found_even_with_pre_releases_off()
    {
        var site = new Site(); site.Files["/vtest/pre/latest.json"] = Latest("0.1.7");
        foreach (bool pre in new[] { false, true })
        {
            var u = Make(site, pre);
            await u.CheckAsync("0.1.6");
            Assert.Null(u.Problem);
            Assert.Equal("0.1.7", u.Newest?.Version);
            Assert.True(u.Newest!.Prerelease);
            Assert.True(u.UpdateReady("0.1.6"));
        }
    }

    [Fact]
    public async Task A_release_wins_unless_pre_releases_are_wanted()
    {
        var site = new Site(); site.Files["/vtest/latest.json"] = Latest("1.0.0"); site.Files["/vtest/pre/latest.json"] = Latest("1.0.1");
        var off = Make(site, false); await off.CheckAsync("0.9.0");
        Assert.Equal("1.0.0", off.Newest?.Version);
        var on = Make(site, true); await on.CheckAsync("0.9.0");
        Assert.Equal("1.0.1", on.Newest?.Version);
    }

    [Fact]
    public async Task Nothing_on_the_site_or_a_broken_site_is_a_problem_not_a_crash()
    {
        var empty = Make(new Site(), false); await empty.CheckAsync("0.1.0");
        Assert.Null(empty.Newest);
        Assert.Null(empty.Problem);   // nothing released yet: nothing to say

        var site = new Site { Broken = HttpStatusCode.InternalServerError };
        var broken = Make(site, true); await broken.CheckAsync("0.1.0");
        Assert.Null(broken.Newest);
        Assert.NotNull(broken.Problem);
    }
}
