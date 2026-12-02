using System.Net;
using System.Net.Http.Json;
using System.Text;
using Application.Players;
using Domain.Domino;
using FluentAssertions;
using IntegrationTests.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace IntegrationTests.WebApi;

public sealed class PlayerEndpointsTests(TestWebApplicationFactory factory) : IClassFixture<TestWebApplicationFactory>
{
    [Theory]
    [InlineData("StrategyA")]
    [InlineData("StrategyB")]
    public async Task Play_ShouldOpenWithDoubleSix_ForBothStrategies(string strategy)
    {
        using TestWebApplicationFactory openingFactory = new() { Strategy = strategy };
        HttpClient client = openingFactory.CreateClient();
        object request = CreatePlayRequest([], null, null, [3, 14, 22, 0, 27, 19, 11]);

        HttpResponseMessage response = await client.PostAsJsonAsync("/play", request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<PlayResponse>()).Should().Be(new PlayResponse(27, "head"));
    }

    [Fact]
    public async Task Play_ShouldChooseHighestScoringLegalTile_OnSubsequentTurn()
    {
        HttpClient client = factory.CreateClient();
        object request = CreatePlayRequest([22, 4, 2], 4, 2, [3, 14, 0, 7, 19, 11]);

        HttpResponseMessage response = await client.PostAsJsonAsync("/play", request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<PlayResponse>()).Should().Be(new PlayResponse(19, "head"));
    }

    [Fact]
    public async Task Play_ShouldReturnPass_WhenNoHandTileMatchesEitherEnd()
    {
        HttpClient client = factory.CreateClient();
        object request = CreatePlayRequest([3], 0, 1, [22, 27]);

        HttpResponseMessage response = await client.PostAsJsonAsync("/play", request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<PlayResponse>()).Should().Be(new PlayResponse(-1, string.Empty));
    }

    [Fact]
    public async Task Play_ShouldUseConfiguredRandomStrategy()
    {
        using TestWebApplicationFactory randomFactory = new() { Strategy = "StrategyB" };
        randomFactory.Services.GetRequiredService<IConfiguration>()["Player:Strategy"].Should().Be("StrategyB");
        HttpClient client = randomFactory.CreateClient();
        object request = CreatePlayRequest([22], 4, 2, [14, 19]);

        HttpResponseMessage response = await client.PostAsJsonAsync("/play", request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<PlayResponse>()).Should().Be(new PlayResponse(14, "tail"));
    }

