using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ExpenseTracker.Api.Contracts;
using Xunit;

namespace ExpenseTracker.Tests;

public sealed class ExpenseApiTests(PostgresApiFactory factory)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Should_return_201_and_persist_when_posting_valid_expense()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();
        var payload = new CreateExpenseRequest(
            Amount: 12.50m,
            Description: "Coffee",
            Date: new DateOnly(2026, 1, 15));

        var response = await client.PostAsJsonAsync("/api/expenses", payload, ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.StartsWith("/api/expenses/", response.Headers.Location?.OriginalString);

        var created = await response.Content.ReadFromJsonAsync<ExpenseResponse>(JsonOptions, ct);
        Assert.NotNull(created);
        Assert.Equal(payload.Amount, created.Amount);
        Assert.Equal(payload.Description, created.Description);
        Assert.Equal(payload.Date, created.Date);
        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.NotEqual(default, created.CreatedAt);

        var listed = await client.GetFromJsonAsync<List<ExpenseResponse>>("/api/expenses", JsonOptions, ct);
        Assert.NotNull(listed);
        Assert.Contains(listed, e => e.Id == created.Id);
    }

    [Fact]
    public async Task Should_return_expenses_ordered_by_date_descending_when_listing()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();
        var older = new CreateExpenseRequest(5m, "Older expense", new DateOnly(2026, 1, 1));
        var newer = new CreateExpenseRequest(7m, "Newer expense", new DateOnly(2026, 2, 1));

        await client.PostAsJsonAsync("/api/expenses", older, ct);
        await client.PostAsJsonAsync("/api/expenses", newer, ct);

        var list = await client.GetFromJsonAsync<List<ExpenseResponse>>("/api/expenses", JsonOptions, ct);

        Assert.NotNull(list);
        var dates = list.Select(e => e.Date).ToList();
        var sorted = dates.OrderByDescending(d => d).ToList();
        Assert.Equal(sorted, dates);
    }

    [Fact]
    public async Task Should_return_400_problem_details_when_description_is_empty()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();
        var payload = new CreateExpenseRequest(
            Amount: 9.99m,
            Description: "",
            Date: new DateOnly(2026, 3, 10));

        var response = await client.PostAsJsonAsync("/api/expenses", payload, ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, ct);
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("Description", out _));
    }

    [Fact]
    public async Task Should_return_only_expenses_within_inclusive_date_range_when_from_and_to_provided()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();

        var before = await CreateExpenseAsync(client, "Before range", new DateOnly(2090, 6, 10), ct);
        var fromBoundary = await CreateExpenseAsync(client, "On from boundary", new DateOnly(2090, 6, 15), ct);
        var middle = await CreateExpenseAsync(client, "In middle of range", new DateOnly(2090, 6, 20), ct);
        var toBoundary = await CreateExpenseAsync(client, "On to boundary", new DateOnly(2090, 6, 25), ct);
        var after = await CreateExpenseAsync(client, "After range", new DateOnly(2090, 6, 30), ct);

        var list = await client.GetFromJsonAsync<List<ExpenseResponse>>(
            "/api/expenses?from=2090-06-15&to=2090-06-25", JsonOptions, ct);

        Assert.NotNull(list);
        Assert.Contains(list, e => e.Id == fromBoundary.Id);
        Assert.Contains(list, e => e.Id == middle.Id);
        Assert.Contains(list, e => e.Id == toBoundary.Id);
        Assert.DoesNotContain(list, e => e.Id == before.Id);
        Assert.DoesNotContain(list, e => e.Id == after.Id);
        Assert.All(list, e => Assert.InRange(e.Date, new DateOnly(2090, 6, 15), new DateOnly(2090, 6, 25)));
    }

    [Fact]
    public async Task Should_return_expenses_on_or_after_from_when_only_from_provided()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();

        var before = await CreateExpenseAsync(client, "Before from", new DateOnly(2091, 1, 5), ct);
        var onFrom = await CreateExpenseAsync(client, "On from", new DateOnly(2091, 1, 15), ct);
        var afterFrom = await CreateExpenseAsync(client, "After from", new DateOnly(2091, 1, 25), ct);

        var list = await client.GetFromJsonAsync<List<ExpenseResponse>>(
            "/api/expenses?from=2091-01-15", JsonOptions, ct);

        Assert.NotNull(list);
        Assert.Contains(list, e => e.Id == onFrom.Id);
        Assert.Contains(list, e => e.Id == afterFrom.Id);
        Assert.DoesNotContain(list, e => e.Id == before.Id);
        Assert.All(list, e => Assert.True(e.Date >= new DateOnly(2091, 1, 15)));
    }

    [Fact]
    public async Task Should_return_expenses_on_or_before_to_when_only_to_provided()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();

        var beforeTo = await CreateExpenseAsync(client, "Before to", new DateOnly(2092, 3, 5), ct);
        var onTo = await CreateExpenseAsync(client, "On to", new DateOnly(2092, 3, 15), ct);
        var afterTo = await CreateExpenseAsync(client, "After to", new DateOnly(2092, 3, 25), ct);

        var list = await client.GetFromJsonAsync<List<ExpenseResponse>>(
            "/api/expenses?to=2092-03-15", JsonOptions, ct);

        Assert.NotNull(list);
        Assert.Contains(list, e => e.Id == beforeTo.Id);
        Assert.Contains(list, e => e.Id == onTo.Id);
        Assert.DoesNotContain(list, e => e.Id == afterTo.Id);
        Assert.All(list, e => Assert.True(e.Date <= new DateOnly(2092, 3, 15)));
    }

    [Fact]
    public async Task Should_return_400_problem_details_when_from_query_param_is_not_a_valid_date()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/expenses?from=not-a-date", ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, ct);
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("from", out _));
    }

    [Fact]
    public async Task Should_return_400_problem_details_when_to_query_param_is_not_a_valid_date()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/expenses?to=also-not-a-date", ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, ct);
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("to", out _));
    }

    [Fact]
    public async Task Should_return_400_with_from_error_only_when_from_is_after_to()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/expenses?from=2026-05-01&to=2026-04-01", ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, ct);
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("from", out _));
        Assert.False(errors.TryGetProperty("to", out _));
    }

    [Fact]
    public async Task Should_treat_empty_from_and_to_query_params_as_not_provided()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();

        var created = await CreateExpenseAsync(client, "Empty filter params", new DateOnly(2093, 7, 4), ct);

        var response = await client.GetAsync("/api/expenses?from=&to=", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var list = await response.Content.ReadFromJsonAsync<List<ExpenseResponse>>(JsonOptions, ct);
        Assert.NotNull(list);
        Assert.Contains(list, e => e.Id == created.Id);
    }

    private static async Task<ExpenseResponse> CreateExpenseAsync(
        HttpClient client,
        string description,
        DateOnly date,
        CancellationToken ct)
    {
        var payload = new CreateExpenseRequest(Amount: 1m, Description: description, Date: date);
        var response = await client.PostAsJsonAsync("/api/expenses", payload, ct);
        var created = await response.Content.ReadFromJsonAsync<ExpenseResponse>(JsonOptions, ct);
        Assert.NotNull(created);
        return created;
    }
}
