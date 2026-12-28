using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DecisionModels.TypedClient;

public sealed record LabelledTicket(string Text, Team Team);

public sealed record TicketResult(string Text, Team Expected, Team? Actual, double Probability, double Milliseconds);

/// <param name="Automated">Tickets that skip the human, because the team is clear enough.</param>
/// <param name="Wrong">Automated tickets that went to the wrong team.</param>
public sealed record ThresholdRow(double Threshold, int Automated, int Wrong);

public static class ThresholdTest
{
    public static JsonSerializerOptions JsonOptions { get; } = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static IReadOnlyList<double> Thresholds { get; } = [0.5, 0.6, 0.7, 0.8, 0.9, 0.95, 0.99];

    public static IReadOnlyList<LabelledTicket> LoadTickets(string path) =>
        JsonSerializer.Deserialize<LabelledTicket[]>(File.ReadAllText(path), JsonOptions)
        ?? throw new InvalidOperationException($"No tickets found in {path}.");

    public static async Task<IReadOnlyList<TicketResult>> RunAsync(
        TicketDesk desk, IEnumerable<LabelledTicket> tickets, CancellationToken cancellationToken = default)
    {
        var results = new List<TicketResult>();
        foreach (var ticket in tickets)
        {
            var started = Stopwatch.GetTimestamp();
            var decision = await desk.DecideAsync(ticket.Text, cancellationToken);
            results.Add(new(ticket.Text, ticket.Team, decision.Triage?.Team, decision.TeamProbability,
                Stopwatch.GetElapsedTime(started).TotalMilliseconds));
        }

        return results;
    }

    public static IReadOnlyList<ThresholdRow> Evaluate(IReadOnlyCollection<TicketResult> results) =>
    [
        .. Thresholds.Select(threshold =>
        {
            var automated = results
                .Where(r => r.Actual is not (null or Team.Unclear) && r.Probability >= threshold)
                .ToArray();
            return new ThresholdRow(threshold, automated.Length, automated.Count(r => r.Actual != r.Expected));
        })
    ];

    public static double MedianMilliseconds(IReadOnlyCollection<TicketResult> results)
    {
        var sorted = results.Select(r => r.Milliseconds).Order().ToArray();
        return sorted.Length == 0 ? 0
            : (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
    }
}
