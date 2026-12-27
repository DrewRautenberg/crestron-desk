using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Desk;
using Xunit;

public class HomeAssistantTests
{
    private static readonly Scene[] Scenes =
    {
        new Scene("Home", "scene.home"),
        new Scene("Away", "scene.away"),
        new Scene("Chill", "scene.chill"),
    };

    /// <summary>Answers requests from a function and records them.</summary>
    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _answer;
        public readonly List<(HttpRequestMessage Request, string Body)> Requests = new List<(HttpRequestMessage, string)>();
        public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) { _answer = answer; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            string body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancel);
            Requests.Add((request, body));
            return _answer(request);
        }
    }

    private static HttpResponseMessage Reply(HttpStatusCode code, string json = "{}") =>
        new HttpResponseMessage(code) { Content = new StringContent(json) };

    private static string SceneState(string when) => $"{{\"entity_id\":\"scene.x\",\"state\":\"{when}\"}}";

    private static HomeAssistant Make(FakeHandler handler, string token = "secret") =>
        new HomeAssistant("http://ha.test:8123", Scenes, token, handler);

    [Fact]
    public async Task Activating_a_scene_posts_it_with_the_token()
    {
        var handler = new FakeHandler(_ => Reply(HttpStatusCode.OK, "[]"));
        var ha = Make(handler);

        Assert.True(await ha.ActivateSceneAsync(3));

        var (request, body) = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("http://ha.test:8123/api/services/scene/turn_on", request.RequestUri.ToString());
        Assert.Equal("Bearer", request.Headers.Authorization.Scheme);
        Assert.Equal("secret", request.Headers.Authorization.Parameter);
        Assert.Equal("{\"entity_id\":\"scene.chill\"}", body);
        Assert.True(ha.IsOnline);
        Assert.Equal(3, ha.ActiveScene);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public async Task A_scene_that_does_not_exist_sends_nothing(int scene)
    {
        var handler = new FakeHandler(_ => Reply(HttpStatusCode.OK));
        Assert.False(await Make(handler).ActivateSceneAsync(scene));
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task Without_a_token_nothing_is_sent_and_the_panel_is_told_why(string token)
    {
        var handler = new FakeHandler(_ => Reply(HttpStatusCode.OK));
        var ha = Make(handler, token);

        Assert.False(await ha.ActivateSceneAsync(1));
        await ha.RefreshAsync();

        Assert.Empty(handler.Requests);
        Assert.False(ha.IsOnline);
        Assert.Equal(HomeAssistant.NoTokenStatus, ha.Status);
    }

    [Fact]
    public async Task A_rejected_token_is_reported()
    {
        var ha = Make(new FakeHandler(_ => Reply(HttpStatusCode.Unauthorized)));

        Assert.False(await ha.ActivateSceneAsync(1));
        Assert.False(ha.IsOnline);
        Assert.Equal("Home Assistant rejected the token", ha.Status);

        await ha.RefreshAsync();
        Assert.Equal("Home Assistant rejected the token", ha.Status);
    }

    [Fact]
    public async Task An_unreachable_server_is_reported_without_throwing()
    {
        var ha = Make(new FakeHandler(_ => throw new HttpRequestException("connection refused")));

        Assert.False(await ha.ActivateSceneAsync(1));
        Assert.StartsWith("Can't reach Home Assistant", ha.Status);

        await ha.RefreshAsync();
        Assert.False(ha.IsOnline);
    }

    [Fact]
    public async Task Refresh_finds_the_scene_activated_last()
    {
        var states = new Dictionary<string, string>
        {
            ["scene.home"] = "2026-12-26T02:55:31.650822+00:00",
            ["scene.away"] = "2026-12-26T18:18:36.494710+00:00",   // latest
            ["scene.chill"] = "2026-12-26T00:16:10+00:00",
        };
        var handler = new FakeHandler(r => Reply(HttpStatusCode.OK, SceneState(states[r.RequestUri.Segments[^1]])));
        var ha = Make(handler);

        await ha.RefreshAsync();

        Assert.True(ha.IsOnline);
        Assert.Equal("Connected", ha.Status);
        Assert.Equal(2, ha.ActiveScene);
        Assert.All(handler.Requests, r => Assert.Equal(HttpMethod.Get, r.Request.Method));
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task Scenes_never_activated_light_nothing()
    {
        var ha = Make(new FakeHandler(_ => Reply(HttpStatusCode.OK, SceneState("unknown"))));
        await ha.RefreshAsync();
        Assert.True(ha.IsOnline);
        Assert.Equal(0, ha.ActiveScene);
    }

    [Fact]
    public async Task A_scene_missing_from_home_assistant_is_named_but_the_rest_still_work()
    {
        var ha = Make(new FakeHandler(r => r.RequestUri.ToString().EndsWith("scene.away")
            ? Reply(HttpStatusCode.NotFound)
            : Reply(HttpStatusCode.OK, SceneState("2026-12-26T00:00:00+00:00"))));

        await ha.RefreshAsync();

        Assert.True(ha.IsOnline);
        Assert.Equal("Not in Home Assistant: scene.away", ha.Status);
        Assert.Equal(1, ha.ActiveScene);
    }

    [Fact]
    public async Task Changed_is_raised_only_when_something_changes()
    {
        var ha = Make(new FakeHandler(_ => Reply(HttpStatusCode.OK, SceneState("unknown"))));
        int raised = 0;
        ha.Changed += () => raised++;

        await ha.RefreshAsync();
        await ha.RefreshAsync();

        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task The_token_never_appears_in_the_status()
    {
        var ha = Make(new FakeHandler(_ => Reply(HttpStatusCode.InternalServerError)), token: "abc.def.ghi");
        await ha.RefreshAsync();
        Assert.DoesNotContain("abc.def.ghi", ha.Status);
        Assert.Equal("Home Assistant replied 500 Internal Server Error", ha.Status);
    }
}
