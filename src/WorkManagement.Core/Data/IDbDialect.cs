using System.Collections.Generic;
using WorkManagement.Models;

namespace WorkManagement.Data;

public interface IDbDialect
{
    DatabaseProviderType Provider { get; }
    string ParameterPrefix { get; }
    string FormatParam(string name);
    IReadOnlyList<string> GetCreateSchemaStatements();
    string GetServerVersionQuery();
}

public static class DbDialectFactory
{
    public static IDbDialect GetDialect(DatabaseProviderType provider) => provider switch
    {
        DatabaseProviderType.Oracle => new OracleDialect(),
        DatabaseProviderType.SqlServer => new SqlServerDialect(),
        _ => new SqliteDialect()
    };
}
