using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace NasimXray.Api.Services;

// Turns an exception nobody handled into the right plain answer, so a database complaint (a value too long, a duplicate, a
// character PostgreSQL refuses) becomes a clean 400/409 with a sentence, not a bare 500. Nothing of the exception - no SQL, path
// or stack - is ever sent to the client; the details go to the server log.
public static class ApiErrors
{
    public static (int Status, string? Message) Describe(Exception? error)
    {
        for (var e = error; e is not null; e = e.InnerException)
        {
            switch (e)
            {
                case DbUpdateConcurrencyException:
                    return (409, "This record was changed by someone else. Reload and try again.");
                case OperationCanceledException:
                    return (499, null);                                   // the caller went away: nothing to answer
                case Microsoft.AspNetCore.Http.BadHttpRequestException bad:
                    return (bad.StatusCode, "The request is not valid.");
                case PostgresException pg:
                    return pg.SqlState switch
                    {
                        "23505" => (409, "That value is already in use."),
                        "23503" => (409, "This record is still in use, or refers to something that no longer exists."),
                        "22001" => (400, "A value is too long."),
                        "22021" or "22P05" => (400, "A value contains characters that are not allowed."),
                        "22003" or "22P02" or "22007" or "22008" => (400, "A number or date is not valid."),
                        "40001" or "40P01" => (409, "The change conflicted with another one. Try again."),
                        _ => (500, null),
                    };
            }
        }

        return (500, null);
    }
}
