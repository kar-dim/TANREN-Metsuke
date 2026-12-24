using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Avalonia.Headless;
using TANREN_Metsuke.Services;
using TANREN_Metsuke.ViewModels;
using Xunit;

namespace TANREN_Metsuke.Tests;

// the server runs only while the Sync page is open, but must not cut off a phone in the middle of a transfer
[Trait("Category", "TlsIntegration")]
public sealed class SyncPageTests
{
    private static async Task RunOnUiThread(Func<Task> test)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(UiTestApplication));
        await session.Dispatch(async () => { await test(); return true; }, CancellationToken.None);
    }

    private static SyncViewModel Page(TestData data, Func<Task> onSyncCompleted) =>
        new(() => data.Workouts, onSyncCompleted, () => [new LanAddress("127.0.0.1", "Test", true)]) { StopPollInterval = TimeSpan.FromMilliseconds(20) };

    private static HttpClient Phone(SyncServer server)
    {
        var client = new HttpClient(new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true });
        client.BaseAddress = new Uri($"https://127.0.0.1:{server.Port}");
        client.DefaultRequestHeaders.Authorization = AuthenticationHeaderValue.Parse(server.AuthorizationHeader);
        return client;
    }

    [Fact]
    public Task ServerListensOnlyWhileThePageIsOpenAndUsesANewTokenEachTime() => RunOnUiThread(async () =>
    {
        using var data = new TestData();
        using var page = Page(data, () => Task.CompletedTask);
        Assert.Null(page.Server);
        await page.SetPageOpenAsync(true);
        Assert.True(page.IsReady, page.StatusText);
        Assert.NotNull(page.QrBitmap);
        var first = page.Server!;
        await page.SetPageOpenAsync(false);
        Assert.Null(page.Server);
        Assert.False(page.IsReady);
        Assert.Null(page.QrBitmap);
        using var phone = Phone(first);
        await Assert.ThrowsAsync<HttpRequestException>(() => phone.GetAsync("/ping"));

        await page.SetPageOpenAsync(true);
        Assert.NotEqual(first.AuthorizationHeader, page.Server!.AuthorizationHeader);
    });

    [Fact]
    public Task ClosingThePageLetsARunningTransferFinishAndReload() => RunOnUiThread(async () =>
    {
        using var data = new TestData();
        var reloaded = new TaskCompletionSource();
        using var page = Page(data, () => { reloaded.SetResult(); return Task.CompletedTask; });
        await page.SetPageOpenAsync(true);
        var server = page.Server!;
        server.CompletionRetryWindow = TimeSpan.Zero;
        using var phone = Phone(server);
        async Task<JsonElement> Post(string path, string body)
        {
            using var response = await phone.PostAsync(path, new StringContent(body, Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        }

        var json = TestData.Workout("2026-10-06");
        var manifest = await Post("/sync/manifest", JsonSerializer.Serialize(new { protocolVersion = 2, complete = true, files = new[] { TestData.Metadata("2026-10-06.json", json) } }));
        var id = manifest.GetProperty("sessionId").GetString();

        var closing = page.SetPageOpenAsync(false);
        await Task.Delay(200); // ten polls
        Assert.False(closing.IsCompleted);
        Assert.Same(server, page.Server);

        // coming back during the transfer keeps the same server and QR code
        await page.SetPageOpenAsync(true);
        await closing.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Same(server, page.Server);
        closing = page.SetPageOpenAsync(false);

        await Post("/sync/upload", $"{{\"sessionId\":\"{id}\",\"filename\":\"2026-10-06.json\",\"content\":{json}}}");
        await Post("/sync/complete", JsonSerializer.Serialize(new { sessionId = id }));
        await closing.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Null(page.Server);
        await reloaded.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Single(new JsonWorkoutRepository(data.Workouts).LoadAll());
    });
}
