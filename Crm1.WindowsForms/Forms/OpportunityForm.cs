using System.Globalization;
using Crm1.WindowsForms.Models;
using Crm1.WindowsForms.Services;

namespace Crm1.WindowsForms.Forms;

/// <summary>
/// Formulario del módulo de oportunidades (specs/011): una posible venta
/// concreta de un cliente o futuro cliente, con su valor estimado, su estado
/// (Nueva / En curso / Ganada / Perdida) y su cierre previsto. Es el eslabón
/// anterior al presupuesto: registra el interés detectado antes de que exista
/// precio formal. La lógica de negocio vive en OpportunityService
/// (constitución, punto 3).
/// </summary>
public partial class OpportunityForm : System.Windows.Forms.Form
{
    // Color del borde que marca las celdas con errores de validación.
    private static readonly System.Drawing.Color ErrorBorderColor = System.Drawing.Color.FromArgb(220, 38, 38);

    // Color y grosor del borde que marca la fila seleccionada, igual que en
    // los demás módulos (skill «seleccionar-cliente»).
    private static readonly System.Drawing.Color SelectionBorderColor = System.Drawing.Color.FromArgb(100, 116, 139);
    private const float SelectionBorderWidth = 3F;

    // Color del texto de las filas deshabilitadas mientras hay edición abierta.
    private static readonly System.Drawing.Color DisabledRowTextColor = System.Drawing.Color.FromArgb(156, 163, 175);

    // Texto por defecto con el que nace cada fila nueva (specs/011 §3).
    private const string DefaultStatusText = "Nueva";

    // Almacén SQL con las oportunidades (specs/011 y specs/006).
    private readonly SqlDataStore? _dataStore;

    // Reglas de negocio de las oportunidades; null si la base no se pudo leer.
    private OpportunityService? _opportunityService;

    // Falso si la base de datos no se pudo abrir o leer: todos los botones
    // de gestión quedan inactivos (constitución, punto 5).
    private bool _canSave;

    // Fila activa para edición (rastreada por referencia); null si no hay sesión.
    private System.Windows.Forms.DataGridViewRow? _activeRow;

    // Instantánea de los valores de la fila activa al empezar la edición,
    // para restaurarlos si se pulsa Cancelar.
    private List<object?> _activeRowSnapshot = new();

    // Última copia guardada de las oportunidades visibles, para recalcular cambios.
    private List<Opportunity> _savedOpportunities = new();

    // Celdas con errores de validación: reciben un borde rojo alrededor.
    private readonly HashSet<System.Windows.Forms.DataGridViewCell> _errorCells = new();

    // Verdadero mientras la tabla se rellena desde disco (no son cambios del usuario).
    private bool _loading;

    // Guarda anti-reentrada al devolver la selección a la fila en edición.
    private bool _restoringSelection;

    // Verdadero cuando hay cambios sin guardar.
    private bool _dirty;

    // Ruta y sello temporal de la base de datos: detecta oportunidades escritas
    // desde fuera para recargar al volver a mostrarse (mismo criterio que
    // ClientForm).
    private readonly string _databaseFilePath = Path.Combine(AppContext.BaseDirectory, "Data", "crm1.db");
    private DateTime _lastDatabaseStamp;

    // Mapas del desplegable «Cliente/Futuro cliente»: texto visible ↔ registro.
    private readonly Dictionary<string, (Guid Id, TaskRelatedType Type)> _relatedByText = new();
    private readonly Dictionary<Guid, string> _relatedTextById = new();

    // Oportunidad actual marcada por el usuario (skill «seleccionar-cliente»):
    // rastreo por identificador, nunca por índice.
    private Guid? _currentOpportunityId;

    // Filtro activo por registro vinculado (botón Oportunidades de ClientForm
    // o ContactForm, specs/011 §7); null = sin filtro.
    private TaskRelatedType? _filterType;
    private Guid? _filterId;
    private string _filterText = string.Empty;

    // Oportunidades ocultas por el filtro: se conservan en memoria y se
    // guardan junto con las visibles, así el filtro nunca hace perder datos.
    private List<Opportunity> _hiddenOpportunities = new();

    /// <summary>
    /// Identificador de la oportunidad actual (fila marcada con un clic), o
    /// null si no hay selección. Skill «seleccionar-cliente».
    /// </summary>
    public Guid? CurrentOpportunityId => _currentOpportunityId;

    /// <summary>
    /// Oportunidad actual reconstruida de la fila marcada, o null si no hay
    /// marca.
    /// </summary>
    public Opportunity? CurrentOpportunity => FindRowById(_currentOpportunityId) is { } row
        ? MapRowToOpportunity(row, out _)
        : null;

    /// <summary>
    /// Verdadero cuando hay cambios sin guardar. Lo consulta MainForm antes
    /// de cerrar la aplicación (specs/011 §7).
    /// </summary>
    public bool HasUnsavedChanges => _dirty;

    /// <summary>
    /// Verdadero mientras hay una fila en edición (Nuevo o Modificar). Lo usa
    /// la búsqueda global antes de navegar hasta una oportunidad (specs/004).
    /// </summary>
    public bool IsEditing => _activeRow is not null;

    /// <summary>
    /// Marca como oportunidad actual la del identificador indicado y desplaza
    /// la tabla hasta su fila (búsqueda global, specs/004). Devuelve false si
    /// hay una edición en curso o la oportunidad no está en la vista actual.
    /// </summary>
    public bool SelectOpportunityById(Guid opportunityId)
    {
        if (_activeRow is not null)
        {
            return false;
        }

        System.Windows.Forms.DataGridViewRow? row = FindRowById(opportunityId);
        if (row is null)
        {
            return false;
        }

        opportunitiesDataGridView.CurrentCell = row.Cells["titleColumn"];
        opportunitiesDataGridView.FirstDisplayedScrollingRowIndex = row.Index;
        return true;
    }

