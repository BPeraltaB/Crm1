using System.Globalization;
using Crm1.WindowsForms.Forms;
using Crm1.WindowsForms.Models;
using Crm1.WindowsForms.Services;
using Xunit;

namespace Crm1.Tests;

[Collection("Formularios UI")]
public sealed class LinkedDeletionTests
{
    private readonly Client _client = Fixtures.Client("Ana", "12345678Z");
    private readonly Contact _prospect = Fixtures.ConvertibleContact();

    public LinkedDeletionTests()
    {
        UiTestEnvironment.EnsureCatalog();
        UiTestEnvironment.WriteClients(_client);
        UiTestEnvironment.WriteContacts(_prospect);
    }

    private static void Delete(Form form) => FormAccess.Click(form, "DeleteButton_Click");
    private static void Save(Form form) => FormAccess.Click(form, "SaveButton_Click");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Delete_lists_all_linked_modules_and_preserves_selection(bool prospect)
    {
        Guid id = prospect ? _prospect.Id : _client.Id;
        TaskRelatedType type = prospect ? TaskRelatedType.Prospect : TaskRelatedType.Client;
        UiTestEnvironment.WriteTasks(Fixtures.Task(id, type), Fixtures.Task(id, type));
        UiTestEnvironment.WriteReminders(Fixtures.Reminder(id, type));
        UiTestEnvironment.WriteOpportunities(new Opportunity { Id = Guid.NewGuid(), RelatedId = id, RelatedType = type });
        UiTestEnvironment.WriteQuotes(Fixtures.Quote(id, type, status: QuoteStatus.Dismissed));
        UiTestEnvironment.WriteOrders(Fixtures.Order(_client.Id), Fixtures.Order(_client.Id, OrderKind.CreditNote));

        WinFormsSta.Run(() =>
        {
            PromptRecorder recorder = new();
            if (prospect)
            {
                using var form = new ContactForm { Prompt = recorder.Answer };
                Assert.True(form.SelectContactById(id));
                Delete(form);
                Assert.Equal(id, form.CurrentContactId);
                Assert.False(form.HasUnsavedChanges);
                Assert.Single(FormAccess.Grid(form, "contactsDataGridView").Rows);
            }
            else
            {
                using var form = new ClientForm { Prompt = recorder.Answer };
                Assert.True(form.SelectClientById(id));
                Delete(form);
                Assert.Equal(id, form.CurrentClientId);
                Assert.False(form.HasUnsavedChanges);
                Assert.Single(FormAccess.Grid(form, "clientsDataGridView").Rows);
            }

            string warning = Assert.Single(recorder.Messages);
            Assert.Contains("Tareas: 2", warning);
            Assert.Contains("Recordatorios: 1", warning);
            Assert.Contains("Oportunidades: 1", warning);
            Assert.Contains("Presupuestos: 1", warning);
            Assert.Equal(!prospect, warning.Contains("Pedidos y abonos: 2"));
            Assert.DoesNotContain("¿Seguro", warning);
        });
    }

    [Fact]
    public void A_credit_note_alone_prevents_deleting_its_client()
    {
        UiTestEnvironment.WriteOrders(Fixtures.Order(_client.Id, OrderKind.CreditNote));
        WinFormsSta.Run(() =>
        {
            PromptRecorder recorder = new();
            using var form = new ClientForm { Prompt = recorder.Answer };
            Assert.True(form.SelectClientById(_client.Id));
            Delete(form);
            Assert.Contains("Pedidos y abonos: 1", Assert.Single(recorder.Messages));
            Assert.False(form.HasUnsavedChanges);
        });
    }

    [Fact]
    public void A_linked_order_cannot_be_removed_from_a_filtered_view_but_can_be_edited()
    {
        Order order = Fixtures.Order(_client.Id);
        UiTestEnvironment.WriteOrders(order);
        UiTestEnvironment.WriteQuotes(Fixtures.Quote(_client.Id, status: QuoteStatus.Accepted, orderId: order.Id));
        WinFormsSta.Run(() =>
        {
            PromptRecorder recorder = new();
            using var form = new OrderForm(recorder.Answer);
            form.ShowOrdersOf(_client.Id, _client.FirstName);
            Assert.True(form.SelectOrderById(order.Id));
            Delete(form);
            Assert.Contains("Presupuestos: 1", Assert.Single(recorder.Messages));
            Assert.Equal(order.Id, form.CurrentOrderId);
            Assert.False(form.HasUnsavedChanges);

            FormAccess.Click(form, "ModifyButton_Click");
            FormAccess.Grid(form, "ordersDataGridView").Rows[0].Cells["referenceColumn"].Value = "Cambio";
            Save(form);
            Assert.Equal("Cambio", Assert.Single(UiTestEnvironment.ReadOrders()).Reference);
            Assert.Equal(order.Id, Assert.Single(UiTestEnvironment.ReadQuotes()).OrderId);
        });
    }

    [Fact]
    public void A_late_link_rolls_back_the_whole_save_and_allows_retry()
    {
        Client other = Fixtures.Client("Luis", "23456781R");
        UiTestEnvironment.WriteClients(_client, other);
        WinFormsSta.Run(() =>
        {
            PromptRecorder recorder = new();
            using var form = new ClientForm { Prompt = recorder.Answer };
            Assert.True(form.SelectClientById(_client.Id));
            Delete(form);
            Assert.True(form.SelectClientById(other.Id));
            Delete(form);
            Assert.Empty(FormAccess.Grid(form, "clientsDataGridView").Rows);
            UiTestEnvironment.WriteTasks(Fixtures.Task(other.Id));
            Save(form);
            Assert.Contains("Tareas: 1", recorder.Messages.Last());
            Assert.Equal(2, UiTestEnvironment.ReadClients().Count);
            Assert.True(form.HasUnsavedChanges);
            Assert.True(FormAccess.Button(form, "saveButton").Enabled);

            UiTestEnvironment.WriteTasks();
            Save(form);
            Assert.Empty(UiTestEnvironment.ReadClients());
            Assert.False(form.HasUnsavedChanges);
        });
    }

