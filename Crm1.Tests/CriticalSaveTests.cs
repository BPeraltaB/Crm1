using System.Globalization;
using Crm1.WindowsForms.Forms;
using Crm1.WindowsForms.Models;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Crm1.Tests;

/// <summary>
/// Varios módulos abiertos sobre la misma base de pruebas. Los cambios se
/// comprueban volviendo a leer SQLite, incluidos los reintentos tras un fallo.
/// </summary>
[Collection("Formularios UI")]
public sealed class CriticalSaveTests
{
    private readonly Client _client = Fixtures.Client("Ana", "12345678Z");
    private readonly Contact _prospect = Fixtures.ConvertibleContact();

    public CriticalSaveTests()
    {
        UiTestEnvironment.EnsureCatalog();
        UiTestEnvironment.WriteClients(_client);
        UiTestEnvironment.WriteContacts(_prospect);
    }

    private static void Save(Form form) => FormAccess.Click(form, "SaveButton_Click");

    private static void Accept(QuoteForm form, Quote quote)
    {
        Assert.True(form.SelectQuoteById(quote.Id));
        FormAccess.Click(form, "AcceptButton_Click");
    }

    [Fact]
    public void Repeated_client_saves_preserve_the_conversion_and_local_edit()
    {
        WinFormsSta.Run(() =>
        {
            using var clients = new ClientForm { Prompt = new PromptRecorder().Answer };
            Assert.True(clients.SelectClientById(_client.Id));
            FormAccess.Click(clients, "ModifyButton_Click");
            DataGridView grid = FormAccess.Grid(clients, "clientsDataGridView");
            grid.Rows[0].Cells["notesColumn"].Value = "Cambio local";

            using var prospects = new ContactForm { Prompt = new PromptRecorder().Answer };
            Assert.True(prospects.SelectContactById(_prospect.Id));
            FormAccess.Click(prospects, "ConvertButton_Click");
            Save(prospects);
            Guid convertedId = UiTestEnvironment.ReadClients().Single(c => c.TaxId == _prospect.TaxId).Id;

            Save(clients);
            Save(clients);
            List<Client> saved = UiTestEnvironment.ReadClients();
            Assert.Equal(2, saved.Count);
            Assert.Contains(saved, c => c.Id == convertedId);
            Assert.Contains(saved, c => c.Id == _client.Id && c.Notes == "Cambio local");
            Assert.Equal(2, grid.Rows.Count);
            Assert.Equal(_client.Id, clients.CurrentClientId);
            Assert.False(clients.HasUnsavedChanges);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Order_edits_keep_new_orders_even_outside_the_view(bool filtered)
    {
        Client other = Fixtures.Client("Luis", "23456781R");
        UiTestEnvironment.WriteClients(_client, other);
        UiTestEnvironment.WriteContacts();
        Order original = Fixtures.Order(_client.Id);
        Quote quote = Fixtures.Quote(filtered ? other.Id : _client.Id);
        UiTestEnvironment.WriteOrders(original);
        UiTestEnvironment.WriteQuotes(quote);

        WinFormsSta.Run(() =>
        {
            using var orders = new OrderForm(new PromptRecorder().Answer);
            if (filtered)
            {
                orders.ShowOrdersOf(_client.Id, "Ana García Pérez");
            }
            Assert.True(orders.SelectOrderById(original.Id));
            FormAccess.Click(orders, "ModifyButton_Click");
            DataGridView grid = FormAccess.Grid(orders, "ordersDataGridView");
            grid.Rows[0].Cells["descriptionColumn"].Value = "Cambio local";

            using var quotes = new QuoteForm(new PromptRecorder().Answer);
            Accept(quotes, quote);
            Save(quotes);
            Guid? createdId = Assert.Single(UiTestEnvironment.ReadQuotes()).OrderId;
            Assert.NotNull(createdId);
            Save(orders);
            Save(orders);

            List<Order> saved = UiTestEnvironment.ReadOrders();
            Assert.Equal(2, saved.Count);
            Assert.Contains(saved, o => o.Id == createdId && o.ClientId == quote.RelatedId);
            Assert.Contains(saved, o => o.Id == original.Id && o.Description == "Cambio local");
            Assert.Equal(filtered ? 1 : 2, grid.Rows.Count);
            Assert.Equal(original.Id, orders.CurrentOrderId);
            Assert.False(orders.HasUnsavedChanges);
        });
    }

    [Fact]
    public void Saving_filtered_quotes_preserves_the_external_conversion_of_a_hidden_prospect()
    {
        Quote visible = Fixtures.Quote(_client.Id);
        Quote hidden = Fixtures.Quote(_prospect.Id, TaskRelatedType.Prospect);
        UiTestEnvironment.WriteQuotes(visible, hidden);
        WinFormsSta.Run(() =>
        {
            using var quotes = new QuoteForm(new PromptRecorder().Answer);
            quotes.ShowQuotesOf(TaskRelatedType.Client, _client.Id, "Ana García Pérez");
            Assert.True(quotes.SelectQuoteById(visible.Id));
            FormAccess.Click(quotes, "ModifyButton_Click");
            DataGridView grid = FormAccess.Grid(quotes, "quotesDataGridView");
            grid.Rows[0].Cells["descriptionColumn"].Value = "Cambio local";

            using var contacts = new ContactForm { Prompt = new PromptRecorder().Answer };
            Assert.True(contacts.SelectContactById(_prospect.Id));
            FormAccess.Click(contacts, "ConvertButton_Click");
            Save(contacts);
            Guid convertedId = UiTestEnvironment.ReadClients().Single(c => c.TaxId == _prospect.TaxId).Id;
            Save(quotes);
            Save(quotes);
            List<Quote> saved = UiTestEnvironment.ReadQuotes();
            Assert.Contains(saved, q => q.Id == visible.Id && q.Description == "Cambio local");
            Assert.Contains(saved, q => q.Id == hidden.Id && q.RelatedType == TaskRelatedType.Client && q.RelatedId == convertedId);
            Assert.Single(grid.Rows);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Conversion_relinks_every_quote_and_follows_the_new_client(bool offerOnSave)
    {
        Quote first = Fixtures.Quote(_prospect.Id, TaskRelatedType.Prospect);
        Quote second = Fixtures.Quote(_prospect.Id, TaskRelatedType.Prospect,
            date: new DateTime(2025, 1, 15), status: QuoteStatus.Dismissed);
        Quote other = Fixtures.Quote(_client.Id);
        UiTestEnvironment.WriteQuotes(first, second, other);

        WinFormsSta.Run(() =>
        {
            using var form = new QuoteForm(new PromptRecorder().Answer);
            form.ShowQuotesOf(TaskRelatedType.Prospect, _prospect.Id, "Clara Nieto Vega");
            DataGridView grid = FormAccess.Grid(form, "quotesDataGridView");
            FormAccess.ComboBox(form, "yearFilterComboBox").SelectedItem = "2026";
            Assert.False(grid.Rows[1].Visible);
            if (offerOnSave)
            {
                Assert.True(form.SelectQuoteById(first.Id));
                FormAccess.Click(form, "ModifyButton_Click");
                grid.CurrentRow!.Cells["statusColumn"].Value = "Aceptado";
            }
            else
            {
                Accept(form, first);
            }
            Save(form);
            Guid id = UiTestEnvironment.ReadClients().Single(c => c.TaxId == _prospect.TaxId).Id;
            List<Quote> saved = UiTestEnvironment.ReadQuotes();
            Assert.Equal(3, saved.Count);
            Assert.Contains(saved, q => q.Id == other.Id && q.RelatedId == _client.Id);
            Assert.Contains(saved, q => q.Id == second.Id && q.Status == QuoteStatus.Dismissed && q.OrderId == null);
            Assert.All(saved.Where(q => q.Id != other.Id), q =>
            {
                Assert.Equal(id, q.RelatedId);
                Assert.Equal(TaskRelatedType.Client, q.RelatedType);
            });
            Assert.Equal(Assert.Single(UiTestEnvironment.ReadOrders()).Id, saved.Single(q => q.Id == first.Id).OrderId);
            Assert.Equal(2, grid.Rows.Count);
            Assert.False(grid.Rows[1].Visible);
            Assert.Equal(first.Id, form.CurrentQuoteId);
            Assert.False(form.IsEditing);
            Save(form);
            Assert.Single(UiTestEnvironment.ReadOrders());
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Several_acceptances_keep_one_client_per_prospect_even_with_identical_names(bool useButton)
    {
        Contact other = Fixtures.ConvertibleContact("23456781R");
        UiTestEnvironment.WriteContacts(_prospect, other);
        QuoteStatus initial = useButton ? QuoteStatus.Pending : QuoteStatus.Accepted;
        Quote first = Fixtures.Quote(_prospect.Id, TaskRelatedType.Prospect, reference: "A", status: initial);
        Quote second = Fixtures.Quote(other.Id, TaskRelatedType.Prospect, reference: "B", status: initial);
        Quote third = Fixtures.Quote(_prospect.Id, TaskRelatedType.Prospect, reference: "C", status: initial);
        UiTestEnvironment.WriteQuotes(first, second, third);

        WinFormsSta.Run(() =>
        {
            var recorder = new PromptRecorder();
            using var form = new QuoteForm(recorder.Answer);
            if (useButton)
            {
                Accept(form, first);
                Accept(form, second);
                Accept(form, third);
            }
            Assert.Empty(UiTestEnvironment.ReadOrders());
            Save(form);
            Save(form);
            Assert.Equal(2, recorder.Captions.Count(caption => caption.Contains("Confirmar conversión")));
            Assert.Empty(UiTestEnvironment.ReadContacts());
            List<Client> clients = UiTestEnvironment.ReadClients();
            Assert.Equal(3, clients.Count);
            List<Order> orders = UiTestEnvironment.ReadOrders();
            List<Quote> quotes = UiTestEnvironment.ReadQuotes();
            Assert.Equal(3, orders.Count);
            Assert.Equal(3, quotes.Count);
            foreach (Quote quote in quotes)
            {
                string taxId = quote.Id == second.Id ? other.TaxId : _prospect.TaxId;
                Assert.Equal(clients.Single(client => client.TaxId == taxId).Id, quote.RelatedId);
                Assert.Equal(TaskRelatedType.Client, quote.RelatedType);
                Order order = orders.Single(item => item.Id == quote.OrderId);
                Assert.Equal(quote.RelatedId, order.ClientId);
                Assert.Equal(quote.Reference, order.Reference);
            }
        });
    }

    [Fact]
    public void Returning_to_the_embedded_contacts_module_refreshes_the_list_and_document_check()
    {
        Quote quote = Fixtures.Quote(_prospect.Id, TaskRelatedType.Prospect, date: DateTime.Today);
        UiTestEnvironment.WriteQuotes(quote);
        WinFormsSta.Run(() =>
        {
            using var main = new MainForm { ShowInTaskbar = false, WindowState = FormWindowState.Minimized };
            main.Show();
            Panel panel = FormAccess.Panel(main, "panelContent");
            FormAccess.Click(main, "ProspectsMenuItem_Click");
            using var contacts = Assert.IsType<ContactForm>(panel.Controls[0]);
            var recorder = new PromptRecorder();
            contacts.Prompt = recorder.Answer;
            DataGridView grid = FormAccess.Grid(contacts, "contactsDataGridView");
            Assert.Single(grid.Rows);
            FormAccess.Click(main, "QuotesMenuItem_Click");
            using var quotes = Assert.IsType<QuoteForm>(panel.Controls[0]);
            quotes.Prompt = new PromptRecorder().Answer;
            Accept(quotes, quote);
            Save(quotes);
            Assert.Empty(UiTestEnvironment.ReadContacts());
            UiTestEnvironment.TouchClientsFile();

            FormAccess.Click(main, "ProspectsMenuItem_Click");
            Assert.Same(contacts, panel.Controls[0]);
            Assert.Empty(grid.Rows);
            FormAccess.Click(contacts, "NewButton_Click");
            grid.Rows[0].Cells["firstNameColumn"].Value = "Otra";
            grid.Rows[0].Cells["taxIdColumn"].Value = _prospect.TaxId;
            grid.Rows[0].Cells["phoneColumn"].Value = "612345678";
            Save(contacts);
            Assert.Contains("ya está registrado en clientes", Assert.Single(recorder.Messages));
            Assert.Empty(UiTestEnvironment.ReadContacts());
        });
    }

    [Fact]
    public void A_new_quote_cannot_reference_a_prospect_converted_while_editing()
    {
        UiTestEnvironment.WriteQuotes();
        WinFormsSta.Run(() =>
        {
            var recorder = new PromptRecorder();
            using var quotes = new QuoteForm(recorder.Answer);
            quotes.ShowQuotesOf(TaskRelatedType.Prospect, _prospect.Id, "Clara Nieto Vega");
            FormAccess.Click(quotes, "NewButton_Click");
            DataGridView grid = FormAccess.Grid(quotes, "quotesDataGridView");
            grid.Rows[0].Cells["quoteDateColumn"].Value = DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            grid.Rows[0].Cells["amountColumn"].Value = "129,95";

            using var contacts = new ContactForm { Prompt = new PromptRecorder().Answer };
            Assert.True(contacts.SelectContactById(_prospect.Id));
            FormAccess.Click(contacts, "ConvertButton_Click");
            Save(contacts);
            Assert.Empty(UiTestEnvironment.ReadContacts());
            Save(quotes);
            Assert.Empty(UiTestEnvironment.ReadQuotes());
            Assert.True(quotes.IsEditing);
            Assert.Contains("Error al guardar", Assert.Single(recorder.Captions));
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Stale_contacts_cannot_restore_a_converted_prospect(bool editAnotherRow)
    {
        Contact other = Fixtures.Contact("Luis");
        UiTestEnvironment.WriteContacts(_prospect, other);
        Quote quote = Fixtures.Quote(_prospect.Id, TaskRelatedType.Prospect);
        UiTestEnvironment.WriteQuotes(quote);
        WinFormsSta.Run(() =>
        {
            using var contacts = new ContactForm { Prompt = new PromptRecorder().Answer };
            DataGridView grid = FormAccess.Grid(contacts, "contactsDataGridView");
            if (editAnotherRow)
            {
                Assert.True(contacts.SelectContactById(other.Id));
                FormAccess.Click(contacts, "ModifyButton_Click");
                grid.CurrentRow!.Cells["notesColumn"].Value = "Seguimiento";
            }
            using var quotes = new QuoteForm(new PromptRecorder().Answer);
            Accept(quotes, quote);
            Save(quotes);
            Assert.Single(UiTestEnvironment.ReadContacts());
            Save(contacts);
            Save(contacts);
            Contact remaining = Assert.Single(UiTestEnvironment.ReadContacts());
            Assert.Equal(other.Id, remaining.Id);
            Assert.Equal(editAnotherRow ? "Seguimiento" : "", remaining.Notes);
            Assert.Single(grid.Rows);
            Assert.False(contacts.HasUnsavedChanges);
        });
    }

    [Fact]
    public void Editing_a_converted_contact_reports_a_conflict_and_keeps_the_draft()
    {
        Quote quote = Fixtures.Quote(_prospect.Id, TaskRelatedType.Prospect);
        UiTestEnvironment.WriteQuotes(quote);
        WinFormsSta.Run(() =>
        {
            var recorder = new PromptRecorder();
            using var contacts = new ContactForm { Prompt = recorder.Answer };
            Assert.True(contacts.SelectContactById(_prospect.Id));
            FormAccess.Click(contacts, "ModifyButton_Click");
            DataGridView grid = FormAccess.Grid(contacts, "contactsDataGridView");
            grid.Rows[0].Cells["notesColumn"].Value = "Borrador";
            using var quotes = new QuoteForm(new PromptRecorder().Answer);
            Accept(quotes, quote);
            Save(quotes);

            Save(contacts);
            Assert.Empty(UiTestEnvironment.ReadContacts());
            Assert.True(contacts.IsEditing);
            Assert.True(contacts.HasUnsavedChanges);
            Assert.Equal("Borrador", FormAccess.CellText(grid.Rows[0], "notesColumn"));
            Assert.Contains("Error", Assert.Single(recorder.Captions));
        });
    }

    [Theory]
    [InlineData(false, "BEFORE INSERT ON Quotes")]
    [InlineData(true, "BEFORE INSERT ON Quotes")]
    [InlineData(true, "BEFORE DELETE ON Contacts")]
    public void Failed_quote_write_rolls_back_order_and_conversion_and_can_be_retried(bool convert, string step)
    {
        Quote quote = convert
            ? Fixtures.Quote(_prospect.Id, TaskRelatedType.Prospect)
            : Fixtures.Quote(_client.Id);
        UiTestEnvironment.WriteQuotes(quote);
        UiTestEnvironment.WriteTasks(Fixtures.Task(_prospect.Id, TaskRelatedType.Prospect));
        UiTestEnvironment.WriteReminders(Fixtures.Reminder(_prospect.Id, TaskRelatedType.Prospect));
        UiTestEnvironment.WriteOpportunities(new Opportunity
        {
            Id = Guid.NewGuid(), Title = "Equipos", RelatedId = _prospect.Id,
            RelatedType = TaskRelatedType.Prospect, CreatedAt = DateTime.Today, ExpectedCloseAt = DateTime.Today
        });

        WinFormsSta.Run(() =>
        {
            var recorder = new PromptRecorder();
            using var form = new QuoteForm(recorder.Answer);
            Accept(form, quote);
            FailDuringSave(form, step);
            Assert.Contains("Error", recorder.Captions.Last());
            Assert.True(form.HasUnsavedChanges);
            Assert.Empty(UiTestEnvironment.ReadOrders());
            Assert.Single(UiTestEnvironment.ReadClients());
            Assert.Single(UiTestEnvironment.ReadContacts());
            Assert.Equal(_prospect.Id, Assert.Single(UiTestEnvironment.ReadTasks()).RelatedId);
            Assert.Equal(_prospect.Id, Assert.Single(UiTestEnvironment.ReadReminders()).RelatedId);
            Assert.Equal(_prospect.Id, Assert.Single(UiTestEnvironment.ReadOpportunities()).RelatedId);
            Quote unchanged = Assert.Single(UiTestEnvironment.ReadQuotes());
            Assert.Equal(QuoteStatus.Pending, unchanged.Status);
            Assert.Null(unchanged.OrderId);

            Save(form);
            Order order = Assert.Single(UiTestEnvironment.ReadOrders());
            Quote saved = Assert.Single(UiTestEnvironment.ReadQuotes());
            Assert.Equal(order.Id, saved.OrderId);
            Assert.Equal(order.ClientId, saved.RelatedId);
            Assert.Equal(QuoteStatus.Accepted, saved.Status);
            Assert.False(form.HasUnsavedChanges);
            if (convert)
            {
                Assert.Empty(UiTestEnvironment.ReadContacts());
                Assert.Equal(order.ClientId, Assert.Single(UiTestEnvironment.ReadTasks()).RelatedId);
                Assert.Equal(order.ClientId, Assert.Single(UiTestEnvironment.ReadReminders()).RelatedId);
                Assert.Equal(order.ClientId, Assert.Single(UiTestEnvironment.ReadOpportunities()).RelatedId);
            }
        });
    }

    [Fact]
    public void A_failed_save_time_conversion_can_be_cancelled_without_leaving_a_draft_order()
    {
        UiTestEnvironment.WriteQuotes();
        WinFormsSta.Run(() =>
        {
            var recorder = new PromptRecorder();
            using var form = new QuoteForm(recorder.Answer);
            form.ShowQuotesOf(TaskRelatedType.Prospect, _prospect.Id, "Clara Nieto Vega");
            FormAccess.Click(form, "NewButton_Click");
            DataGridView grid = FormAccess.Grid(form, "quotesDataGridView");
            grid.Rows[0].Cells["quoteDateColumn"].Value = DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            grid.Rows[0].Cells["amountColumn"].Value = "210,00";
            grid.Rows[0].Cells["statusColumn"].Value = "Aceptado";
            FailDuringSave(form, "BEFORE DELETE ON Contacts");
            Assert.Contains("Error al guardar", recorder.Captions.Last());
            Assert.True(form.IsEditing);
            Assert.True(form.HasUnsavedChanges);
            Assert.Single(UiTestEnvironment.ReadContacts());
            Assert.Empty(UiTestEnvironment.ReadOrders());
            FormAccess.Click(form, "CancelButton_Click");
            Assert.Empty(grid.Rows);
            Assert.False(form.HasUnsavedChanges);
            Save(form);
            Assert.Single(UiTestEnvironment.ReadClients());
            Assert.Single(UiTestEnvironment.ReadContacts());
            Assert.Empty(UiTestEnvironment.ReadQuotes());
            Assert.Empty(UiTestEnvironment.ReadOrders());
        });
    }

    [Fact]
    public void Two_pending_conversions_of_the_same_prospect_cannot_create_a_second_client()
    {
        Quote quote = Fixtures.Quote(_prospect.Id, TaskRelatedType.Prospect);
        UiTestEnvironment.WriteQuotes(quote);
        WinFormsSta.Run(() =>
        {
            var recorder = new PromptRecorder();
            using var contacts = new ContactForm { Prompt = recorder.Answer };
            Assert.True(contacts.SelectContactById(_prospect.Id));
            FormAccess.Click(contacts, "ConvertButton_Click");
            using var quotes = new QuoteForm(new PromptRecorder().Answer);
            Accept(quotes, quote);
            Save(quotes);
            Save(contacts);
            Assert.Contains("Error al guardar", recorder.Captions.Last());
            Assert.True(contacts.HasUnsavedChanges);
            Assert.Empty(UiTestEnvironment.ReadContacts());
            Client converted = Assert.Single(UiTestEnvironment.ReadClients(), c => c.TaxId == _prospect.TaxId);
            Assert.Equal(converted.Id, Assert.Single(UiTestEnvironment.ReadOrders()).ClientId);
            Assert.Equal(converted.Id, Assert.Single(UiTestEnvironment.ReadQuotes()).RelatedId);
        });
    }

    [Fact]
    public void Failed_contact_conversion_leaves_every_table_unchanged_until_retry()
    {
        UiTestEnvironment.WriteQuotes(Fixtures.Quote(_prospect.Id, TaskRelatedType.Prospect));
        WinFormsSta.Run(() =>
        {
            var recorder = new PromptRecorder();
            using var contacts = new ContactForm { Prompt = recorder.Answer };
            Assert.True(contacts.SelectContactById(_prospect.Id));
            FormAccess.Click(contacts, "ConvertButton_Click");
            FailDuringSave(contacts, "BEFORE DELETE ON Contacts");
            Assert.Contains("Error", recorder.Captions.Last());
            Assert.True(contacts.HasUnsavedChanges);
            Assert.Single(UiTestEnvironment.ReadClients());
            Assert.Single(UiTestEnvironment.ReadContacts());
            Assert.Equal(_prospect.Id, Assert.Single(UiTestEnvironment.ReadQuotes()).RelatedId);

            Save(contacts);
            Assert.Empty(UiTestEnvironment.ReadContacts());
            Guid id = UiTestEnvironment.ReadClients().Single(c => c.TaxId == _prospect.TaxId).Id;
            Assert.Equal(id, Assert.Single(UiTestEnvironment.ReadQuotes()).RelatedId);
        });
    }

    // Fuerza un fallo de SQLite en el paso elegido, solo en la base de pruebas.
    private static void FailDuringSave(Form form, string step)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = UiTestEnvironment.DatabasePath, Pooling = false
        }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"CREATE TRIGGER FailSave {step} BEGIN SELECT RAISE(ABORT, 'Fallo simulado'); END";
        command.ExecuteNonQuery();
        try
        {
            Save(form);
        }
        finally
        {
            command.CommandText = "DROP TRIGGER FailSave";
            command.ExecuteNonQuery();
        }
    }
}
