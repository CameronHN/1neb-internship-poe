using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace Portfolio.WebApi.ReverseProxy
{
    public static class ReverseProxySetup
    {
        public const string TrustedProxiesKey = "ReverseProxy:TrustedProxies";

        /// <summary>
        /// Uses the caller's IP address and scheme from X-Forwarded-For and X-Forwarded-Proto
        /// when the request comes from a proxy listed in ReverseProxy:TrustedProxies. Anyone can
        /// send these headers, so they are ignored from every other address, and from all of
        /// them while the list is empty. Must run before anything that reads the IP or scheme.
        /// </summary>
        public static WebApplication UseTrustedProxies(this WebApplication app)
        {
            var trustedProxies =
                app.Configuration.GetSection(TrustedProxiesKey).Get<string[]>() ?? [];

            // The middleware trusts every sender when both of its lists are empty, so it must
            // not be added without at least one proxy.
            if (trustedProxies.Length > 0)
            {
                app.UseForwardedHeaders(CreateOptions(trustedProxies));
            }

            return app;
        }

        /// <summary>
        /// Trusts exactly the given IP addresses and CIDR ranges. Throws when one is invalid, so
        /// a typing mistake stops the app from starting instead of switching the feature off.
        /// A range that covers every address (0.0.0.0/0) is invalid too: it would let any
        /// client choose its own IP address and avoid the rate limits.
        /// </summary>
        public static ForwardedHeadersOptions CreateOptions(IEnumerable<string> trustedProxies)
        {
            var options = new ForwardedHeadersOptions
            {
                ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
                // No fixed number of proxies: the middleware reads the addresses from the last
                // one back and stops at the first that is not trusted, which is the client.
                ForwardLimit = null,
            };

            // Loopback is trusted by default. Only trust what is configured.
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();

            foreach (var trustedProxy in trustedProxies)
            {
                if (IPAddress.TryParse(trustedProxy, out var address))
                {
                    options.KnownProxies.Add(address);
                }
                else if (
                    System.Net.IPNetwork.TryParse(trustedProxy, out var network)
                    && network.PrefixLength > 0
                )
                {
                    options.KnownIPNetworks.Add(network);
                }
                else
                {
                    throw new InvalidOperationException(
                        $"{TrustedProxiesKey} contains '{trustedProxy}'. Use an IP address (10.0.0.5) or "
                            + "a CIDR range (10.0.0.0/24) that does not cover every address."
                    );
                }
            }

            return options;
        }
    }
}
