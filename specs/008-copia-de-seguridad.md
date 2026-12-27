# Especificación 008: Copia de seguridad de la base de datos

**Estado:** Activa e **implementada** en su alcance actual: copia diaria automática al arrancar, una por día y rotación de las últimas 7 (decisión del usuario, 16/11/2026).

## 1. Objetivo

Proteger los datos de todos los módulos de `Data/crm1.db` (specs/006) y conservar copias válidas para la restauración manual.

## 2. Comportamiento (implementado)

- **Cuándo**: en `Program.Main`, antes de crear formularios o procesar caducidades. `BackupService.RunDailyBackup` abre `Data/crm1.db` en solo lectura y comprueba su integridad y los datos de CRM1 (specs/006).
- **Una copia por día**: SQLite genera una copia temporal que incluye las transacciones confirmadas. Tras verificarla y cerrarla se renombra en la misma carpeta para sustituir `Data/backup/crm1-AAAA-MM-DD.db`. Si no se completa la sustitución se conserva la copia anterior y se retira el temporal.
- **Rotación**: se conservan las **últimas 7 copias** (`BackupService.KeepCount`), contando la del día; la más antigua se retira al crearse una nueva. Los ajenos a `crm1-*.db` no se tocan.
- **Primera ejecución**: si `crm1.db` no existe, no hay copia ni error (nada que copiar).
- **Origen ilegible o dañado**: se avisa, se conservan el original y las copias anteriores sin rotación y se desactivan los módulos de datos. Solo queda disponible «Salir». Se omiten los avisos y la caducidad automática tanto al abrir como al cerrar.
- **Destino no disponible o fallo de rotación**: se muestra una advertencia y se puede seguir trabajando si la base es válida.
- **Restauración manual**: cerrar CRM1, comprobar que el archivo sea accesible y, si está dañado, conservarlo aparte con sus archivos auxiliares de SQLite si existen. Copiar una copia válida de `Data/backup` como `Data/crm1.db` y abrir CRM1. Los cambios posteriores a la copia no estarán en ella.

## 3. Fuera de alcance

- Copias a otras ubicaciones (nube, otra unidad), copia al cerrar y restauración asistida desde la interfaz.

## 4. Pruebas

- `BackupServiceTests`: crea la copia del día; sin base no copia ni falla; dos ejecuciones el mismo día dejan una sola copia refrescada; la rotación conserva exactamente las últimas 7 (la del 10 retirada al llegar la del 17; la del 11 queda) y los archivos ajenos quedan intactos.
- También cubre archivos vacíos, ilegibles y truncados con cabecera SQLite, datos y columnas no legibles, pérdida de la marca de migración y fallo al sustituir un destino bloqueado.
