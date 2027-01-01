using System.Reflection;
using Crm1.WindowsForms.Forms;
using Crm1.WindowsForms.Models;
using Crm1.WindowsForms.Services;
using Xunit;

namespace Crm1.Tests;

/// <summary>
/// Navegación entre los módulos embebidos, con los eventos de las tablas y
/// los botones reales. La base está en la salida del proyecto de pruebas.
/// </summary>
[Collection("Formularios UI")]
public sealed class RecordNavigationTests
{
    private readonly Client _client = Fixtures.Client("Luis", "23456781R");
    private readonly Client _other = Fixtures.Client("Ana", "12345678Z");
    private readonly Contact _contact = Fixtures.ConvertibleContact();

    public RecordNavigationTests()
    {
        UiTestEnvironment.EnsureCatalog();
        UiTestEnvironment.WriteClients(_other, _client);
        UiTestEnvironment.WriteContacts(Fixtures.Contact("Eva"), _contact);
    }

    private static MainForm OpenMain(PromptRecorder? warnings = null)
    {
        var main = new MainForm { ShowInTaskbar = false, WindowState = FormWindowState.Minimized };
        main.NavigationPrompt = warnings is null
            ? (message, _, _, _) => throw new InvalidOperationException(message)
            : warnings.Answer;
        main.Show();
        return main;
    }

    private static Form Current(MainForm main) =>
        Assert.Single(FormAccess.Panel(main, "panelContent").Controls.OfType<Form>());

    private static SearchForm Search(MainForm main, string text)
    {
        FormAccess.Click(main, "SearchMenuItem_Click");
        var search = Assert.IsType<SearchForm>(Current(main));
        FormAccess.TextBox(search, "searchTextBox").Text = text;
        return search;
    }

    private static void Navigate(DataGridView grid, object tag, bool enter = false)
    {
        var row = Assert.Single(grid.Rows.Cast<DataGridViewRow>(), r => Equals(r.Tag, tag));
        grid.CurrentCell = row.Cells[0];
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        if (enter)
        {
            var key = new KeyEventArgs(Keys.Enter);
            typeof(DataGridView).GetMethod("OnKeyDown", flags)!.Invoke(grid, [key]);
            Assert.True(key.Handled);
        }
        else
        {
            typeof(DataGridView).GetMethod("OnCellDoubleClick", flags)!
                .Invoke(grid, [new DataGridViewCellEventArgs(0, row.Index)]);
        }
    }

    private static void AssertSelected(DataGridView grid, Guid expected)
    {
        var selected = Assert.Single(grid.SelectedRows.Cast<DataGridViewRow>());
        Assert.True(selected.Visible);
        Assert.Equal(expected, selected.Tag);
        Assert.Same(selected, grid.CurrentRow);
    }

