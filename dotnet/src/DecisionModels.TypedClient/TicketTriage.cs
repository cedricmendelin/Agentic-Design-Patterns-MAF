using System.ComponentModel;
using Microsoft.Extensions.AI;

namespace DecisionModels.TypedClient;

public enum Team
{
    [Description("Charges, invoices, payments, and refunds.")]
    Billing,

    [Description("Software errors, bugs, failed integrations, and outages.")]
    Technical,

    [Description("Sign-in, password, and account-access problems.")]
    Account,

    [Description("Insufficient evidence, several equally important problems, or outside these teams.")]
    Unclear
}

/// <param name="RefundRequested">Probability that the customer asks for money back.</param>
/// <param name="Severity">Expected zero-based severity level, so it can fall between two levels.</param>
public sealed record TicketTriage(Team Team, double RefundRequested, double Severity)
{
    public static DecisionDefinition<TicketTriage> Definition { get; } =
        DecisionDefinition<TicketTriage>.Create(builder =>
        {
            builder.Choice(t => t.Team,
                "Which team should handle this support request? Select the primary problem.");
            builder.BinaryProbability(t => t.RefundRequested,
                "Does the customer ask for money to be returned or a refund?");
            builder.ExpectedScore(t => t.Severity,
            [
                new("cosmetic", "No functionality lost."),
                new("minor", "Isolated inconvenience with a workaround."),
                new("major", "Important functionality blocked for one customer."),
                new("critical", "Widespread outage affecting many customers.")
            ], "How severe is the reported issue? Use only stated impact.");
        });
}
