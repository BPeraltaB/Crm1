using Crm1.WindowsForms.Models;
using Microsoft.Data.Sqlite;

namespace Crm1.WindowsForms.Services;

// La confirmación corresponde a los datos del futuro que se le mostraron al usuario.
internal sealed record ClientConversion(Contact Prospect, Client Client);

public sealed partial class SqlDataStore
{
    // El bloqueo de escritura abarca la comprobación de la vista, las altas,
    // las reasignaciones y las bajas. Dispose revierte si no se llega a Commit.
    private T InTransaction<T>(Func<SqliteConnection, SqliteTransaction, T> operation) =>
        Execute(connection =>
        {
            EnsureSchemaAndMigrate(connection);
            using SqliteTransaction transaction = connection.BeginTransaction();
            T result = operation(connection, transaction);
            transaction.Commit();
            return result;
        });

    internal List<Client> SaveClientChanges(List<Client> original, List<Client> edited) =>
        InTransaction((connection, transaction) =>
        {
            ApplyChanges(connection, transaction, "Clients", original, edited,
                client => client.Id, RecordComparison.Equal, MapClient, InsertClientRow);
            List<Client> clients = LoadTable(connection, "Clients", MapClient, transaction);
            CheckClientDocuments(clients);
            return clients;
        });

    internal (int Moved, List<Contact> Contacts, HashSet<string> Documents) SaveContactChanges(
        List<Contact> original, List<Contact> edited,
        IReadOnlyCollection<ClientConversion> conversions) =>
        InTransaction((connection, transaction) =>
        {
            // La baja de cada convertido se hace junto con su alta de cliente.
            var convertedIds = conversions.Select(item => item.Prospect.Id).ToHashSet();
            ApplyChanges(connection, transaction, "Contacts",
                original.Where(contact => !convertedIds.Contains(contact.Id)), edited,
                contact => contact.Id, RecordComparison.Equal, MapContact, InsertContactRow);
            int moved = ConvertProspects(connection, transaction, conversions);

            var documents = LoadTable(connection, "Clients", MapClient, transaction)
                .Select(client => SpanishDocuments.Normalize(client.TaxId)).ToHashSet();
            List<Contact> contacts = LoadTable(connection, "Contacts", MapContact, transaction);
            foreach (Contact contact in contacts)
            {
                if (contact.TaxId.Length > 0 && documents.Contains(SpanishDocuments.Normalize(contact.TaxId)))
                {
                    throw new InvalidOperationException("El documento de un futuro cliente ya está registrado en Clientes.");
                }
            }
            return (moved, contacts, documents);
        });

    internal (List<Order> Orders, List<Client> Clients) SaveOrderChanges(List<Order> original, List<Order> edited) =>
        InTransaction((connection, transaction) =>
        {
            var changed = ApplyChanges(connection, transaction, "Orders", original, edited,
                order => order.Id, RecordComparison.Equal, MapOrder, InsertOrderRow);
            List<Client> clients = LoadTable(connection, "Clients", MapClient, transaction);
            var clientIds = clients.Select(client => client.Id).ToHashSet();
            if (changed.Any(order => !clientIds.Contains(order.ClientId)))
            {
                throw new InvalidOperationException("El cliente del pedido o abono ya no existe. Revisa el vínculo.");
            }
            return (LoadTable(connection, "Orders", MapOrder, transaction), clients);
        });

