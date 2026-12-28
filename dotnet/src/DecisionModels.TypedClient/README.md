# Decision Models with IDecisionClient

A variant of [DecisionModels](../DecisionModels/README.md) on the official `IDecisionClient` of
Microsoft.Extensions.AI 11.1.0. The interface is **experimental** and can change. The original demo
keeps the community SDK and stays the default.

## Where to look in code

| File | Responsibility |
|---|---|
| [TicketTriage](TicketTriage.cs) | One record and its three questions: team, refund, severity |
| [DecisionClients](DecisionClients.cs) | The only place that knows the provider |
| [TicketDesk](TicketDesk.cs) | Thresholds, and a person for every unanswered ticket |
| [ThresholdTest](ThresholdTest.cs) | Automated and wrong tickets per threshold |

## Same call, different number of requests

| Model | Adapter | Requests per ticket |
|---|---|---|
| `gpt-6-luna` | `Microsoft.Extensions.AI.OpenAI` | 1 with three questions |
| Microsoft-Decision | `ElBruno.AI.Decisions.Foundry` | 3, one after the other |

[RequestCountTests](../../tests/DecisionModels.TypedClient.Tests/RequestCountTests.cs) checks both numbers offline.

## Run

Use the [same user-secrets and deployment aliases](../DecisionModels/README.md#setup-and-run),
`decision` and `openaiDecision`, plus `Foundry:ApiKey`. These commands call paid models:

```powershell
dotnet run --framework net11.0 --project dotnet\src\DecisionModels.TypedClient -- ticket "My account is locked."
dotnet run --framework net11.0 --project dotnet\src\DecisionModels.TypedClient -- compare
```

`ticket` sends 4 requests. `compare` runs 40 invented, labelled tickets through both models, which
makes 160 requests. It prints one table per model and saves `threshold-results.json`:

- **Automated:** tickets where the team is not `Unclear` and its probability meets the threshold.
- **Wrong:** automated tickets that went to a different team than the label says.

Forty invented tickets show the method. They don't prove a threshold for production: use your own
labelled tickets for that.

## Verify offline

```powershell
dotnet test dotnet\tests\DecisionModels.TypedClient.Tests
```
