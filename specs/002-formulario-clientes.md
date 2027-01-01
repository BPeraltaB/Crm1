# Especificación 002: Formulario de clientes

**Estado:** Activa. Rige la interfaz y el comportamiento de `ClientForm`. Modelo, reglas de negocio y almacenamiento en specs/000-fundamentos.md.

## 1. Objetivo

Formulario del módulo de clientes: tabla con todos los campos del cliente y botones de gestión. El formulario solo presenta la interfaz y llama a los servicios; las reglas viven fuera (constitución, punto 3).

## 2. Acceso

- El elemento "Clientes" del menú lateral de `MainForm` muestra `ClientForm` **embebido en el área central** (`panelContent`): `TopLevel = false`, sin borde (`FormBorderStyle.None`) y `Dock = Fill`. Instancia única: los clics repetidos no acumulan copias ni recargan el archivo. Implementado.

## 3. Diseño

- Embebido en el área central de `MainForm`: se adapta al espacio disponible (`Dock = Fill`), sin borde ni título propio. El diseño de referencia es de 1200×650.
- Panel superior (`buttonPanel`, 100 px, fondo #F3F4F6) con la botonera en **dos filas** (decisión del 19/11: en una sola, los botones del registro caían fuera de pantalla en ventanas normales — el área central mide ventana − 220 px de menú):

  - **Fila 1 — gestión** (y=12): Nuevo, Modificar, Eliminar, Guardar y Cancelar (120×35 en 12, 144, 276, 408 y 540).
  - **Fila 2 — registro marcado** (y=47): Tareas, Historial, Presupuestos, Pedidos y Oportunidades (12, 144, 276, 408 y 540; todos de 120 px). Al añadir «Oportunidades» (25/11, specs/011 §6) se reempaquetó la fila: Presupuestos pasó de 150 a 120 px y Pedidos se movió de 438 a 408 para que los cinco botones quepan en el ancho mínimo.

| Control (código)  | Texto     | Estado       |
|-------------------|-----------|--------------|
| `newButton`       | Nuevo     | Implementado (sección 4) |
| `modifyButton`    | Modificar | Implementado (sección 4) |
| `deleteButton`    | Eliminar  | Implementado (sección 4) |
| `saveButton`      | Guardar   | Implementado (sección 4) |
| `cancelButton`    | Cancelar  | Implementado (sección 4) |
| `tasksButton`     | Tareas    | Implementado (sección 4; filtra specs/005) |
| `quotesButton`    | Presupuestos | Implementado (filtra specs/009 §7) |
| `ordersButton`    | Pedidos   | Implementado (filtra specs/009 §7) |
| `historyButton`   | Historial | Implementado (abre specs/010 §4) |
| `opportunitiesButton` | Oportunidades | Implementado (filtra specs/011 §6) |

- **Regresión de layout**: una prueba de interfaz recorre los botones de la botonera y comprueba que ninguno se solapa con otro y que todos caben en el ancho del área central con la ventana de `MainForm` al mínimo (900 px − 220 px = 680 px); cubre los bugs del 17/11 (solape Presupuestos/Convertir) y del 19/11 (Historial fuera de pantalla).

- Barra de búsqueda (`filterPanel`, 40 px, fondo #F3F4F6) bajo la botonera: cuadro de texto `searchTextBox` con **búsqueda en vivo** (coincidencia parcial, sin mayúsculas ni tildes, en las 13 columnas) y contador `counterLabel` "Mostrando X de Y" según lo filtrado. Bloqueada durante la edición, igual que la botonera; si el cliente actual queda oculto, la marca se retira. Guardar conserva también las filas ocultas por la búsqueda. Sin desplegable de estado (decisión del 16/11: solo la caja).

- Tabla `clientsDataGridView` con las columnas **en este orden**:

| #  | Columna (HeaderText) | Campo del modelo | Tipo de columna |
|----|----------------------|------------------|-----------------|
| 1  | Nombre               | `FirstName` | Texto |
| 2  | Primer apellido      | `LastName1` | Texto |
| 3  | Segundo apellido     | `LastName2` | Texto |
| 4 | Documento            | `TaxId` | Texto |
| 5  | Teléfono             | `Phone` | Texto |
| 6  | Correo electrónico   | `Email` | Texto |
| 7  | Dirección            | `Address` | Texto |
| 8  | Código postal        | `PostalCode` | Texto |
| 9  | Ciudad               | `City` | Texto |
| 10 | Provincia            | `Province` | **Desplegable** (52 provincias oficiales del catálogo) |
| 11 | Estado               | `Status` | **Desplegable** (Activo / Inactivo) |
| 12 | Fecha de alta        | `RegistrationDate` | Texto (dd/MM/aaaa) |
| 13 | Observaciones        | `Notes` | Texto |

- La columna `Id` no se muestra; el identificador viaja en `Tag` de cada fila.
- Todas las filas están en **solo lectura** salvo la fila activa para edición (sección 4).
- Selección por fila completa, selección única, sin cabecera de filas, **columnas con ancho automático al contenido** (`AllCells`: crecen mientras se escribe, la cabecera marca el ancho mínimo) y **barra de desplazamiento horizontal** cuando el conjunto no cabe en la ventana. Las celdas se ven **siempre blancas** (`SelectionBackColor` blanco): la fila seleccionada se marca con un **borde grueso (3 px, gris pizarra) alrededor de toda la fila**, nunca con un tinte azul.
- Limitación asumida: las columnas desplegables no ordenan al pulsar su cabecera.

## 4. Comportamiento implementado

- **Solo lectura por defecto**: la tabla no se puede reescribir; la edición pasa por Nuevo o Modificar (patrón de la skill «modificar»).
- **Carga al abrir**: la tabla se rellena con los clientes de la base de datos `Data/crm1.db`, tabla `Clients` (primera ejecución = tabla vacía).
- **Nuevo**: inserta una fila vacía como primera fila, la activa para edición y entra en la celda Nombre.
- **Modificar**: activa las celdas de la **fila seleccionada** para reescribir las que se quiera (si no hay selección, aviso). Solo hay **una fila en edición a la vez**, rastreada por referencia a la fila.
- **Cancelar**: descarta la edición en curso — una fila nueva se elimina y una modificada vuelve a los valores de la instantánea tomada al activarla — y recalcula si quedan otros cambios pendientes comparando con la última copia guardada.
- **Eliminar** (skill «borrar»): requiere un cliente marcado y ninguna edición en curso. Si tiene tareas, recordatorios, oportunidades, presupuestos, pedidos o abonos, se muestran los recuentos por módulo y se conserva la fila marcada. En otro caso se confirma **solo con el nombre** («¿Seguro que quieres eliminar a Juan García López?»), se retira la fila de la vista y se limpia la marca. **Guardar** comprueba de nuevo los vínculos antes de confirmar la baja (specs/006 §3). Salir sin guardar deja el archivo intacto.
- **Estados de la botonera**: sin edición → Nuevo/Modificar/Eliminar/Tareas/Presupuestos/Pedidos/Historial/Oportunidades/Guardar activos y Cancelar inactivo; en edición → Nuevo/Modificar/Eliminar/Tareas/Presupuestos/Pedidos/Historial/Oportunidades inactivos y Cancelar activo; error de carga (catálogo o base de datos) → todo inactivo. La ordenación por cabeceras se bloquea durante la edición.
- **Filas deshabilitadas durante la edición**: mientras hay una fila activa, las demás se ven atenuadas en gris y no se pueden seleccionar (ni con clic ni con teclado: la selección y la celda actual vuelven a la fila en edición); se rehabilitan al guardar con éxito o al cancelar.
- **Cliente actual (skill «seleccionar-cliente»)**: un clic en cualquier celda de una fila (o el teclado) la marca como cliente actual, rastreado **por identificador** (nunca por índice) y expuesto como `CurrentClient`/`CurrentClientId` para acciones futuras. Sin selección no hay cliente actual; la fila marcada se ve rodeada por un **borde grueso** (la marca visual del patrón, también en la fila en edición); si la fila marcada desaparece, la marca se limpia; tras Guardar, la marca se mantiene sobre el mismo identificador. **Modificar actúa sobre el cliente actual** (aviso si no hay ninguno marcado).
- **Tareas** (specs/005 §7): con un cliente marcado, abre el módulo de Tareas embebido en MainForm **filtrado** a sus tareas (evento `TasksRequested` con identificador y nombre; sin acoplar formularios). Sin selección → aviso; inactivo durante la edición o con error de carga.
- **Presupuestos y Pedidos** (specs/009 §7): igual que Tareas — eventos `QuotesRequested`/`OrdersRequested` y vistas filtradas de esos módulos al cliente marcado.
- **Historial** (specs/010 §4): con un cliente marcado, abre `HistoryForm` embebido en MainForm con la vista cronológica completa del cliente (evento `HistoryRequested` con identificador y nombre). Sin selección → aviso «Selecciona un cliente de la tabla.»; inactivo durante la edición o con error de carga.
- **Navegación desde Búsqueda e Historial (specs/004 y 010)**: `SelectClientById(Guid)` marca y muestra la fila. Si la oculta el texto local, lo limpia solo cuando no hay cambios pendientes. Con edición en curso, registro ausente o fila que sigue oculta, se avisa y se permanece en el origen. Los botones del cliente se conectan también al entrar por primera vez desde Búsqueda.
- **Búsqueda del listado**: la barra `filterPanel` filtra en vivo las filas de la tabla con `ClientService.MatchesFilter` (coincidencia parcial, sin mayúsculas ni tildes, en las columnas visibles); las filas solo se **ocultan** — Guardar conserva también las ocultas — y el contador muestra cuántas se ven de cuántas hay. Si el cliente actual queda oculto, la marca se retira (se remarca con un clic al volver a verse); la fila nueva de Nuevo siempre visible; la caja queda bloqueada durante la edición y se re-aplica el filtro al cerrarla.
- **Recarga al volver al módulo**: si la base de datos `Data/crm1.db` cambió en disco mientras el formulario no estaba visible (p. ej. una conversión desde Futuros clientes) y aquí no hay cambios sin guardar, la tabla se recarga sola al mostrarse; si hay cambios pendientes, se conservan. Al guardar se aplican los cambios por identificador y se actualiza la vista con las altas de otros módulos. Estas se conservan también en los guardados sucesivos (specs/006 §3).
- **Guardar**:
  1. Confirma la celda en edición (`EndEdit`).
  2. Ignora las filas totalmente vacías.
  3. Normaliza lo escrito —recortes, documento en mayúsculas y sin espacios, teléfono sin espacios y **mayúsculas según las normas de la lengua**: inicial mayúscula en cada palabra de nombre, apellidos, dirección y ciudad (partículas como "de" o "la" en minúscula si no abren el texto y siglas SA/SL conservadas) y observaciones solo con la primera letra— y lo refleja en las celdas.
  4. Valida todas las filas con `ClientService` (reglas 1-10 de specs/000).
  5. Si hay errores: **no se guarda nada**; cada celda con error recibe un **borde rojo alrededor** (dibujado con `CellPainting`; las celdas permanecen siempre blancas para escribir) y el MessageBox muestra una línea por error, **solo con el mensaje corto**. El borde rojo desaparece en cuanto se corrige la celda correspondiente.
   6. Si todo es correcto: asigna `Id` a las altas y aplica los cambios en `Clients` en una transacción (specs/006). Se vuelve a comprobar que los documentos sean únicos, incluidas las altas de otros módulos. Tras confirmar, se actualizan la vista y el contador, se retiran las filas vacías y se cierra la edición. Si hay un conflicto o un fallo de escritura, se avisa y se conserva la edición.

### 4.1 Mensajes de error

| Situación | Mensaje |
|---|---|
| Celda obligatoria vacía | La celda está vacía. |
| Documento con formato o control incorrecto | El documento no es válido. |
| Documento repetido | El documento está repetido. |
| Teléfono que no es un móvil español | El teléfono no es un móvil válido. |
| Correo con formato incorrecto | El correo electrónico no es válido. |
| Código postal sin 5 dígitos | El código postal debe tener 5 dígitos. |
| Código postal inexistente | El código postal no existe. |
| Código postal que no corresponde a la ciudad | El código postal no corresponde a la ciudad. |
| Ciudad fuera de la provincia | La ciudad no pertenece a la provincia. |
| Fecha de alta mal escrita | La fecha no es válida (dd/mm/aaaa). |
| Estado no válido | El estado no es válido. |
- **Protecciones de datos**: si no se puede cargar el catálogo de CP o la base de datos `Data/crm1.db` está dañada, se muestra el error y **Guardar queda deshabilitado** (nunca se sobrescribe un almacén ilegible). Salir del formulario no modifica la base de datos en ningún caso: solo Guardar escribe.
- **Cierre con cambios sin guardar**: al cerrar la aplicación (o pulsar Salir) con cambios sin guardar en Clientes, `MainForm` pregunta "¿Seguro que quieres salir sin guardar?" (consulta `ClientForm.HasUnsavedChanges`); si se sale, el archivo conserva los datos de la última vez que se guardó.

## 5. Pendiente

- Nada pendiente del módulo de Clientes.

## 6. Fuera de alcance

- Cualquier lógica de negocio dentro del formulario (vive en `Services/`).
- Otros módulos y formularios (specs/001-formularios-base.md).