    [Theory]
    [InlineData("p0")]
    [InlineData("p1")]
    [InlineData("p2")]
    [InlineData("p3")]
    public async Task Play_ShouldAllowEverySeatAfterTheOpening(string playerId)
    {
        using TestWebApplicationFactory seatFactory = new() { PlayerId = playerId };
        HttpClient client = seatFactory.CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync("/play",
            CreatePlayRequest([27], 6, 6, [26], toPlay: playerId));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<PlayResponse>()).Should().Be(new PlayResponse(26, "head"));
    }

    [Theory]
    [InlineData("p4")]
    [InlineData("")]
    [InlineData("Player1")]
    public void Startup_ShouldRejectAnInvalidConfiguredSeat(string playerId)
    {
        using TestWebApplicationFactory invalidFactory = new() { PlayerId = playerId };

        Action start = () => invalidFactory.CreateClient();

        start.Should().Throw<OptionsValidationException>().WithMessage("*Player:Id*");
    }

    [Fact]
    public async Task Play_ShouldAcceptNullHistoryForAnotherPlayer()
    {
        HttpClient client = factory.CreateClient();
        object request = CreatePlayRequest([], null, null, [27], nullP1: true);

        HttpResponseMessage response = await client.PostAsJsonAsync("/play", request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    [InlineData(26)]
    public async Task Play_ShouldForwardTheSuppliedTurnNumberToTheRecorder(int? turnNumber)
    {
        CapturingPlayerRecorder recorder = new();
        using Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> numberedFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPlayerResultRecorder>(recorder)));
        HttpClient client = numberedFactory.CreateClient();
        object request = CreatePlayRequest([], null, null, [27], turnNumber: turnNumber);

        HttpResponseMessage firstResponse = await client.PostAsJsonAsync("/play", request);
        HttpResponseMessage repeatedResponse = await client.PostAsJsonAsync("/play", request);

        firstResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        repeatedResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        recorder.TurnNumbers.Should().Equal(turnNumber, turnNumber);
    }

    [Theory]
    [MemberData(nameof(InvalidPlayRequests))]
    public async Task Play_ShouldReturnBadRequest_WhenRequestIsInvalid(object request)
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync("/play", request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task End_ShouldAcceptWinnerNotification(bool win)
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync("/end", new { win });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task End_ShouldForwardTheTeamResultWithRemainingTilesAndAllowANewGame(bool win)
    {
        CapturingPlayerRecorder recorder = new();
        using Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> resultFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPlayerResultRecorder>(recorder)));
        HttpClient client = resultFactory.CreateClient();

        HttpResponseMessage firstResult = await client.PostAsJsonAsync("/end", new { win, your_tiles = new[] { 14, 19 } });
        HttpResponseMessage repeatedResult = await client.PostAsJsonAsync("/end", new { win, your_tiles = new[] { 14, 19 } });
        HttpResponseMessage nextGame = await client.PostAsJsonAsync("/play",
            CreatePlayRequest([], null, null, [0, 27]));

        firstResult.StatusCode.Should().Be(HttpStatusCode.OK);
        repeatedResult.StatusCode.Should().Be(HttpStatusCode.OK);
        recorder.Results.Should().HaveCount(2);
        recorder.Results.Should().OnlyContain(result => result.Win == win);
        recorder.Results.Should().AllSatisfy(result => result.Tiles.Should().Equal(14, 19));
        nextGame.StatusCode.Should().Be(HttpStatusCode.OK);
        (await nextGame.Content.ReadFromJsonAsync<PlayResponse>()).Should().Be(new PlayResponse(27, "head"));
    }

    [Fact]
    public async Task End_ShouldReturnBadRequest_WhenWinIsMissing()
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync("/end", new { });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("{\"win\":true,\"your_tiles\":[]}")]
    [InlineData("{\"win\":false,\"your_tiles\":[0,14,19]}")]
    [InlineData("{\"win\":true,\"your_tiles\":[14,19]}")]
    [InlineData("{\"win\":false,\"your_tiles\":null}")]
    public async Task End_ShouldAcceptOptionalFinalHand(string json)
    {
        HttpClient client = factory.CreateClient();
        using StringContent content = new(json, Encoding.UTF8, "application/json");

        HttpResponseMessage response = await client.PostAsync("/end", content);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty();
    }

    [Theory]
    [InlineData("[-1]")]
    [InlineData("[28]")]
    [InlineData("[0,0]")]
    [InlineData("[0,1,2,3,4,5,6,7]")]
    [InlineData("[1.5]")]
    [InlineData("\"not an array\"")]
    public async Task End_ShouldRejectMalformedFinalHand(string handJson)
    {
        HttpClient client = factory.CreateClient();
        using StringContent content = new($"{{\"win\":false,\"your_tiles\":{handJson}}}", Encoding.UTF8, "application/json");

        HttpResponseMessage response = await client.PostAsync("/end", content);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
    }

    private const string GameId = "f47ac10b-58cc-4372-a567-0e02b2c3d479";

    [Fact]
    public async Task MasterShapedPayloads_ShouldBeAcceptedAndForwardTheGameId()
    {
        // Exact field set sent by master_api PlayerHttpClient (domino-master.md, Step 5).
        CapturingPlayerRecorder recorder = new();
        using Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> masterFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPlayerResultRecorder>(recorder)));
        HttpClient client = masterFactory.CreateClient();
        string play = $$"""
            {"game_id":"{{GameId}}","turn":3,"table":[27,26],"head":6,"tail":5,"p0":[27],"p1":[26],"p2":[],"p3":[],
             "to_play":"p2","your_tiles":[25,8,1,16,22,6,12]}
            """;
        string end = $$"""{"win":false,"your_tiles":[0,14,19],"game_id":"{{GameId}}","turn":25}""";

        using StringContent playContent = new(play, Encoding.UTF8, "application/json");
        using StringContent endContent = new(end, Encoding.UTF8, "application/json");
        HttpResponseMessage playResponse = await client.PostAsync("/play", playContent);
        HttpResponseMessage endResponse = await client.PostAsync("/end", endContent);

        playResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        endResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        recorder.TurnNumbers.Should().Equal(3);
        recorder.GameIds.Should().Equal(Guid.Parse(GameId), Guid.Parse(GameId));
    }

    [Theory]
    [InlineData("/play", "{\"game_id\":\"not-a-guid\",\"table\":[],\"head\":null,\"tail\":null,\"p0\":[],\"p1\":[],\"p2\":[],\"p3\":[],\"to_play\":\"p0\",\"your_tiles\":[27]}")]
    [InlineData("/end", "{\"win\":true,\"game_id\":\"not-a-guid\"}")]
    [InlineData("/end", "{\"win\":true,\"turn\":0}")]
    public async Task InvalidDiagnosticFields_ShouldReturnBadRequest(string path, string json)
    {
        HttpClient client = factory.CreateClient();
        using StringContent content = new(json, Encoding.UTF8, "application/json");

        HttpResponseMessage response = await client.PostAsync(path, content);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task End_ShouldAcceptAndForwardMasterOutcomeDetails()
    {
        CapturingPlayerRecorder recorder = new();
        using Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> detailsFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPlayerResultRecorder>(recorder)));
        HttpClient client = detailsFactory.CreateClient();
        using StringContent full = new(
            $$"""{"win":true,"your_tiles":[],"game_id":"{{GameId}}","turn":9,"player":"p3","reason":"domino","winning_team":"Team1"}""",
            Encoding.UTF8, "application/json");
        using StringContent noWinner = new("""{"win":false,"reason":"no_contest","winning_team":null}""", Encoding.UTF8, "application/json");

        (await client.PostAsync("/end", full)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.PostAsync("/end", noWinner)).StatusCode.Should().Be(HttpStatusCode.OK);

        recorder.EndDetails[0].Should().Be(new GameEndDetails(Guid.Parse(GameId), "p3", "domino", "Team1"));
        recorder.EndDetails[1].Should().Be(new GameEndDetails(null, null, "no_contest", null));
    }

    [Theory]
    [InlineData("{\"win\":true,\"player\":\"p4\"}")]
    [InlineData("{\"win\":true,\"player\":\"P0\"}")]
    [InlineData("{\"win\":true,\"reason\":\"timeout\"}")]
    [InlineData("{\"win\":true,\"winning_team\":\"Team2\"}")]
    [InlineData("{\"win\":true,\"winning_team\":1}")]
    public async Task End_ShouldRejectInvalidOutcomeDetails(string json)
    {
        HttpClient client = factory.CreateClient();
        using StringContent content = new(json, Encoding.UTF8, "application/json");

        HttpResponseMessage response = await client.PostAsync("/end", content);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(false, HttpStatusCode.OK)]
    [InlineData(true, HttpStatusCode.BadRequest)]
    public async Task Play_ShouldWarnOnSeatMismatchAndRejectOnlyInStrictMode(bool strict, HttpStatusCode expected)
    {
        CapturingPlayerRecorder recorder = new();
        using TestWebApplicationFactory seatFactory = new() { PlayerId = "p0", StrictSeat = strict };
        using Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> recordingFactory = seatFactory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPlayerResultRecorder>(recorder)));
        HttpClient client = recordingFactory.CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync("/play",
            CreatePlayRequest([27], 6, 6, [26, 3], p0: [27], toPlay: "p1"));

        response.StatusCode.Should().Be(expected);
        recorder.SeatMismatches.Should().Equal(("p0", "p1", strict));
        if (strict)
        {
            response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
        }
    }

    [Theory]
    [InlineData("SuitControl")]
    [InlineData("blocking")]
    [InlineData("PARTNER")]
    public async Task Play_ShouldUseConfiguredHeuristicStrategies(string strategy)
    {
        using TestWebApplicationFactory heuristicFactory = new() { Strategy = strategy };
        HttpClient client = heuristicFactory.CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync("/play", CreatePlayRequest([27], 6, 6, [26, 3], p0: [27], toPlay: "p0"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<PlayResponse>()).Should().Be(new PlayResponse(26, "head"));
    }

    public static IEnumerable<object[]> InvalidPlayRequests()
    {
        yield return [CreatePlayRequest([], null, null, [22])];
        yield return [CreatePlayRequest([], null, null, [27], toPlay: "p1")];
        yield return [CreatePlayRequest([], null, null, [27], toPlay: "p2")];
        yield return [CreatePlayRequest([], null, null, [27], toPlay: "p3")];
        yield return [CreatePlayRequest([], null, null, [])];
        yield return [CreatePlayRequest([], null, null, [28])];
        yield return [CreatePlayRequest([], null, null, [0, 0])];
        yield return [CreatePlayRequest([0, 0], 0, 0, [1])];
        yield return [CreatePlayRequest([0], 0, 1, [0])];
        yield return [CreatePlayRequest([0], 7, 1, [1])];
        yield return [CreatePlayRequest([], null, null, [27], nullP0: true)];
        yield return [CreatePlayRequest([], null, null, [27], toPlay: "p4")];
        yield return [CreatePlayRequest([], null, null, [27], turnNumber: 0)];
        yield return [CreatePlayRequest([], null, null, [27], turnNumber: -1)];
    }

    private static object CreatePlayRequest(
        int[] table,
        int? head,
        int? tail,
        int[] yourTiles,
        int[]? p0 = null,
        string toPlay = "p0",
        bool nullP0 = false,
        bool nullP1 = false,
        int? turnNumber = null) => new
        {
            table,
            head,
            tail,
            p0 = nullP0 ? null : p0 ?? [],
            p1 = nullP1 ? null : (int[]?)[],
            p2 = (int[]?)[],
            p3 = (int[]?)[],
            to_play = toPlay,
            turn = turnNumber,
            your_tiles = yourTiles
        };

    private sealed class CapturingPlayerRecorder : IPlayerResultRecorder
    {
        public List<int?> TurnNumbers { get; } = [];

        public List<Guid?> GameIds { get; } = [];

        public List<(bool Win, IReadOnlyList<int>? Tiles)> Results { get; } = [];

        public void RecordMove(TurnState turn, TileMove move, int? turnNumber = null, Guid? gameId = null)
        {
            TurnNumbers.Add(turnNumber);
            GameIds.Add(gameId);
        }

        public List<GameEndDetails?> EndDetails { get; } = [];

        public List<(string Configured, string Requested, bool Rejected)> SeatMismatches { get; } = [];

        public void Record(bool win, IReadOnlyList<int>? finalTiles = null, GameEndDetails? details = null)
        {
            Results.Add((win, finalTiles));
            GameIds.Add(details?.GameId);
            EndDetails.Add(details);
        }

        public void RecordSeatMismatch(string configuredSeat, string requestedSeat, bool rejected) =>
            SeatMismatches.Add((configuredSeat, requestedSeat, rejected));
    }

    private sealed record PlayResponse(int Tile, string Position);
}