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
    public async Task Should_return_only_expenses_within_date_range_when_using_from_and_to()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();
        var marker = Guid.NewGuid();
        var before = new CreateExpenseRequest(1m, $"Before-{marker}", new DateOnly(2026, 4, 1));
        var inside = new CreateExpenseRequest(2m, $"Inside-{marker}", new DateOnly(2026, 4, 15));
        var after = new CreateExpenseRequest(3m, $"After-{marker}", new DateOnly(2026, 4, 30));

        var beforeId = await CreateAndGetIdAsync(client, before, ct);
        var insideId = await CreateAndGetIdAsync(client, inside, ct);
        var afterId = await CreateAndGetIdAsync(client, after, ct);

        var list = await client.GetFromJsonAsync<List<ExpenseResponse>>(
            "/api/expenses?from=2026-04-10&to=2026-04-20", JsonOptions, ct);

        Assert.NotNull(list);
        Assert.Contains(list, e => e.Id == insideId);
        Assert.DoesNotContain(list, e => e.Id == beforeId);
        Assert.DoesNotContain(list, e => e.Id == afterId);
    }

    [Fact]
    public async Task Should_include_boundary_dates_when_filtering_by_range()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();
        var marker = Guid.NewGuid();
        var onFrom = new CreateExpenseRequest(1m, $"OnFrom-{marker}", new DateOnly(2026, 5, 1));
        var onTo = new CreateExpenseRequest(1m, $"OnTo-{marker}", new DateOnly(2026, 5, 10));

        var onFromId = await CreateAndGetIdAsync(client, onFrom, ct);
        var onToId = await CreateAndGetIdAsync(client, onTo, ct);

        var list = await client.GetFromJsonAsync<List<ExpenseResponse>>(
            "/api/expenses?from=2026-05-01&to=2026-05-10", JsonOptions, ct);

        Assert.NotNull(list);
        Assert.Contains(list, e => e.Id == onFromId);
        Assert.Contains(list, e => e.Id == onToId);
    }

    [Fact]
    public async Task Should_filter_using_only_from_when_to_is_omitted()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();
        var marker = Guid.NewGuid();
        var beforeFrom = new CreateExpenseRequest(1m, $"BeforeFrom-{marker}", new DateOnly(2026, 7, 1));
        var onOrAfterFrom = new CreateExpenseRequest(1m, $"OnOrAfterFrom-{marker}", new DateOnly(2026, 7, 20));

        var beforeId = await CreateAndGetIdAsync(client, beforeFrom, ct);
        var afterId = await CreateAndGetIdAsync(client, onOrAfterFrom, ct);

        var list = await client.GetFromJsonAsync<List<ExpenseResponse>>(
            "/api/expenses?from=2026-07-10", JsonOptions, ct);

        Assert.NotNull(list);
        Assert.Contains(list, e => e.Id == afterId);
        Assert.DoesNotContain(list, e => e.Id == beforeId);
    }

    [Fact]
    public async Task Should_filter_using_only_to_when_from_is_omitted()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();
        var marker = Guid.NewGuid();
        var onOrBeforeTo = new CreateExpenseRequest(1m, $"OnOrBeforeTo-{marker}", new DateOnly(2026, 8, 1));
        var afterTo = new CreateExpenseRequest(1m, $"AfterTo-{marker}", new DateOnly(2026, 8, 20));

        var beforeId = await CreateAndGetIdAsync(client, onOrBeforeTo, ct);
        var afterId = await CreateAndGetIdAsync(client, afterTo, ct);

        var list = await client.GetFromJsonAsync<List<ExpenseResponse>>(
            "/api/expenses?to=2026-08-10", JsonOptions, ct);

        Assert.NotNull(list);
        Assert.Contains(list, e => e.Id == beforeId);
        Assert.DoesNotContain(list, e => e.Id == afterId);
    }

    [Fact]
    public async Task Should_return_400_problem_details_when_from_is_after_to()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/expenses?from=2026-06-10&to=2026-06-01", ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, ct);
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("From", out _));
    }

    [Fact]
    public async Task Should_return_400_problem_details_when_date_cannot_be_parsed()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/expenses?from=not-a-date", ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, ct);
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("From", out _));
    }

    private static async Task<Guid> CreateAndGetIdAsync(
        HttpClient client,
        CreateExpenseRequest payload,
        CancellationToken ct)
    {
        var response = await client.PostAsJsonAsync("/api/expenses", payload, ct);
        var created = await response.Content.ReadFromJsonAsync<ExpenseResponse>(JsonOptions, ct);
        return created!.Id;
    }
}
