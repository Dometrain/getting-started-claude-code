using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ExpenseTracker.Api.Contracts;
using Xunit;

namespace ExpenseTracker.Tests;

public sealed class ExpenseApiTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _client;
    private readonly CancellationToken _ct;

    public ExpenseApiTests(PostgresApiFactory factory)
    {
        _client = factory.CreateClient();
        _ct = TestContext.Current.CancellationToken;
    }

    [Fact]
    public async Task Should_return_201_and_persist_when_posting_valid_expense()
    {
        var payload = new CreateExpenseRequest(
            Amount: 12.50m,
            Description: "Coffee",
            Date: new DateOnly(2026, 1, 15));

        var response = await _client.PostAsJsonAsync("/api/expenses", payload, _ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.StartsWith("/api/expenses/", response.Headers.Location?.OriginalString);

        var created = await response.Content.ReadFromJsonAsync<ExpenseResponse>(JsonOptions, _ct);
        Assert.NotNull(created);
        Assert.Equal(payload.Amount, created.Amount);
        Assert.Equal(payload.Description, created.Description);
        Assert.Equal(payload.Date, created.Date);
        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.NotEqual(default, created.CreatedAt);

        var listed = await _client.GetFromJsonAsync<List<ExpenseResponse>>("/api/expenses", JsonOptions, _ct);
        Assert.NotNull(listed);
        Assert.Contains(listed, e => e.Id == created.Id);
    }

    [Fact]
    public async Task Should_return_expenses_ordered_by_date_descending_when_listing()
    {
        var older = new CreateExpenseRequest(5m, "Older expense", new DateOnly(2026, 1, 1));
        var newer = new CreateExpenseRequest(7m, "Newer expense", new DateOnly(2026, 2, 1));

        await _client.PostAsJsonAsync("/api/expenses", older, _ct);
        await _client.PostAsJsonAsync("/api/expenses", newer, _ct);

        var list = await _client.GetFromJsonAsync<List<ExpenseResponse>>("/api/expenses", JsonOptions, _ct);

        Assert.NotNull(list);
        var dates = list.Select(e => e.Date).ToList();
        var sorted = dates.OrderByDescending(d => d).ToList();
        Assert.Equal(sorted, dates);
    }

    [Fact]
    public async Task Should_return_400_problem_details_when_description_is_empty()
    {
        var payload = new CreateExpenseRequest(
            Amount: 9.99m,
            Description: "",
            Date: new DateOnly(2026, 3, 10));

        var response = await _client.PostAsJsonAsync("/api/expenses", payload, _ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, _ct);
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("Description", out _));
    }

    [Fact]
    public async Task Should_default_currency_to_EUR_when_currency_is_omitted()
    {
        var payload = new CreateExpenseRequest(
            Amount: 4.50m,
            Description: "Currency default: omitted",
            Date: new DateOnly(2026, 3, 11));

        var response = await _client.PostAsJsonAsync("/api/expenses", payload, _ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<ExpenseResponse>(JsonOptions, _ct);
        Assert.NotNull(created);
        Assert.Equal("EUR", created.Currency);
    }

    [Fact]
    public async Task Should_treat_empty_currency_as_omitted_and_default_to_EUR()
    {
        var payload = new CreateExpenseRequest(
            Amount: 4.75m,
            Description: "Currency default: empty string",
            Date: new DateOnly(2026, 3, 12),
            Currency: "");

        var response = await _client.PostAsJsonAsync("/api/expenses", payload, _ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<ExpenseResponse>(JsonOptions, _ct);
        Assert.NotNull(created);
        Assert.Equal("EUR", created.Currency);
    }

    [Fact]
    public async Task Should_accept_allowed_currency_codes_other_than_the_default()
    {
        var usdPayload = new CreateExpenseRequest(
            Amount: 15m,
            Description: "Currency: USD",
            Date: new DateOnly(2026, 3, 13),
            Currency: "USD");
        var gbpPayload = new CreateExpenseRequest(
            Amount: 12m,
            Description: "Currency: GBP",
            Date: new DateOnly(2026, 3, 14),
            Currency: "GBP");

        var usdResponse = await _client.PostAsJsonAsync("/api/expenses", usdPayload, _ct);
        var gbpResponse = await _client.PostAsJsonAsync("/api/expenses", gbpPayload, _ct);

        Assert.Equal(HttpStatusCode.Created, usdResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, gbpResponse.StatusCode);

        var usdCreated = await usdResponse.Content.ReadFromJsonAsync<ExpenseResponse>(JsonOptions, _ct);
        var gbpCreated = await gbpResponse.Content.ReadFromJsonAsync<ExpenseResponse>(JsonOptions, _ct);
        Assert.NotNull(usdCreated);
        Assert.NotNull(gbpCreated);
        Assert.Equal("USD", usdCreated.Currency);
        Assert.Equal("GBP", gbpCreated.Currency);
    }

    [Fact]
    public async Task Should_return_400_problem_details_when_currency_is_not_in_allowed_set()
    {
        var payload = new CreateExpenseRequest(
            Amount: 8m,
            Description: "Currency: not allowed",
            Date: new DateOnly(2026, 3, 15),
            Currency: "XXX");

        var response = await _client.PostAsJsonAsync("/api/expenses", payload, _ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, _ct);
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("Currency", out _));
    }

    [Fact]
    public async Task Should_return_only_expenses_within_inclusive_date_range_when_from_and_to_provided()
    {
        var before = await CreateExpenseAsync("Before range", new DateOnly(2090, 6, 10));
        var fromBoundary = await CreateExpenseAsync("On from boundary", new DateOnly(2090, 6, 15));
        var middle = await CreateExpenseAsync("In middle of range", new DateOnly(2090, 6, 20));
        var toBoundary = await CreateExpenseAsync("On to boundary", new DateOnly(2090, 6, 25));
        var after = await CreateExpenseAsync("After range", new DateOnly(2090, 6, 30));

        var list = await _client.GetFromJsonAsync<List<ExpenseResponse>>(
            "/api/expenses?from=2090-06-15&to=2090-06-25", JsonOptions, _ct);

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
        var before = await CreateExpenseAsync("Before from", new DateOnly(2091, 1, 5));
        var onFrom = await CreateExpenseAsync("On from", new DateOnly(2091, 1, 15));
        var afterFrom = await CreateExpenseAsync("After from", new DateOnly(2091, 1, 25));

        var list = await _client.GetFromJsonAsync<List<ExpenseResponse>>(
            "/api/expenses?from=2091-01-15", JsonOptions, _ct);

        Assert.NotNull(list);
        Assert.Contains(list, e => e.Id == onFrom.Id);
        Assert.Contains(list, e => e.Id == afterFrom.Id);
        Assert.DoesNotContain(list, e => e.Id == before.Id);
        Assert.All(list, e => Assert.True(e.Date >= new DateOnly(2091, 1, 15)));
    }

    [Fact]
    public async Task Should_return_expenses_on_or_before_to_when_only_to_provided()
    {
        var beforeTo = await CreateExpenseAsync("Before to", new DateOnly(2092, 3, 5));
        var onTo = await CreateExpenseAsync("On to", new DateOnly(2092, 3, 15));
        var afterTo = await CreateExpenseAsync("After to", new DateOnly(2092, 3, 25));

        var list = await _client.GetFromJsonAsync<List<ExpenseResponse>>(
            "/api/expenses?to=2092-03-15", JsonOptions, _ct);

        Assert.NotNull(list);
        Assert.Contains(list, e => e.Id == beforeTo.Id);
        Assert.Contains(list, e => e.Id == onTo.Id);
        Assert.DoesNotContain(list, e => e.Id == afterTo.Id);
        Assert.All(list, e => Assert.True(e.Date <= new DateOnly(2092, 3, 15)));
    }

    [Fact]
    public async Task Should_return_400_problem_details_when_from_query_param_is_not_a_valid_date()
    {
        var response = await _client.GetAsync("/api/expenses?from=not-a-date", _ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, _ct);
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("from", out _));
    }

    [Fact]
    public async Task Should_return_400_problem_details_when_to_query_param_is_not_a_valid_date()
    {
        var response = await _client.GetAsync("/api/expenses?to=also-not-a-date", _ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, _ct);
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("to", out _));
    }

    [Fact]
    public async Task Should_return_400_with_from_error_only_when_from_is_after_to()
    {
        var response = await _client.GetAsync("/api/expenses?from=2026-05-01&to=2026-04-01", _ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, _ct);
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("from", out _));
        Assert.False(errors.TryGetProperty("to", out _));
    }

    [Fact]
    public async Task Should_treat_empty_from_and_to_query_params_as_not_provided()
    {
        var created = await CreateExpenseAsync("Empty filter params", new DateOnly(2093, 7, 4));

        var response = await _client.GetAsync("/api/expenses?from=&to=", _ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var list = await response.Content.ReadFromJsonAsync<List<ExpenseResponse>>(JsonOptions, _ct);
        Assert.NotNull(list);
        Assert.Contains(list, e => e.Id == created.Id);
    }

    [Fact]
    public async Task Should_return_only_expenses_within_last_7_days_when_listing_recent()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var current = await CreateExpenseAsync("Recent: today", today);
        var threeDaysAgo = await CreateExpenseAsync("Recent: 3 days ago", today.AddDays(-3));
        var sixDaysAgo = await CreateExpenseAsync("Recent: 6 days ago (boundary)", today.AddDays(-6));
        var sevenDaysAgo = await CreateExpenseAsync("Not recent: 7 days ago", today.AddDays(-7));
        var tenDaysAgo = await CreateExpenseAsync("Not recent: 10 days ago", today.AddDays(-10));

        var response = await _client.GetAsync("/api/expenses/recent", _ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var list = await response.Content.ReadFromJsonAsync<List<ExpenseResponse>>(JsonOptions, _ct);
        Assert.NotNull(list);
        Assert.Contains(list, e => e.Id == current.Id);
        Assert.Contains(list, e => e.Id == threeDaysAgo.Id);
        Assert.Contains(list, e => e.Id == sixDaysAgo.Id);
        Assert.DoesNotContain(list, e => e.Id == sevenDaysAgo.Id);
        Assert.DoesNotContain(list, e => e.Id == tenDaysAgo.Id);
        Assert.All(list, e => Assert.InRange(e.Date, today.AddDays(-6), today));

        var dates = list.Select(e => e.Date).ToList();
        var sorted = dates.OrderByDescending(d => d).ToList();
        Assert.Equal(sorted, dates);
    }

    private async Task<ExpenseResponse> CreateExpenseAsync(string description, DateOnly date)
    {
        var payload = new CreateExpenseRequest(Amount: 1m, Description: description, Date: date);
        var response = await _client.PostAsJsonAsync("/api/expenses", payload, _ct);
        var created = await response.Content.ReadFromJsonAsync<ExpenseResponse>(JsonOptions, _ct);
        Assert.NotNull(created);
        return created;
    }
}
