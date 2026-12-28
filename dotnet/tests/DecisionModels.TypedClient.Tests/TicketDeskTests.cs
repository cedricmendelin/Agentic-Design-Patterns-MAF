using Microsoft.Extensions.AI;
using Xunit;

namespace DecisionModels.TypedClient.Tests;

public sealed class TicketDeskTests
{
    [Theory]
    [InlineData("Billing", 0.8, 0.5, NextStep.RefundReview)]
    [InlineData("Billing", 0.8, 0.49, NextStep.DraftResponse)]
    [InlineData("Billing", 0.79, 0.9, NextStep.HumanReview)]
    [InlineData("Unclear", 0.99, 0.1, NextStep.HumanReview)]
    public async Task DecideAsync_AppliesThresholds(string team, double probability, double refund, NextStep expected)
    {
        using var client = new FakeDecisionClient(team, probability, refund);

        var decision = await new TicketDesk(client, new()).DecideAsync("ticket");

        Assert.Equal(expected, decision.NextStep);
        Assert.Equal(probability, decision.TeamProbability);
    }

    [Fact]
    public async Task DecideAsync_SendsUnansweredTicketToPerson()
    {
        using var client = new FakeDecisionClient("Billing", 0.99, refund: null);

        var decision = await new TicketDesk(client, new()).DecideAsync("ticket");

        Assert.Equal(new TicketDecision(NextStep.HumanReview, null, 0), decision);
    }

    [Fact]
    public async Task DecideAsync_PropagatesProviderErrors()
    {
        using var client = new FakeDecisionClient("Billing", 0.99, 0.1) { Error = new HttpRequestException("503") };

        await Assert.ThrowsAsync<HttpRequestException>(() => new TicketDesk(client, new()).DecideAsync("ticket"));
    }

    [Fact]
    public async Task DecideAsync_AsksAllQuestionsInOneCall()
    {
        using var client = new FakeDecisionClient("Billing", 0.99, 0.1);

        await new TicketDesk(client, new()).DecideAsync("ticket");

        Assert.Equal([3], client.QuestionsPerCall);
    }

    [Fact]
    public void Evaluate_CountsAutomatedAndWrongTickets()
    {
        TicketResult[] results =
        [
            new("right", Team.Billing, Team.Billing, 0.95, 10),
            new("wrong", Team.Account, Team.Technical, 0.85, 20),
            new("unclear", Team.Unclear, Team.Unclear, 0.99, 30),
            new("unanswered", Team.Billing, null, 0, 40)
        ];

        var rows = ThresholdTest.Evaluate(results);

        Assert.Equal(new ThresholdRow(0.8, 2, 1), rows.Single(r => r.Threshold == 0.8));
        Assert.Equal(new ThresholdRow(0.9, 1, 0), rows.Single(r => r.Threshold == 0.9));
        Assert.Equal(25, ThresholdTest.MedianMilliseconds(results));
    }

    [Fact]
    public void Tickets_CoverEveryTeamEqually()
    {
        var tickets = ThresholdTest.LoadTickets(Path.Combine(AppContext.BaseDirectory, "tickets.json"));

        Assert.Equal(40, tickets.Select(t => t.Text).Distinct().Count());
        Assert.All(Enum.GetValues<Team>(), team => Assert.Equal(10, tickets.Count(t => t.Team == team)));
    }

    private sealed class FakeDecisionClient(string team, double probability, double? refund) : IDecisionClient
    {
        public List<int> QuestionsPerCall { get; } = [];
        public Exception? Error { get; init; }

        public Task<DecisionResponse> GetDecisionAsync(
            DecisionRequest request, DecisionOptions? options = null, CancellationToken cancellationToken = default)
        {
            if (Error is not null)
            {
                throw Error;
            }

            QuestionsPerCall.Add(request.Questions.Count);
            return Task.FromResult(new DecisionResponse([.. request.Questions.Select(Answer)]));
        }

        private DecisionAnswer Answer(DecisionQuestion question) => question switch
        {
            ChoiceDecisionQuestion choice => new ChoiceDecisionAnswer(choice.Id, team,
                [.. choice.Candidates.Select(c => new DecisionProbability(
                    c.Id, c.Id == team ? probability : (1 - probability) / (choice.Candidates.Count - 1)))]),
            BinaryDecisionQuestion binary when refund is { } value => new BinaryDecisionAnswer(binary.Id, value),
            ScoreDecisionQuestion score => new ScoreDecisionAnswer(score.Id, 1,
                [.. score.Levels.Select((l, i) => new DecisionProbability(l.Id, i == 1 ? 1 : 0))]),
            _ => new UnansweredDecisionAnswer(question.Id, question.Kind)
        };

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() { }
    }
}
