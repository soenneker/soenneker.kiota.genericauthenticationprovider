using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Kiota.Abstractions;
using Microsoft.Kiota.Abstractions.Authentication;

namespace Soenneker.Kiota.GenericAuthenticationProvider;

public sealed class GenericAuthenticationProvider : IAuthenticationProvider
{
    private readonly string _headerName;
    private readonly (string Name, string Value)[] _additionalHeaders;
    private readonly string _headerValue;
    private readonly AllowedHostsValidator? _allowedHostsValidator;
    private readonly bool _allowInsecureHttp;
    private string? _pinnedHost;

    public GenericAuthenticationProvider(string headerName = "Authorization", string headerValue = "Bearer ",
        Dictionary<string, string>? additionalHeaders = null, IEnumerable<string>? allowedHosts = null, bool allowInsecureHttp = false)
    {
        _headerName = headerName;
        _additionalHeaders = additionalHeaders is { Count: > 0 } ? new (string, string)[additionalHeaders.Count] : [];
        if (additionalHeaders != null)
        {
            int i = 0;
            foreach ((string name, string value) in additionalHeaders)
                _additionalHeaders[i++] = (name, value);
        }
        _headerValue = headerValue;
        string[] hosts = allowedHosts switch
        {
            null => [],
            string[] array => CopyHosts(array),
            List<string> list when list.GetType() == typeof(List<string>) => CopyHosts(CollectionsMarshal.AsSpan(list)),
            _ => allowedHosts.Where(static host => !string.IsNullOrWhiteSpace(host)).ToArray()
        };
        _allowedHostsValidator = hosts.Length == 0 ? null : new AllowedHostsValidator(hosts);
        _allowInsecureHttp = allowInsecureHttp;
    }

    private static string[] CopyHosts(ReadOnlySpan<string> hosts)
    {
        if (hosts.IsEmpty) return [];
        if (hosts is [var onlyHost])
            return string.IsNullOrWhiteSpace(onlyHost) ? [] : [onlyHost];

        int count = 0;
        foreach (string host in hosts)
            if (!string.IsNullOrWhiteSpace(host))
                count++;

        if (count == hosts.Length)
            return hosts.ToArray();
        if (count == 0)
            return [];

        var copy = new string[count];
        int index = 0;
        foreach (string host in hosts)
            if (!string.IsNullOrWhiteSpace(host))
                copy[index++] = host;
        return copy;
    }

    /// <summary>
    /// Authenticates request Async for the generic authentication provider.
    /// </summary>
    /// <param name="request">request that defines the request to send.</param>
    /// <param name="additionalAuthenticationContext">additional Authentication Context to process.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>A task that completes when the authenticate request async operation is complete.</returns>
    public Task AuthenticateRequestAsync(RequestInformation request, Dictionary<string, object>? additionalAuthenticationContext = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        request.Headers.Remove(_headerName);

        foreach ((string header, _) in _additionalHeaders)
            request.Headers.Remove(header);

        Uri uri = request.URI;
        bool transportAllowed = uri.Scheme == Uri.UriSchemeHttps || _allowInsecureHttp && uri.Scheme == Uri.UriSchemeHttp;
        if (!transportAllowed || !IsHostAllowed(uri))
            return Task.CompletedTask;

        request.Headers.TryAdd(_headerName, _headerValue);

        foreach (var header in _additionalHeaders)
        {
            if (!request.Headers.TryAdd(header.Name, header.Value))
                request.Headers[header.Name] = [header.Value];
        }

        return Task.CompletedTask;
    }

    private bool IsHostAllowed(Uri uri)
    {
        if (_allowedHostsValidator is not null)
            return _allowedHostsValidator.IsUrlHostValid(uri);

        string host = uri.Host;
        string pinned = Volatile.Read(ref _pinnedHost) ?? Interlocked.CompareExchange(ref _pinnedHost, host, null) ?? host;
        return string.Equals(pinned, host, StringComparison.OrdinalIgnoreCase);
    }
}
