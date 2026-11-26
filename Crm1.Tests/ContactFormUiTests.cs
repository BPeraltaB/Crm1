using Crm1.WindowsForms.Forms;
using Crm1.WindowsForms.Models;
using Xunit;

namespace Crm1.Tests;

/// <summary>
/// Pruebas de interfaz de ContactForm (specs/003) con el formulario REAL
/// instanciado en un hilo STA: Nuevo/Modificar/Cancelar, contador del listado,
/// Guardar y la conversión en cliente con doble confirmación. Los diálogos se
/// responden con PromptRecorder en lugar de MessageBox.
/// </summary>
[Collection("Formularios UI")]
public sealed class ContactFormUiTests
{
    public ContactFormUiTests()
    {
        UiTestEnvironment.EnsureCatalog();
    }

    // Regresión del error «La celda proporcionada no pertenece a este control
    // DataGridView»: Cancelar sobre una fila nueva debe limpiarla sin errores.
    [Fact]
    public void New_row_cancelled_disappears_without_errors()
    {
        UiTestEnvironment.WriteClients(
            Fixtures.Client("Ana", "12345678Z"),
            Fixtures.Client("Luis", "23456781R"));
        UiTestEnvironment.WriteContacts(
            Fixtures.Contact("Elena"),
            Fixtures.Contact("Iker"));

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            var recorder = new PromptRecorder();
            form.Prompt = recorder.Answer;
            DataGridView grid = FormAccess.Grid(form, "contactsDataGridView");

            FormAccess.Click(form, "NewButton_Click");
            Assert.Equal(3, grid.Rows.Count);
            grid.Rows[0].Cells["firstNameColumn"].Value = "Prueba";

            FormAccess.Click(form, "CancelButton_Click");

            Assert.Equal(2, grid.Rows.Count);
            Assert.False(form.HasUnsavedChanges);
            Assert.Empty(recorder.Messages);
        });
    }

    [Fact]
    public void Modify_then_cancel_restores_the_previous_values()
    {
        Contact elena = Fixtures.Contact("Elena");
        UiTestEnvironment.WriteClients(Fixtures.Client("Ana", "12345678Z"));
        UiTestEnvironment.WriteContacts(elena, Fixtures.Contact("Iker"));

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            form.Prompt = new PromptRecorder().Answer;
            DataGridView grid = FormAccess.Grid(form, "contactsDataGridView");

            grid.CurrentCell = grid.Rows[0].Cells["firstNameColumn"];
            Assert.Equal(elena.Id, form.CurrentContactId);

            FormAccess.Click(form, "ModifyButton_Click");
            Assert.True(form.IsEditing);
            grid.Rows[0].Cells["firstNameColumn"].Value = "Cambiado";
            grid.Rows[0].Cells["phoneColumn"].Value = "600999888";

            FormAccess.Click(form, "CancelButton_Click");

            Assert.False(form.IsEditing);
            Assert.Equal("Elena", FormAccess.CellText(grid.Rows[0], "firstNameColumn"));
            Assert.Equal(elena.Phone, FormAccess.CellText(grid.Rows[0], "phoneColumn"));
            Assert.False(form.HasUnsavedChanges);
        });
    }

    // Sin filtro local (specs/003: la búsqueda vive en el formulario
    // principal, specs/004), el contador refleja cuántas filas con datos hay;
    // las filas vacías de un Nuevo en curso no cuentan.
    [Fact]
    public void Counter_counts_rows_with_data_and_ignores_empty_new_rows()
    {
        UiTestEnvironment.WriteClients(Fixtures.Client("Ana", "12345678Z"));
        UiTestEnvironment.WriteContacts(
            Fixtures.Contact("Elena", status: ContactStatus.Pending),
            Fixtures.Contact("Iker", status: ContactStatus.Discarded));

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            form.Prompt = new PromptRecorder().Answer;
            DataGridView grid = FormAccess.Grid(form, "contactsDataGridView");
            Label counter = FormAccess.Label(form, "counterLabel");

            Assert.Equal("Mostrando 2 de 2", counter.Text);

            FormAccess.Click(form, "NewButton_Click");
            Assert.Equal(3, grid.Rows.Count);
            FormAccess.Click(form, "CancelButton_Click");
            Assert.Equal(2, grid.Rows.Count);
            Assert.Equal("Mostrando 2 de 2", counter.Text);
        });
    }

    // specs/003, sección 7: tras los dos «Sí», la conversión queda en memoria
    // y al Guardar se da el alta en clients.json y la baja en contacts.json.
    [Fact]
    public void Convert_with_double_confirmation_moves_the_contact_to_clients_on_save()
    {
        Contact convertible = Fixtures.ConvertibleContact();
        UiTestEnvironment.WriteClients(
            Fixtures.Client("Ana", "12345678Z"),
            Fixtures.Client("Luis", "23456781R"));
        UiTestEnvironment.WriteContacts(convertible, Fixtures.Contact("Iker"));

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            var recorder = new PromptRecorder(DialogResult.Yes, DialogResult.Yes, DialogResult.OK);
            form.Prompt = recorder.Answer;
            DataGridView grid = FormAccess.Grid(form, "contactsDataGridView");

            grid.CurrentCell = grid.Rows[0].Cells["firstNameColumn"];
            FormAccess.Click(form, "ConvertButton_Click");

            // Dos diálogos: resumen del alta y advertencia final.
            Assert.Equal("CRM1 — Convertir en cliente", recorder.Captions[0]);
            Assert.Equal("CRM1 — Confirmar conversión", recorder.Captions[1]);
            Assert.Equal(1, grid.Rows.Count); // la fila se retira de la vista
            Assert.True(form.HasUnsavedChanges);

            FormAccess.Click(form, "SaveButton_Click");

            Assert.Contains("dado de alta 1 cliente(s)", recorder.Messages[2]);
            Assert.False(form.HasUnsavedChanges);

            Assert.Single(UiTestEnvironment.ReadContacts());
            List<Client> clients = UiTestEnvironment.ReadClients();
            Assert.Equal(3, clients.Count);
            Client converted = clients.Single(client => client.TaxId == "11111111H");
            Assert.Equal("Clara", converted.FirstName);
            Assert.Equal(ClientStatus.Active, converted.Status);
            Assert.Equal(new DateTime(2026, 2, 10), converted.RegistrationDate);
        });
    }

    // specs/003 §7 + specs/005/007: al convertir, las tareas y recordatorios
    // del futuro pasan a estar vinculados al cliente nuevo.
    [Fact]
    public void Convert_relinks_tasks_and_reminders_to_the_new_client()
    {
        Contact convertible = Fixtures.ConvertibleContact();
        Client client = Fixtures.Client("Ana", "12345678Z");
        UiTestEnvironment.WriteClients(client, Fixtures.Client("Luis", "23456781R"));
        UiTestEnvironment.WriteContacts(convertible, Fixtures.Contact("Iker"));
        UiTestEnvironment.WriteTasks(
            Fixtures.Task(convertible.Id, TaskRelatedType.Prospect),
            Fixtures.Task(client.Id, TaskRelatedType.Client));
        UiTestEnvironment.WriteReminders(
            Fixtures.Reminder(convertible.Id, TaskRelatedType.Prospect));

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            var recorder = new PromptRecorder(DialogResult.Yes, DialogResult.Yes, DialogResult.OK);
            form.Prompt = recorder.Answer;
            DataGridView grid = FormAccess.Grid(form, "contactsDataGridView");

            grid.CurrentCell = grid.Rows[0].Cells["firstNameColumn"];
            FormAccess.Click(form, "ConvertButton_Click");
            FormAccess.Click(form, "SaveButton_Click");

            // 1 tarea + 1 recordatorio reasignados, y el mensaje lo cuenta.
            Assert.Contains("reasignad", recorder.Messages[2]);

            Assert.Single(UiTestEnvironment.ReadContacts());
            List<Client> clients = UiTestEnvironment.ReadClients();
            Assert.Equal(3, clients.Count);
            Client converted = clients.Single(c => c.TaxId == "11111111H");

            var tasks = UiTestEnvironment.ReadTasks();
            Assert.Equal(2, tasks.Count);
            Assert.Contains(tasks, t => t.RelatedId == converted.Id && t.RelatedType == TaskRelatedType.Client);
            Assert.Contains(tasks, t => t.RelatedId == client.Id && t.RelatedType == TaskRelatedType.Client);

            var reminder = Assert.Single(UiTestEnvironment.ReadReminders());
            Assert.Equal(converted.Id, reminder.RelatedId);
            Assert.Equal(TaskRelatedType.Client, reminder.RelatedType);
        });
    }

    [Fact]
    public void Convert_refused_in_the_second_confirmation_keeps_everything()
    {
        UiTestEnvironment.WriteClients(
            Fixtures.Client("Ana", "12345678Z"),
            Fixtures.Client("Luis", "23456781R"));
        UiTestEnvironment.WriteContacts(Fixtures.ConvertibleContact(), Fixtures.Contact("Iker"));

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            var recorder = new PromptRecorder(DialogResult.Yes, DialogResult.No, DialogResult.OK);
            form.Prompt = recorder.Answer;
            DataGridView grid = FormAccess.Grid(form, "contactsDataGridView");

            grid.CurrentCell = grid.Rows[0].Cells["firstNameColumn"];
            FormAccess.Click(form, "ConvertButton_Click");

            Assert.Equal(2, grid.Rows.Count);
            Assert.False(form.HasUnsavedChanges);

            FormAccess.Click(form, "SaveButton_Click");

            Assert.Equal(2, UiTestEnvironment.ReadContacts().Count);
            Assert.Equal(2, UiTestEnvironment.ReadClients().Count);
        });
    }

    [Fact]
    public void Convert_incomplete_contact_lists_what_is_missing_and_keeps_the_row()
    {
        // Teléfono fijo: vale para un futuro cliente, pero el cliente exige móvil.
        Contact incomplete = Fixtures.Contact("Elena", phone: "912345678");
        UiTestEnvironment.WriteClients(Fixtures.Client("Ana", "12345678Z"));
        UiTestEnvironment.WriteContacts(incomplete, Fixtures.Contact("Iker"));

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            var recorder = new PromptRecorder(DialogResult.OK);
            form.Prompt = recorder.Answer;
            DataGridView grid = FormAccess.Grid(form, "contactsDataGridView");

            grid.CurrentCell = grid.Rows[0].Cells["firstNameColumn"];
            FormAccess.Click(form, "ConvertButton_Click");

            Assert.Single(recorder.Messages);
            Assert.Equal("CRM1 — Convertir en cliente", recorder.Captions[0]);
            Assert.Contains("Teléfono", recorder.Messages[0]);
            Assert.Contains("6 o 7", recorder.Messages[0]);
            Assert.Equal(2, grid.Rows.Count);
            Assert.False(form.HasUnsavedChanges);
            Assert.Equal(2, UiTestEnvironment.ReadContacts().Count);
        });
    }

    // Tercera capa de seguridad: Cancelar sin edición deshace las conversiones.
    [Fact]
    public void Convert_then_cancel_returns_the_contact_to_the_table()
    {
        UiTestEnvironment.WriteClients(
            Fixtures.Client("Ana", "12345678Z"),
            Fixtures.Client("Luis", "23456781R"));
        UiTestEnvironment.WriteContacts(Fixtures.ConvertibleContact(), Fixtures.Contact("Iker"));

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            // Sí, Sí (conversión) + Sí (deshacer) + OK (guardar posterior).
            var recorder = new PromptRecorder(DialogResult.Yes, DialogResult.Yes, DialogResult.Yes, DialogResult.OK);
            form.Prompt = recorder.Answer;
            DataGridView grid = FormAccess.Grid(form, "contactsDataGridView");

            grid.CurrentCell = grid.Rows[0].Cells["firstNameColumn"];
            FormAccess.Click(form, "ConvertButton_Click");
            Assert.Equal(1, grid.Rows.Count);

            FormAccess.Click(form, "CancelButton_Click");

            Assert.Equal("CRM1 — Cancelar conversiones", recorder.Captions[2]);
            Assert.Equal(2, grid.Rows.Count); // la fila vuelve a la tabla
            Assert.False(form.HasUnsavedChanges);

            FormAccess.Click(form, "SaveButton_Click");

            Assert.Equal(2, UiTestEnvironment.ReadContacts().Count);
            Assert.Equal(2, UiTestEnvironment.ReadClients().Count);
        });
    }

    [Fact]
    public void Cancel_without_edits_or_conversions_does_nothing()
    {
        UiTestEnvironment.WriteClients(Fixtures.Client("Ana", "12345678Z"));
        UiTestEnvironment.WriteContacts(Fixtures.Contact("Elena"), Fixtures.Contact("Iker"));

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            var recorder = new PromptRecorder();
            form.Prompt = recorder.Answer;
            DataGridView grid = FormAccess.Grid(form, "contactsDataGridView");

            FormAccess.Click(form, "CancelButton_Click");

            Assert.Equal(2, grid.Rows.Count);
            Assert.Empty(recorder.Messages);
            Assert.False(form.HasUnsavedChanges);
        });
    }

    [Fact]
    public void Save_with_a_valid_new_contact_persists_it()
    {
        UiTestEnvironment.WriteClients(Fixtures.Client("Ana", "12345678Z"));
        UiTestEnvironment.WriteContacts(Fixtures.Contact("Elena"), Fixtures.Contact("Iker"));

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            var recorder = new PromptRecorder(DialogResult.OK);
            form.Prompt = recorder.Answer;
            DataGridView grid = FormAccess.Grid(form, "contactsDataGridView");

            FormAccess.Click(form, "NewButton_Click");
            grid.Rows[0].Cells["firstNameColumn"].Value = "Noa";
            grid.Rows[0].Cells["phoneColumn"].Value = "600777888";

            FormAccess.Click(form, "SaveButton_Click");

            Assert.Contains("3 futuro(s) cliente(s)", recorder.Messages[0]);
            Assert.False(form.HasUnsavedChanges);

            List<Contact> saved = UiTestEnvironment.ReadContacts();
            Assert.Equal(3, saved.Count);
            Contact noa = saved.Single(contact => contact.FirstName == "Noa");
            Assert.Equal("600777888", noa.Phone);
            Assert.Equal(ContactStatus.Pending, noa.Status); // estado vacío → Pendiente
        });
    }

    // El botón Eliminar (skill «borrar») no tenía prueba de interfaz: se cubre
    // aquí junto con el contador, que debe reflejar la fila retirada ya al
    // eliminar y seguir correcto tras Guardar (sin edición abierta).
    [Fact]
    public void Delete_confirmed_refreshes_the_counter_and_saves()
    {
        UiTestEnvironment.WriteClients(Fixtures.Client("Ana", "12345678Z"));
        UiTestEnvironment.WriteContacts(Fixtures.Contact("Elena"), Fixtures.Contact("Iker"));

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            var recorder = new PromptRecorder(DialogResult.Yes, DialogResult.OK);
            form.Prompt = recorder.Answer;
            DataGridView grid = FormAccess.Grid(form, "contactsDataGridView");

            grid.CurrentCell = grid.Rows[0].Cells["firstNameColumn"];
            FormAccess.Click(form, "DeleteButton_Click");

            Assert.Equal("CRM1 — Eliminar", recorder.Captions[0]);
            Assert.Single(grid.Rows);
            Assert.True(form.HasUnsavedChanges);

            // El contador refleja la fila retirada ya al eliminar.
            Assert.Equal("Mostrando 1 de 1", FormAccess.Label(form, "counterLabel").Text);

            FormAccess.Click(form, "SaveButton_Click");

            Assert.Equal("Mostrando 1 de 1", FormAccess.Label(form, "counterLabel").Text);
            Assert.Single(UiTestEnvironment.ReadContacts());
        });
    }

    // Navegación usada por la búsqueda global (specs/004) sobre este módulo.
    [Fact]
    public void SelectContactById_marks_the_contact_as_current()
    {
        Contact elena = Fixtures.Contact("Elena");
        UiTestEnvironment.WriteClients(Fixtures.Client("Ana", "12345678Z"));
        UiTestEnvironment.WriteContacts(elena, Fixtures.Contact("Iker"));

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            form.Prompt = new PromptRecorder().Answer;

            Assert.True(form.SelectContactById(elena.Id));
            Assert.Equal(elena.Id, form.CurrentContactId);
            Assert.False(form.SelectContactById(Guid.NewGuid()));
        });
    }

    // Pruebas del botón Tareas (abre el módulo filtrado, specs/005 §7).

    [Fact]
    public void Tasks_button_without_selection_shows_a_notice()
    {
        UiTestEnvironment.WriteClients(Fixtures.Client("Ana", "12345678Z"));
        UiTestEnvironment.WriteContacts(Fixtures.Contact("Elena"));

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            var recorder = new PromptRecorder(DialogResult.OK);
            form.Prompt = recorder.Answer;

            FormAccess.Click(form, "TasksButton_Click");

            Assert.Single(recorder.Messages);
            Assert.Contains("Selecciona un futuro cliente", recorder.Messages[0]);
        });
    }

    [Fact]
    public void Tasks_button_with_a_marked_contact_raises_the_event()
    {
        Contact elena = Fixtures.Contact("Elena");
        UiTestEnvironment.WriteClients(Fixtures.Client("Ana", "12345678Z"));
        UiTestEnvironment.WriteContacts(elena);

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            form.Prompt = new PromptRecorder().Answer;
            DataGridView grid = FormAccess.Grid(form, "contactsDataGridView");
            grid.CurrentCell = grid.Rows[0].Cells["firstNameColumn"];

            Guid? requestedId = null;
            string? requestedName = null;
            form.TasksRequested += (id, name) =>
            {
                requestedId = id;
                requestedName = name;
            };

            FormAccess.Click(form, "TasksButton_Click");

            Assert.Equal(elena.Id, requestedId);
            Assert.Equal("Elena", requestedName);
        });
    }

    // Pruebas del botón Historial (abre la vista cronológica, specs/010 §4).

    [Fact]
    public void History_button_without_selection_shows_a_notice()
    {
        UiTestEnvironment.WriteClients(Fixtures.Client("Ana", "12345678Z"));
        UiTestEnvironment.WriteContacts(Fixtures.Contact("Elena"));

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            var recorder = new PromptRecorder(DialogResult.OK);
            form.Prompt = recorder.Answer;

            FormAccess.Click(form, "HistoryButton_Click");

            Assert.Single(recorder.Messages);
            Assert.Contains("Selecciona un futuro cliente", recorder.Messages[0]);
            Assert.Equal("CRM1 — Historial", recorder.Captions[0]);
        });
    }

    [Fact]
    public void History_button_with_a_marked_contact_raises_the_event()
    {
        Contact elena = Fixtures.Contact("Elena");
        UiTestEnvironment.WriteClients(Fixtures.Client("Ana", "12345678Z"));
        UiTestEnvironment.WriteContacts(elena);

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            form.Prompt = new PromptRecorder().Answer;
            DataGridView grid = FormAccess.Grid(form, "contactsDataGridView");
            grid.CurrentCell = grid.Rows[0].Cells["firstNameColumn"];

            Guid? requestedId = null;
            string? requestedName = null;
            form.HistoryRequested += (id, name) =>
            {
                requestedId = id;
                requestedName = name;
            };

            FormAccess.Click(form, "HistoryButton_Click");

            Assert.Equal(elena.Id, requestedId);
            Assert.Equal("Elena", requestedName);
        });
    }

    // Pruebas del botón Oportunidades (abre el módulo filtrado, specs/011 §7).

    [Fact]
    public void Opportunities_button_without_selection_shows_a_notice()
    {
        UiTestEnvironment.WriteClients(Fixtures.Client("Ana", "12345678Z"));
        UiTestEnvironment.WriteContacts(Fixtures.Contact("Elena"));

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            var recorder = new PromptRecorder(DialogResult.OK);
            form.Prompt = recorder.Answer;

            FormAccess.Click(form, "OpportunitiesButton_Click");

            Assert.Single(recorder.Messages);
            Assert.Contains("Selecciona un futuro cliente", recorder.Messages[0]);
            Assert.Equal("CRM1 — Oportunidades", recorder.Captions[0]);
        });
    }

    [Fact]
    public void Opportunities_button_with_a_marked_contact_raises_the_event()
    {
        Contact elena = Fixtures.Contact("Elena");
        UiTestEnvironment.WriteClients(Fixtures.Client("Ana", "12345678Z"));
        UiTestEnvironment.WriteContacts(elena);

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            form.Prompt = new PromptRecorder().Answer;
            DataGridView grid = FormAccess.Grid(form, "contactsDataGridView");
            grid.CurrentCell = grid.Rows[0].Cells["firstNameColumn"];

            Guid? requestedId = null;
            string? requestedName = null;
            form.OpportunitiesRequested += (id, name) =>
            {
                requestedId = id;
                requestedName = name;
            };

            FormAccess.Click(form, "OpportunitiesButton_Click");

            Assert.Equal(elena.Id, requestedId);
            Assert.Equal("Elena", requestedName);
        });
    }

    // Pruebas del layout de la botonera en dos filas (specs/003 §3): nada se
    // solapa y todo cabe incluso con la ventana de MainForm al mínimo.

    [Fact]
    public void Button_panel_buttons_never_overlap_and_fit_the_minimum_width()
    {
        UiTestEnvironment.WriteClients(Fixtures.Client("Ana", "12345678Z"));
        UiTestEnvironment.WriteContacts(Fixtures.Contact("Elena"));

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            form.Prompt = new PromptRecorder().Answer;

            ButtonLayoutRules.AssertButtonsFitAndDoNotOverlap(
                FormAccess.Panel(form, "buttonPanel"));
        });
    }

    // Pruebas de la caja de búsqueda del listado (specs/003 §6).

    [Fact]
    public void Search_box_filters_rows_and_updates_the_counter()
    {
        UiTestEnvironment.WriteClients(Fixtures.Client("Ana", "12345678Z"));
        UiTestEnvironment.WriteContacts(Fixtures.Contact("Elena"), Fixtures.Contact("Iker"));

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            form.Prompt = new PromptRecorder().Answer;
            DataGridView grid = FormAccess.Grid(form, "contactsDataGridView");
            TextBox searchBox = FormAccess.TextBox(form, "searchTextBox");

            searchBox.Text = "elena";

            Assert.Single(grid.Rows.Cast<DataGridViewRow>(), row => row.Visible);
            Assert.Equal("Mostrando 1 de 2", FormAccess.Label(form, "counterLabel").Text);
        });
    }

    [Fact]
    public void Saving_with_filter_keeps_hidden_contacts()
    {
        UiTestEnvironment.WriteClients(Fixtures.Client("Ana", "12345678Z"));
        UiTestEnvironment.WriteContacts(Fixtures.Contact("Elena"), Fixtures.Contact("Iker"));

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            form.Prompt = new PromptRecorder(DialogResult.OK).Answer;
            DataGridView grid = FormAccess.Grid(form, "contactsDataGridView");
            TextBox searchBox = FormAccess.TextBox(form, "searchTextBox");

            searchBox.Text = "iker";
            FormAccess.Click(form, "SaveButton_Click");

            // Las filas ocultas por la búsqueda se conservan al guardar.
            Assert.Equal(2, UiTestEnvironment.ReadContacts().Count);
        });
    }

    // Regresión del 25/11: disponer el formulario con el editor de una celda
    // de texto abierto (cierre de la aplicación a mitad de edición) rompía
    // DataGridView al limpiar las columnas.

    [Fact]
    public void Dispose_while_a_text_cell_editor_is_open_does_not_crash()
    {
        UiTestEnvironment.WriteClients(Fixtures.Client("Ana", "12345678Z"));
        UiTestEnvironment.WriteContacts(Fixtures.Contact("Elena"));

        WinFormsSta.Run(() =>
        {
            using var form = new ContactForm();
            form.Prompt = new PromptRecorder().Answer;

            // Nuevo abre el editor sobre la celda de texto del Nombre.
            FormAccess.Click(form, "NewButton_Click");
        });
    }
}
