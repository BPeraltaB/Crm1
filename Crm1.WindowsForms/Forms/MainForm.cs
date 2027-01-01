using Crm1.WindowsForms.Models;
using Crm1.WindowsForms.Services;

namespace Crm1.WindowsForms.Forms;

/// <summary>
/// Formulario principal de la aplicación.
/// </summary>
public partial class MainForm : System.Windows.Forms.Form
{
    // Instancias únicas de los formularios de módulo embebidos en el área central.
    private ClientForm? clientForm;
    private ContactForm? contactForm;
    private SearchForm? searchForm;
    private TaskForm? taskForm;
    private ReminderForm? reminderForm;
    private QuoteForm? quoteForm;
    private OrderForm? orderForm;
    private HistoryForm? historyForm;
    private OpportunityForm? opportunityForm;

    private readonly bool _databaseAvailable;

    // Las pruebas pueden registrar los avisos sin abrir un diálogo modal.
    internal Func<string, string, MessageBoxButtons, MessageBoxIcon, DialogResult> NavigationPrompt { get; set; }

    public MainForm() : this(true)
    {
    }

    internal MainForm(bool databaseAvailable)
    {
        // Inicializa los componentes definidos en el diseñador.
        InitializeComponent();
        NavigationPrompt = (text, caption, buttons, icon) => MessageBox.Show(this, text, caption, buttons, icon);
        _databaseAvailable = databaseAvailable;
        if (!_databaseAvailable)
        {
            foreach (var item in menuStrip.Items.OfType<ToolStripMenuItem>())
            {
                item.Enabled = item == exitMenuItem;
            }
            statusLabelApp.Text = "CRM1 — Base de datos no disponible";
        }

        // Aplica el tema oscuro al menú lateral.
        menuStrip.Renderer = new DarkMenuRenderer();

        // Muestra la fecha y hora iniciales en la barra de estado.
        UpdateClock();
    }

    /// <summary>
    /// Muestra el formulario de clientes embebido en el área central.
    /// </summary>
    private void ClientsMenuItem_Click(object? sender, EventArgs e) => ShowModule(GetClientForm());

    // Menú, Búsqueda e Historial comparten la misma instancia y sus eventos,
    // independientemente de cuál sea el primer acceso al módulo.
    private ClientForm GetClientForm()
    {
        if (clientForm is null)
        {
            clientForm = new ClientForm();
            clientForm.TasksRequested += (id, name) =>
                ShowFilteredTasks(Crm1.WindowsForms.Models.TaskRelatedType.Client, id, name);
            clientForm.QuotesRequested += (id, name) =>
                ShowFilteredQuotes(Crm1.WindowsForms.Models.TaskRelatedType.Client, id, name);
            clientForm.OrdersRequested += (id, name) =>
                ShowFilteredOrders(id, name);
            clientForm.HistoryRequested += (id, name) =>
                ShowFilteredHistory(Crm1.WindowsForms.Models.TaskRelatedType.Client, id, name);
            clientForm.OpportunitiesRequested += (id, name) =>
                ShowFilteredOpportunities(Crm1.WindowsForms.Models.TaskRelatedType.Client, id, name);
        }

        return clientForm;
    }

    /// <summary>
    /// Muestra el formulario de futuros clientes embebido en el área central.
    /// </summary>
    private void ProspectsMenuItem_Click(object? sender, EventArgs e) => ShowModule(GetContactForm());

    private ContactForm GetContactForm()
    {
        if (contactForm is null)
        {
            contactForm = new ContactForm();
            contactForm.TasksRequested += (id, name) =>
                ShowFilteredTasks(Crm1.WindowsForms.Models.TaskRelatedType.Prospect, id, name);
            contactForm.QuotesRequested += (id, name) =>
                ShowFilteredQuotes(Crm1.WindowsForms.Models.TaskRelatedType.Prospect, id, name);
            contactForm.HistoryRequested += (id, name) =>
                ShowFilteredHistory(Crm1.WindowsForms.Models.TaskRelatedType.Prospect, id, name);
            contactForm.OpportunitiesRequested += (id, name) =>
                ShowFilteredOpportunities(Crm1.WindowsForms.Models.TaskRelatedType.Prospect, id, name);
        }

        return contactForm;
    }

