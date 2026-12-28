using System.ClientModel;
using AgenticDesignPatterns.Shared;
using ElBruno.AI.Decisions;
using ElBruno.AI.Decisions.Foundry;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using OpenAI;
using IDecisionClient = Microsoft.Extensions.AI.IDecisionClient;

namespace DecisionModels.TypedClient;

public static class DecisionClients
{
    public static FoundrySettings LoadSettings(IConfiguration configuration) => new()
    {
        ProjectEndpoint = Required(configuration, "Foundry:ProjectEndpoint"),
        ApiKey = Required(configuration, "Foundry:ApiKey"),
        ModelDeployment = "",
        ModelDeployments = configuration.GetSection("Foundry:ModelDeployments")
            .Get<Dictionary<string, string>>() ?? []
    };

    /// <summary>gpt-6-luna through the official adapter. All questions travel in one request.</summary>
    public static IDecisionClient CreateOpenAI(FoundrySettings settings)
    {
        var openAI = new OpenAIClient(
            new ApiKeyCredential(settings.ApiKey),
            new OpenAIClientOptions { Endpoint = settings.OpenAIEndpoint });
        return openAI.GetDecisionsClient()
            .AsIDecisionClient(settings.ResolveModelDeployment("openaiDecision"));
    }

    /// <summary>
    /// Microsoft-Decision through the community SDK. The adapter sends one request per question.
    /// Disposing the adapter does not dispose <paramref name="provider"/>.
    /// </summary>
    public static IDecisionClient CreateMicrosoft(FoundrySettings settings, out FoundryDecisionClient provider)
    {
        provider = new FoundryDecisionClient(new FoundryDecisionOptions
        {
            Endpoint = new Uri(new Uri(settings.ProjectEndpoint).GetLeftPart(UriPartial.Authority)),
            Model = settings.ResolveModelDeployment("decision"),
            ApiKey = settings.ApiKey
        });
        return provider.AsIDecisionClient();
    }

    private static string Required(IConfiguration configuration, string key) =>
        configuration[key] is { Length: > 0 } value ? value
            : throw new InvalidOperationException($"Configure {key} in the Shared user-secrets.");
}
