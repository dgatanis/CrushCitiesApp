using System.Data;
using Microsoft.Data.SqlClient;

namespace SleeperFunctions.Application;

internal static class StoredProcedureCommand
{
    public static SqlCommand Create(
        SqlConnection connection,
        string procedureName,
        SqlTransaction? transaction = null) =>
        new(procedureName, connection, transaction)
        {
            CommandType = CommandType.StoredProcedure
        };
}