    internal (List<Quote> Quotes, List<Client> Clients, List<Contact> Contacts) SaveQuoteChanges(
        List<Quote> original, List<Quote> edited,
        IReadOnlyCollection<Order> orders, IReadOnlyCollection<ClientConversion> conversions) =>
        InTransaction((connection, transaction) =>
        {
            foreach (Order order in orders)
            {
                if (!edited.Any(quote => quote.OrderId == order.Id && quote.Status == QuoteStatus.Accepted
                    && quote.RelatedType == TaskRelatedType.Client && quote.RelatedId == order.ClientId))
                {
                    throw new InvalidOperationException("Un pedido pendiente ya no corresponde a su presupuesto aceptado.");
                }
                InsertOrderRow(connection, transaction, order);
            }

            var changed = ApplyChanges(connection, transaction, "Quotes", original, edited,
                quote => quote.Id, RecordComparison.Equal, MapQuote, InsertQuoteRow);

            // Reasignar al final incluye los presupuestos de otros años y estados,
            // también los que no estaban en pantalla al confirmar la conversión.
            ConvertProspects(connection, transaction, conversions);
            List<Quote> quotes = LoadTable(connection, "Quotes", MapQuote, transaction);
            List<Client> clients = LoadTable(connection, "Clients", MapClient, transaction);
            List<Contact> contacts = LoadTable(connection, "Contacts", MapContact, transaction);

            // Una fila nueva también puede proceder de un desplegable antiguo.
            // Comprobar el titular definitivo después de las reasignaciones.
            var owners = clients.Select(client => (client.Id, TaskRelatedType.Client))
                .Concat(contacts.Select(contact => (contact.Id, TaskRelatedType.Prospect))).ToHashSet();
            var changedIds = changed.Select(quote => quote.Id).ToHashSet();
            if (quotes.Any(quote => changedIds.Contains(quote.Id) && !owners.Contains((quote.RelatedId, quote.RelatedType))))
            {
                throw new InvalidOperationException("El titular del presupuesto ya no existe o se ha convertido en cliente. Revisa el vínculo.");
            }
            return (quotes, clients, contacts);
        });

    private static int ConvertProspects(SqliteConnection connection, SqliteTransaction transaction,
        IReadOnlyCollection<ClientConversion> conversions)
    {
        if (conversions.Count == 0)
        {
            return 0;
        }

        var contacts = LoadTable(connection, "Contacts", MapContact, transaction).ToDictionary(c => c.Id);
        int moved = 0;
        foreach (ClientConversion conversion in conversions)
        {
            Guid id = conversion.Prospect.Id;
            if (!contacts.Remove(id, out Contact? stored) || !RecordComparison.Equal(stored, conversion.Prospect))
            {
                throw new InvalidOperationException("El futuro cliente ha cambiado o ya se ha convertido. Revisa sus datos.");
            }

            InsertClientRow(connection, transaction, conversion.Client);
            moved += RelinkRelatedRecords(connection, transaction, id, conversion.Client.Id);
            ExecuteNonQuery(connection, transaction, "DELETE FROM Contacts WHERE Id = @id", ("@id", id.ToString()));
        }
        CheckClientDocuments(LoadTable(connection, "Clients", MapClient, transaction));
        return moved;
    }

    // La validación inicial del formulario pudo hacerse antes de otra alta.
    private static void CheckClientDocuments(List<Client> clients)
    {
        var documents = new HashSet<string>();
        foreach (Client client in clients)
        {
            if (!documents.Add(SpanishDocuments.Normalize(client.TaxId)))
            {
                throw new InvalidOperationException("El documento está repetido en Clientes.");
            }
        }
    }

    // Solo los Id cargados en la vista pueden ser bajas. Una fila sin cambios
    // locales nunca se reescribe: puede haber cambiado de titular o desaparecido.
    private static IReadOnlyCollection<T> ApplyChanges<T>(SqliteConnection connection, SqliteTransaction transaction, string table,
        IEnumerable<T> original, List<T> edited, Func<T, Guid> id, Func<T, T, bool> equal,
        Func<SqliteDataReader, T> map, Action<SqliteConnection, SqliteTransaction, T> insert) where T : class
    {
        var stored = LoadTable(connection, table, map, transaction).ToDictionary(id);
        var pending = edited.ToDictionary(id);
        foreach (T previous in original)
        {
            Guid key = id(previous);
            if (pending.TryGetValue(key, out T? current) && equal(previous, current))
            {
                pending.Remove(key);
                continue;
            }

            if (!stored.TryGetValue(key, out T? row) || !equal(previous, row))
            {
                throw new InvalidOperationException(
                    "Otro módulo ha cambiado o eliminado el registro. Se conservan tus cambios en pantalla. " +
                    "Revisa el registro antes de volver a guardar.");
            }

            if (current is null)
            {
                CheckDeletion(connection, transaction, table, key);
            }
            // Las modificaciones se vuelven a insertar en esta misma transacción.
            ExecuteNonQuery(connection, transaction, $"DELETE FROM {table} WHERE Id = @id", ("@id", key.ToString()));
        }
        foreach (T item in pending.Values)
        {
            insert(connection, transaction, item);
        }
        return pending.Values;
    }
}
