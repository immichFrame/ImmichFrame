using System.Net;
using System.Text;
using ImmichFrame.Core.Api;
using NUnit.Framework;

namespace ImmichFrame.Core.Tests.Api;

[TestFixture]
public class ImmichApiV4CompatibilityTests
{
    [Test]
    public async Task SearchAssetsAsync_AcceptsImmichV4ResponseWithoutAlbumsOrFacets()
    {
        const string body = """
            {
              "assets": {
                "count": 1,
                "items": [
                  {
                    "checksum": "test-checksum",
                    "createdAt": "2026-01-01T00:00:00Z",
                    "duration": null,
                    "fileCreatedAt": "2026-01-01T00:00:00Z",
                    "fileModifiedAt": "2026-01-01T00:00:00Z",
                    "hasMetadata": true,
                    "height": 100,
                    "id": "8a1d4b8e-3c2f-4e7a-9b6d-1f2e3d4c5b6a",
                    "isArchived": false,
                    "isEdited": false,
                    "isFavorite": false,
                    "isOffline": false,
                    "isTrashed": false,
                    "localDateTime": "2026-01-01T00:00:00Z",
                    "originalFileName": "photo.jpg",
                    "originalPath": "/photo.jpg",
                    "ownerId": "0b7c6d5e-4f3a-4b2c-8d1e-9f8a7b6c5d4e",
                    "thumbhash": null,
                    "type": "IMAGE",
                    "updatedAt": "2026-01-01T00:00:00Z",
                    "visibility": "timeline",
                    "width": 100
                  }
                ],
                "nextCursor": null,
                "nextPage": null
              }
            }
            """;
        var api = new ImmichApi("http://immich.test", new HttpClient(new RecordingHandler(body)));

        var response = await api.SearchAssetsAsync(null, null, new MetadataSearchDto());

        Assert.That(response.Assets.Items.Single().Id,
            Is.EqualTo(Guid.Parse("8a1d4b8e-3c2f-4e7a-9b6d-1f2e3d4c5b6a")));
    }

    private sealed class RecordingHandler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
    }
}