    /// <summary>
    /// Muestra solo las oportunidades del cliente o futuro cliente indicado,
    /// con el aviso «Oportunidades de: …» y el botón «Ver todas» (botón
    /// Oportunidades de ClientForm/ContactForm, specs/011 §7). Con edición o
    /// cambios pendientes no se cambia de vista (constitución, punto 5).
    /// Guardar conserva las oportunidades ocultas por el filtro.
    /// </summary>
    public void ShowOpportunitiesOf(TaskRelatedType relatedType, Guid relatedId, string displayName)
    {
        if (_activeRow is not null || _dirty)
        {
            return;
        }

        _filterType = relatedType;
        _filterId = relatedId;
        _filterText = $"{(relatedType == TaskRelatedType.Client ? "(Cliente)" : "(Futuro cliente)")} {displayName}";
        filterLabel.Text = $"Oportunidades de: {_filterText}";
        filterLabel.Visible = true;
        showAllButton.Visible = true;
        LoadOpportunities();
    }

    /// <summary>
    /// Quita el filtro y vuelve a mostrar todas las oportunidades.
    /// </summary>
    public void ShowAllOpportunities()
    {
        if (_activeRow is not null || _dirty)
        {
            return;
        }

        _filterType = null;
        _filterId = null;
        _filterText = string.Empty;
        filterLabel.Visible = false;
        showAllButton.Visible = false;
        LoadOpportunities();
    }

    /// <summary>
    /// Atiende el botón «Ver todas»: quita el filtro del listado.
    /// </summary>
    private void ShowAllButton_Click(object? sender, EventArgs e) => ShowAllOpportunities();

    /// <summary>
    /// Diálogos del formulario (avisos, confirmaciones y errores): todo pasa
    /// por aquí. En la aplicación es un MessageBox con este formulario como
    /// dueño; las pruebas automatizadas de interfaz lo sustituyen por un
    /// delegado que responde sin bloquear.
    /// </summary>
    internal Func<string, string, MessageBoxButtons, MessageBoxIcon, DialogResult> Prompt { get; set; }

    /// <summary>
    /// Crea el formulario y carga las oportunidades guardadas. Si la base de
    /// datos falla, la tabla queda vacía y los botones inactivos
    /// (constitución, punto 5).
    /// </summary>
    public OpportunityForm() : this(null)
    {
    }

    /// <summary>
    /// Constructor con costura de pruebas: permite sustituir los diálogos
    /// antes de que la constructora cargue los datos, porque un error de base
    /// de datos durante la carga ya muestra un mensaje.
    /// </summary>
    internal OpportunityForm(Func<string, string, MessageBoxButtons, MessageBoxIcon, DialogResult>? prompt)
    {
        InitializeComponent();

        // En la aplicación los diálogos son MessageBox con este formulario
        // como dueño (costura de pruebas: ver el comentario de la propiedad).
        Prompt = prompt ?? ((text, caption, buttons, icon) =>
            MessageBox.Show(this, text, caption, buttons, icon));

        try
        {
            _dataStore = new SqlDataStore();
        }
        catch (Exception ex)
        {
            ReportDataError(ex);
            return;
        }

        LoadOpportunities();
    }

    /// <summary>
    /// Carga en la tabla las oportunidades guardadas y prepara el desplegable
    /// de «Cliente/Futuro cliente». La vista queda ordenada por fecha de
    /// creación descendente (lo más reciente arriba, specs/011 §3).
    /// </summary>
    private void LoadOpportunities()
    {
        if (_dataStore is null)
        {
            return;
        }
        List<Opportunity> opportunities;
        List<Client> clients;
        List<Contact> contacts;
        try
        {
            opportunities = _dataStore.LoadOpportunities();
            clients = _dataStore.LoadClients();
            contacts = _dataStore.LoadContacts();
        }
        catch (Exception ex)
        {
            ReportDataError(ex);
            return;
        }

        _loading = true;
        opportunitiesDataGridView.Rows.Clear();
        PopulateRelatedColumn(clients, contacts);

        // Con el filtro activo solo se muestran las oportunidades del registro
        // vinculado; las demás quedan ocultas y se conservan para Guardar.
        List<Opportunity> visible = opportunities;
        if (_filterId is Guid filterId && _filterType is TaskRelatedType filterType)
        {
            visible = opportunities.Where(opportunity =>
                opportunity.RelatedId == filterId && opportunity.RelatedType == filterType).ToList();
            _hiddenOpportunities = opportunities.Where(opportunity =>
                opportunity.RelatedId != filterId || opportunity.RelatedType != filterType).ToList();
        }
        else
        {
            _hiddenOpportunities.Clear();
        }

        foreach (Opportunity opportunity in visible.OrderByDescending(opportunity => opportunity.CreatedAt))
        {
            AddOpportunityRow(opportunity);
        }

        _loading = false;
        _savedOpportunities = visible;
        _dirty = false;
        _canSave = true;
        _lastDatabaseStamp = GetDatabaseStamp();

        // Sin oportunidad actual hasta que el usuario marque una fila con un
        // clic (skill «seleccionar-cliente»).
        _currentOpportunityId = null;
        opportunitiesDataGridView.ClearSelection();
        ApplyFilters();
        UpdateButtonStates();
    }

    /// <summary>
    /// Rellena el desplegable «Cliente/Futuro cliente» con la unión de
    /// clientes y futuros clientes, y construye los mapas texto ↔ registro
    /// que usa Guardar para reconstruir el vínculo. Si dos registros se
    /// llaman igual, el segundo añade « (2)» para que el texto sea único.
    /// </summary>
    private void PopulateRelatedColumn(List<Client> clients, List<Contact> contacts)
    {
        relatedColumn.Items.Clear();
        _relatedByText.Clear();
        _relatedTextById.Clear();

        foreach (Client client in clients)
        {
            AddRelatedItem(
                $"(Cliente) {DisplayName(client.FirstName, client.LastName1, client.LastName2)}",
                client.Id, TaskRelatedType.Client);
        }
        foreach (Contact contact in contacts)
        {
            AddRelatedItem(
                $"(Futuro cliente) {DisplayName(contact.FirstName, contact.LastName1, contact.LastName2)}",
                contact.Id, TaskRelatedType.Prospect);
        }

        // Las reglas de negocio necesitan saber qué registros existen.
        _opportunityService = new OpportunityService(
            _relatedByText.Values.ToDictionary(item => item.Id, item => item.Type));
    }