    [Fact]
    public void Prospect_deletion_is_rechecked_when_saving()
    {
        WinFormsSta.Run(() =>
        {
            PromptRecorder recorder = new();
            using var form = new ContactForm { Prompt = recorder.Answer };
            Assert.True(form.SelectContactById(_prospect.Id));
            Delete(form);
            UiTestEnvironment.WriteReminders(Fixtures.Reminder(_prospect.Id, TaskRelatedType.Prospect));
            Save(form);
            Assert.Contains("Recordatorios: 1", recorder.Messages.Last());
            Assert.Equal(_prospect.Id, Assert.Single(UiTestEnvironment.ReadContacts()).Id);
            Assert.True(form.HasUnsavedChanges);
        });
    }

    [Fact]
    public void Order_deletion_is_rechecked_when_saving()
    {
        Order order = Fixtures.Order(_client.Id);
        UiTestEnvironment.WriteOrders(order);
        WinFormsSta.Run(() =>
        {
            PromptRecorder recorder = new();
            using var form = new OrderForm(recorder.Answer);
            Assert.True(form.SelectOrderById(order.Id));
            Delete(form);
            UiTestEnvironment.WriteQuotes(Fixtures.Quote(_client.Id, status: QuoteStatus.Accepted, orderId: order.Id));
            Save(form);
            Assert.Contains("Presupuestos: 1", recorder.Messages.Last());
            Assert.Equal(order.Id, Assert.Single(UiTestEnvironment.ReadOrders()).Id);
            Assert.True(form.HasUnsavedChanges);
        });
    }

    [Fact]
    public void Replacing_complete_tables_cannot_bypass_the_link_checks()
    {
        Order order = Fixtures.Order(_client.Id);
        UiTestEnvironment.WriteOrders(order);
        UiTestEnvironment.WriteQuotes(Fixtures.Quote(_client.Id, status: QuoteStatus.Accepted, orderId: order.Id));
        UiTestEnvironment.WriteTasks(Fixtures.Task(_prospect.Id, TaskRelatedType.Prospect));
        SqlDataStore store = new();
        Assert.Throws<InvalidOperationException>(() => store.SaveClients([]));
        Assert.Throws<InvalidOperationException>(() => store.SaveContacts([]));
        Assert.Throws<InvalidOperationException>(() => store.SaveOrders([]));
        Assert.Single(store.LoadClients());
        Assert.Single(store.LoadContacts());
        Assert.Single(store.LoadOrders());
    }

    [Fact]
    public void Same_identifier_of_a_different_owner_type_does_not_block_deletion()
    {
        _prospect.Id = _client.Id;
        UiTestEnvironment.WriteContacts(_prospect);
        UiTestEnvironment.WriteTasks(Fixtures.Task(_prospect.Id, TaskRelatedType.Prospect));
        WinFormsSta.Run(() =>
        {
            using var form = new ClientForm { Prompt = new PromptRecorder().Answer };
            Assert.True(form.SelectClientById(_client.Id));
            Delete(form);
            Save(form);
            Assert.Empty(UiTestEnvironment.ReadClients());
            Assert.Single(UiTestEnvironment.ReadContacts());
            Assert.Single(UiTestEnvironment.ReadTasks());
        });
    }

    [Theory]
    [InlineData("tasksDataGridView")]
    [InlineData("remindersDataGridView")]
    [InlineData("opportunitiesDataGridView")]
    public void An_old_dropdown_cannot_recreate_a_link_to_a_deleted_owner(string gridName)
    {
        WinFormsSta.Run(() =>
        {
            PromptRecorder recorder = new();
            using Form form = gridName switch
            {
                "tasksDataGridView" => new TaskForm(recorder.Answer),
                "remindersDataGridView" => new ReminderForm(recorder.Answer),
                _ => new OpportunityForm(recorder.Answer)
            };
            FormAccess.Click(form, "NewButton_Click");
            var row = FormAccess.Grid(form, gridName).Rows[0];
            row.Cells["relatedColumn"].Value = "(Cliente) Ana García Pérez";
            if (form is TaskForm)
            {
                row.Cells["actionColumn"].Value = "Visitar";
                row.Cells["dueDateColumn"].Value = "15/12/2026";
                row.Cells["priorityColumn"].Value = "Alta";
            }
            else if (form is ReminderForm)
            {
                row.Cells["subjectColumn"].Value = "Llamar";
                row.Cells["remindAtColumn"].Value = "18/11/2026 09:45";
            }
            else
            {
                row.Cells["titleColumn"].Value = "Oficina";
                row.Cells["createdAtColumn"].Value = DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
                row.Cells["expectedCloseColumn"].Value = DateTime.Today.AddDays(1).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            }
            using var clients = new ClientForm(new PromptRecorder().Answer);
            Assert.True(clients.SelectClientById(_client.Id));
            Delete(clients);
            Save(clients);
            Assert.Empty(UiTestEnvironment.ReadClients());

            Save(form);
            Assert.Contains("titular", Assert.Single(recorder.Messages));
            Assert.False(row.ReadOnly);
            Assert.Empty(UiTestEnvironment.ReadTasks());
            Assert.Empty(UiTestEnvironment.ReadReminders());
            Assert.Empty(UiTestEnvironment.ReadOpportunities());
            FormAccess.Click(form, "CancelButton_Click");
            Assert.Empty(FormAccess.Grid(form, gridName).Rows);
        });
    }
}
