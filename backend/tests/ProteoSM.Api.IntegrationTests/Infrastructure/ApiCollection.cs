namespace ProteoSM.Api.IntegrationTests.Infrastructure;

/// <summary>
/// API tests share one host and database per collection and run one after another inside it. The tests are split
/// over <see cref="ApiCollection"/> and <see cref="ApiCollection2"/> to <see cref="ApiCollection4"/>, which xunit
/// runs in parallel, each on its own database.
/// </summary>
[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}

/// <summary>Second parallel share of the API tests; see <see cref="ApiCollection"/>.</summary>
[CollectionDefinition(Name)]
public sealed class ApiCollection2 : ICollectionFixture<ApiFactory>
{
    public const string Name = "api-2";
}

/// <summary>Third parallel share of the API tests; see <see cref="ApiCollection"/>.</summary>
[CollectionDefinition(Name)]
public sealed class ApiCollection3 : ICollectionFixture<ApiFactory>
{
    public const string Name = "api-3";
}

/// <summary>Fourth parallel share of the API tests; see <see cref="ApiCollection"/>.</summary>
[CollectionDefinition(Name)]
public sealed class ApiCollection4 : ICollectionFixture<ApiFactory>
{
    public const string Name = "api-4";
}
