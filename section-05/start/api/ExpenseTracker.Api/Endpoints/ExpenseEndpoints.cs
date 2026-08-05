using System.Linq.Expressions;
using ExpenseTracker.Api.Contracts;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Api.Endpoints;

public static class ExpenseEndpoints
{
    private static readonly HashSet<string> AllowedCurrencies = new(StringComparer.Ordinal) { "EUR", "USD", "GBP" };

    private static readonly Expression<Func<Expense, ExpenseResponse>> ToResponseExpression =
        e => new ExpenseResponse(e.Id, e.Amount, e.Currency, e.Description, e.Date, e.CreatedAt);

    private static readonly Func<Expense, ExpenseResponse> ToResponse = ToResponseExpression.Compile();

    public static IEndpointRouteBuilder MapExpenseEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/expenses");

        group.MapPost("/", CreateAsync);
        group.MapGet("/", ListAsync);
        group.MapGet("/recent", RecentAsync);
        group.MapGet("/{id:guid}", GetByIdAsync);

        return routes;
    }

    private static async Task<IResult> GetByIdAsync(
        Guid id,
        ExpenseDbContext db,
        CancellationToken cancellationToken)
    {
        var expense = await db.Expenses
            .AsNoTracking()
            .Where(e => e.Id == id)
            .Select(ToResponseExpression)
            .FirstOrDefaultAsync(cancellationToken);

        return expense is null ? Results.NotFound() : Results.Ok(expense);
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

        var currency = string.IsNullOrWhiteSpace(request.Currency)
            ? "EUR"
            : request.Currency.Trim().ToUpperInvariant();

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

        DateOnly? ParseDate(string? value, string field)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            if (DateOnly.TryParseExact(value, "yyyy-MM-dd", out var parsed))
            {
                return parsed;
            }

            errors[field] = [$"{field} must be a valid date in YYYY-MM-DD format."];
            return null;
        }

        var fromDate = ParseDate(from, "From");
        var toDate = ParseDate(to, "To");

        if (fromDate.HasValue && toDate.HasValue && fromDate.Value > toDate.Value)
        {
            errors["From"] = ["From must not be after To."];
        }

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var expenses = await QueryExpenses(db, fromDate, toDate).ToListAsync(cancellationToken);

        return Results.Ok(expenses);
    }

    private static async Task<IResult> RecentAsync(
        ExpenseDbContext db,
        CancellationToken cancellationToken)
    {
        var earliest = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-6);

        var expenses = await QueryExpenses(db, earliest, toDate: null).ToListAsync(cancellationToken);

        return Results.Ok(expenses);
    }

    private static IQueryable<ExpenseResponse> QueryExpenses(
        ExpenseDbContext db, DateOnly? fromDate, DateOnly? toDate)
    {
        var query = db.Expenses.AsNoTracking();

        if (fromDate.HasValue)
        {
            query = query.Where(e => e.Date >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            query = query.Where(e => e.Date <= toDate.Value);
        }

        return query
            .OrderByDescending(e => e.Date)
            .ThenByDescending(e => e.CreatedAt)
            .Select(ToResponseExpression);
    }
}
