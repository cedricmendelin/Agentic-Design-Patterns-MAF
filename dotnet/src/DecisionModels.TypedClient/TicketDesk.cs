using Microsoft.Extensions.AI;

namespace DecisionModels.TypedClient;

public enum NextStep { HumanReview, RefundReview, DraftResponse }

/// <summary>Thresholds belong to one model. Measure them again when the model changes.</summary>
public sealed record TriageThresholds(double Team = 0.8, double Refund = 0.5);

public sealed record TicketDecision(NextStep NextStep, TicketTriage? Triage, double TeamProbability);

public sealed class TicketDesk(IDecisionClient client, TriageThresholds thresholds)
{
    public async Task<TicketDecision> DecideAsync(string ticket, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ticket);
        try
        {
            var response = await client.GetDecisionAsync(
                ticket, TicketTriage.Definition, cancellationToken: cancellationToken);
            var probability = response.GetChoiceDistribution(t => t.Team)[response.Result.Team];
            return new(ApplyPolicy(response.Result, probability, thresholds), response.Result, probability);
        }
        catch (DecisionUnansweredException)
        {
            // No answer is not a low probability. A person takes over.
            return new(NextStep.HumanReview, null, 0);
        }
    }

    public static NextStep ApplyPolicy(TicketTriage triage, double teamProbability, TriageThresholds thresholds) =>
        triage.Team == Team.Unclear || teamProbability < thresholds.Team ? NextStep.HumanReview
        : triage.RefundRequested >= thresholds.Refund ? NextStep.RefundReview
        : NextStep.DraftResponse;
}
