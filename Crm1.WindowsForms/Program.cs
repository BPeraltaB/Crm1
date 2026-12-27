using Crm1.WindowsForms.Services;

namespace Crm1.WindowsForms;

static class Program
{
    /// <summary>
    ///  Punto de entrada de la aplicación.
    /// </summary>
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();

        // Validación en solo lectura antes de abrir los módulos y ejecutar
        // las caducidades automáticas. Un fallo del destino solo se avisa.
        bool databaseAvailable = true;
        try
        {
            BackupService.RunDailyBackup(
                Path.Combine(AppContext.BaseDirectory, "Data", "crm1.db"),
                Path.Combine(AppContext.BaseDirectory, "Data", "backup"),
                DateTime.Today);
        }
        catch (InvalidDataException ex)
        {
            databaseAvailable = false;
            MessageBox.Show(ex.Message, "CRM1 — Error de datos", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "No se ha podido hacer la copia de seguridad diaria de la base de datos.\n\n" +
                ex.Message,
                "CRM1 — Copia de seguridad",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        Application.Run(new Forms.MainForm(databaseAvailable));
    }
}
