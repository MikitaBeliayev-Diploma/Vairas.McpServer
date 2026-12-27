namespace Vairas.McpServer.Business.Tests.Infrastructure;

/// <summary>Assertions the tests share: a refusal of the service, whatever its kind.</summary>
internal static class Expect
{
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

    public static Task<VairasBaseException> ThrowsBusinessAsync(Func<Task> action)
    {
        return CatchAsync<VairasBaseException>(action);
    }

    public static VairasBaseException ThrowsBusiness(Action action)
    {
        return Assert.Catch<VairasBaseException>(() => action())!;
    }
}
