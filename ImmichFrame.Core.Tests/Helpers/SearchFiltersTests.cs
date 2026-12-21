using ImmichFrame.Core.Api;
using ImmichFrame.Core.Helpers;
using ImmichFrame.Core.Interfaces;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace ImmichFrame.Core.Tests.Helpers;

[TestFixture]
public class SearchFiltersTests
{
    [Test]
    public void ForAccount_SerializesTakenAtWithTimezone()
    {
        var settings = new Mock<IAccountSettings>();
        settings.SetupGet(s => s.ImagesFromDate).Returns(new DateTime(2026, 1, 1));

        var filter = SearchFilters.ForAccount(settings.Object, Array.Empty<Guid>());
        var json = JsonConvert.SerializeObject(new RandomSearchDto { Filter = filter });
        Console.WriteLine(json);

        using var reader = new JsonTextReader(new StringReader(json))
        {
            DateParseHandling = DateParseHandling.None
        };
        var takenAt = JObject.Load(reader).SelectToken("filter.takenAt.gt")?.Value<string>();
        Assert.That(takenAt, Does.Match(@"T\d{2}:\d{2}:\d{2}(?:\.\d+)?(?:Z|[+-]\d{2}:\d{2})$"));
    }
}
