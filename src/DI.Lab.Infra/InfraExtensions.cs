using DI.Lab.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace DI.Lab.Infra;

public static class InfraExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Registra as estratégias (Strategies)
        services.AddKeyedScoped<ICoreService, ServiceA>("CallerA");
        services.AddKeyedScoped<ICoreService, ServiceB>("CallerB");

        // Factory transparente no DI usando a porta ICallerContext
        services.AddScoped<ICoreService>(sp =>
        {
            var caller = sp.GetRequiredService<CallerContext>();
            return sp.GetKeyedService<ICoreService>(caller.ClientId)
                   ?? throw new InvalidOperationException($"Caller not supported: {caller.ClientId}");
        });

        return services;
    }
}