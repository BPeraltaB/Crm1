using Crm1.WindowsForms.Forms;
using Crm1.WindowsForms.Models;
using Crm1.WindowsForms.Services;
using Xunit;

namespace Crm1.Tests;

/// <summary>
/// Pruebas de interfaz del módulo de Oportunidades (specs/011): carga
/// descendente con totales, edición completa (Nuevo, Modificar, Eliminar),
/// registro actual, búsqueda en vivo y la vista filtrada por registro.
/// </summary>
[Collection("Formularios UI")]
public sealed class OpportunityFormUiTests
{
    public OpportunityFormUiTests()
    {
        UiTestEnvironment.EnsureCatalog();
    }

    // Fechas relativas a hoy: la fecha de creación no puede ser anterior a
    // hoy al alta (specs/011 §5).
    private static DateTime Tomorrow => DateTime.Today.AddDays(1);
    private static string TodayText => DateTime.Today.ToString("dd/MM/yyyy");
    private static string TomorrowText => Tomorrow.ToString("dd/MM/yyyy");
    private static string YesterdayText => DateTime.Today.AddDays(-1).ToString("dd/MM/yyyy");

    private static Opportunity OpportunityOf(Guid relatedId, DateTime createdAt,
        TaskRelatedType relatedType = TaskRelatedType.Client,
        OpportunityStatus status = OpportunityStatus.New,
        decimal? estimatedValue = 3000.50m,
        string title = "Servidor nuevo para la oficina") => new()
    {
        Id = Guid.NewGuid(),
        Title = title,
        Description = "Renovación completa del parque",
        EstimatedValue = estimatedValue,
        Status = status,
        CreatedAt = createdAt,
        ExpectedCloseAt = createdAt.AddMonths(1),
        RelatedId = relatedId,
        RelatedType = relatedType
    };

    [Fact]
    public void Load_shows_opportunities_from_newest_to_oldest_with_totals()
    {
        Client ana = Fixtures.Client("Ana", "12345678Z");
        UiTestEnvironment.WriteClients(ana);
        UiTestEnvironment.WriteContacts();
        UiTestEnvironment.WriteOpportunities(
            OpportunityOf(ana.Id, new DateTime(2026, 11, 10)),
            OpportunityOf(ana.Id, new DateTime(2026, 11, 15), status: OpportunityStatus.InProgress),
            OpportunityOf(ana.Id, new DateTime(2026, 11, 12), status: OpportunityStatus.Lost, estimatedValue: 500m));

        WinFormsSta.Run(() =>
        {
            using var form = new OpportunityForm(new PromptRecorder().Answer);
            DataGridView grid = FormAccess.Grid(form, "opportunitiesDataGridView");

            // Más reciente primero (specs/011 §3) y valor en formato español.
            Assert.Equal(3, grid.Rows.Count);
            Assert.Equal("15/11/2026", FormAccess.CellText(grid.Rows[0], "createdAtColumn"));
            Assert.Equal("12/11/2026", FormAccess.CellText(grid.Rows[1], "createdAtColumn"));
            Assert.Equal("3.000,50", FormAccess.CellText(grid.Rows[0], "valueColumn"));
            Assert.Equal("(Cliente) Ana García Pérez", FormAccess.CellText(grid.Rows[0], "relatedColumn"));
            Assert.Equal("En curso", FormAccess.CellText(grid.Rows[0], "statusColumn"));
            Assert.Equal("Perdida", FormAccess.CellText(grid.Rows[1], "statusColumn"));

            // Totales: 3 en total, 1 en curso y el valor de las no perdidas
            // (6.001,00 = dos de 3.000,50; la perdida de 500 no cuenta,
            // specs/011 §3).
            Assert.Equal("3 oportunidad(es) — 1 en curso — Total estimado: 6.001,00 €",
                FormAccess.Label(form, "totalsLabel").Text);
            Assert.Equal("Mostrando 3 de 3", FormAccess.Label(form, "counterLabel").Text);
        });
    }