    /// <summary>
    /// Muestra el formulario de tareas embebido en el área central. Desde el
    /// menú siempre se ven todas (sin filtro).
    /// </summary>
    private void TasksMenuItem_Click(object? sender, EventArgs e)
    {
        // Crea el formulario de tareas una sola vez.
        taskForm ??= new TaskForm();
        taskForm.ShowAllTasks();
        ShowModule(taskForm);
    }

    /// <summary>
    /// Muestra el formulario de recordatorios embebido en el área central.
    /// </summary>
    private void RemindersMenuItem_Click(object? sender, EventArgs e)
    {
        // Crea el formulario de recordatorios una sola vez.
        reminderForm ??= new ReminderForm();
        ShowModule(reminderForm);
    }

    /// <summary>
    /// Muestra el formulario de oportunidades embebido en el área central.
    /// Desde el menú siempre se ven todas (sin filtro).
    /// </summary>
    private void OpportunitiesMenuItem_Click(object? sender, EventArgs e)
    {
        // Crea el formulario de oportunidades una sola vez.
        opportunityForm ??= new OpportunityForm();
        opportunityForm.ShowAllOpportunities();
        ShowModule(opportunityForm);
    }

    /// <summary>
    /// Muestra el formulario de presupuestos embebido en el área central.
    /// Desde el menú siempre se ven todos (sin filtro).
    /// </summary>
    private void QuotesMenuItem_Click(object? sender, EventArgs e)
    {
        // Crea el formulario de presupuestos una sola vez.
        quoteForm ??= new QuoteForm();
        quoteForm.ShowAllQuotes();
        ShowModule(quoteForm);
    }

    /// <summary>
    /// Muestra el formulario de pedidos embebido en el área central. Desde
    /// el menú siempre se ven todos (sin filtro).
    /// </summary>
    private void OrdersMenuItem_Click(object? sender, EventArgs e)
    {
        // Crea el formulario de pedidos una sola vez.
        orderForm ??= new OrderForm();
        orderForm.ShowAllOrders();
        ShowModule(orderForm);
    }

    /// <summary>
    /// Muestra el módulo de Tareas filtrado al cliente o futuro cliente
    /// indicado (botón Tareas de ClientForm/ContactForm, specs/005 §7).
    /// </summary>
    private void ShowFilteredTasks(Crm1.WindowsForms.Models.TaskRelatedType relatedType, Guid relatedId, string displayName)
    {
        taskForm ??= new TaskForm();
        taskForm.ShowTasksOf(relatedType, relatedId, displayName);
        ShowModule(taskForm);
    }

    /// <summary>
    /// Muestra el módulo de Oportunidades filtrado al cliente o futuro cliente
    /// indicado (botón Oportunidades de ClientForm/ContactForm, specs/011 §7).
    /// </summary>
    private void ShowFilteredOpportunities(Crm1.WindowsForms.Models.TaskRelatedType relatedType, Guid relatedId, string displayName)
    {
        opportunityForm ??= new OpportunityForm();
        opportunityForm.ShowOpportunitiesOf(relatedType, relatedId, displayName);
        ShowModule(opportunityForm);
    }

    /// <summary>
    /// Muestra el módulo de Presupuestos filtrado al cliente o futuro cliente
    /// indicado (botón Presupuestos de ClientForm/ContactForm, specs/009 §7).
    /// </summary>
    private void ShowFilteredQuotes(Crm1.WindowsForms.Models.TaskRelatedType relatedType, Guid relatedId, string displayName)
    {
        quoteForm ??= new QuoteForm();
        quoteForm.ShowQuotesOf(relatedType, relatedId, displayName);
        ShowModule(quoteForm);
    }

