using Crm1.WindowsForms.Models;

namespace Crm1.WindowsForms.Services;

/// <summary>
/// Compara los valores de dos filas del mismo Id. Guardar y Cancelar usan
/// los mismos campos, independientemente de la posición de la fila en la tabla.
/// </summary>
internal static class RecordComparison
{
    internal static bool Equal(Client a, Client b) =>
        (a.FirstName, a.LastName1, a.LastName2, a.TaxId, a.Address, a.PostalCode, a.City,
            a.Province, a.Phone, a.Email, a.Notes, a.RegistrationDate, a.Status) ==
        (b.FirstName, b.LastName1, b.LastName2, b.TaxId, b.Address, b.PostalCode, b.City,
            b.Province, b.Phone, b.Email, b.Notes, b.RegistrationDate, b.Status);

    internal static bool Equal(Contact a, Contact b) =>
        (a.FirstName, a.LastName1, a.LastName2, a.TaxId, a.Address, a.PostalCode, a.City,
            a.Province, a.Phone, a.Email, a.Notes, a.RegistrationDate, a.Status) ==
        (b.FirstName, b.LastName1, b.LastName2, b.TaxId, b.Address, b.PostalCode, b.City,
            b.Province, b.Phone, b.Email, b.Notes, b.RegistrationDate, b.Status);

    internal static bool Equal(Order a, Order b) =>
        (a.Kind, a.OrderDate, a.Amount, a.Reference, a.Description, a.ClientId) ==
        (b.Kind, b.OrderDate, b.Amount, b.Reference, b.Description, b.ClientId);

    internal static bool Equal(Quote a, Quote b) =>
        (a.QuoteDate, a.Amount, a.Reference, a.Description, a.Status, a.RelatedId, a.RelatedType, a.OrderId) ==
        (b.QuoteDate, b.Amount, b.Reference, b.Description, b.Status, b.RelatedId, b.RelatedType, b.OrderId);
}