    [Fact]
    public void New_opportunity_saved_persists_all_fields()
    {
        Client ana = Fixtures.Client("Ana", "12345678Z");
        UiTestEnvironment.WriteClients(ana);
        UiTestEnvironment.WriteContacts();
        UiTestEnvironment.WriteOpportunities();

        WinFormsSta.Run(() =>
        {
            var recorder = new PromptRecorder(DialogResult.OK);
            using var form = new OpportunityForm(recorder.Answer);
            DataGridView grid = FormAccess.Grid(form, "opportunitiesDataGridView");

            FormAccess.Click(form, "NewButton_Click");
            grid.Rows[0].Cells["titleColumn"].Value = "Climatización del almacén";
            grid.Rows[0].Cells["relatedColumn"].Value = "(Cliente) Ana García Pérez";
            grid.Rows[0].Cells["descriptionColumn"].Value = "Split y conductos";
            grid.Rows[0].Cells["valueColumn"].Value = "1.234,56";
            grid.Rows[0].Cells["createdAtColumn"].Value = TodayText;
            grid.Rows[0].Cells["expectedCloseColumn"].Value = TomorrowText;

            FormAccess.Click(form, "SaveButton_Click");

            Opportunity saved = Assert.Single(UiTestEnvironment.ReadOpportunities());
            Assert.Equal("Climatización del almacén", saved.Title);
            Assert.Equal("Split y conductos", saved.Description);
            Assert.Equal(1234.56m, saved.EstimatedValue);
            Assert.Equal(OpportunityStatus.New, saved.Status);
            Assert.Equal(DateTime.Today, saved.CreatedAt);
            Assert.Equal(Tomorrow, saved.ExpectedCloseAt);
            Assert.Equal(ana.Id, saved.RelatedId);
            Assert.Equal(TaskRelatedType.Client, saved.RelatedType);
            Assert.False(form.HasUnsavedChanges);
        });
    }

    [Fact]
    public void New_opportunity_without_estimated_value_is_valid()
    {
        Client ana = Fixtures.Client("Ana", "12345678Z");
        UiTestEnvironment.WriteClients(ana);
        UiTestEnvironment.WriteContacts();
        UiTestEnvironment.WriteOpportunities();

        WinFormsSta.Run(() =>
        {
            var recorder = new PromptRecorder(DialogResult.OK);
            using var form = new OpportunityForm(recorder.Answer);
            DataGridView grid = FormAccess.Grid(form, "opportunitiesDataGridView");

            FormAccess.Click(form, "NewButton_Click");
            grid.Rows[0].Cells["titleColumn"].Value = "Climatización del almacén";
            grid.Rows[0].Cells["relatedColumn"].Value = "(Cliente) Ana García Pérez";
            grid.Rows[0].Cells["createdAtColumn"].Value = TodayText;
            grid.Rows[0].Cells["expectedCloseColumn"].Value = TomorrowText;

            FormAccess.Click(form, "SaveButton_Click");

            Opportunity saved = Assert.Single(UiTestEnvironment.ReadOpportunities());
            Assert.Null(saved.EstimatedValue);
        });
    }

    [Fact]
    public void Saving_with_a_past_creation_date_shows_the_message_and_keeps_the_edit()
    {
        Client ana = Fixtures.Client("Ana", "12345678Z");
        UiTestEnvironment.WriteClients(ana);
        UiTestEnvironment.WriteContacts();
        UiTestEnvironment.WriteOpportunities();

        WinFormsSta.Run(() =>
        {
            var recorder = new PromptRecorder(DialogResult.OK);
            using var form = new OpportunityForm(recorder.Answer);
            DataGridView grid = FormAccess.Grid(form, "opportunitiesDataGridView");

            FormAccess.Click(form, "NewButton_Click");
            grid.Rows[0].Cells["titleColumn"].Value = "Climatización del almacén";
            grid.Rows[0].Cells["relatedColumn"].Value = "(Cliente) Ana García Pérez";
            grid.Rows[0].Cells["createdAtColumn"].Value = YesterdayText;
            grid.Rows[0].Cells["expectedCloseColumn"].Value = TomorrowText;

            FormAccess.Click(form, "SaveButton_Click");

            Assert.Equal("La fecha no puede ser anterior a hoy.", recorder.Messages[0]);
            Assert.True(form.IsEditing);
            Assert.Empty(UiTestEnvironment.ReadOpportunities());
        });
    }

