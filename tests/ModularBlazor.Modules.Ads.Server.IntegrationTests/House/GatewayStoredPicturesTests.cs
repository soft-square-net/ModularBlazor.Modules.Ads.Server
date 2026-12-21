using System.Net;
using Microsoft.Extensions.Options;
using ModularBlazor.Modules.Ads.Server.Infrastructure.House;
using ModularBlazor.Modules.Ads.Server.UseCases;
using Shouldly;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.IntegrationTests.House;

/// <summary>Fetching a creative's picture from Storage's public address through the gateway: pictures only, within the size limit.</summary>
public class GatewayStoredPicturesTests
{
    private const string Path = "/api/storage/public/acme/0190-ab/dates.png";
    private CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<Uri> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Add(request.RequestUri!);
            return Task.FromResult(answer(request));
        }
    }

    private static GatewayStoredPictures Pictures(Stub stub, string? baseUrl = "https://api.example.com/", int maxBytes = 1000) =>
        new(new HttpClient(stub), Options.Create(new AdsOptions { Media = new MediaOptions { ApiBaseUrl = baseUrl, MaxBytes = maxBytes } }));

    private static HttpResponseMessage Ok(string type, byte[] bytes)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        response.Content.Headers.ContentType = new(type);
        return response;
    }

    [Fact]
    public async Task A_picture_is_fetched_from_the_gateway_at_the_public_storage_path()
    {
        var stub = new Stub(_ => Ok("image/png", [1, 2, 3]));
        var picture = await Pictures(stub).FetchAsync(Path, Ct);
        picture.ShouldNotBeNull();
        picture.ContentType.ShouldBe("image/png");
        picture.Content.ShouldBe([1, 2, 3]);
        stub.Asked.Single().ToString().ShouldBe("https://api.example.com" + Path);
    }

    [Theory]
    [InlineData("image/svg+xml")]
    [InlineData("text/html")]
    [InlineData("application/octet-stream")]
    public async Task Only_picture_types_are_passed_on(string type) =>
        (await Pictures(new Stub(_ => Ok(type, [1, 2, 3]))).FetchAsync(Path, Ct)).ShouldBeNull();

    [Fact]
    public async Task A_picture_over_the_limit_an_error_and_an_empty_answer_are_not_passed_on()
    {
        (await Pictures(new Stub(_ => Ok("image/png", new byte[1001]))).FetchAsync(Path, Ct)).ShouldBeNull();
        (await Pictures(new Stub(_ => Ok("image/png", new byte[1000]))).FetchAsync(Path, Ct)).ShouldNotBeNull();
        (await Pictures(new Stub(_ => new HttpResponseMessage(HttpStatusCode.NotFound))).FetchAsync(Path, Ct)).ShouldBeNull();
        (await Pictures(new Stub(_ => Ok("image/png", []))).FetchAsync(Path, Ct)).ShouldBeNull();
        (await Pictures(new Stub(_ => throw new HttpRequestException("down"))).FetchAsync(Path, Ct)).ShouldBeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a url")]
    [InlineData("ftp://example.com")]
    public async Task Without_a_gateway_address_nothing_is_fetched(string? baseUrl)
    {
        var stub = new Stub(_ => Ok("image/png", [1]));
        var pictures = Pictures(stub, baseUrl);
        pictures.Available.ShouldBeFalse();
        (await pictures.FetchAsync(Path, Ct)).ShouldBeNull();
        stub.Asked.ShouldBeEmpty();
    }
}