    // Añade una entrada al desplegable con un texto único.
    private void AddRelatedItem(string baseText, Guid id, TaskRelatedType type)
    {
        string text = baseText;
        for (int attempt = 2; _relatedByText.ContainsKey(text); attempt++)
        {
            text = $"{baseText} ({attempt})";
        }

        _relatedByText[text] = (id, type);
        _relatedTextById[id] = text;
        relatedColumn.Items.Add(text);

        // Las reglas deben conocer también los registros añadidos en marcha:
        // el servicio se reconstruye con el mapa completo.
        _opportunityService = new OpportunityService(
            _relatedByText.Values.ToDictionary(item => item.Id, item => item.Type));
    }

    // Nombre para mostrar: nombre y apellidos no vacíos (razón social en
    // empresas, apellidos ausentes en muchos futuros clientes).
    private static string DisplayName(string firstName, string lastName1, string lastName2) =>
        string.Join(" ", new[] { firstName, lastName1, lastName2 }
            .Where(part => !string.IsNullOrWhiteSpace(part)));

    /// <summary>
    /// Añade a la tabla una fila con los datos de una oportunidad guardada.
    /// </summary>
    private void AddOpportunityRow(Opportunity opportunity)
    {
        // Si el registro vinculado ya no existe, se muestra «—»; se añade a la
        // lista del desplegable para que la celda pueda pintarlo (mismo truco
        // que ClientForm con las provincias no oficiales).
        string related = _relatedTextById.TryGetValue(opportunity.RelatedId, out string? text)
            ? text
            : "—";
        if (related == "—" && !relatedColumn.Items.Contains("—"))
        {
            relatedColumn.Items.Add("—");
        }

        int index = opportunitiesDataGridView.Rows.Add(
            opportunity.Title,
            related,
            opportunity.Description,
            opportunity.EstimatedValue is decimal value ? SpanishPrice.Format(value) : string.Empty,
            OpportunityService.StatusText(opportunity.Status),
            opportunity.CreatedAt.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            opportunity.ExpectedCloseAt.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));