    [Theory]
    [InlineData(false, "tasksButton", typeof(TaskForm))]
    [InlineData(false, "quotesButton", typeof(QuoteForm))]
    [InlineData(false, "ordersButton", typeof(OrderForm))]
    [InlineData(false, "historyButton", typeof(HistoryForm))]
    [InlineData(false, "opportunitiesButton", typeof(OpportunityForm))]
    [InlineData(true, "tasksButton", typeof(TaskForm))]
    [InlineData(true, "quotesButton", typeof(QuoteForm))]
    [InlineData(true, "historyButton", typeof(HistoryForm))]
    [InlineData(true, "opportunitiesButton", typeof(OpportunityForm))]
    public void First_visit_from_search_connects_the_owner_buttons(bool prospect, string button, Type destination)
    {
        WinFormsSta.Run(() =>
        {
            using var main = OpenMain();
            string name = prospect ? _contact.FirstName : _client.FirstName;
            using var search = Search(main, name);
            var target = prospect ? (SearchModule.Contact, _contact.Id) : (SearchModule.Client, _client.Id);
            Navigate(FormAccess.Grid(search, "resultsDataGridView"), target, enter: prospect);
            using var owner = Current(main);
            if (prospect)
            {
                var contacts = Assert.IsType<ContactForm>(owner);
                contacts.Prompt = new PromptRecorder().Answer;
                Assert.Equal(_contact.Id, contacts.CurrentContactId);
            }
            else
            {
                var clients = Assert.IsType<ClientForm>(owner);
                clients.Prompt = new PromptRecorder().Answer;
                Assert.Equal(_client.Id, clients.CurrentClientId);
            }
            FormAccess.Button(owner, button).PerformClick();
            using var module = Current(main);
            Assert.IsType(destination, module);
            Assert.Contains(name, FormAccess.Label(module, "filterLabel").Text);
            FormAccess.Click(main, prospect ? "ProspectsMenuItem_Click" : "ClientsMenuItem_Click");
            Assert.Same(owner, Current(main));
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Global_search_reveals_the_owner_hidden_by_a_local_search(bool prospect)
    {
        WinFormsSta.Run(() =>
        {
            using var main = OpenMain();
            FormAccess.Click(main, prospect ? "ProspectsMenuItem_Click" : "ClientsMenuItem_Click");
            using var owner = Current(main);
            var grid = FormAccess.Grid(owner, prospect ? "contactsDataGridView" : "clientsDataGridView");
            var local = FormAccess.TextBox(owner, "searchTextBox");
            local.Text = prospect ? "Eva" : "Ana";
            Assert.Equal(1, grid.Rows.GetRowCount(DataGridViewElementStates.Visible));
            using var search = Search(main, prospect ? _contact.FirstName : _client.FirstName);
            var target = prospect ? (SearchModule.Contact, _contact.Id) : (SearchModule.Client, _client.Id);
            Navigate(FormAccess.Grid(search, "resultsDataGridView"), target, enter: !prospect);
            Assert.Same(owner, Current(main));
            AssertSelected(grid, target.Item2);
            Assert.Empty(local.Text);
            Assert.Equal("Mostrando 2 de 2", FormAccess.Label(owner, "counterLabel").Text);
        });
    }

    [Theory]
    [InlineData(SearchModule.Order, "2026", "Mobiliario", "Todos", "Mobiliario")]
    [InlineData(SearchModule.Order, "2025", "Inexistente", "2025", "")]
    [InlineData(SearchModule.Quote, "2026", "Inexistente", "Todos", "")]
    [InlineData(SearchModule.Quote, "2025", "Mobiliario", "2025", "Mobiliario")]
    public void Navigation_only_removes_filters_that_hide_the_target(SearchModule module,
        string year, string term, string expectedYear, string expectedTerm)
    {
        var date = new DateTime(2025, 6, 12);
        var order = Fixtures.Order(_client.Id, OrderKind.CreditNote, date, reference: "B3-2025");
        var quote = Fixtures.Quote(_client.Id, date: date, reference: "B3-2025", status: QuoteStatus.Dismissed);
        UiTestEnvironment.WriteOrders(Fixtures.Order(_other.Id), order);
        UiTestEnvironment.WriteQuotes(Fixtures.Quote(_other.Id, status: QuoteStatus.Dismissed), quote);
        bool orders = module == SearchModule.Order;
        Guid id = orders ? order.Id : quote.Id;
        WinFormsSta.Run(() =>
        {
            using var main = OpenMain();
            FormAccess.Click(main, orders ? "OrdersMenuItem_Click" : "QuotesMenuItem_Click");
            using var form = Current(main);
            var grid = FormAccess.Grid(form, orders ? "ordersDataGridView" : "quotesDataGridView");
            var filter = FormAccess.ComboBox(form, "yearFilterComboBox");
            var text = FormAccess.TextBox(form, "searchTextBox");
            filter.SelectedItem = year;
            text.Text = term;
            using var search = Search(main, "B3-2025");
            Navigate(FormAccess.Grid(search, "tasksDataGridView"), (module, id), enter: orders);
            Assert.Same(form, Current(main));
            AssertSelected(grid, id);
            Assert.Equal(expectedYear, filter.SelectedItem);
            Assert.Equal(expectedTerm, text.Text);
            Assert.Equal(expectedYear == "Todos" ? "Mostrando 2 de 2" : "Mostrando 1 de 2",
                FormAccess.Label(form, "counterLabel").Text);
            Assert.Equal(id, orders ? ((OrderForm)form).CurrentOrderId : ((QuoteForm)form).CurrentQuoteId);
        });
    }

    [Fact]
    public void Opportunity_outside_the_owner_view_and_the_text_filter_is_revealed()
    {
        var opportunity = new Opportunity
        {
            Id = Guid.NewGuid(), RelatedId = _client.Id, RelatedType = TaskRelatedType.Client,
            Title = "Reforma", CreatedAt = DateTime.Today, ExpectedCloseAt = DateTime.Today.AddDays(10)
        };
        UiTestEnvironment.WriteOpportunities(opportunity);
        WinFormsSta.Run(() =>
        {
            using var main = OpenMain();
            FormAccess.Click(main, "OpportunitiesMenuItem_Click");
            using var form = Assert.IsType<OpportunityForm>(Current(main));
            form.ShowOpportunitiesOf(TaskRelatedType.Client, _other.Id, _other.FirstName);
            var grid = FormAccess.Grid(form, "opportunitiesDataGridView");
            Assert.Empty(grid.Rows);
            FormAccess.TextBox(form, "searchTextBox").Text = "Otro texto";
            using var search = Search(main, "Reforma");
            Navigate(FormAccess.Grid(search, "tasksDataGridView"), (SearchModule.Opportunity, opportunity.Id));
            Assert.Same(form, Current(main));
            AssertSelected(grid, opportunity.Id);
            Assert.Equal(opportunity.Id, form.CurrentOpportunityId);
            Assert.False(FormAccess.Label(form, "filterLabel").Visible);
            Assert.Empty(FormAccess.TextBox(form, "searchTextBox").Text);
        });
    }

    [Fact]
    public void First_visit_scrolls_to_a_result_below_the_first_screen()
    {
        var reminders = Enumerable.Range(1, 80).Select(i =>
        {
            var reminder = Fixtures.Reminder(_client.Id, subject: $"Visita {i}");
            reminder.RemindAt = DateTime.Today.AddDays(i + 2);
            return reminder;
        }).ToArray();
        UiTestEnvironment.WriteReminders(reminders);
        WinFormsSta.Run(() =>
        {
            using var main = OpenMain();
            using var search = Search(main, reminders[^1].Subject);
            Navigate(FormAccess.Grid(search, "tasksDataGridView"), (SearchModule.Reminder, reminders[^1].Id));
            using var form = Assert.IsType<ReminderForm>(Current(main));
            var grid = FormAccess.Grid(form, "remindersDataGridView");
            AssertSelected(grid, reminders[^1].Id);
            Assert.Equal(reminders[^1].Id, form.CurrentReminderId);
            Assert.True(grid.FirstDisplayedScrollingRowIndex > 0);
            Assert.True(grid.CurrentRow!.Displayed);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Search_and_history_select_a_task_after_leaving_another_owners_view(bool fromHistory)
    {
        var task = Fixtures.Task(_client.Id);
        UiTestEnvironment.WriteTasks(task, Fixtures.Task(_other.Id));
        WinFormsSta.Run(() =>
        {
            using var main = OpenMain();
            FormAccess.Click(main, "TasksMenuItem_Click");
            using var tasks = Assert.IsType<TaskForm>(Current(main));
            tasks.ShowTasksOf(TaskRelatedType.Client, _other.Id, _other.FirstName);
            Assert.False(tasks.SelectTaskById(task.Id));
            using var search = Search(main, _client.FirstName);
            if (fromHistory)
            {
                Navigate(FormAccess.Grid(search, "resultsDataGridView"), (SearchModule.Client, _client.Id));
                using var owner = Assert.IsType<ClientForm>(Current(main));
                FormAccess.Button(owner, "historyButton").PerformClick();
                using var history = Assert.IsType<HistoryForm>(Current(main));
                Navigate(FormAccess.Grid(history, "historyDataGridView"), (HistoryEntryKind.Task, (Guid?)task.Id), enter: true);
            }
            else
            {
                Navigate(FormAccess.Grid(search, "tasksDataGridView"), (SearchModule.Task, task.Id));
            }
            Assert.Same(tasks, Current(main));
            AssertSelected(FormAccess.Grid(tasks, "tasksDataGridView"), task.Id);
            Assert.Equal(task.Id, tasks.CurrentTaskId);
            Assert.False(FormAccess.Label(tasks, "filterLabel").Visible);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void History_registration_reselects_the_owner_even_if_the_current_cell_did_not_change(bool prospect)
    {
        WinFormsSta.Run(() =>
        {
            using var main = OpenMain();
            using var search = Search(main, prospect ? _contact.FirstName : _client.FirstName);
            var target = prospect ? (SearchModule.Contact, _contact.Id) : (SearchModule.Client, _client.Id);
            Navigate(FormAccess.Grid(search, "resultsDataGridView"), target);
            using var owner = Current(main);
            var grid = FormAccess.Grid(owner, prospect ? "contactsDataGridView" : "clientsDataGridView");
            FormAccess.Button(owner, "historyButton").PerformClick();
            using var history = Assert.IsType<HistoryForm>(Current(main));
            grid.ClearSelection();
            Assert.Empty(grid.SelectedRows);
            Assert.Equal(target.Item2, grid.CurrentRow!.Tag);
            Navigate(FormAccess.Grid(history, "historyDataGridView"), (HistoryEntryKind.Registration, (Guid?)null));
            Assert.Same(owner, Current(main));
            AssertSelected(grid, target.Item2);
            Assert.Equal(target.Item2, prospect ? ((ContactForm)owner).CurrentContactId : ((ClientForm)owner).CurrentClientId);
        });
    }

    [Fact]
    public void Search_keeps_an_open_edit_and_its_local_filter()
    {
        WinFormsSta.Run(() =>
        {
            var warnings = new PromptRecorder();
            using var main = OpenMain(warnings);
            FormAccess.Click(main, "ClientsMenuItem_Click");
            using var clients = Assert.IsType<ClientForm>(Current(main));
            clients.Prompt = new PromptRecorder().Answer;
            var local = FormAccess.TextBox(clients, "searchTextBox");
            local.Text = _other.FirstName;
            Assert.True(clients.SelectClientById(_other.Id));
            FormAccess.Button(clients, "modifyButton").PerformClick();
            var grid = FormAccess.Grid(clients, "clientsDataGridView");
            grid.CurrentRow!.Cells["notesColumn"].Value = "Borrador";
            using var search = Search(main, _client.FirstName);
            Navigate(FormAccess.Grid(search, "resultsDataGridView"), (SearchModule.Client, _client.Id));
            Assert.Same(search, Current(main));
            Assert.Contains("edición en curso", Assert.Single(warnings.Messages));
            Assert.True(clients.IsEditing);
            Assert.Equal(_other.FirstName, local.Text);
            Assert.Equal(_other.Id, clients.CurrentClientId);
            Assert.Equal("Borrador", clients.CurrentClient!.Notes);
            Assert.Empty(UiTestEnvironment.ReadClients().Single(c => c.Id == _other.Id).Notes);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Search_preserves_a_pending_deletion_when_the_target_is_filtered_out(bool otherOwner)
    {
        var removed = Fixtures.Order(_other.Id);
        var target = Fixtures.Order(otherOwner ? _client.Id : _other.Id,
            date: new DateTime(2025, 6, 12), reference: "B3-2025");
        UiTestEnvironment.WriteOrders(removed, target, Fixtures.Order(_other.Id, reference: "Conservar"));
        WinFormsSta.Run(() =>
        {
            var warnings = new PromptRecorder();
            using var main = OpenMain(warnings);
            FormAccess.Click(main, "OrdersMenuItem_Click");
            using var orders = Assert.IsType<OrderForm>(Current(main));
            orders.Prompt = new PromptRecorder().Answer;
            orders.ShowOrdersOf(_other.Id, _other.FirstName);
            var year = FormAccess.ComboBox(orders, "yearFilterComboBox");
            year.SelectedItem = "2026";
            Assert.True(orders.SelectOrderById(removed.Id));
            FormAccess.Button(orders, "deleteButton").PerformClick();
            var local = FormAccess.TextBox(orders, "searchTextBox");
            local.Text = "Conservar";
            using var search = Search(main, target.Reference);
            Navigate(FormAccess.Grid(search, "tasksDataGridView"), (SearchModule.Order, target.Id));
            Assert.Same(search, Current(main));
            Assert.Contains("cambios sin guardar", Assert.Single(warnings.Messages));
            Assert.True(orders.HasUnsavedChanges);
            Assert.Equal("2026", year.SelectedItem);
            Assert.Equal("Conservar", local.Text);
            Assert.Contains(_other.FirstName, FormAccess.Label(orders, "filterLabel").Text);
            var grid = FormAccess.Grid(orders, "ordersDataGridView");
            Assert.DoesNotContain(grid.Rows.Cast<DataGridViewRow>(), r => Equals(r.Tag, removed.Id));
            Assert.Equal(3, UiTestEnvironment.ReadOrders().Count);
        });
    }

    [Fact]
    public void A_stale_result_does_not_open_another_record()
    {
        WinFormsSta.Run(() =>
        {
            var warnings = new PromptRecorder();
            using var main = OpenMain(warnings);
            FormAccess.Click(main, "ClientsMenuItem_Click");
            using var clients = Assert.IsType<ClientForm>(Current(main));
            using var search = Search(main, _client.FirstName);
            UiTestEnvironment.WriteClients(_other);
            Navigate(FormAccess.Grid(search, "resultsDataGridView"), (SearchModule.Client, _client.Id));
            Assert.Same(search, Current(main));
            Assert.Contains("Clientes", Assert.Single(warnings.Captions));
            Assert.Null(clients.CurrentClientId);
        });
    }

    [Fact]
    public void Navigation_refreshes_the_destination_before_selecting_a_new_reminder()
    {
        var reminder = Fixtures.Reminder(_client.Id);
        reminder.RemindAt = DateTime.Today.AddDays(10);
        WinFormsSta.Run(() =>
        {
            using var main = OpenMain();
            FormAccess.Click(main, "RemindersMenuItem_Click");
            using var form = Assert.IsType<ReminderForm>(Current(main));
            UiTestEnvironment.WriteReminders(reminder);
            UiTestEnvironment.TouchClientsFile();
            using var search = Search(main, _client.FirstName);
            Navigate(FormAccess.Grid(search, "resultsDataGridView"), (SearchModule.Client, _client.Id));
            using var owner = Assert.IsType<ClientForm>(Current(main));
            FormAccess.Button(owner, "historyButton").PerformClick();
            using var history = Assert.IsType<HistoryForm>(Current(main));
            Navigate(FormAccess.Grid(history, "historyDataGridView"), (HistoryEntryKind.Reminder, (Guid?)reminder.Id));
            Assert.Same(form, Current(main));
            AssertSelected(FormAccess.Grid(form, "remindersDataGridView"), reminder.Id);
            Assert.Equal(reminder.Id, form.CurrentReminderId);
        });
    }
}
