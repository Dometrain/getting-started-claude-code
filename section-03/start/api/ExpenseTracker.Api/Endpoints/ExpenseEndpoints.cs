using System.Globalization;
using ExpenseTracker.Api.Contracts;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Api.Endpoints;

public static class ExpenseEndpoints
{
    private const string DefaultCurrency = "EUR";
    private static readonly HashSet<string> AllowedCurrencies = ["EUR", "USD", "GBP"];

    public static IEndpointRouteBuilder MapExpenseEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/expenses");

        group.MapPost("/", CreateAsync);
        group.MapGet("/", ListAsync);
        group.MapGet("/recent", ListRecentAsync);

        return routes;
    }

    private static async Task<IResult> CreateAsync(
        CreateExpenseRequest request,
        ExpenseDbContext db,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();

        if (request.Amount <= 0)
        {
            errors["Amount"] = ["Amount must be greater than zero."];
        }

        if (string.IsNullOrWhiteSpace(request.Description))
        {
            errors["Description"] = ["Description is required."];
        }
        else if (request.Description.Length > 200)
        {
            errors["Description"] = ["Description must be 200 characters or fewer."];
        }

        if (request.Date == default)
        {
            errors["Date"] = ["Date is required."];
        }

        var currency = string.IsNullOrWhiteSpace(request.Currency) ? DefaultCurrency : request.Currency.Trim();

        if (!AllowedCurrencies.Contains(currency))
        {
            errors["Currency"] = [$"Currency must be one of: {string.Join(", ", AllowedCurrencies)}."];
        }

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var expense = new Expense
        {
            Amount = decimal.Round(request.Amount, 2, MidpointRounding.AwayFromZero),
            Currency = currency,
            Description = request.Description!.Trim(),
            Date = request.Date,
        };

        db.Expenses.Add(expense);
        await db.SaveChangesAsync(cancellationToken);
        await db.Entry(expense).ReloadAsync(cancellationToken);

        var response = ToResponse(expense);
        return Results.Created($"/api/expenses/{response.Id}", response);
    }

    private static async Task<IResult> ListAsync(
        string? from,
        string? to,
        ExpenseDbContext db,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();

        if (!TryParseOptionalDate(from, out var fromDate))
        {
            errors["from"] = ["from must be a valid date in yyyy-MM-dd format."];
        }

        if (!TryParseOptionalDate(to, out var toDate))
        {
            errors["to"] = ["to must be a valid date in yyyy-MM-dd format."];
        }

        if (fromDate is not null && toDate is not null && fromDate > toDate)
        {
            errors["from"] = ["from must not be after to."];
        }

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        IQueryable<Expense> query = db.Expenses.AsNoTracking();

        if (fromDate is not null)
        {
            query = query.Where(e => e.Date >= fromDate.Value);
        }

        if (toDate is not null)
        {
            query = query.Where(e => e.Date <= toDate.Value);
        }

        var expenses = await query
            .OrderByDescending(e => e.Date)
            .ThenByDescending(e => e.CreatedAt)
            .Select(e => new ExpenseResponse(e.Id, e.Amount, e.Currency, e.Description, e.Date, e.CreatedAt))
            .ToListAsync(cancellationToken);

        return Results.Ok(expenses);
    }

    private static async Task<IResult> ListRecentAsync(
        ExpenseDbContext db,
        CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var startDate = today.AddDays(-6);

        var expenses = await db.Expenses
            .AsNoTracking()
            .Where(e => e.Date >= startDate && e.Date <= today)
            .OrderByDescending(e => e.Date)
            .ThenByDescending(e => e.CreatedAt)
            .Select(e => new ExpenseResponse(e.Id, e.Amount, e.Currency, e.Description, e.Date, e.CreatedAt))
            .ToListAsync(cancellationToken);

        return Results.Ok(expenses);
    }

    private static bool TryParseOptionalDate(string? raw, out DateOnly? value)
    {
        value = null;

        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        if (DateOnly.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            value = parsed;
            return true;
        }

        return false;
    }

    private static ExpenseResponse ToResponse(Expense e) =>
        new(e.Id, e.Amount, e.Currency, e.Description, e.Date, e.CreatedAt);
}
