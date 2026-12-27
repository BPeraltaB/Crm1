using Crm1.WindowsForms.Models;
using Microsoft.Data.Sqlite;
using Task = Crm1.WindowsForms.Models.Task;

namespace Crm1.WindowsForms.Services;

public sealed partial class SqlDataStore
{
    // Eliminar consulta la base completa. Guardar repite la misma consulta
    // bajo el bloqueo de la transacción, por si se añadió algún vínculo.
    internal void CheckClientDeletion(Guid id) => CheckDeletion("Clients", id);
    internal void CheckContactDeletion(Guid id) => CheckDeletion("Contacts", id);
    internal void CheckOrderDeletion(Guid id) => CheckDeletion("Orders", id);

    private void CheckDeletion(string table, Guid id) => Execute<object?>(connection =>
    {
        CheckDeletion(connection, null, table, id);
        return null;
    });

    private static void CheckDeletion(SqliteConnection connection, SqliteTransaction? transaction,
        string table, Guid id)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.Parameters.AddWithValue("@id", id.ToString());
        if (table == "Orders")
        {
            command.CommandText = "SELECT COUNT(*) AS Presupuestos FROM Quotes WHERE OrderId = @id";
        }
        else if (table is "Clients" or "Contacts")
        {
            command.Parameters.AddWithValue("@type",
                table == "Clients" ? nameof(TaskRelatedType.Client) : nameof(TaskRelatedType.Prospect));
            command.CommandText = """
                SELECT
                    (SELECT COUNT(*) FROM Tasks WHERE RelatedType = @type AND RelatedId = @id) AS Tareas,
                    (SELECT COUNT(*) FROM Reminders WHERE RelatedType = @type AND RelatedId = @id) AS Recordatorios,
                    (SELECT COUNT(*) FROM Opportunities WHERE RelatedType = @type AND RelatedId = @id) AS Oportunidades,
                    (SELECT COUNT(*) FROM Quotes WHERE RelatedType = @type AND RelatedId = @id) AS Presupuestos,
                    (SELECT COUNT(*) FROM Orders WHERE @type = 'Client' AND ClientId = @id) AS "Pedidos y abonos"
                """;
        }
        else
        {
            return;
        }

        using var reader = command.ExecuteReader();
        reader.Read();
        var links = new List<string>();
        for (int i = 0; i < reader.FieldCount; i++)
        {
            long count = reader.GetInt64(i);
            if (count > 0)
            {
                links.Add($"{reader.GetName(i)}: {count}");
            }
        }
        if (links.Count > 0)
        {
            throw new InvalidOperationException(
                "No se puede eliminar el registro porque tiene vínculos guardados:\n\n" +
                string.Join("\n", links) + "\n\nRevisa esos vínculos antes de eliminarlo.");
        }
    }

    // Las sustituciones completas también deben distinguir una baja real
    // de la reinserción de un registro que conserva su identificador.
    private static void CheckRemovedIds(SqliteConnection connection, SqliteTransaction transaction,
        string table, IEnumerable<Guid> retained)
    {
        var ids = retained.ToHashSet();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT Id FROM {table}";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            Guid id = reader.GetGuid(0);
            if (!ids.Contains(id))
            {
                CheckDeletion(connection, transaction, table, id);
            }
        }
    }

    // En un formulario ya abierto, el desplegable puede incluir titulares
    // eliminados o convertidos por otro módulo desde la última lectura.
    internal void SaveTaskChanges(List<Task> tasks) =>
        ReplaceRelatedRows("Tasks", tasks, InsertTaskRow, checkOwners: true);

    internal void SaveReminderChanges(List<Reminder> reminders) =>
        ReplaceRelatedRows("Reminders", reminders, InsertReminderRow, checkOwners: true);

    internal void SaveOpportunityChanges(List<Opportunity> opportunities) =>
        ReplaceRelatedRows("Opportunities", opportunities, InsertOpportunityRow, checkOwners: true);

    private void ReplaceRelatedRows<T>(string table, List<T> rows,
        Action<SqliteConnection, SqliteTransaction, T> insert, bool checkOwners) =>
        InTransaction<object?>((connection, transaction) =>
        {
            ExecuteNonQuery(connection, transaction, $"DELETE FROM {table}");
            foreach (T row in rows)
            {
                insert(connection, transaction, row);
            }
            if (checkOwners)
            {
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = $"""
                    SELECT 1 FROM {table} AS r
                    WHERE NOT EXISTS (SELECT 1 FROM Clients WHERE r.RelatedType = 'Client' AND Id = r.RelatedId)
                      AND NOT EXISTS (SELECT 1 FROM Contacts WHERE r.RelatedType = 'Prospect' AND Id = r.RelatedId)
                    LIMIT 1
                    """;
                if (command.ExecuteScalar() is not null)
                {
                    throw new InvalidOperationException(
                        "El titular ya no existe o se ha convertido en cliente. Revisa el vínculo antes de guardar.");
                }
            }
            return null;
        });
}
