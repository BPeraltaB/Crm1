using Crm1.WindowsForms.Models;
using Crm1.WindowsForms.Services;
using Xunit;

namespace Crm1.Tests;

/// <summary>
/// Pruebas de las reglas de negocio de las oportunidades (specs/011):
/// título, vínculo y cierre previsto obligatorios, valor estimado opcional
/// pero mayor que cero, y la fecha de creación solo limitada al alta.
/// </summary>
public sealed class OpportunityServiceTests
{
    private readonly Client _client = new() { Id = Guid.NewGuid(), FirstName = "Ana" };
    private readonly Contact _prospect = new() { Id = Guid.NewGuid(), FirstName = "Eva" };

    private OpportunityService NewOpportunityService()
    {
        var records = new Dictionary<Guid, TaskRelatedType>
        {
            [_client.Id] = TaskRelatedType.Client,
            [_prospect.Id] = TaskRelatedType.Prospect
        };
        return new OpportunityService(records);
    }

    private Opportunity ValidOpportunity(Action<Opportunity>? tweak = null)
    {
        var opportunity = new Opportunity
        {
            Title = "Servidor nuevo para la oficina",
            RelatedId = _client.Id,
            RelatedType = TaskRelatedType.Client,
            Description = "Renovación completa del parque",
            EstimatedValue = 3000m,
            CreatedAt = DateTime.Today,
            ExpectedCloseAt = DateTime.Today.AddMonths(1)
        };
        tweak?.Invoke(opportunity);
        return opportunity;
    }

    [Fact]
    public void Valid_opportunity_passes()
    {
        Assert.Null(NewOpportunityService().Validate(ValidOpportunity()));
    }

    [Fact]
    public void Opportunity_without_title_is_rejected()
    {
        OpportunityValidationError? error = NewOpportunityService().Validate(
            ValidOpportunity(o => o.Title = "   "));
        Assert.Equal(nameof(Opportunity.Title), error!.Field);
        Assert.Equal("La celda está vacía.", error.Message);
    }

    [Fact]
    public void Opportunity_without_creation_date_is_rejected()
    {
        OpportunityValidationError? error = NewOpportunityService().Validate(
            ValidOpportunity(o => o.CreatedAt = default));
        Assert.Equal(nameof(Opportunity.CreatedAt), error!.Field);
    }

    [Fact]
    public void Opportunity_with_a_creation_date_before_today_is_rejected_on_creation_with_a_message()
    {
        OpportunityValidationError? error = NewOpportunityService().Validate(
            ValidOpportunity(o => o.CreatedAt = DateTime.Today.AddDays(-1)), isNewCreation: true);
        Assert.Equal(nameof(Opportunity.CreatedAt), error!.Field);
        Assert.Equal("La fecha no puede ser anterior a hoy.", error.Message);
    }

    [Fact]
    public void Opportunity_with_an_old_creation_date_is_allowed_when_modifying_an_existing_one()
    {
        // Un histórico puede modificarse con su fecha antigua (specs/011 §5).
        OpportunityValidationError? error = NewOpportunityService().Validate(
            ValidOpportunity(o => o.CreatedAt = DateTime.Today.AddDays(-25)));
        Assert.Null(error);
    }

    [Fact]
    public void Opportunity_without_expected_close_date_is_rejected()
    {
        OpportunityValidationError? error = NewOpportunityService().Validate(
            ValidOpportunity(o => o.ExpectedCloseAt = default));
        Assert.Equal(nameof(Opportunity.ExpectedCloseAt), error!.Field);
        Assert.Equal("La celda está vacía.", error.Message);
    }

    [Fact]
    public void Opportunity_with_expected_close_before_creation_is_rejected_with_a_message()
    {
        OpportunityValidationError? error = NewOpportunityService().Validate(
            ValidOpportunity(o => o.ExpectedCloseAt = o.CreatedAt.AddDays(-1)));
        Assert.Equal(nameof(Opportunity.ExpectedCloseAt), error!.Field);
        Assert.Equal("El cierre previsto no puede ser anterior a la fecha de creación.", error.Message);
    }