    [Fact]
    public void Saving_without_expected_close_date_shows_the_empty_message()
    {
        Client ana = Fixtures.Client("Ana", "12345678Z");
        UiTestEnvironment.WriteClients(ana);
        UiTestEnvironment.WriteContacts();
        UiTestEnvironment.WriteOpportunities();

        WinFormsSta.Run(() =>
        {
            var recorder = new PromptRecorder(DialogResult.OK);
            using var form = new OpportunityForm(recorder.Answer);
            DataGridView grid = FormAccess.Grid(form, "opportunitiesDataGridView");

            FormAccess.Click(form, "NewButton_Click");
            grid.Rows[0].Cells["titleColumn"].Value = "Climatización del almacén";
            grid.Rows[0].Cells["relatedColumn"].Value = "(Cliente) Ana García Pérez";
            grid.Rows[0].Cells["createdAtColumn"].Value = TodayText;

            FormAccess.Click(form, "SaveButton_Click");

            Assert.Equal("La celda está vacía.", recorder.Messages[0]);
            Assert.True(form.IsEditing);
            Assert.Empty(UiTestEnvironment.ReadOpportunities());
        });
    }

    [Fact]
    public void Saving_with_a_close_date_before_creation_is_rejected()
    {
        Client ana = Fixtures.Client("Ana", "12345678Z");
        UiTestEnvironment.WriteClients(ana);
        UiTestEnvironment.WriteContacts();
        UiTestEnvironment.WriteOpportunities();

        WinFormsSta.Run(() =>
        {
            var recorder = new PromptRecorder(DialogResult.OK);
            using var form = new OpportunityForm(recorder.Answer);
            DataGridView grid = FormAccess.Grid(form, "opportunitiesDataGridView");

            FormAccess.Click(form, "NewButton_Click");
            grid.Rows[0].Cells["titleColumn"].Value = "Climatización del almacén";
            grid.Rows[0].Cells["relatedColumn"].Value = "(Cliente) Ana García Pérez";
            grid.Rows[0].Cells["createdAtColumn"].Value = TomorrowText;
            grid.Rows[0].Cells["expectedCloseColumn"].Value = TodayText;

            FormAccess.Click(form, "SaveButton_Click");

            Assert.Equal("El cierre previsto no puede ser anterior a la fecha de creación.",
                recorder.Messages[0]);
            Assert.Empty(UiTestEnvironment.ReadOpportunities());
        });
    }

    [Fact]
    public void Modifying_a_historical_opportunity_is_not_blocked_by_its_old_date()
    {
        Client ana = Fixtures.Client("Ana", "12345678Z");
        Opportunity old = OpportunityOf(ana.Id, new DateTime(2026, 10, 15));
        UiTestEnvironment.WriteClients(ana);
        UiTestEnvironment.WriteContacts();
        UiTestEnvironment.WriteOpportunities(old);

        WinFormsSta.Run(() =>
        {
            var recorder = new PromptRecorder(DialogResult.OK);
            using var form = new OpportunityForm(recorder.Answer);
            DataGridView grid = FormAccess.Grid(form, "opportunitiesDataGridView");

            grid.CurrentCell = grid.Rows[0].Cells["titleColumn"];
            FormAccess.Click(form, "ModifyButton_Click");
            grid.Rows[0].Cells["statusColumn"].Value = "Ganada";

            FormAccess.Click(form, "SaveButton_Click");

            Opportunity saved = Assert.Single(UiTestEnvironment.ReadOpportunities());
            Assert.Equal(OpportunityStatus.Won, saved.Status);
        });
    }

