namespace Vairas.McpServer.Tests.Infrastructure;

/// <summary>Assertions the tests share: the one item of a sequence, a refusal of the service and its kind.</summary>
internal static class Expect
{
    /// <summary>The only item of the sequence; fails when there is none or more than one.</summary>
    public static T Single<T>(IEnumerable<T> items)
    {
        var found = items.ToList();
        Assert.That(found, Has.Count.EqualTo(1));
        return found[0];
    }

    /// <summary>The only item of the sequence that matches; fails when none or more than one does.</summary>
    public static T Single<T>(IEnumerable<T> items, Func<T, bool> matches)
    {
        return Single(items.Where(matches));
    }

    public static void All<T>(IEnumerable<T> items, Action<T> check)
    {
        foreach (var item in items)
        {
            check(item);
        }
    }

    /// <summary>The exception the action throws; fails unless it is of the given type or derives from it.</summary>
    public static async Task<TException> CatchAsync<TException>(Func<Task> action)
        where TException : Exception
    {
        try
        {
            await action();
        }
        catch (TException exception)
        {
            return exception;
        }

        Assert.Fail($"Expected {typeof(TException).Name}, but nothing was thrown.");
        throw new UnreachableException();
    }

    /// <summary>The refusal of the service the action ends with, whatever its kind.</summary>
    public static Task<VairasBaseException> ThrowsBusinessAsync(Func<Task> action)
    {
        return CatchAsync<VairasBaseException>(action);
    }

    public static VairasBaseException ThrowsBusiness(Action action)
    {
        return Assert.Catch<VairasBaseException>(() => action())!;
    }

    /// <summary>The HTTP status a refusal of this kind stands for.</summary>
    public static int HttpStatus(this VairasBaseException exception)
    {
        return exception switch
        {
            BadRequestException => 400,
            UnauthorizedException => 401,
            ForbiddenException => 403,
            NotFoundException => 404,
            ConflictException => 409,
            UnprocessableEntityException => 422,
            ServiceUnavailableException => 503,
            _ => 500,
        };
    }
}
