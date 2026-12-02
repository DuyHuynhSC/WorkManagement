using System;
using System.Data.Common;
using Oracle.ManagedDataAccess.Client;

namespace WorkManagement.Data;

public static class DbCommandExtensions
{
    public static void PrepareForDialect(this DbCommand cmd, IDbDialect dialect)
    {
        if (cmd is OracleCommand oracleCmd)
        {
            oracleCmd.BindByName = true;
        }
    }

    public static void AddParam(this DbCommand cmd, IDbDialect dialect, string name, object? value)
    {
        if (cmd is OracleCommand oracleCmd)
        {
            oracleCmd.BindByName = true;
        }

        var p = cmd.CreateParameter();
        p.ParameterName = dialect.FormatParam(name);
        p.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(p);
    }

    public static string GetSafeString(this DbDataReader reader, int ordinal, string defaultValue = "")
    {
        return reader.IsDBNull(ordinal) ? defaultValue : Convert.ToString(reader.GetValue(ordinal)) ?? defaultValue;
    }

    public static string? GetNullableString(this DbDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? null : Convert.ToString(reader.GetValue(ordinal));
    }

    public static int GetSafeInt32(this DbDataReader reader, int ordinal, int defaultValue = 0)
    {
        return reader.IsDBNull(ordinal) ? defaultValue : Convert.ToInt32(reader.GetValue(ordinal));
    }

    public static bool GetSafeBool(this DbDataReader reader, int ordinal, bool defaultValue = false)
    {
        return reader.IsDBNull(ordinal) ? defaultValue : Convert.ToInt32(reader.GetValue(ordinal)) != 0;
    }

    public static double GetSafeDouble(this DbDataReader reader, int ordinal, double defaultValue = 0.0)
    {
        return reader.IsDBNull(ordinal) ? defaultValue : Convert.ToDouble(reader.GetValue(ordinal));
    }
}
