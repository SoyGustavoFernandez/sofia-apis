namespace SOFIA.IntegrationTests.Sunat;

// One database and one fake billing API for every billing flow test, run one after the other
[CollectionDefinition(Name)]
public sealed class SunatFacturacionCollection : ICollectionFixture<SunatWebAppFactory>
{
    public const string Name = "SunatFacturacion";
}