    [Fact]
    public void Opportunity_with_expected_close_on_creation_day_is_valid()
    {
        OpportunityValidationError? error = NewOpportunityService().Validate(
            ValidOpportunity(o => o.ExpectedCloseAt = o.CreatedAt));
        Assert.Null(error);
    }

    [Fact]
    public void Opportunity_without_estimated_value_is_valid()
    {
        // El valor estimado es opcional (specs/011 §5).
        OpportunityValidationError? error = NewOpportunityService().Validate(
            ValidOpportunity(o => o.EstimatedValue = null));
        Assert.Null(error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Opportunity_with_non_positive_estimated_value_is_rejected(decimal value)
    {
        OpportunityValidationError? error = NewOpportunityService().Validate(
            ValidOpportunity(o => o.EstimatedValue = value));
        Assert.Equal(nameof(Opportunity.EstimatedValue), error!.Field);
        Assert.Equal("El valor debe ser mayor que cero.", error.Message);
    }

    [Fact]
    public void Opportunity_for_client_and_prospect_are_both_valid()
    {
        Assert.Null(NewOpportunityService().Validate(ValidOpportunity()));
        Assert.Null(NewOpportunityService().Validate(ValidOpportunity(o =>
        {
            o.RelatedId = _prospect.Id;
            o.RelatedType = TaskRelatedType.Prospect;
        })));
    }

    [Fact]
    public void Opportunity_with_unknown_link_is_rejected()
    {
        OpportunityValidationError? error = NewOpportunityService().Validate(
            ValidOpportunity(o => o.RelatedId = Guid.NewGuid()));
        Assert.Equal(nameof(Opportunity.RelatedId), error!.Field);
        Assert.Equal("Debes elegir un cliente o futuro cliente.", error.Message);
    }

    [Fact]
    public void Opportunity_with_a_link_type_mismatch_is_rejected()
    {
        // El identificador existe pero como cliente, no como futuro.
        OpportunityValidationError? error = NewOpportunityService().Validate(ValidOpportunity(o =>
        {
            o.RelatedType = TaskRelatedType.Prospect;
        }));
        Assert.Equal(nameof(Opportunity.RelatedId), error!.Field);
    }

    [Fact]
    public void ValidateOpportunities_reports_one_error_per_broken_row()
    {
        var valid = ValidOpportunity();
        var noTitle = ValidOpportunity(o => o.Title = string.Empty);
        var noClose = ValidOpportunity(o => o.ExpectedCloseAt = default);

        List<OpportunityRowValidationError> errors =
            NewOpportunityService().ValidateOpportunities(new List<Opportunity> { valid, noTitle, noClose });

        Assert.Equal(2, errors.Count);
        Assert.Equal(1, errors[0].RowIndex);
        Assert.Equal(nameof(Opportunity.Title), errors[0].Error.Field);
        Assert.Equal(2, errors[1].RowIndex);
        Assert.Equal(nameof(Opportunity.ExpectedCloseAt), errors[1].Error.Field);
    }

    [Fact]
    public void MatchesFilter_looks_at_all_visible_columns_without_case_or_accents()
    {
        var opportunity = ValidOpportunity();
        string relatedName = "(Cliente) Ana";

        Assert.True(OpportunityService.MatchesFilter(opportunity, "servidor", relatedName));
        Assert.True(OpportunityService.MatchesFilter(opportunity, "ANA", relatedName));
        Assert.True(OpportunityService.MatchesFilter(opportunity, "3.000,00", relatedName));
        Assert.True(OpportunityService.MatchesFilter(opportunity, "cliente", relatedName));
        Assert.False(OpportunityService.MatchesFilter(opportunity, "albacete", relatedName));
        Assert.True(OpportunityService.MatchesFilter(opportunity, string.Empty, relatedName));
    }

    [Fact]
    public void StatusText_uses_the_labels_of_the_combo_box()
    {
        Assert.Equal("Nueva", OpportunityService.StatusText(OpportunityStatus.New));
        Assert.Equal("En curso", OpportunityService.StatusText(OpportunityStatus.InProgress));
        Assert.Equal("Ganada", OpportunityService.StatusText(OpportunityStatus.Won));
        Assert.Equal("Perdida", OpportunityService.StatusText(OpportunityStatus.Lost));
    }
}
