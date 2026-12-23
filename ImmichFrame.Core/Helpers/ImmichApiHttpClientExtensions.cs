using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;

namespace ImmichFrame.Core.Helpers;

public static class ImmichApiHttpClientExtensions
{
    public const string ImmichApiAccountClient = "ImmichApiAccountClient";

    public static IHttpClientBuilder AddImmichApiHttpClient(this IServiceCollection services)
    {
        services.AddTransient<RedirectLoggingHandler>();

        // HttpClient sends no User-Agent by default, which firewalls in front of Immich may block.
        var version = typeof(ImmichApiHttpClientExtensions).Assembly.GetName().Version?.ToString();
        var userAgent = new ProductInfoHeaderValue("ImmichFrame", version);

        return services.AddHttpClient(ImmichApiAccountClient, client => client.DefaultRequestHeaders.UserAgent.Add(userAgent))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .AddHttpMessageHandler<RedirectLoggingHandler>();
    }
}
