namespace Crm1.WindowsForms.Models;

/// <summary>
/// Estado de una oportunidad comercial (specs/011): Nueva al detectarse,
/// En curso mientras se trabaja, Ganada o Perdida al resolverse.
/// </summary>
public enum OpportunityStatus
{
    /// <summary>Recién detectada, todavía sin trabajar.</summary>
    New,

    /// <summary>En marcha: se está trabajando el negocio.</summary>
    InProgress,

    /// <summary>El negocio se ha cerrado a favor.</summary>
    Won,

    /// <summary>El negocio se ha perdido.</summary>
    Lost
}
