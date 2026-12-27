namespace Vairas.McpServer.Business.Services;

/// <summary>
/// Runs a reading or preview tool. The session of the user and the access to the school are checked before the
/// owning service is asked and again after it has answered: a result is given out only when the access did not
/// change in between.
/// </summary>
public sealed class ToolExecutor(IMcpOwners owners, TimeProvider clock) : IToolExecutor
{
    public async Task<JsonElement> ExecuteAsync(
        string name,
        JsonElement arguments,
        McpActor actor,
        CancellationToken ct
    )
    {
        var tool = ToolCatalog.Definition(name);
        if (!actor.Scopes.Contains(ToolScopes.Of(name), StringComparer.Ordinal))
        {
            throw new ForbiddenException(FailureReasons.ToolScopeRequired);
        }

        InputRules.RequireId(actor.SchoolId);
        var normalized = ToolCatalog.Normalize(name, arguments, actor.SchoolId);

        actor = await owners.ReadmitAsync(actor, ct);
        var before = await AdmitToSchoolAsync(actor, ct);

        var result = tool.Preview
            ? Wire.Element(await owners.PreviewAsync(name, normalized, actor.SchoolId, actor, ct))
            : await owners.ReadToolAsync(name, normalized, actor.SchoolId, actor, ct);
        RequireContract(name, result);

        actor = await owners.ReadmitAsync(actor, ct);
        var after = await AdmitToSchoolAsync(actor, ct);
        if (after.AccessStamp != before.AccessStamp)
        {
            throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        }

        return result;
    }

    private async Task<SchoolAccess> AdmitToSchoolAsync(McpActor actor, CancellationToken ct)
    {
        var access = await owners.AccessAsync(actor.SchoolId, actor, ct);
        if (
            access.SchoolId != actor.SchoolId
            || access.ActorUserId != actor.UserId
            || string.IsNullOrWhiteSpace(access.AccessStamp)
        )
        {
            throw new ServiceUnavailableException(FailureReasons.InvalidAuthority);
        }

        InputRules.RequireFresh(actor.ValidUntil, clock.GetUtcNow());
        InputRules.RequireFresh(access.ValidUntil, clock.GetUtcNow());
        if (!access.Allowed)
        {
            throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        }

        return access;
    }

    /// <summary>A result that is too large or does not match the published schema of the tool is not given out.</summary>
    private static void RequireContract(string name, JsonElement result)
    {
        if (
            Encoding.UTF8.GetByteCount(result.GetRawText()) > ToolLimits.ResultBytes
            || result.ValueKind != JsonValueKind.Object
            || !OutputContracts.Valid(name, result)
        )
        {
            throw new ServiceUnavailableException(FailureReasons.ToolResultInvalid);
        }
    }
}