    [Fact]
    public void Modify_then_cancel_restores_and_save_persists_the_change()
    {
        Client ana = Fixtures.Client("Ana", "12345678Z");
        Opportunity opportunity = OpportunityOf(ana.Id, new DateTime(2026, 11, 15));
        UiTestEnvironment.WriteClients(ana);
        UiTestEnvironment.WriteContacts();
        UiTestEnvironment.WriteOpportunities(opportunity);

        WinFormsSta.Run(() =>
        {
            var recorder = new PromptRecorder(DialogResult.OK);
            using var form = new OpportunityForm(recorder.Answer);
            DataGridView grid = FormAccess.Grid(form, "opportunitiesDataGridView");

            grid.CurrentCell = grid.Rows[0].Cells["titleColumn"];
            FormAccess.Click(form, "ModifyButton_Click");
            grid.Rows[0].Cells["valueColumn"].Value = "999,99";
            FormAccess.Click(form, "CancelButton_Click");
            Assert.Equal("3.000,50", FormAccess.CellText(grid.Rows[0], "valueColumn"));
            Assert.False(form.HasUnsavedChanges);

            grid.CurrentCell = grid.Rows[0].Cells["titleColumn"];
            FormAccess.Click(form, "ModifyButton_Click");
            grid.Rows[0].Cells["valueColumn"].Value = "999,99";
            FormAccess.Click(form, "SaveButton_Click");

            Assert.Equal(999.99m, Assert.Single(UiTestEnvironment.ReadOpportunities()).EstimatedValue);
        });
    }

    [Fact]
    public void Modify_without_selection_warns()
    {
        Client ana = Fixtures.Client("Ana", "12345678Z");
        UiTestEnvironment.WriteClients(ana);
        UiTestEnvironment.WriteContacts();
        UiTestEnvironment.WriteOpportunities(OpportunityOf(ana.Id, new DateTime(2026, 11, 15)));

        WinFormsSta.Run(() =>
        {
            var recorder = new PromptRecorder(DialogResult.OK);
            using var form = new OpportunityForm(recorder.Answer);
            DataGridView grid = FormAccess.Grid(form, "opportunitiesDataGridView");

            // Sin clic previo no hay oportunidad marcada (skill «seleccionar-cliente»).
            Assert.Null(form.CurrentOpportunityId);

            FormAccess.Click(form, "ModifyButton_Click");

            Assert.Equal("Selecciona una oportunidad de la tabla.", recorder.Messages[0]);
            Assert.True(grid.Rows[0].ReadOnly);
        });
    }

    [Fact]
    public void Selection_marks_the_current_opportunity_by_id()
    {
        Client ana = Fixtures.Client("Ana", "12345678Z");
        Opportunity first = OpportunityOf(ana.Id, new DateTime(2026, 11, 15));
        Opportunity second = OpportunityOf(ana.Id, new DateTime(2026, 11, 10), title: "Web corporativa");
        UiTestEnvironment.WriteClients(ana);
        UiTestEnvironment.WriteContacts();
        UiTestEnvironment.WriteOpportunities(first, second);

        WinFormsSta.Run(() =>
        {
            using var form = new OpportunityForm(new PromptRecorder().Answer);
            DataGridView grid = FormAccess.Grid(form, "opportunitiesDataGridView");

            grid.CurrentCell = grid.Rows[1].Cells["titleColumn"];

            Assert.Equal(second.Id, form.CurrentOpportunityId);
            Assert.NotNull(form.CurrentOpportunity);
            Assert.Equal("Web corporativa", form.CurrentOpportunity!.Title);
        });
    }

