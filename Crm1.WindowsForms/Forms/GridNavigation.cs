namespace Crm1.WindowsForms.Forms;

/// <summary>
/// Selección desde Búsqueda e Historial. Los controles de filtro actualizan
/// la visibilidad, el contador y los totales mediante sus eventos habituales.
/// </summary>
internal static class GridNavigation
{
    internal static bool TrySelect(DataGridViewRow? row, DataGridViewColumn column,
        bool hasUnsavedChanges, TextBox? search = null, ComboBox? yearFilter = null,
        DataGridViewColumn? dateColumn = null)
    {
        if (row?.DataGridView is not { } grid || !column.Visible)
        {
            return false;
        }

        if (!row.Visible && !hasUnsavedChanges)
        {
            // Quitar primero el año solo si excluye la fecha de esta fila.
            // Así se conserva la búsqueda local cuando el texto sí coincide.
            if (yearFilter is { SelectedIndex: > 0 } && dateColumn is not null
                && row.Cells[dateColumn.Index].Value?.ToString()?.Trim()
                    .EndsWith($"/{yearFilter.SelectedItem}", StringComparison.Ordinal) != true)
            {
                yearFilter.SelectedIndex = 0;
            }
            if (!row.Visible)
            {
                search?.Clear();
            }
        }

        // WinForms rechaza CurrentCell y el desplazamiento a una fila oculta.
        if (!row.Visible)
        {
            return false;
        }

        grid.CurrentCell = row.Cells[column.Index];
        // Si la celda ya era la actual tras ClearSelection, asignarla de
        // nuevo no selecciona la fila ni actualiza el identificador marcado.
        row.Selected = true;
        if (grid.IsHandleCreated && !row.Frozen)
        {
            grid.FirstDisplayedScrollingRowIndex = row.Index;
        }
        return true;
    }
}
