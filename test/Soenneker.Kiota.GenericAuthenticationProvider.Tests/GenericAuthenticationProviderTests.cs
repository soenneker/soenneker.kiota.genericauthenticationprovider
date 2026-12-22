using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Kiota.Abstractions;
using Soenneker.Tests.HostedUnit;

namespace Soenneker.Kiota.GenericAuthenticationProvider.Tests;

[ClassDataSource<Host>(Shared = SharedType.PerTestSession)]
public sealed class GenericAuthenticationProviderTests : HostedUnitTest
{
    public GenericAuthenticationProviderTests(Host host) : base(host)
    {
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async ValueTask Filtered_hosts_are_independent_of_the_caller(bool useList, CancellationToken cancellationToken)
    {
        string[] array = ["api.example.com", " ", "files.example.com"];
        IList<string> hosts = useList ? new List<string>(array) : array;
        var provider = new GenericAuthenticationProvider(headerValue: "test", allowedHosts: hosts);
        hosts[2] = "other.example.com";
        var request = new RequestInformation { URI = new System.Uri("https://files.example.com") };

        await provider.AuthenticateRequestAsync(request, cancellationToken: cancellationToken);
        await Assert.That(request.Headers.ContainsKey("Authorization")).IsTrue();

        request.URI = new System.Uri("https://other.example.com");
        await provider.AuthenticateRequestAsync(request, cancellationToken: cancellationToken);
        await Assert.That(request.Headers.ContainsKey("Authorization")).IsFalse();
    }

    [Test]
    public async ValueTask Repeated_authentication_replaces_stale_headers_and_keeps_original_hosts(CancellationToken cancellationToken)
    {
        string[] hosts = ["api.example.com"];
        var headers = new Dictionary<string, string> { ["authorization"] = "override" };
        var provider = new GenericAuthenticationProvider(headerValue: "initial", additionalHeaders: headers, allowedHosts: hosts);
        headers["authorization"] = "changed";
        hosts[0] = "other.example.com";
        var request = new RequestInformation { URI = new System.Uri("https://api.example.com/path") };
        request.Headers.Add("Authorization", "stale");

        await provider.AuthenticateRequestAsync(request, cancellationToken: cancellationToken);
        await provider.AuthenticateRequestAsync(request, cancellationToken: cancellationToken);
        string[] values = request.Headers["Authorization"].ToArray();
        await Assert.That(values.Length).IsEqualTo(2);
        await Assert.That(values.Contains("initial")).IsTrue();
        await Assert.That(values.Contains("override")).IsTrue();

        request.URI = new System.Uri("https://other.example.com/path");
        await provider.AuthenticateRequestAsync(request, cancellationToken: cancellationToken);
        await Assert.That(request.Headers.ContainsKey("Authorization")).IsFalse();
    }

    [Test]
    public async ValueTask Explicit_allowlist_prevents_header_leaks(CancellationToken cancellationToken)
    {
        var provider = new GenericAuthenticationProvider("X-Api-Key", "secret",
            new Dictionary<string, string> { ["Api-Version"] = "1" },
            new[] { "api.example.com" });
        var request = new RequestInformation { URI = new System.Uri("https://api.example.com/v1") };

        await provider.AuthenticateRequestAsync(request, cancellationToken: cancellationToken);
        await Assert.That(request.Headers.ContainsKey("X-Api-Key")).IsTrue();
        await Assert.That(request.Headers.ContainsKey("Api-Version")).IsTrue();

        request.URI = new System.Uri("https://attacker.example/v1");
        await provider.AuthenticateRequestAsync(request, cancellationToken: cancellationToken);
        await Assert.That(request.Headers.ContainsKey("X-Api-Key")).IsFalse();
        await Assert.That(request.Headers.ContainsKey("Api-Version")).IsFalse();
    }

    [Test]
    public async ValueTask Compatibility_mode_pins_the_first_https_host(CancellationToken cancellationToken)
    {
        var provider = new GenericAuthenticationProvider(headerValue: "secret");
        var request = new RequestInformation { URI = new System.Uri("https://first.example/v1") };

        await provider.AuthenticateRequestAsync(request, cancellationToken: cancellationToken);
        request.URI = new System.Uri("https://second.example/v1");
        await provider.AuthenticateRequestAsync(request, cancellationToken: cancellationToken);

        await Assert.That(request.Headers.ContainsKey("Authorization")).IsFalse();
    }
}
