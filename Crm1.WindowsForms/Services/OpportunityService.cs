using Crm1.WindowsForms.Models;

namespace Crm1.WindowsForms.Services;

/// <summary>
/// Error de validación de una oportunidad sobre un campo concreto.
/// </summary>
public sealed class OpportunityValidationError
{
    /// <summary>
    /// Campo del modelo afectado (nombre de la propiedad, en inglés).
    /// </summary>
    public string Field { get; init; } = string.Empty;

    /// <summary>
    /// Mensaje de error para el usuario, en español.
    /// </summary>
    public string Message { get; init; } = string.Empty;
}

/// <summary>
/// Error de validación asociado a una fila de la tabla de oportunidades.
/// </summary>
public sealed class OpportunityRowValidationError
{
    /// <summary>
    /// Índice (base cero) de la oportunidad dentro de la lista validada.
    /// </summary>
    public int RowIndex { get; init; }

    /// <summary>
    /// Error del campo concreto.
    /// </summary>
    public OpportunityValidationError Error { get; init; } = new();
}

/// <summary>
/// Reglas de negocio de las oportunidades (specs/011): título obligatorio,
/// vínculo obligatorio con un cliente o futuro cliente existente, valor
/// estimado opcional pero mayor que cero, cierre previsto obligatorio y nunca
/// anterior a la fecha de creación, y fecha de creación no anterior a hoy al
/// dar de alta (modificar un existente nunca se bloquea por su fecha
/// histórica, igual que los presupuestos, specs/009 §5). Vive fuera de los
/// formularios (constitución, punto 3).
/// </summary>
public sealed class OpportunityService
{
    // Registros vinculables conocidos: Id → tipo (lo construye el formulario
    // con los clientes y futuros clientes de la base).
    private readonly IReadOnlyDictionary<Guid, TaskRelatedType> _relatedRecords;

    /// <summary>
    /// Crea el servicio con los registros vinculables existentes en la base.
    /// </summary>
    public OpportunityService(IReadOnlyDictionary<Guid, TaskRelatedType> relatedRecords)
    {
        _relatedRecords = relatedRecords;
    }

    /// <summary>
    /// Valida una oportunidad concreta; devuelve el error del primer campo
    /// que falla o null si es correcta. La fecha de creación no puede ser
    /// anterior a hoy SOLO al dar de alta (isNewCreation): modificar un
    /// registro existente nunca se bloquea por su fecha histórica
    /// (specs/011, specs/009 §5).
    /// </summary>
    public OpportunityValidationError? Validate(Opportunity opportunity, bool isNewCreation = false)
    {
        if (opportunity.Title.Trim().Length == 0)
        {
            return new OpportunityValidationError
            {
                Field = nameof(Opportunity.Title),
                Message = "La celda está vacía."
            };
        }

        if (opportunity.CreatedAt == default)
        {
            return new OpportunityValidationError
            {
                Field = nameof(Opportunity.CreatedAt),
                Message = "La celda está vacía."
            };
        }

        if (isNewCreation && opportunity.CreatedAt.Date < DateTime.Today)
        {
            return new OpportunityValidationError
            {
                Field = nameof(Opportunity.CreatedAt),
                Message = "La fecha no puede ser anterior a hoy."
            };
        }

        if (opportunity.ExpectedCloseAt == default)
        {
            return new OpportunityValidationError
            {
                Field = nameof(Opportunity.ExpectedCloseAt),
                Message = "La celda está vacía."
            };
        }

        if (opportunity.ExpectedCloseAt.Date < opportunity.CreatedAt.Date)
        {
            return new OpportunityValidationError
            {
                Field = nameof(Opportunity.ExpectedCloseAt),
                Message = "El cierre previsto no puede ser anterior a la fecha de creación."
            };
        }

        if (opportunity.EstimatedValue is decimal value && value <= 0)
        {
            return new OpportunityValidationError
            {
                Field = nameof(Opportunity.EstimatedValue),
                Message = "El valor debe ser mayor que cero."
            };
        }

        if (!_relatedRecords.TryGetValue(opportunity.RelatedId, out TaskRelatedType type)
            || type != opportunity.RelatedType)
        {
            return new OpportunityValidationError
            {
                Field = nameof(Opportunity.RelatedId),
                Message = "Debes elegir un cliente o futuro cliente."
            };
        }

        return null;
    }

    /// <summary>
    /// Valida todas las oportunidades y devuelve un error por fila defectuosa.
    /// </summary>
    public List<OpportunityRowValidationError> ValidateOpportunities(List<Opportunity> opportunities)
    {
        var errors = new List<OpportunityRowValidationError>();
        for (int i = 0; i < opportunities.Count; i++)
        {
            OpportunityValidationError? error = Validate(opportunities[i]);
            if (error is not null)
            {
                errors.Add(new OpportunityRowValidationError { RowIndex = i, Error = error });
            }
        }
        return errors;
    }

    /// <summary>
    /// Indica si una oportunidad pasa el filtro del listado (specs/011 §3):
    /// coincidencia parcial, sin mayúsculas ni tildes, en las columnas
    /// visibles — relatedName es el texto del vínculo tal como se muestra y
    /// estimatedValue el texto del valor tal como se pinta. Un texto vacío
    /// deja pasar todo.
    /// </summary>
    public static bool MatchesFilter(Opportunity opportunity, string? text, string relatedName)
    {
        string normalized = SearchService.NormalizeText(text ?? string.Empty);
        if (normalized.Length == 0)
        {
            return true;
        }

        return SearchableValues(opportunity, relatedName).Any(value =>
            value.Length > 0 && SearchService.NormalizeText(value).Contains(normalized, StringComparison.Ordinal));
    }

    // Valores visibles de una oportunidad en el orden de las columnas.
    private static IEnumerable<string> SearchableValues(Opportunity opportunity, string relatedName)
    {
        yield return opportunity.Title;
        yield return relatedName;
        yield return opportunity.Description;
        yield return opportunity.EstimatedValue is decimal value ? SpanishPrice.Format(value) : string.Empty;
        yield return StatusText(opportunity.Status);
        yield return opportunity.CreatedAt.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        yield return opportunity.ExpectedCloseAt.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Etiqueta en español del estado (constitución, punto 6); coincide con
    /// los elementos del desplegable del Designer.
    /// </summary>
    public static string StatusText(OpportunityStatus status) => status switch
    {
        OpportunityStatus.InProgress => "En curso",
        OpportunityStatus.Won => "Ganada",
        OpportunityStatus.Lost => "Perdida",
        _ => "Nueva"
    };
}
