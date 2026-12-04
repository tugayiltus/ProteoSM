namespace ProteoSM.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Test settings from environment variables: <c>PROTEOSM_&lt;name&gt;</c>.
/// </summary>
public static class TestEnvironment
{
    public const string Prefix = "PROTEOSM_";

    public static string? Get(string name) =>
        Environment.GetEnvironmentVariable(Prefix + name);
}
