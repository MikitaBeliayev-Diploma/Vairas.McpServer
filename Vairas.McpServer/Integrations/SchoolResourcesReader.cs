namespace Vairas.McpServer.Integrations;

/// <summary>
/// Names and identifiers of the school's branches, groups, people and vehicles from their owners. Each owner decides
/// what the caller may see; a part it refuses is reported as unavailable instead of failing the whole answer.
/// </summary>
public sealed class SchoolResourcesReader(
    OwnerTransport transport,
    DependencyOptions options,
    DelegatedTokens delegated
)
{
    private const string Branches = "branches";
    private const string Groups = "groups";
    private const string People = "people";
    private const string Vehicles = "vehicles";

    public async Task<JsonElement> ReadAsync(Guid school, McpActor actor, CancellationToken ct)
    {
        var scope = ToolScopes.Of(ToolNames.GetSchoolResources);
        var schoolToken = await delegated.ForOwnerAsync(actor, IntegrationConstants.SchoolManagement, scope, ct);
        var vehicleToken = await delegated.ForOwnerAsync(actor, IntegrationConstants.VehicleManagement, scope, ct);

        var unavailable = new List<string>();
        var limit = IntegrationConstants.ResourceListLimit;
        var branches = await ReadPartAsync(
            Branches,
            $"api/v1/schools/{school:D}/branches",
            schoolToken,
            unavailable,
            ct
        );
        var groups = await ReadPartAsync(Groups, $"api/v1/schools/{school:D}/groups", schoolToken, unavailable, ct);
        var people = await ReadPartAsync(People, $"api/v1/schools/{school:D}/people", schoolToken, unavailable, ct);
        var vehicles = await ReadPartAsync(
            Vehicles,
            $"api/v1/schools/{school:D}/vehicles?limit={limit}",
            vehicleToken,
            unavailable,
            ct
        );

        return Wire.Element(
            new
            {
                branches = Items(branches, school)
                    .Select(branch => new
                    {
                        branchId = Text(branch, "branchId"),
                        name = Text(branch, "name"),
                        city = Text(branch, "city"),
                        status = Text(branch, "status"),
                    })
                    .ToArray(),
                groups = Items(groups, school)
                    .Select(group => new
                    {
                        groupId = Text(group, "groupId"),
                        branchId = Text(group, "branchId"),
                        name = Text(group, "name"),
                        categoryCode = Text(group, "categoryCode"),
                    })
                    .ToArray(),
                people = people is null
                    ? null
                    : Items(people, school)
                        .Select(person => new
                        {
                            userId = Text(person, "userId"),
                            firstName = Text(person, "firstName"),
                            lastName = Text(person, "lastName"),
                            roles = Texts(person, "roles"),
                            studentId = Text(person, "studentId"),
                            teacherId = Text(person, "teacherId"),
                        })
                        .ToArray(),
                vehicles = vehicles is null
                    ? null
                    : Items(PageItems(vehicles.Value), school)
                        .Select(vehicle => new
                        {
                            vehicleId = Text(vehicle, "vehicleId"),
                            branchId = Text(vehicle, "branchId"),
                            registrationNumber = Text(vehicle, "registrationNumber"),
                            manufacturer = Text(vehicle, "manufacturer"),
                            model = Text(vehicle, "model"),
                            transmission = Text(vehicle, "transmission"),
                            status = Text(vehicle, "status"),
                            categories = Texts(vehicle, "categories"),
                            teacherIds = AssignedTeachers(vehicle),
                        })
                        .ToArray(),
                unavailable,
            }
        );
    }

    /// <summary>One list of the school. A list the owner does not show the caller is noted and left out.</summary>
    private async Task<JsonElement?> ReadPartAsync(
        string part,
        string path,
        string token,
        List<string> unavailable,
        CancellationToken ct
    )
    {
        try
        {
            return await transport.SendAsync(options.BusinessApiBaseUrl, path, HttpMethod.Get, null, token, ct);
        }
        catch (NotFoundException)
        {
            unavailable.Add(part);
            return null;
        }
    }

    /// <summary>The items of a list that belong to the school, or to no school in particular, up to the limit.</summary>
    private static IEnumerable<JsonElement> Items(JsonElement? list, Guid school)
    {
        if (list is not { ValueKind: JsonValueKind.Array } array)
        {
            return [];
        }

        return array
            .EnumerateArray()
            .Where(item =>
                !item.TryGetProperty(ToolArguments.SchoolId, out var owner)
                || owner.ValueKind != JsonValueKind.String
                || owner.GetGuid() == school
            )
            .Take(IntegrationConstants.ResourceListLimit);
    }

    /// <summary>Vehicles come as a page; its items are the list.</summary>
    private static JsonElement? PageItems(JsonElement page)
    {
        return page.ValueKind == JsonValueKind.Object && page.TryGetProperty("items", out var items) ? items : null;
    }

    private static string? Text(JsonElement item, string name)
    {
        return item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static string?[] Texts(JsonElement item, string name)
    {
        return item.TryGetProperty(name, out var values) && values.ValueKind == JsonValueKind.Array
            ? values
                .EnumerateArray()
                .Where(v => v.ValueKind == JsonValueKind.String)
                .Select(v => v.GetString())
                .ToArray()
            : [];
    }

    private static string?[] AssignedTeachers(JsonElement vehicle)
    {
        return
            vehicle.TryGetProperty("teacherAssignments", out var assignments)
            && assignments.ValueKind == JsonValueKind.Array
            ? assignments
                .EnumerateArray()
                .Select(assignment => Text(assignment, "teacherId"))
                .Where(teacher => teacher is not null)
                .ToArray()
            : [];
    }
}
