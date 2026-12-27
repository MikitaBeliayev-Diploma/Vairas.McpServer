namespace Vairas.McpServer.Business.Tests.Services;

[Category("Unit")]
public sealed class CanonicalJsonTests
{
    [TestCase("{\"b\":2,\"a\":1}", "{\"a\":1,\"b\":2}")]
    [TestCase("[null,true,false,0,-2]", "[null,true,false,0,-2]")]
    [TestCase("{\"text\":\"Литва🚗\"}", "{\"text\":\"Литва🚗\"}")]
    [TestCase("\"\\b\\t\\n\\f\\r\\\"\\\\\\u0001\"", "\"\\b\\t\\n\\f\\r\\\"\\\\\\u0001\"")]
    public void Canonical_JSON_is_sorted_UTF8_and_preserves_array_order(string json, string canonical)
    {
        using var parsed = JsonDocument.Parse(json);
        Assert.That(CanonicalJson.Serialize(parsed.RootElement), Is.EqualTo(canonical));
        Assert.That(CanonicalJson.Hash(parsed.RootElement).Length, Is.EqualTo(64));
    }

    [TestCase("{\"a\":1,\"a\":2}")]
    [TestCase("1.25")]
    [TestCase("9007199254740992")]
    [TestCase("-9007199254740992")]
    public void Ambiguous_or_unsafe_canonical_arguments_are_rejected(string json)
    {
        using var parsed = JsonDocument.Parse(json);
        Expect.ThrowsBusiness(() => CanonicalJson.Serialize(parsed.RootElement));
    }
}