        // El identificador de la oportunidad viaja en la fila sin mostrarse.
        opportunitiesDataGridView.Rows[index].Tag = opportunity.Id;
    }

    /// <summary>
    /// Aplica el filtro del listado (specs/011 §3): el texto busca en las
    /// columnas visibles (parcial, sin mayúsculas ni tildes), combinable con
    /// la vista filtrada por registro. Las filas solo se ocultan: Guardar
    /// conserva también las ocultas, y si la oportunidad marcada queda
    /// oculta, la marca se retira.
    /// </summary>
    private void ApplyFilters()
    {
        if (_loading)
        {
            return;
        }

        string text = searchTextBox.Text;

        // Se recuerda la oportunidad actual porque al soltar la celda o la
        // selección el evento SelectionChanged limpia la marca; se restaura
        // al final si su fila sigue visible.
        Guid? currentId = _currentOpportunityId;

        int visibleCount = 0;
        int totalCount = 0;
        int inProgressCount = 0;
        decimal estimatedTotal = 0m;
        foreach (System.Windows.Forms.DataGridViewRow row in opportunitiesDataGridView.Rows)
        {
            // Las filas vacías (solo posibles con edición abierta) se dejan ver.
            if (IsEmptyRow(row))
            {
                row.Visible = true;
                continue;
            }

            totalCount++;
            string relatedName = CellText(row, "relatedColumn");
            bool matches = OpportunityService.MatchesFilter(
                MapRowToOpportunity(row, out _), text, relatedName);

            // La celda actual se suelta antes de ocultar su fila: el control
            // no permite ocultar la fila que la contiene.
            if (!matches && opportunitiesDataGridView.CurrentCell?.OwningRow == row)
            {
                opportunitiesDataGridView.CurrentCell = null;
                opportunitiesDataGridView.ClearSelection();
            }

            row.Visible = matches;
            if (matches)
            {
                visibleCount++;
                string status = CellText(row, "statusColumn");
                if (status == "En curso")
                {
                    inProgressCount++;
                }

                // El total estimado cuenta el dinero en juego: las Perdidas
                // no se suman (specs/011 §3).
                if (status != "Perdida"
                    && SpanishPrice.TryParse(CellText(row, "valueColumn"), out decimal estimated))
                {
                    estimatedTotal += estimated;
                }
            }
        }

        counterLabel.Text = $"Mostrando {visibleCount} de {totalCount}";
        totalsLabel.Text =
            $"{totalCount} oportunidad(es) — {inProgressCount} en curso — Total estimado: {SpanishPrice.Format(estimatedTotal)} €";

        // Si la oportunidad actual quedó oculta por el filtro, la marca se
        // retira (volverá a marcarse con un clic cuando vuelva a verse).
        System.Windows.Forms.DataGridViewRow? currentRow = FindRowById(currentId);
        if (currentRow is null || !currentRow.Visible)
        {
            _currentOpportunityId = null;
            opportunitiesDataGridView.ClearSelection();
        }
    }

    /// <summary>
    /// Vuelve a aplicar el filtro al cambiar el texto buscado (en vivo).
    /// </summary>
    private void SearchTextBox_TextChanged(object? sender, EventArgs e) => ApplyFilters();

    /// <summary>
    /// Actualiza los botones según el estado (normal o edición) y si se
    /// pueden validar y guardar datos (skill «modificar»). La búsqueda
    /// también se bloquea durante la edición.
    /// </summary>
    private void UpdateButtonStates()
    {
        bool editing = _activeRow is not null;

        newButton.Enabled = _canSave && !editing;
        modifyButton.Enabled = _canSave && !editing;
        deleteButton.Enabled = _canSave && !editing;
        saveButton.Enabled = _canSave;
        cancelButton.Enabled = _canSave && editing;
        searchTextBox.Enabled = _canSave && !editing;
    }

    /// <summary>
    /// Inserta una fila vacía como primera fila con el valor por defecto
    /// (Estado «Nueva»), la activa para edición y coloca el cursor en el
    /// Título.
    /// </summary>
    private void NewButton_Click(object? sender, EventArgs e)
    {
        if (!_canSave || _activeRow is not null)
        {
            return;
        }

        opportunitiesDataGridView.Rows.Insert(0, 1);
        System.Windows.Forms.DataGridViewRow row = opportunitiesDataGridView.Rows[0];
        row.Cells["statusColumn"].Value = DefaultStatusText;

        // Con el filtro activo, la oportunidad nueva nace vinculada al
        // registro filtrado (todos los botones, pero solo para él, §7).
        if (_filterId is not null)
        {
            row.Cells["relatedColumn"].Value = _filterText;
        }

        ActivateRowEditing(row);

        // Selecciona la fila nueva y entra a editar la celda Título.
        opportunitiesDataGridView.CurrentCell = row.Cells["titleColumn"];
        opportunitiesDataGridView.BeginEdit(true);
    }

    /// <summary>
    /// Activa una fila para edición (solo ella pierde la solo lectura) y toma
    /// una instantánea de sus valores para poder cancelar.
    /// </summary>
    private void ActivateRowEditing(System.Windows.Forms.DataGridViewRow row)
    {
        // Instantánea de los valores actuales para Cancelar.
        _activeRowSnapshot = row.Cells.Cast<System.Windows.Forms.DataGridViewCell>()
            .Select(cell => (object?)cell.Value)
            .ToList();

        _activeRow = row;
        row.ReadOnly = false;

        // Con el filtro activo, el vínculo queda fijo en la fila editada.
        // Ojo con WinForms: poner una celda ReadOnly=false DESPUÉS de poner
        // su fila ReadOnly=true reactiva la fila, así que solo se toca aquí.
        row.Cells["relatedColumn"].ReadOnly = _filterId is not null;

        // Durante la edición, la oportunidad actual es la de esta fila (skill
        // «seleccionar-cliente», regla 6).
        if (row.Tag is Guid activeId)
        {
            _currentOpportunityId = activeId;
        }

        // Las demás filas quedan deshabilitadas: atenuadas en gris y sin
        // selección posible mientras dure la edición (skill «modificar»).
        foreach (System.Windows.Forms.DataGridViewRow other in opportunitiesDataGridView.Rows)
        {
            if (other != row)
            {
                other.DefaultCellStyle.ForeColor = DisabledRowTextColor;
            }
        }

        // Bloquea la ordenación por cabeceras mientras hay una fila abierta.
        SetColumnsSortable(false);

        UpdateButtonStates();
    }

    /// <summary>
    /// Cierra la sesión de edición dejando todas las filas en solo lectura.
    /// </summary>
    private void EndEditingSession()
    {
        if (_activeRow is null)
        {
            return;
        }

        _activeRow.ReadOnly = true;
        _activeRow = null;
        _activeRowSnapshot.Clear();

        // Rehabilita todas las filas: color normal y selección posible.
        foreach (System.Windows.Forms.DataGridViewRow gridRow in opportunitiesDataGridView.Rows)
        {
            gridRow.DefaultCellStyle.ForeColor = System.Drawing.SystemColors.ControlText;
        }
        SetColumnsSortable(true);
        UpdateButtonStates();
        ApplyFilters();
    }

    /// <summary>
    /// Activa o desactiva la ordenación por cabeceras (bloqueada durante la
    /// edición para no descuadrar la fila abierta). Las columnas de
    /// desplegable nunca ordenan.
    /// </summary>
    private void SetColumnsSortable(bool sortable)
    {
        foreach (System.Windows.Forms.DataGridViewColumn column in opportunitiesDataGridView.Columns)
        {
            if (column is System.Windows.Forms.DataGridViewComboBoxColumn)
            {
                continue;
            }

            column.SortMode = sortable
                ? System.Windows.Forms.DataGridViewColumnSortMode.Automatic
                : System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
        }
    }

    /// <summary>
    /// Activa las celdas de la oportunidad marcada para reescribir las que se
    /// quieran (skill «modificar»).
    /// </summary>
    private void ModifyButton_Click(object? sender, EventArgs e)
    {
        if (!_canSave || _activeRow is not null)
        {
            return;
        }

        // Oportunidad marcada con un clic (skill «seleccionar-cliente»).
        System.Windows.Forms.DataGridViewRow? row = FindRowById(_currentOpportunityId);
        if (row is null)
        {
            Prompt(
                "Selecciona una oportunidad de la tabla.",
                "CRM1 — Modificar",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ActivateRowEditing(row);

        // Coloca el cursor en la primera celda de la fila.
        opportunitiesDataGridView.CurrentCell = row.Cells["titleColumn"];
        opportunitiesDataGridView.BeginEdit(true);
    }

    /// <summary>
    /// Elimina la oportunidad marcada tras pedir confirmación identificada
    /// por su título y su registro vinculado. La eliminación es en memoria:
    /// solo se hace permanente al pulsar Guardar (skill «borrar»;
    /// constitución, punto 5).
    /// </summary>
    private void DeleteButton_Click(object? sender, EventArgs e)
    {
        if (!_canSave || _activeRow is not null)
        {
            return;
        }

        // Oportunidad marcada con un clic (skill «seleccionar-cliente»).
        System.Windows.Forms.DataGridViewRow? row = FindRowById(_currentOpportunityId);
        if (row is null)
        {
            Prompt(
                "Selecciona una oportunidad de la tabla.",
                "CRM1 — Eliminar",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        // Confirmación antes de eliminar, identificando la oportunidad por su
        // título entrecomillado y su registro vinculado (specs/011 §4.1).
        DialogResult result = Prompt(
            $"¿Seguro que quieres eliminar la oportunidad {RowDisplayName(row)}?\n\n" +
            "Se quitará de la tabla y se eliminará por completo de la base de datos al pulsar Guardar.",
            "CRM1 — Eliminar",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (result != DialogResult.Yes)
        {
            return;
        }

        // Eliminación en memoria: solo Guardar escribe en disco.
        opportunitiesDataGridView.Rows.Remove(row);

        // Si la fila eliminada era la marcada, la marca se limpia (regla 5).
        EnsureCurrentOpportunityExists();

        // Queda un cambio sin guardar pendiente de Guardar.
        _dirty = true;

        // Totales y contador deben reflejar la fila retirada también sin
        // edición abierta.
        ApplyFilters();
    }

    /// <summary>
    /// Nombre visible de una fila de oportunidad: su título entrecomillado y
    /// su registro vinculado, para identificarla sin ambigüedad.
    /// </summary>
    private static string RowDisplayName(System.Windows.Forms.DataGridViewRow row) =>
        $"\"{CellText(row, "titleColumn")}\" de {CellText(row, "relatedColumn")}";

    /// <summary>
    /// Descarta la edición en curso: una fila nueva se elimina de la tabla y
    /// una modificada vuelve a los valores de la instantánea.
    /// </summary>
    private void CancelButton_Click(object? sender, EventArgs e)
    {
        if (_activeRow is null)
        {
            return;
        }

        // Confirma la celda en edición antes de restaurar.
        opportunitiesDataGridView.EndEdit();

        System.Windows.Forms.DataGridViewRow row = _activeRow;

        if (row.Tag is not Guid)
        {
            // Fila creada con Nuevo y aún no guardada: se elimina.
            opportunitiesDataGridView.Rows.Remove(row);
        }
        else
        {
            // Fila guardada antes: vuelve a los valores anteriores.
            for (int i = 0; i < row.Cells.Count && i < _activeRowSnapshot.Count; i++)
            {
                row.Cells[i].Value = _activeRowSnapshot[i];
            }
        }

        // Si la fila retirada era la marcada, la marca se limpia (regla 5).
        EnsureCurrentOpportunityExists();

        EndEditingSession();
        ClearErrorMarks();

        // Recalcula si quedan otros cambios sin guardar (comparación con la
        // última copia guardada) para que el aviso al cerrar nunca mienta.
        _dirty = GridDiffersFromSaved();
        ApplyFilters();
    }

    /// <summary>
    /// Valida toda la tabla y, si todo es correcto, guarda las oportunidades
    /// en la base de datos (specs/011 §4).
    /// </summary>
    private void SaveButton_Click(object? sender, EventArgs e)
    {
        if (!_canSave)
        {
            return;
        }

        // Confirma la celda en edición para leer su último valor.
        opportunitiesDataGridView.EndEdit();

        // Limpia las marcas rojas de una validación anterior.
        ClearErrorMarks();

        var errors = new List<(int Row, OpportunityValidationError Error)>();
        var opportunities = new List<Opportunity>();
        var rowIndexes = new List<int>();
        var changedOpportunities = new List<Opportunity>();
        var changedRowIndexes = new List<int>();

        // Copia guardada por Id: una fila idéntica a lo guardado es historial
        // que se reescribe tal cual — su fecha de creación anterior a hoy
        // sigue siendo válida como historial (specs/011 §5, specs/009 §5);
        // solo se validan los cambios.
        var savedById = _savedOpportunities.ToDictionary(saved => saved.Id);

        for (int i = 0; i < opportunitiesDataGridView.Rows.Count; i++)
        {
            System.Windows.Forms.DataGridViewRow row = opportunitiesDataGridView.Rows[i];

            // Las filas totalmente vacías se ignoran (p. ej. un Nuevo por
            // accidente); el Estado «Nueva» por defecto no cuenta como dato.
            if (IsEmptyRow(row))
            {
                continue;
            }

            // Recorta los valores antes de validar y guardar.
            NormalizeRowCells(row);

            Opportunity opportunity = MapRowToOpportunity(row, out OpportunityValidationError? error);
            if (error is not null)
            {
                errors.Add((i, error));
                continue;
            }

            opportunities.Add(opportunity);
            rowIndexes.Add(i);
            if (!(opportunity.Id != Guid.Empty && savedById.TryGetValue(opportunity.Id, out Opportunity? saved)
                && OpportunitiesEqual(opportunity, saved)))
            {
                changedOpportunities.Add(opportunity);
                changedRowIndexes.Add(i);
            }
        }

        // Reglas de negocio fuera del formulario (constitución, punto 3),
        // aplicadas a las filas nuevas o modificadas. La regla de «no anterior
        // a hoy» solo aplica al ALTA: una fila guardada que se modifica nunca
        // se bloquea por su fecha histórica (specs/011 §5, specs/009 §5).
        for (int i = 0; i < changedOpportunities.Count; i++)
        {
            bool isNew = !(changedOpportunities[i].Id != Guid.Empty && savedById.ContainsKey(changedOpportunities[i].Id));
            OpportunityValidationError? error = _opportunityService!.Validate(changedOpportunities[i], isNewCreation: isNew);
            if (error is not null)
            {
                errors.Add((changedRowIndexes[i], error));
            }
        }

        if (errors.Count > 0)
        {
            ShowValidationErrors(errors);
            return;
        }

        // Asigna identificadores estables también a las filas nuevas.
        for (int i = 0; i < opportunities.Count; i++)
        {
            if (opportunities[i].Id == Guid.Empty)
            {
                opportunities[i].Id = Guid.NewGuid();
            }
        }

        try
        {
            // Con el filtro activo, las oportunidades ocultas se conservan.
            List<Opportunity> opportunitiesToSave = _hiddenOpportunities.Concat(opportunities).ToList();
            _dataStore!.SaveOpportunityChanges(opportunitiesToSave);
        }
        catch (Exception ex) when (SqlDataStore.IsDatabaseFailure(ex))
        {
            ReportDataError(ex);
            return;
        }
        catch (Exception ex)
        {
            // Un fallo de escritura nunca se presenta como éxito (constitución, punto 5).
            Prompt(
                "No se han podido guardar las oportunidades.\n\n" + ex.Message,
                "CRM1 — Error al guardar",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        // Hasta confirmar, Cancelar debe reconocer las altas sin guardar.
        for (int i = 0; i < opportunities.Count; i++)
        {
            opportunitiesDataGridView.Rows[rowIndexes[i]].Tag = opportunities[i].Id;
        }
        _savedOpportunities = opportunities;
        _dirty = false;
        _lastDatabaseStamp = GetDatabaseStamp();

        // La oportunidad actual pasa a ser la de la fila editada, ya con su
        // identificador asignado (skill «seleccionar-cliente», regla 6).
        if (_activeRow is not null && _activeRow.Tag is Guid savedId)
        {
            _currentOpportunityId = savedId;
        }

        // Todo vuelve a solo lectura y las filas vacías se retiran de la vista.
        RemoveEmptyRows();
        EndEditingSession();
        EnsureCurrentOpportunityExists();

        // La vista queda ordenada por fecha de creación descendente (specs/011 §3).
        SortByDateDescending();
        ApplyFilters();

        Prompt(
            $"Se han guardado {opportunities.Count} oportunidad(es) correctamente.",
            "CRM1 — Guardar",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    /// <summary>
    /// Reordena la tabla por fecha de creación descendente manteniendo la
    /// marca de la oportunidad actual sobre su fila (la vista queda siempre
    /// cronológica inversa, specs/011 §3).
    /// </summary>
    private void SortByDateDescending()
    {
        var byId = new Dictionary<Guid, System.Windows.Forms.DataGridViewRow>();
        foreach (System.Windows.Forms.DataGridViewRow row in opportunitiesDataGridView.Rows)
        {
            if (row.Tag is Guid id)
            {
                byId[id] = row;
            }
        }

        Guid? currentId = _currentOpportunityId;

        // La ordenación se materializa ANTES de Clear: una fila separada del
        // control pierde la resolución de sus columnas por nombre.
        List<System.Windows.Forms.DataGridViewRow> sorted = byId.Values
            .OrderByDescending(row => ParseDateCell(row, "createdAtColumn"))
            .ToList();

        _loading = true;
        opportunitiesDataGridView.Rows.Clear();
        foreach (System.Windows.Forms.DataGridViewRow row in sorted)
        {
            opportunitiesDataGridView.Rows.Add(row);
        }
        _loading = false;

        // La marca sigue al mismo identificador donde haya quedado (regla 4 de
        // la skill «seleccionar-cliente»).
        _currentOpportunityId = currentId;
        EnsureCurrentOpportunityExists();
        System.Windows.Forms.DataGridViewRow? currentRow = FindRowById(currentId);
        if (currentRow is not null)
        {
            currentRow.Selected = true;
        }
    }

    // Fecha de una fila como DateTime (MinValue si no se puede leer).
    private static DateTime ParseDateCell(System.Windows.Forms.DataGridViewRow row, string columnName)
    {
        string text = CellText(row, columnName);
        return DateTime.TryParseExact(text, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date)
            ? date
            : DateTime.MinValue;
    }

    /// <summary>
    /// Retira de la vista las filas totalmente vacías (nunca se guardan).
    /// </summary>
    private void RemoveEmptyRows()
    {
        for (int i = opportunitiesDataGridView.Rows.Count - 1; i >= 0; i--)
        {
            if (IsEmptyRow(opportunitiesDataGridView.Rows[i]))
            {
                opportunitiesDataGridView.Rows.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// Indica si la tabla (filas no vacías) difiere de la última copia
    /// guardada, comparando por identificador para no depender del orden.
    /// </summary>
    private bool GridDiffersFromSaved()
    {
        var current = new List<Opportunity>();
        foreach (System.Windows.Forms.DataGridViewRow row in opportunitiesDataGridView.Rows)
        {
            if (IsEmptyRow(row))
            {
                continue;
            }
            current.Add(MapRowToOpportunity(row, out _));
        }

        if (current.Count != _savedOpportunities.Count)
        {
            return true;
        }

        var savedById = new Dictionary<Guid, Opportunity>();
        foreach (Opportunity opportunity in _savedOpportunities)
        {
            savedById[opportunity.Id] = opportunity;
        }

        foreach (Opportunity opportunity in current)
        {
            if (!savedById.TryGetValue(opportunity.Id, out Opportunity? saved) || !OpportunitiesEqual(opportunity, saved))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Compara dos oportunidades campo a campo.
    /// </summary>
    private static bool OpportunitiesEqual(Opportunity a, Opportunity b)
    {
        return string.Equals(a.Title, b.Title, StringComparison.Ordinal)
            && a.RelatedId == b.RelatedId
            && a.RelatedType == b.RelatedType
            && string.Equals(a.Description, b.Description, StringComparison.Ordinal)
            && a.EstimatedValue == b.EstimatedValue
            && a.Status == b.Status
            && a.CreatedAt == b.CreatedAt
            && a.ExpectedCloseAt == b.ExpectedCloseAt;
    }

    /// <summary>
    /// Convierte una fila en una oportunidad; los errores de forma (título,
    /// valor, fechas, estado o vínculo) se devuelven como error de validación.
    /// </summary>
    private Opportunity MapRowToOpportunity(System.Windows.Forms.DataGridViewRow row, out OpportunityValidationError? error)
    {
        error = null;

        // Título obligatorio.
        string title = CellText(row, "titleColumn");
        if (title.Length == 0)
        {
            error = new OpportunityValidationError
            {
                Field = nameof(Opportunity.Title),
                Message = "La celda está vacía."
            };
        }

        // Vínculo: el texto del desplegable se traduce a (Id, tipo).
        Guid relatedId = Guid.Empty;
        TaskRelatedType relatedType = TaskRelatedType.Client;
        if (error is null)
        {
            string relatedText = CellText(row, "relatedColumn");
            if (relatedText.Length == 0 || relatedText == "—"
                || !_relatedByText.TryGetValue(relatedText, out (Guid Id, TaskRelatedType Type) related))
            {
                error = new OpportunityValidationError
                {
                    Field = nameof(Opportunity.RelatedId),
                    Message = "Debes elegir un cliente o futuro cliente."
                };
            }
            else
            {
                relatedId = related.Id;
                relatedType = related.Type;
            }
        }

        // Valor estimado en formato español; vacío = sin valor (specs/011 §5).
        decimal? estimatedValue = null;
        if (error is null)
        {
            string valueText = CellText(row, "valueColumn");
            if (valueText.Length > 0)
            {
                if (!SpanishPrice.TryParse(valueText, out decimal parsed))
                {
                    error = new OpportunityValidationError
                    {
                        Field = nameof(Opportunity.EstimatedValue),
                        Message = "El valor no es válido (usa el formato 1234,56)."
                    };
                }
                else
                {
                    estimatedValue = parsed;
                }
            }
        }

        // Estado: desplegable con cuatro valores.
        string statusText = CellText(row, "statusColumn");
        OpportunityStatus status = StatusFromText(statusText);
        if (error is null && statusText is not ("Nueva" or "En curso" or "Ganada" or "Perdida"))
        {
            error = new OpportunityValidationError
            {
                Field = nameof(Opportunity.Status),
                Message = "El estado no es válido."
            };
        }

        // Fecha de creación en formato dd/MM/aaaa.
        DateTime createdAt = default;
        if (error is null)
        {
            error = ParseDateCellError(row, "createdAtColumn", nameof(Opportunity.CreatedAt));
            createdAt = ParseDateCell(row, "createdAtColumn");
        }

        // Cierre previsto en formato dd/MM/aaaa.
        DateTime expectedCloseAt = default;
        if (error is null)
        {
            error = ParseDateCellError(row, "expectedCloseColumn", nameof(Opportunity.ExpectedCloseAt));
            expectedCloseAt = ParseDateCell(row, "expectedCloseColumn");
        }

        return new Opportunity
        {
            Id = row.Tag is Guid id ? id : Guid.Empty,
            Title = title,
            RelatedId = relatedId,
            RelatedType = relatedType,
            Description = CellText(row, "descriptionColumn"),
            EstimatedValue = estimatedValue,
            Status = status,
            CreatedAt = createdAt,
            ExpectedCloseAt = expectedCloseAt
        };
    }

    // Traduce el texto del desplegable de estado al valor del enum.
    private static OpportunityStatus StatusFromText(string statusText) => statusText switch
    {
        "En curso" => OpportunityStatus.InProgress,
        "Ganada" => OpportunityStatus.Won,
        "Perdida" => OpportunityStatus.Lost,
        _ => OpportunityStatus.New
    };

    // Lee una celda de fecha: vacía o ilegible devuelve el error de validación.
    private static OpportunityValidationError? ParseDateCellError(
        System.Windows.Forms.DataGridViewRow row, string columnName, string field)
    {
        string text = CellText(row, columnName);
        if (text.Length == 0)
        {
            return new OpportunityValidationError
            {
                Field = field,
                Message = "La celda está vacía."
            };
        }

        if (!DateTime.TryParseExact(text, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            return new OpportunityValidationError
            {
                Field = field,
                Message = "La fecha no es válida (dd/mm/aaaa)."
            };
        }

        return null;
    }

    /// <summary>
    /// Recorta los valores de la fila antes de validar y guardar.
    /// </summary>
    private static void NormalizeRowCells(System.Windows.Forms.DataGridViewRow row)
    {
        foreach (System.Windows.Forms.DataGridViewCell cell in row.Cells)
        {
            if (cell.Value is string text)
            {
                cell.Value = text.Trim();
            }
        }
    }

    /// <summary>
    /// Indica si todas las celdas de la fila están vacías. El Estado «Nueva»
    /// por defecto de una fila nueva y el vínculo pre-llenado por el filtro
    /// no cuentan como contenido, para poder descartar Nuevos por accidente.
    /// </summary>
    private bool IsEmptyRow(System.Windows.Forms.DataGridViewRow row)
    {
        foreach (System.Windows.Forms.DataGridViewCell cell in row.Cells)
        {
            string value = cell.Value?.ToString()?.Trim() ?? string.Empty;

            // El valor por defecto de Estado se ignora.
            if (cell.OwningColumn.Name == "statusColumn" && value == DefaultStatusText)
            {
                continue;
            }

            // El vínculo pre-llenado por el filtro no cuenta como contenido.
            if (cell.OwningColumn.Name == "relatedColumn" && value == _filterText)
            {
                continue;
            }

            if (value.Length > 0)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Devuelve el texto de una celda de la fila (cadena vacía si es nula).
    /// </summary>
    private static string CellText(System.Windows.Forms.DataGridViewRow row, string columnName)
    {
        object? value = row.Cells[columnName].Value;
        return value?.ToString()?.Trim() ?? string.Empty;
    }

    /// <summary>
    /// Muestra una línea por error, solo con el mensaje corto, y marca las
    /// celdas afectadas con un borde rojo (specs/002 §4.1, mismo patrón).
    /// </summary>
    private void ShowValidationErrors(List<(int Row, OpportunityValidationError Error)> errors)
    {
        foreach (var (row, opportunityError) in errors)
        {
            string? columnName = ColumnNameFor(opportunityError.Field);
            if (columnName is not null)
            {
                _errorCells.Add(opportunitiesDataGridView.Rows[row].Cells[columnName]);
            }
        }
        opportunitiesDataGridView.Invalidate();

        IEnumerable<string> messages = errors.Select(item => item.Error.Message);
        Prompt(
            string.Join("\n", messages),
            "CRM1 — Errores de validación",
            MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    /// <summary>
    /// Quita las marcas rojas de una validación anterior.
    /// </summary>
    private void ClearErrorMarks()
    {
        _errorCells.Clear();
        opportunitiesDataGridView.Invalidate();
    }

    /// <summary>
    /// Nombre de columna de la tabla para un campo del modelo.
    /// </summary>
    private static string? ColumnNameFor(string field) => field switch
    {
        nameof(Opportunity.Title) => "titleColumn",
        nameof(Opportunity.RelatedId) => "relatedColumn",
        nameof(Opportunity.Description) => "descriptionColumn",
        nameof(Opportunity.EstimatedValue) => "valueColumn",
        nameof(Opportunity.Status) => "statusColumn",
        nameof(Opportunity.CreatedAt) => "createdAtColumn",
        nameof(Opportunity.ExpectedCloseAt) => "expectedCloseColumn",
        _ => null
    };

    /// <summary>
    /// Sello temporal de la base de datos: cambia cuando alguien más la escribe.
    /// </summary>
    private DateTime GetDatabaseStamp() =>
        File.Exists(_databaseFilePath) ? File.GetLastWriteTimeUtc(_databaseFilePath) : DateTime.MinValue;

    /// <summary>
    /// Al volver a mostrar el módulo, recarga las oportunidades si la base de
    /// datos cambió en disco y aquí no hay nada pendiente (mismo criterio que
    /// ClientForm).
    /// </summary>
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);

        if (Visible && _canSave && !_dirty && _activeRow is null
            && GetDatabaseStamp() != _lastDatabaseStamp)
        {
            LoadOpportunities();
        }
    }

    /// <summary>
    /// Muestra el error de datos y desactiva la gestión (constitución, punto 5).
    /// </summary>
    private void ReportDataError(Exception ex)
    {
        Prompt(
            "No se pudo leer la base de datos de oportunidades (Data/crm1.db).\n\n" +
            "Los botones de gestión quedan desactivados.\n\n" +
            ex.Message,
            "CRM1 — Error de datos",
            MessageBoxButtons.OK, MessageBoxIcon.Error);
        _canSave = false;
        UpdateButtonStates();
    }

    /// <summary>
    /// Marca que hay cambios sin guardar cuando cambia una celda.
    /// </summary>
    private void OpportunitiesDataGridView_CellValueChanged(object? sender, System.Windows.Forms.DataGridViewCellEventArgs e)
    {
        if (!_loading && e.RowIndex >= 0)
        {
            _dirty = true;
        }

        // Al corregir una celda marcada, su borde rojo desaparece al momento.
        if (e.RowIndex >= 0 && e.ColumnIndex >= 0
            && _errorCells.Remove(opportunitiesDataGridView.Rows[e.RowIndex].Cells[e.ColumnIndex]))
        {
            opportunitiesDataGridView.Invalidate();
        }
    }

    /// <summary>
    /// Marca que hay cambios sin guardar cuando se añade una fila; toda fila
    /// nueva nace en solo lectura (la activa se desbloquea al activarse).
    /// </summary>
    private void OpportunitiesDataGridView_RowsAdded(object? sender, System.Windows.Forms.DataGridViewRowsAddedEventArgs e)
    {
        if (!_loading)
        {
            _dirty = true;
        }

        if (e.RowIndex >= 0)
        {
            opportunitiesDataGridView.Rows[e.RowIndex].ReadOnly = true;
        }
    }

    /// <summary>
    /// Dibuja el borde rojo alrededor de las celdas con errores de validación.
    /// Las celdas permanecen siempre blancas para escribir.
    /// </summary>
    private void OpportunitiesDataGridView_CellPainting(object? sender, System.Windows.Forms.DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0)
        {
            return;
        }

        System.Windows.Forms.DataGridViewCell cell = opportunitiesDataGridView.Rows[e.RowIndex].Cells[e.ColumnIndex];
        if (!_errorCells.Contains(cell))
        {
            return;
        }

        e.Paint(e.CellBounds, System.Windows.Forms.DataGridViewPaintParts.All);
        if (e.Graphics is not null)
        {
            using var pen = new System.Drawing.Pen(ErrorBorderColor, 2F);
            e.Graphics.DrawRectangle(
                pen,
                e.CellBounds.X + 1, e.CellBounds.Y + 1,
                e.CellBounds.Width - 3, e.CellBounds.Height - 3);
        }
        e.Handled = true;
    }

    /// <summary>
    /// Evita que la tabla lance excepciones con valores ausentes de los
    /// desplegables.
    /// </summary>
    private void OpportunitiesDataGridView_DataError(object? sender, System.Windows.Forms.DataGridViewDataErrorEventArgs e)
    {
        e.ThrowException = false;
    }

    /// <summary>
    /// Durante la edición las demás filas están deshabilitadas: la selección
    /// (clic o teclado) se devuelve a la fila en edición (skill «modificar»).
    /// Si esa fila ya se retiró de la tabla, no se toca: sus celdas dejaron
    /// de pertenecer al control y reasignar la celda actual lanzaría «La
    /// celda proporcionada no pertenece a este control».
    /// </summary>
    private void OpportunitiesDataGridView_SelectionChanged(object? sender, EventArgs e)
    {
        if (_loading)
        {
            return;
        }

        System.Windows.Forms.DataGridViewRow? selected = opportunitiesDataGridView.SelectedRows.Count > 0
            ? opportunitiesDataGridView.SelectedRows[0]
            : null;

        if (_activeRow is not null && _activeRow.Index >= 0
            && !_restoringSelection && selected != _activeRow)
        {
            _restoringSelection = true;
            try
            {
                opportunitiesDataGridView.ClearSelection();

                // Devuelve también la celda actual a la fila en edición,
                // manteniendo la columna en la que estaba el usuario.
                int column = opportunitiesDataGridView.CurrentCell?.ColumnIndex ?? 0;
                if (column >= 0 && column < _activeRow.Cells.Count)
                {
                    opportunitiesDataGridView.CurrentCell = _activeRow.Cells[column];
                }

                _activeRow.Selected = true;
            }
            finally
            {
                _restoringSelection = false;
            }
            return;
        }

        if (_restoringSelection)
        {
            return;
        }

        // La fila seleccionada marca la oportunidad actual (clic o teclado);
        // sin selección no hay oportunidad actual, nunca un valor inventado.
        _currentOpportunityId = selected?.Tag is Guid opportunityId ? opportunityId : null;
    }

    /// <summary>
    /// Dibuja el borde grueso alrededor de la fila seleccionada, igual que en
    /// los demás módulos. Las celdas siguen siempre blancas.
    /// </summary>
    private void OpportunitiesDataGridView_RowPostPaint(object? sender, System.Windows.Forms.DataGridViewRowPostPaintEventArgs e)
    {
        if (e.RowIndex < 0 || !opportunitiesDataGridView.Rows[e.RowIndex].Selected)
        {
            return;
        }

        if (e.Graphics is not null)
        {
            using var pen = new System.Drawing.Pen(SelectionBorderColor, SelectionBorderWidth);
            e.Graphics.DrawRectangle(
                pen,
                e.RowBounds.X + 1, e.RowBounds.Y + 1,
                e.RowBounds.Width - 3, e.RowBounds.Height - 3);
        }
    }

    /// <summary>
    /// Busca la fila de la oportunidad con el identificador indicado (rastreo
    /// por Id, nunca por índice: admite ordenar o recargar la tabla).
    /// </summary>
    private System.Windows.Forms.DataGridViewRow? FindRowById(Guid? opportunityId)
    {
        if (opportunityId is null)
        {
            return null;
        }

        foreach (System.Windows.Forms.DataGridViewRow row in opportunitiesDataGridView.Rows)
        {
            if (row.Tag is Guid id && id == opportunityId)
            {
                return row;
            }
        }

        return null;
    }

    /// <summary>
    /// Limpia la marca de oportunidad actual si su fila ya no existe (regla 5
    /// de la skill «seleccionar-cliente»: sin identificadores huérfanos).
    /// </summary>
    private void EnsureCurrentOpportunityExists()
    {
        if (FindRowById(_currentOpportunityId) is null)
        {
            _currentOpportunityId = null;
            opportunitiesDataGridView.ClearSelection();
        }
    }
}
