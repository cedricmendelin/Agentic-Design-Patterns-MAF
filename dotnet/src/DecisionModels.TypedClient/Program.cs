using System.Globalization;
using System.Text.Json;
using AgenticDesignPatterns.Shared;
using DecisionModels.TypedClient;
using ElBruno.AI.Decisions.Foundry;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args is not (["ticket" or "compare"] or ["ticket", _]))
{
    Console.WriteLine("""
        DecisionModels.TypedClient ticket ["support request"]   One ticket, both models (4 requests)
        DecisionModels.TypedClient compare                      All labelled tickets, both models (160 requests)
        """);
    return;
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancellation.Cancel(); };

var settings = DecisionClients.LoadSettings(new ConfigurationBuilder()
    .AddUserSecrets(typeof(FoundrySettings).Assembly)
    .AddEnvironmentVariables().Build());
using var microsoft = DecisionClients.CreateMicrosoft(settings, out var provider);
using FoundryDecisionClient ownedProvider = provider;
using var openAI = DecisionClients.CreateOpenAI(settings);
(string Name, IDecisionClient Client)[] models =
[
    ($"OpenAI adapter ({settings.ResolveModelDeployment("openaiDecision")})", openAI),
    ($"Microsoft-Decision ({settings.ResolveModelDeployment("decision")})", microsoft)
];

if (args[0] == "ticket")
{
    var ticket = args.ElementAtOrDefault(1) ?? "I was charged twice. Please return the extra payment.";
    foreach (var (name, client) in models)
    {
        var decision = await new TicketDesk(client, new()).DecideAsync(ticket, cancellation.Token);
        Console.WriteLine($"{name}: {decision}");
    }

    return;
}

var tickets = ThresholdTest.LoadTickets(Path.Combine(AppContext.BaseDirectory, "tickets.json"));
var report = new Dictionary<string, object>();
foreach (var (name, client) in models)
{
    Console.WriteLine($"\n### {name}\n\n| Threshold | Automated | Wrong |\n| --- | --- | --- |");
    var results = await ThresholdTest.RunAsync(new TicketDesk(client, new()), tickets, cancellation.Token);
    var rows = ThresholdTest.Evaluate(results);
    foreach (var row in rows)
    {
        Console.WriteLine($"| {row.Threshold} | {row.Automated} of {results.Count} | {row.Wrong} |");
    }

    var median = ThresholdTest.MedianMilliseconds(results);
    Console.WriteLine($"\nMedian time per ticket: {median:F0} ms");
    report[name] = new { MedianMilliseconds = median, Rows = rows, Results = results };
}

await File.WriteAllTextAsync("threshold-results.json",
    JsonSerializer.Serialize(report, ThresholdTest.JsonOptions), cancellation.Token);
Console.WriteLine("\nSaved threshold-results.json");
