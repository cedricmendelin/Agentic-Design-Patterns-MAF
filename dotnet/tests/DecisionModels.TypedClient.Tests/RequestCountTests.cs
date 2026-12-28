using System.ClientModel;
using System.ClientModel.Primitives;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using ElBruno.AI.Decisions;
using ElBruno.AI.Decisions.Foundry;
using Microsoft.Extensions.AI;
using OpenAI;
using Xunit;

namespace DecisionModels.TypedClient.Tests;

/// <summary>The same typed call costs a different number of requests per provider.</summary>
public sealed class RequestCountTests
{
    [Fact]
    public async Task MicrosoftAdapter_SendsOneRequestPerQuestion()
    {
        var handler = new RecordingHandler(AnswerSystemOne);
        using var http = new HttpClient(handler);
        using var provider = new FoundryDecisionClient(http, new FoundryDecisionOptions
        {
            Endpoint = new Uri("https://example.services.ai.azure.com"),
            Model = "decision",
            ApiKey = "test"
        });
        using var client = provider.AsIDecisionClient();

        var decision = await new TicketDesk(client, new()).DecideAsync("ticket");

        Assert.Equal(NextStep.RefundReview, decision.NextStep);
        Assert.Equal([1, 1, 1], handler.QuestionsPerRequest);
    }

    [Fact]
    public async Task OpenAIAdapter_SendsAllQuestionsInOneRequest()
    {
        var handler = new RecordingHandler(_ => null);
        using var http = new HttpClient(handler);
        var openAI = new OpenAIClient(new ApiKeyCredential("test"), new OpenAIClientOptions
        {
            Endpoint = new Uri("https://example.openai.azure.com/openai/v1/"),
            Transport = new HttpClientPipelineTransport(http)
        });
        using var client = openAI.GetDecisionsClient().AsIDecisionClient("luna");

        // The stub rejects the call. Only the outgoing request matters here.
        await Assert.ThrowsAsync<ClientResultException>(() => new TicketDesk(client, new()).DecideAsync("ticket"));

        Assert.Equal([3], handler.QuestionsPerRequest);
    }

    private static JsonNode AnswerSystemOne(JsonNode request)
    {
        var (name, question) = request["questions"]!.AsObject().Single();
        JsonNode answer = (string)question!["type"]! switch
        {
            "choice" => new JsonObject
            {
                ["type"] = "choice",
                ["choice"] = "Billing",
                ["confidence"] = 0.9,
                ["probabilities"] = new JsonObject
                {
                    ["Billing"] = 0.97, ["Technical"] = 0.01, ["Account"] = 0.01, ["Unclear"] = 0.01
                }
            },
            "score" => new JsonObject
            {
                ["type"] = "score", ["score"] = 1, ["confidence"] = 0.9,
                ["probabilities"] = new JsonObject { ["0"] = 0, ["1"] = 1, ["2"] = 0, ["3"] = 0 }
            },
            _ => new JsonObject { ["type"] = "noul", ["noul"] = 0.9 }
        };
        return new JsonObject
        {
            ["model"] = "microsoft-decision-1.1",
            ["answers"] = new JsonObject { [name] = answer },
            ["usage"] = new JsonObject { ["input_tokens"] = 1, ["output_tokens"] = 1 }
        };
    }

    private sealed class RecordingHandler(Func<JsonNode, JsonNode?> respond) : HttpMessageHandler
    {
        public List<int> QuestionsPerRequest { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!;
            QuestionsPerRequest.Add(body["questions"] switch
            {
                JsonObject named => named.Count,
                JsonArray list => list.Count,
                _ => throw new InvalidOperationException(body.ToJsonString())
            });
            var answer = respond(body);
            return new(answer is null ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
            {
                Content = new StringContent(answer?.ToJsonString() ?? "{}", Encoding.UTF8, "application/json")
            };
        }
    }
}