    /// <summary>
    /// Muestra el módulo de Pedidos filtrado al cliente indicado (botón
    /// Pedidos de ClientForm, specs/009 §7).
    /// </summary>
    private void ShowFilteredOrders(Guid clientId, string displayName)
    {
        orderForm ??= new OrderForm();
        orderForm.ShowOrdersOf(clientId, displayName);
        ShowModule(orderForm);
    }

    /// <summary>
    /// Muestra el módulo de Historial del cliente o futuro cliente indicado
    /// (botón Historial de ClientForm/ContactForm, specs/010 §4). Sin menú:
    /// el historial solo se abre desde el registro marcado. También recuerda
    /// el registro objetivo para la navegación con doble clic (§6).
    /// </summary>
    private void ShowFilteredHistory(Crm1.WindowsForms.Models.TaskRelatedType relatedType, Guid relatedId, string displayName)
    {
        if (historyForm is null)
        {
            historyForm = new HistoryForm();
            historyForm.NavigateRequested += HistoryForm_NavigateRequested;
        }

        _historyRelatedType = relatedType;
        _historyRelatedId = relatedId;
        _historyDisplayName = displayName;
        historyForm.ShowHistoryOf(relatedType, relatedId, displayName);
        ShowModule(historyForm);
    }

    // Registro objetivo del historial abierto: lo usa la navegación con doble
    // clic para las vistas filtradas de las líneas de resumen (specs/010 §6).
    private Crm1.WindowsForms.Models.TaskRelatedType _historyRelatedType;
    private Guid _historyRelatedId;
    private string _historyDisplayName = string.Empty;

    /// <summary>
    /// Navega desde una línea del historial hasta su registro o su módulo
    /// (specs/010 §6): el alta lleva al propio cliente o futuro, las tareas y
    /// recordatorios detallados a su fila, y las líneas de resumen anual a la
    /// vista del módulo filtrada al registro (Recordatorios sin filtrar: no
    /// tiene vista por registro). Con una edición en curso en el módulo
    /// destino, avisa y no navega.
    /// </summary>
    private void HistoryForm_NavigateRequested(HistoryEntryKind kind, Guid? targetId)
    {
        switch (kind)
        {
            case HistoryEntryKind.Registration:
                NavigateToRecord(_historyRelatedType == TaskRelatedType.Client
                    ? SearchModule.Client : SearchModule.Contact, _historyRelatedId);
                break;

            case HistoryEntryKind.Task when targetId is Guid taskId:
                NavigateToRecord(SearchModule.Task, taskId);
                break;

            case HistoryEntryKind.Reminder when targetId is Guid reminderId:
                NavigateToRecord(SearchModule.Reminder, reminderId);
                break;

            case HistoryEntryKind.TaskSummary:
                taskForm ??= new TaskForm();
                if (WarnIfEditing(taskForm.IsEditing, "Tareas"))
                {
                    return;
                }
                taskForm.ShowTasksOf(_historyRelatedType, _historyRelatedId, _historyDisplayName);
                ShowModule(taskForm);
                break;

            case HistoryEntryKind.ReminderSummary:
                // Recordatorios no tiene vista por registro: se abre el
                // módulo completo (recarga solo al mostrarse).
                reminderForm ??= new ReminderForm();
                if (WarnIfEditing(reminderForm.IsEditing, "Recordatorios"))
                {
                    return;
                }
                ShowModule(reminderForm);
                break;

            case HistoryEntryKind.QuoteSummary:
                quoteForm ??= new QuoteForm();
                if (WarnIfEditing(quoteForm.IsEditing, "Presupuestos"))
                {
                    return;
                }
                quoteForm.ShowQuotesOf(_historyRelatedType, _historyRelatedId, _historyDisplayName);
                ShowModule(quoteForm);
                break;

            case HistoryEntryKind.ConsumptionSummary:
                // Las líneas de consumo solo existen en clientes (specs/010).
                orderForm ??= new OrderForm();
                if (WarnIfEditing(orderForm.IsEditing, "Pedidos"))
                {
                    return;
                }
                orderForm.ShowOrdersOf(_historyRelatedId, _historyDisplayName);
                ShowModule(orderForm);
                break;
        }
    }

