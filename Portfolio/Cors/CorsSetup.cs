using Microsoft.AspNetCore.Cors.Infrastructure;

namespace Portfolio.WebApi.Cors
{
    public static class CorsSetup
    {
        public const string FrontendPolicy = "Frontend";
        public const string AllowedOriginsKey = "Cors:AllowedOrigins";

        /// <summary>
        /// Registers the policy that lets the frontend call the API with cookies, from the
        /// origins in Cors:AllowedOrigins. An empty list allows no other origin.
        /// </summary>
        public static IServiceCollection AddFrontendCors(this IServiceCollection services)
        {
            services.AddCors();

            // Configured through IOptions so the settings are read at first use, after tests
            // have added their own configuration.
            services
                .AddOptions<CorsOptions>()
                .Configure<IConfiguration>(
                    (options, configuration) =>
                    {
                        var origins =
                            configuration.GetSection(AllowedOriginsKey).Get<string[]>() ?? [];

                        options.AddPolicy(
                            FrontendPolicy,
                            policy =>
                                policy
                                    // Browsers send an origin without a trailing slash, and an
                                    // origin must match exactly.
                                    .WithOrigins(
                                        origins.Select(origin => origin.TrimEnd('/')).ToArray()
                                    )
                                    .AllowAnyMethod()
                                    .AllowAnyHeader()
                                    .AllowCredentials()
                                    // Lets the frontend read when a rate-limited request can be retried.
                                    .WithExposedHeaders("Retry-After")
                        );
                    }
                );

            return services;
        }
    }
}
