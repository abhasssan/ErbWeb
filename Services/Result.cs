using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>Outcome of a service call: success, or a message that can be shown to the user.</summary>
public readonly record struct Result(bool Ok, string? Error)
{
    public static Result Success() => new(true, null);
    public static Result Fail(string error) => new(false, error);
}

public static class DbContextExtensions
{
    /// <summary>
    /// Saves changes and turns the common database problems into messages for the user:
    /// concurrent edits (RowVersion), duplicates and records that are still in use.
    /// </summary>
    public static async Task<Result> TrySaveAsync(this DbContext db)
    {
        try
        {
            await db.SaveChangesAsync();
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Fail("Someone else changed or deleted this record while you were editing it. Reload and try again.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql)
        {
            return sql.Number switch
            {
                2601 or 2627 => Result.Fail("A record with the same code, name or email already exists."),
                547 => Result.Fail("This record is linked to other data, so it cannot be changed or deleted this way."),
                _ => Result.Fail("Database error: " + sql.Message)
            };
        }
    }
}