    /// <summary>
    /// Avisa de que el módulo destino tiene una edición en curso; devuelve
    /// verdadero cuando la navegación debe detenerse.
    /// </summary>
    private bool WarnIfEditing(bool isEditing, string moduleName)
    {
        if (!isEditing)
        {
            return false;
        }

        WarnNavigationBlocked(moduleName,
            $"Hay una edición en curso en {moduleName}.\n\nCancela o guarda los cambios antes de continuar.");
        return true;
    }

    /// <summary>
    /// Muestra el formulario de búsqueda global embebido en el área central.
    /// </summary>
    private void SearchMenuItem_Click(object? sender, EventArgs e)
    {
        // Crea el formulario de búsqueda una sola vez y atiende su navegación.
        if (searchForm is null)
        {
            searchForm = new SearchForm();
            searchForm.NavigateRequested += NavigateToRecord;
        }

        ShowModule(searchForm);
    }

    /// <summary>
    /// Búsqueda e Historial solo se sustituyen cuando el destino ha podido
    /// marcar la fila correcta. Las vistas por titular se amplían si no hay
    /// cambios pendientes (specs/004 y 010).
    /// </summary>
    private void NavigateToRecord(SearchModule module, Guid id)
    {
        switch (module)
        {
            case SearchModule.Client:
                ClientForm clients = GetClientForm();
                Navigate(clients, "Clientes", clients.IsEditing, clients.SelectClientById);
                break;

            case SearchModule.Contact:
                ContactForm contacts = GetContactForm();
                Navigate(contacts, "Futuros clientes", contacts.IsEditing, contacts.SelectContactById);
                break;

            case SearchModule.Task:
                taskForm ??= new TaskForm();
                Navigate(taskForm, "Tareas", taskForm.IsEditing, taskForm.SelectTaskById, taskForm.ShowAllTasks);
                break;

            case SearchModule.Reminder:
                reminderForm ??= new ReminderForm();
                Navigate(reminderForm, "Recordatorios", reminderForm.IsEditing, reminderForm.SelectReminderById);
                break;

            case SearchModule.Quote:
                quoteForm ??= new QuoteForm();
                Navigate(quoteForm, "Presupuestos", quoteForm.IsEditing, quoteForm.SelectQuoteById, quoteForm.ShowAllQuotes);
                break;

            case SearchModule.Order:
                orderForm ??= new OrderForm();
                Navigate(orderForm, "Pedidos", orderForm.IsEditing, orderForm.SelectOrderById, orderForm.ShowAllOrders);
                break;

            case SearchModule.Opportunity:
                opportunityForm ??= new OpportunityForm();
                Navigate(opportunityForm, "Oportunidades", opportunityForm.IsEditing,
                    opportunityForm.SelectOpportunityById, opportunityForm.ShowAllOpportunities);
                break;
        }

        void Navigate(Form form, string name, bool isEditing, Func<Guid, bool> select, Action? showAll = null)
        {
            if (WarnIfEditing(isEditing, name))
            {
                return;
            }

            showAll?.Invoke();
            if (!select(id))
            {
                WarnNavigationBlocked(name,
                    $"No se puede mostrar el registro en {name}. Puede que ya no exista o que haya cambios sin guardar.");
                return;
            }

            ShowModule(form);
        }
    }

    /// <summary>
    /// Avisa de que la navegación no ha podido completarse.
    /// </summary>
    private void WarnNavigationBlocked(string moduleName, string message)
    {
        string source = historyForm?.Parent == panelContent ? "Historial" : "Búsqueda";
        NavigationPrompt(message, $"CRM1 — {source} ({moduleName})",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    /// <summary>
    /// Prepara un formulario de módulo para incrustarse (sin nivel superior,
    /// sin borde y ocupando todo el espacio) y lo muestra en el área central,
    /// reemplazando al módulo visible anteriormente.
    /// </summary>
    private void ShowModule(Form moduleForm)
    {
        moduleForm.TopLevel = false;
        moduleForm.FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;
        moduleForm.Dock = System.Windows.Forms.DockStyle.Fill;

        // Reemplaza el contenido del área central por el módulo solicitado.
        panelContent.Controls.Clear();
        panelContent.Controls.Add(moduleForm);
        moduleForm.Show();
    }

    /// <summary>
    /// Nada más mostrar la ventana, avisa de los recordatorios activos
    /// vencidos o de hoy (specs/007 §7) y procesa la caducidad de los
    /// presupuestos (specs/009 §10); sin nada que avisar no muestra
    /// diálogo. Las reglas viven en los servicios (constitución, punto 3).
    /// </summary>
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!_databaseAvailable)
        {
            return;
        }
        ShowRemindersDueOnOpen();
        ProcessQuoteExpiryNotices();
    }