    [Fact]
    public void Delete_without_selection_warns_and_confirmed_delete_only_persists_on_save()
    {
        Client ana = Fixtures.Client("Ana", "12345678Z");
        Opportunity opportunity = OpportunityOf(ana.Id, new DateTime(2026, 11, 15));
        UiTestEnvironment.WriteClients(ana);
        UiTestEnvironment.WriteContacts();
        UiTestEnvironment.WriteOpportunities(opportunity);

        WinFormsSta.Run(() =>
        {
            // Sin selección: aviso y nada se borra.
            var recorder = new PromptRecorder(DialogResult.OK, DialogResult.No, DialogResult.Yes);
            using var form = new OpportunityForm(recorder.Answer);
            DataGridView grid = FormAccess.Grid(form, "opportunitiesDataGridView");

            FormAccess.Click(form, "DeleteButton_Click");
            Assert.Equal("Selecciona una oportunidad de la tabla.", recorder.Messages[0]);

            // Con selección pero confirmación rechazada: la fila se queda.
            grid.CurrentCell = grid.Rows[0].Cells["titleColumn"];
            FormAccess.Click(form, "DeleteButton_Click");
            Assert.Contains("¿Seguro que quieres eliminar la oportunidad \"Servidor nuevo para la oficina\" de (Cliente) Ana García Pérez?",
                recorder.Messages[1]);
            Assert.Single(grid.Rows);
            Assert.False(form.HasUnsavedChanges);

            // Confirmada: en memoria hasta Guardar (skill «borrar»).
            FormAccess.Click(form, "DeleteButton_Click");
            Assert.Empty(grid.Rows);
            Assert.True(form.HasUnsavedChanges);
            Assert.Single(UiTestEnvironment.ReadOpportunities());

            FormAccess.Click(form, "SaveButton_Click");
            Assert.Empty(UiTestEnvironment.ReadOpportunities());
            Assert.False(form.HasUnsavedChanges);
        });
    }

    [Fact]
    public void Search_box_filters_rows_and_clears_the_mark()
    {
        Client ana = Fixtures.Client("Ana", "12345678Z");
        UiTestEnvironment.WriteClients(ana);
        UiTestEnvironment.WriteContacts();
        UiTestEnvironment.WriteOpportunities(
            OpportunityOf(ana.Id, new DateTime(2026, 11, 15), title: "Servidor nuevo para la oficina"),
            OpportunityOf(ana.Id, new DateTime(2026, 11, 10), title: "Web corporativa"));

        WinFormsSta.Run(() =>
        {
            using var form = new OpportunityForm(new PromptRecorder().Answer);
            DataGridView grid = FormAccess.Grid(form, "opportunitiesDataGridView");
            TextBox search = FormAccess.TextBox(form, "searchTextBox");

            grid.CurrentCell = grid.Rows[0].Cells["titleColumn"];
            Assert.NotNull(form.CurrentOpportunityId);

            search.Text = "web";

            Assert.Equal("Mostrando 1 de 2", FormAccess.Label(form, "counterLabel").Text);
            Assert.False(grid.Rows[0].Visible);
            Assert.True(grid.Rows[1].Visible);
            // La marca de la fila oculta se retira (regla 5 de la skill).
            Assert.Null(form.CurrentOpportunityId);
        });
    }

    [Fact]
    public void ShowOpportunitiesOf_filters_the_view_and_saving_keeps_hidden_ones()
    {
        Client ana = Fixtures.Client("Ana", "12345678Z");
        Client luis = Fixtures.Client("Luis", "23456781R");
        Opportunity anaOpportunity = OpportunityOf(ana.Id, new DateTime(2026, 11, 15));
        Opportunity luisOpportunity = OpportunityOf(luis.Id, new DateTime(2026, 11, 10));
        UiTestEnvironment.WriteClients(ana, luis);
        UiTestEnvironment.WriteContacts();
        UiTestEnvironment.WriteOpportunities(anaOpportunity, luisOpportunity);

        WinFormsSta.Run(() =>
        {
            var recorder = new PromptRecorder(DialogResult.OK);
            using var form = new OpportunityForm(recorder.Answer);
            DataGridView grid = FormAccess.Grid(form, "opportunitiesDataGridView");

            form.ShowOpportunitiesOf(TaskRelatedType.Client, ana.Id, "Ana García Pérez");

            Assert.Single(grid.Rows);
            Assert.Equal("Mostrando 1 de 1", FormAccess.Label(form, "counterLabel").Text);
            Assert.Contains("Oportunidades de: (Cliente) Ana García Pérez",
                FormAccess.Label(form, "filterLabel").Text);

            // El filtro nunca hace perder datos: Guardar conserva las ocultas.
            FormAccess.Click(form, "SaveButton_Click");
            Assert.Equal(2, UiTestEnvironment.ReadOpportunities().Count);

            form.ShowAllOpportunities();
            Assert.Equal(2, grid.Rows.Count);
        });
    }

