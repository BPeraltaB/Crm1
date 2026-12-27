using Microsoft.Data.Sqlite;

namespace Crm1.WindowsForms.Services;

public sealed partial class SqlDataStore
{
    internal const string RecoveryMessage =
        "No se ha podido verificar Data/crm1.db. La base puede estar dañada o no ser accesible. " +
        "Se ha bloqueado la escritura.\n\n" +
        "Cierra CRM1 y comprueba el acceso al archivo. Si está dañado, conserva el original aparte " +
        "y restaura manualmente una copia válida de Data/backup con el nombre Data/crm1.db.";

    // Los errores de validación o una escritura fallida que se puede reintentar
    // no deben bloquear el formulario como lo haría una base ilegible.
    internal static bool IsDatabaseFailure(Exception error) =>
        error.InnerException is InvalidDataException or SqliteException { SqliteErrorCode: 11 or 26 };

    internal static SqliteConnection CreateConnection(string path, SqliteOpenMode mode) =>
        new(new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString());

    // Comprobar antes de crear tablas: SQLite considera válido un archivo de
    // cero bytes y podría inicializarlo como si fuera una primera ejecución.
    internal static void VerifyDatabase(SqliteConnection connection, bool forBackup = false)
    {
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA integrity_check";
            if (command.ExecuteScalar() is not "ok")
            {
                throw new InvalidDataException(RecoveryMessage);
            }

            // Una migración interrumpida solo puede reintentarse con las dos
            // tablas vacías. Importar JSON sobre datos existentes los borraría.
            command.CommandText = "SELECT EXISTS(SELECT Id FROM Clients) OR EXISTS(SELECT Id FROM Contacts)";
            bool hasOwners = (long)command.ExecuteScalar()! != 0;
            if (!HasSchemaValue(connection, null, MigrationKey))
            {
                if (hasOwners)
                {
                    throw new InvalidDataException(RecoveryMessage);
                }
                if (forBackup)
                {
                    throw new InvalidOperationException("La primera importación de datos todavía no se ha completado.");
                }
            }

            // SQLite puede estar íntegro aunque haya fechas o identificadores
            // ilegibles. Validar con los lectores de CRM1 antes de escribir.
            LoadTable(connection, "Clients", MapClient);
            LoadTable(connection, "Contacts", MapContact);
            // Una versión anterior puede carecer de módulos completos.
            // Si la tabla existe debe tener todas las columnas esperadas.
            command.CommandText = "SELECT name FROM sqlite_schema WHERE type = 'table'";
            var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    tables.Add(reader.GetString(0));
                }
            }
            if (tables.Contains("Tasks"))
            {
                string tasks = HasColumn(connection, null, "Tasks", "Title") ? "LegacyTasks" : "Tasks";
                LoadTable(connection, tasks, MapTask);
            }
            if (tables.Contains("Reminders"))
            {
                LoadTable(connection, "Reminders", MapReminder);
            }
            if (tables.Contains("Opportunities"))
            {
                LoadTable(connection, "Opportunities", MapOpportunity);
            }
            if (tables.Contains("Quotes") || tables.Contains("Orders"))
            {
                LoadTable(connection, "Quotes", MapQuote);
                LoadTable(connection, "Orders", MapOrder);
            }
        }
        catch (Exception ex) when (ex is SqliteException or FormatException or ArgumentException or OverflowException or InvalidCastException)
        {
            throw new InvalidDataException(RecoveryMessage, ex);
        }
    }
}