    /// <summary>
    /// Muestra el aviso de recordatorios de apertura: los Activos vencidos o
    /// de hoy, con su asunto, fecha y hora y registro vinculado. Solo
    /// informa: no descarta ni modifica nada.
    /// </summary>
    private void ShowRemindersDueOnOpen()
    {
        try
        {
            SqlDataStore store = new();
            List<Reminder> due = ReminderService.GetDueOnOpen(store.LoadReminders(), DateTime.Now);
            if (due.Count == 0)
            {
                return;
            }

            MessageBox.Show(this,
                $"Tienes {due.Count} recordatorio(s) vencidos o para hoy:\n\n" +
                BuildReminderLines(due, store.LoadClients(), store.LoadContacts()),
                "CRM1 — Recordatorios",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            // Fallo de lectura: error visible, la aplicación sigue
            // (constitución, punto 5).
            MessageBox.Show(this,
                "No se pudieron leer los recordatorios para el aviso de apertura.\n\n" + ex.Message,
                "CRM1 — Error de datos",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>
    /// Muestra el aviso de recordatorios de cierre: los Activos vencidos
    /// —incluidos los de hoy— y los del día siguiente. Solo informa y nunca
    /// bloquea la salida (specs/007 §7).
    /// </summary>
    private void ShowRemindersDueOnClose()
    {
        try
        {
            SqlDataStore store = new();
            List<Reminder> due = ReminderService.GetDueOnClose(store.LoadReminders(), DateTime.Now);
            if (due.Count == 0)
            {
                return;
            }

            MessageBox.Show(this,
                $"Antes de cerrar: {due.Count} recordatorio(s) vencidos, de hoy o de mañana:\n\n" +
                BuildReminderLines(due, store.LoadClients(), store.LoadContacts()),
                "CRM1 — Recordatorios",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            // Error visible y cierre igualmente: el aviso nunca bloquea.
            MessageBox.Show(this,
                "No se pudieron leer los recordatorios para el aviso de cierre.\n\n" + ex.Message,
                "CRM1 — Error de datos",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>
    /// Una línea por recordatorio: asunto entrecomillado, fecha y hora y el
    /// registro vinculado con el mismo prefijo que en la tabla del módulo.
    /// </summary>
    private static string BuildReminderLines(List<Reminder> reminders, List<Client> clients, List<Contact> contacts)
    {
        var names = new Dictionary<Guid, string>();
        foreach (Client client in clients)
        {
            names[client.Id] = $"(Cliente) {JoinDisplayName(client.FirstName, client.LastName1, client.LastName2)}";
        }
        foreach (Contact contact in contacts)
        {
            names[contact.Id] = $"(Futuro cliente) {JoinDisplayName(contact.FirstName, contact.LastName1, contact.LastName2)}";
        }

        return string.Join("\n", reminders.Select(reminder =>
            $"• \"{reminder.Subject}\" — {reminder.RemindAt:dd/MM/yyyy HH:mm} — " +
            (names.TryGetValue(reminder.RelatedId, out string? name) ? name : "—")));
    }

    // Nombre para mostrar: nombre y apellidos no vacíos (razón social en
    // empresas, apellidos ausentes en muchos futuros clientes).
    private static string JoinDisplayName(string firstName, string lastName1, string lastName2) =>
        string.Join(" ", new[] { firstName, lastName1, lastName2 }
            .Where(part => !string.IsNullOrWhiteSpace(part)));

    /// <summary>
    /// Cierra la aplicación al pulsar el menú Salir.
    /// </summary>
    private void ExitMenuItem_Click(object? sender, EventArgs e)
    {
        Close();
    }

    /// <summary>
    /// Pregunta antes de cerrar la aplicación si algún módulo embebido (Clientes,
    /// Futuros clientes, Tareas o Recordatorios) tiene cambios sin guardar
    /// (protección de specs/002, specs/003, specs/005 y specs/007).
    /// </summary>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!_databaseAvailable)
        {
            return;
        }

        // Módulos embebidos con cambios sin guardar.
        var unsavedModules = new List<string>();
        if (clientForm?.HasUnsavedChanges == true)
        {
            unsavedModules.Add("Clientes");
        }
        if (contactForm?.HasUnsavedChanges == true)
        {
            unsavedModules.Add("Futuros clientes");
        }
        if (taskForm?.HasUnsavedChanges == true)
        {
            unsavedModules.Add("Tareas");
        }
        if (reminderForm?.HasUnsavedChanges == true)
        {
            unsavedModules.Add("Recordatorios");
        }
        if (quoteForm?.HasUnsavedChanges == true)
        {
            unsavedModules.Add("Presupuestos");
        }
        if (orderForm?.HasUnsavedChanges == true)
        {
            unsavedModules.Add("Pedidos");
        }
        if (opportunityForm?.HasUnsavedChanges == true)
        {
            unsavedModules.Add("Oportunidades");
        }

        if (e.Cancel)
        {
            return;
        }

        if (unsavedModules.Count > 0)
        {
            DialogResult result = MessageBox.Show(this,
                $"Hay cambios sin guardar en {string.Join(" y ", unsavedModules)}. " +
                "¿Seguro que quieres salir sin guardar?\n\n" +
                "Si sales ahora, los archivos conservan los datos de la última vez que guardaste.",
                "CRM1 — Cambios sin guardar",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

            if (result == DialogResult.No)
            {
                e.Cancel = true;
                return;
            }
        }

        // Aviso informativo de recordatorios justo antes de cerrar (specs/007
        // §7), ya confirmada la salida: nunca bloquea el cierre.
        ShowRemindersDueOnClose();

        // Caducidad y avisos de presupuestos también al cerrar, para no
        // perder ninguno si algo caduca con la aplicación abierta (specs/009
        // §10); nunca bloquea el cierre.
        ProcessQuoteExpiryNotices();
    }

    /// <summary>
    /// Caduca los presupuestos Pendientes con la validez agotada (día 31:
    /// pasan a Descartado automáticamente, escrito directamente en la base,
    /// sin esperar a Guardar) y avisa de los que están en un día de aviso
    /// (15, 23, 27, 28, 29 y 30), solo Pendientes (specs/009 §10). Se
    /// comprueba al abrir y al cerrar la aplicación; nunca bloquea y un
    /// fallo de lectura es error visible sin impedir seguir (constitución,
    /// punto 5).
    /// </summary>
    private void ProcessQuoteExpiryNotices()
    {
        try
        {
            SqlDataStore store = new();
            List<Quote> quotes = store.LoadQuotes();
            DateTime today = DateTime.Today;

            List<Quote> expired = QuoteService.GetExpired(quotes, today);
            if (expired.Count > 0)
            {
                foreach (Quote quote in expired)
                {
                    quote.Status = QuoteStatus.Dismissed;
                }
                store.SaveQuotes(quotes);
            }

            List<(Quote Quote, int DaysLeft)> expiring = QuoteService.GetExpiring(quotes, today);
            if (expired.Count == 0 && expiring.Count == 0)
            {
                return;
            }

            // Registro vinculado con el mismo prefijo que en las tablas.
            Dictionary<Guid, string> names = SearchService.BuildRelatedNames(
                store.LoadClients(), store.LoadContacts());

            var lines = new List<string>();
            foreach (Quote quote in expired)
            {
                lines.Add(
                    $"• {QuoteDisplayName(quote)} de {names.GetValueOrDefault(quote.RelatedId, "—")} — " +
                    $"{quote.QuoteDate:dd/MM/yyyy} — " +
                    (quote.Status == QuoteStatus.Accepted
                        ? "caducado sin convertir el futuro cliente: pasa a Descartado"
                        : "caducado: pasa a Descartado"));
            }
            foreach ((Quote quote, int daysLeft) in expiring)
            {
                string pendingConversion = quote.Status == QuoteStatus.Accepted ? "pendiente de convertir: " : string.Empty;
                lines.Add(
                    $"• {QuoteDisplayName(quote)} de {names.GetValueOrDefault(quote.RelatedId, "—")} — " +
                    $"{quote.QuoteDate:dd/MM/yyyy} — " + pendingConversion +
                    (daysLeft == 0 ? "¡último día de validez!" : daysLeft == 1 ? "caduca mañana" : $"caduca en {daysLeft} días"));
            }

            string intro = expired.Count > 0
                ? $"{expired.Count} presupuesto(s) han caducado y pasado a Descartado automáticamente"
                    + (expiring.Count > 0 ? $" y hay {expiring.Count} por caducar" : string.Empty)
                : $"{expiring.Count} presupuesto(s) por caducar";
            MessageBox.Show(this,
                $"{intro}:\n\n{string.Join("\n", lines)}",
                "CRM1 — Presupuestos",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            // Fallo de lectura o escritura: error visible, la aplicación sigue
            // (constitución, punto 5).
            MessageBox.Show(this,
                "No se pudieron comprobar los presupuestos caducados o por caducar.\n\n" + ex.Message,
                "CRM1 — Error de datos",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // Nombre visible de un presupuesto para los avisos: descripción o
    // referencia, o una identificación neutra si no hay nada.
    private static string QuoteDisplayName(Quote quote) =>
        quote.Description.Length > 0 ? quote.Description
        : quote.Reference.Length > 0 ? quote.Reference
        : "Presupuesto";

    /// <summary>
    /// Actualiza el reloj de la barra de estado en cada intervalo del temporizador.
    /// </summary>
    private void ClockTimer_Tick(object? sender, EventArgs e)
    {
        UpdateClock();
    }

    /// <summary>
    /// Actualiza la fecha y la hora mostradas en la barra de estado.
    /// </summary>
    private void UpdateClock()
    {
        statusLabelClock.Text = DateTime.Now.ToString("dd/MM/yyyy HH:mm");
    }

    /// <summary>
    /// Renderer con la paleta de colores del tema oscuro para el menú lateral.
    /// </summary>
    private sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        /// <summary>
        /// Inicializa el renderer con la tabla de colores del tema oscuro.
        /// </summary>
        public DarkMenuRenderer()
            : base(new DarkColorTable())
        {
        }

        /// <summary>
        /// Paleta de colores del menú lateral oscuro.
        /// </summary>
        private sealed class DarkColorTable : ProfessionalColorTable
        {
            // Colores del tema oscuro del menú lateral.
            private static readonly Color Background = Color.FromArgb(45, 55, 72);   // #2D3748
            private static readonly Color Highlight = Color.FromArgb(59, 74, 95);    // #3B4A5F
            private static readonly Color Separator = Color.FromArgb(74, 85, 105);   // #4A5568

            public override Color MenuStripGradientBegin => Background;

            public override Color MenuStripGradientEnd => Background;

            public override Color MenuItemSelected => Highlight;

            public override Color MenuItemSelectedGradientBegin => Highlight;

            public override Color MenuItemSelectedGradientEnd => Highlight;

            public override Color MenuItemBorder => Highlight;

            public override Color SeparatorDark => Separator;

            public override Color SeparatorLight => Separator;

            public override Color MenuBorder => Background;

            public override Color ToolStripDropDownBackground => Background;

            public override Color ImageMarginGradientBegin => Background;

            public override Color ImageMarginGradientMiddle => Background;

            public override Color ImageMarginGradientEnd => Background;
        }
    }
}