    [Fact]
    public void ShowOpportunitiesOf_prelinks_new_rows_to_the_filtered_record()
    {
        Client ana = Fixtures.Client("Ana", "12345678Z");
        UiTestEnvironment.WriteClients(ana);
        UiTestEnvironment.WriteContacts();
        UiTestEnvironment.WriteOpportunities(OpportunityOf(ana.Id, new DateTime(2026, 11, 15)));

        WinFormsSta.Run(() =>
        {
            var recorder = new PromptRecorder(DialogResult.OK);
            using var form = new OpportunityForm(recorder.Answer);
            DataGridView grid = FormAccess.Grid(form, "opportunitiesDataGridView");

            form.ShowOpportunitiesOf(TaskRelatedType.Client, ana.Id, "Ana García Pérez");
            FormAccess.Click(form, "NewButton_Click");

            // La fila nueva nace vinculada a Ana (specs/011 §7).
            Assert.Equal("(Cliente) Ana García Pérez", FormAccess.CellText(grid.Rows[0], "relatedColumn"));
            grid.Rows[0].Cells["titleColumn"].Value = "Ampliación de memoria";
            grid.Rows[0].Cells["createdAtColumn"].Value = TodayText;
            grid.Rows[0].Cells["expectedCloseColumn"].Value = TomorrowText;

            FormAccess.Click(form, "SaveButton_Click");

            List<Opportunity> saved = UiTestEnvironment.ReadOpportunities();
            Assert.Equal(2, saved.Count);
            Assert.All(saved, opportunity => Assert.Equal(ana.Id, opportunity.RelatedId));
        });
    }

    [Fact]
    public void SelectOpportunityById_marks_the_row_and_fails_while_editing()
    {
        Client ana = Fixtures.Client("Ana", "12345678Z");
        Opportunity first = OpportunityOf(ana.Id, new DateTime(2026, 11, 15));
        Opportunity second = OpportunityOf(ana.Id, new DateTime(2026, 11, 10), title: "Web corporativa");
        UiTestEnvironment.WriteClients(ana);
        UiTestEnvironment.WriteContacts();
        UiTestEnvironment.WriteOpportunities(first, second);

        WinFormsSta.Run(() =>
        {
            using var form = new OpportunityForm(new PromptRecorder().Answer);
            DataGridView grid = FormAccess.Grid(form, "opportunitiesDataGridView");

            Assert.True(form.SelectOpportunityById(second.Id));
            Assert.Equal(second.Id, form.CurrentOpportunityId);
            Assert.True(grid.Rows[1].Selected);

            // Con la edición abierta la búsqueda global no navega (specs/004).
            FormAccess.Click(form, "NewButton_Click");
            Assert.False(form.SelectOpportunityById(first.Id));
        });
    }

    // Regresión del 25/11 (descubierta con este módulo): disponer el
    // formulario con el editor de una celda de texto abierto (cierre de la
    // aplicación a mitad de edición) rompía DataGridView al limpiar las
    // columnas.

    [Fact]
    public void Dispose_while_a_text_cell_editor_is_open_does_not_crash()
    {
        Client ana = Fixtures.Client("Ana", "12345678Z");
        UiTestEnvironment.WriteClients(ana);
        UiTestEnvironment.WriteContacts();
        UiTestEnvironment.WriteOpportunities();

        WinFormsSta.Run(() =>
        {
            using var form = new OpportunityForm(new PromptRecorder().Answer);

            // Nuevo abre el editor sobre la celda de texto del Título.
            FormAccess.Click(form, "NewButton_Click");
        });
    }
}
