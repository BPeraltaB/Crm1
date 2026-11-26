namespace Crm1.WindowsForms.Models;

/// <summary>
/// Oportunidad comercial (specs/011): una posible venta concreta de un
/// cliente o futuro cliente —su título, su valor estimado y el desenlace
/// previsto—, con el estado que cuenta cómo acabó. Es el eslabón anterior al
/// presupuesto: registra el interés detectado antes de que exista precio
/// formal (el documento vive en el programa de administración).
/// </summary>
public class Opportunity
{
    /// <summary>
    /// Identificador único de la oportunidad (no se muestra en la tabla).
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Título de la oportunidad: el negocio en una frase («Servidor nuevo
    /// para la oficina»). Obligatorio.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Registro vinculado: cliente o futuro cliente (obligatorio).
    /// </summary>
    public Guid RelatedId { get; set; }

    /// <summary>
    /// Tipo del registro vinculado (se reutiliza el de las tareas).
    /// </summary>
    public TaskRelatedType RelatedType { get; set; } = TaskRelatedType.Client;

    /// <summary>
    /// Descripción (opcional).
    /// </summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// Valor económico estimado (opcional; mayor que cero si se indica,
    /// en formato español en la tabla).
    /// </summary>
    public decimal? EstimatedValue { get; set; }

    /// <summary>
    /// Estado de la oportunidad.
    /// </summary>
    public OpportunityStatus Status { get; set; } = OpportunityStatus.New;

    /// <summary>
    /// Fecha de creación de la oportunidad (dd/MM/aaaa, sin hora). Al darla
    /// de alta no puede ser anterior a hoy; modificar una existente nunca se
    /// bloquea por su fecha histórica (misma regla que los presupuestos,
    /// specs/009 §5).
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Fecha de cierre previsto (dd/MM/aaaa, sin hora): obligatoria y nunca
    /// anterior a la fecha de creación.
    /// </summary>
    public DateTime ExpectedCloseAt { get; set; }
}
