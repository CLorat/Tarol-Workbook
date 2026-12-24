using Workbook.Language;

namespace Workbook.Hosting;

/// <summary>The AI that writes checklists (<see cref="ChecklistAi"/>), for the operations that use it.</summary>
public static class WorkbookAi
{
    /// <summary>Registers the AI client when <see cref="AiSettings"/> are complete; without it the operations answer that there is no AI.</summary>
    /// <param name="services">The host's services.</param>
    /// <param name="configuration">The host's configuration.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddChecklistAi(this IServiceCollection services, IConfiguration configuration)
    {
        if (AiSettings.From(configuration) is { } settings)
        {
            services.AddSingleton(settings);
            services.AddHttpClient<ChecklistAi>(c => c.Timeout = TimeSpan.FromMinutes(2));
        }
        return services;
    }
}
