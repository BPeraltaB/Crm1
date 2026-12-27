using Crm1.WindowsForms.Forms;
using Crm1.WindowsForms.Services;
using Xunit;

namespace Crm1.Tests;

[Collection("Formularios UI")]
public sealed class DamagedDatabaseTests
{
    private readonly byte[] _damage = "Esto no es una base SQLite"u8.ToArray();

    public DamagedDatabaseTests()
    {
        UiTestEnvironment.EnsureCatalog();
        UiTestEnvironment.WriteClients(Fixtures.Client("Ana", "12345678Z"));
        UiTestEnvironment.WriteContacts(Fixtures.ConvertibleContact());
    }

    [Theory]
    [InlineData("Clientes")]
    [InlineData("Futuros clientes")]
    [InlineData("Tareas")]
    [InlineData("Recordatorios")]
    [InlineData("Oportunidades")]
    [InlineData("Presupuestos")]
    [InlineData("Pedidos")]
    public void Each_editor_handles_unreadable_data_without_writing(string module)
    {
        File.WriteAllBytes(UiTestEnvironment.DatabasePath, _damage);
        WinFormsSta.Run(() =>
        {
            PromptRecorder recorder = new();
            using Form form = module switch
            {
                "Clientes" => new ClientForm(recorder.Answer),
                "Futuros clientes" => new ContactForm(recorder.Answer),
                "Tareas" => new TaskForm(recorder.Answer),
                "Recordatorios" => new ReminderForm(recorder.Answer),
                "Oportunidades" => new OpportunityForm(recorder.Answer),
                "Presupuestos" => new QuoteForm(recorder.Answer),
                "Pedidos" => new OrderForm(recorder.Answer),
                _ => throw new ArgumentOutOfRangeException(nameof(module))
            };
            // El menú llama también a «Ver todos» tras crear estos formularios.
            if (form is TaskForm tasks) tasks.ShowAllTasks();
            if (form is OpportunityForm opportunities) opportunities.ShowAllOpportunities();
            if (form is QuoteForm quotes) quotes.ShowAllQuotes();
            if (form is OrderForm orders) orders.ShowAllOrders();
            foreach (string button in new[] { "newButton", "deleteButton", "modifyButton", "saveButton" })
            {
                Assert.False(FormAccess.Button(form, button).Enabled);
            }
            FormAccess.Click(form, "SaveButton_Click");
            Assert.Contains("Data/backup", Assert.Single(recorder.Messages));
            Assert.Equal(_damage, File.ReadAllBytes(UiTestEnvironment.DatabasePath));
        });
    }

    [Fact]
    public void Search_catches_database_creation_errors_and_clears_previous_results()
    {
        WinFormsSta.Run(() =>
        {
            PromptRecorder recorder = new();
            using var form = new SearchForm(recorder.Answer);
            var search = FormAccess.TextBox(form, "searchTextBox");
            search.Text = "Ana";
            Assert.Single(FormAccess.Grid(form, "resultsDataGridView").Rows);
            File.WriteAllBytes(UiTestEnvironment.DatabasePath, _damage);
            search.Text = "Clara";
            Assert.Empty(FormAccess.Grid(form, "resultsDataGridView").Rows);
            Assert.Empty(FormAccess.Grid(form, "tasksDataGridView").Rows);
            Assert.Contains("Data/backup", Assert.Single(recorder.Messages));

            using var reopened = new SearchForm(recorder.Answer);
            FormAccess.TextBox(reopened, "searchTextBox").Text = "Ana";
            Assert.Equal(2, recorder.Messages.Count);
            Assert.Equal(_damage, File.ReadAllBytes(UiTestEnvironment.DatabasePath));
        });
    }

    [Fact]
    public void A_truncated_file_is_not_treated_as_a_first_run()
    {
        File.WriteAllBytes(UiTestEnvironment.DatabasePath, []);
        Assert.Throws<InvalidOperationException>(() => new SqlDataStore());
        Assert.Empty(File.ReadAllBytes(UiTestEnvironment.DatabasePath));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Damage_after_loading_is_detected_before_delete_or_save(bool delete)
    {
        WinFormsSta.Run(() =>
        {
            PromptRecorder recorder = new();
            using var form = new ClientForm(recorder.Answer);
            var row = FormAccess.Grid(form, "clientsDataGridView").Rows[0];
            Assert.True(form.SelectClientById((Guid)row.Tag!));
            if (!delete)
            {
                FormAccess.Click(form, "ModifyButton_Click");
                row.Cells["notesColumn"].Value = "Borrador";
            }
            File.WriteAllBytes(UiTestEnvironment.DatabasePath, _damage);
            FormAccess.Click(form, delete ? "DeleteButton_Click" : "SaveButton_Click");
            Assert.Contains("Data/backup", Assert.Single(recorder.Messages));
            Assert.False(FormAccess.Button(form, "saveButton").Enabled);
            Assert.False(FormAccess.Button(form, "deleteButton").Enabled);
            Assert.Single(FormAccess.Grid(form, "clientsDataGridView").Rows);
            if (!delete)
            {
                Assert.True(form.HasUnsavedChanges);
                Assert.Equal("Borrador", row.Cells["notesColumn"].Value);
            }
            Assert.Equal(_damage, File.ReadAllBytes(UiTestEnvironment.DatabasePath));
        });
    }

    [Fact]
    public void Protected_startup_keeps_exit_available_and_skips_automatic_database_access()
    {
        // Si se ejecutaran los avisos o la caducidad se crearía la base.
        Assert.False(File.Exists(UiTestEnvironment.DatabasePath));
        WinFormsSta.Run(() =>
        {
            using var main = new MainForm(databaseAvailable: false) { ShowInTaskbar = false };
            main.Show();
            var menu = main.Controls.OfType<MenuStrip>().Single();
            var enabled = Assert.Single(menu.Items.OfType<ToolStripMenuItem>(), item => item.Enabled);
            Assert.Equal("Salir", enabled.Text);
            main.Close();
        });
        Assert.False(File.Exists(UiTestEnvironment.DatabasePath));
    }
}
