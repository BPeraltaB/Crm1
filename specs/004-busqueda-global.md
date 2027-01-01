# Especificación 004: Búsqueda global

**Estado:** Activa. Rige la búsqueda en clientes, futuros clientes, tareas, recordatorios, presupuestos, pedidos y oportunidades guardados. Modelo y almacenamiento en specs/000-fundamentos.md y specs/006; los módulos buscados se definen en specs/002, specs/003, specs/005, specs/007, specs/009 y specs/011.

## 1. Objetivo

Desde el menú "Búsqueda" de `MainForm`, encontrar registros por texto libre con coincidencia total o parcial en cualquier campo visible de las tablas de Clientes, Futuros clientes, Tareas, Recordatorios, Presupuestos, Pedidos y Oportunidades, y navegar hasta el registro elegido.

## 2. Acceso

- El elemento "Búsqueda" del menú lateral de `MainForm` muestra `SearchForm` (`Forms/SearchForm.cs` + `Forms/SearchForm.Designer.cs`) embebido en el área central (`panelContent`), como los demás módulos. Instancia única. Implementado.

## 3. Diseño

- Panel superior (60 px, #F3F4F6) con etiqueta "Buscar:" y cuadro de texto ancho; la búsqueda se repite **en vivo** al escribir y el foco vuelve al cuadro cada vez que se muestra el módulo.
- Tabla de resultados `resultsDataGridView`: **la misma tabla que los módulos** — primera columna **Módulo** (Clientes / Futuros clientes) y las 13 columnas de specs/002 y specs/003 con los mismos nombres, cabeceras y orden. Solo lectura, selección por fila completa y única, sin cabecera de filas, columnas autoajustadas, celdas siempre blancas y **borde grueso** (3 px, #64748B) en la fila seleccionada, igual que en ClientForm/ContactForm. Sin resaltado de coincidencias: todas las celdas iguales.
- **Tabla inferior de tareas, recordatorios, presupuestos, pedidos y oportunidades** (implementado, specs/004 §7): como no encajan en las 13 columnas de clientes, debajo aparece —solo cuando hay coincidencias— una segunda tabla `tasksDataGridView` (180 px, Dock=Bottom) con la etiqueta «Tareas, recordatorios, presupuestos, pedidos y oportunidades» (28 px) sobre ella y cinco columnas: **Tipo** (Tarea / Recordatorio / Presupuesto / Pedido / Abono / Oportunidad), **Título / Asunto**, **Cliente/Futuro cliente** («(Cliente) …» / «(Futuro cliente) …», «—» si el vínculo está roto), **Fecha** (límite dd/MM/aaaa o aviso dd/MM/aaaa HH:mm) y **Estado** (vacío en pedidos y abonos, que ya llevan el tipo). Mismas reglas visuales y de navegación que la tabla superior.
- Término vacío o en blanco = lista vacía (y la tabla inferior oculta).

## 4. Coincidencia (SearchService)

- Origen de los datos: **la base de datos guardada en disco** (`Data/crm1.db`, tablas `Clients`, `Contacts`, `Tasks`, `Reminders`, `Quotes`, `Orders` y `Opportunities`, specs/006), leída en cada búsqueda. Los cambios sin Guardar no aparecen hasta guardarse.
- Coincidencia **total o parcial** (subcadena), **sin mayúsculas/minúsculas** y **sin tildes** ("malaga" encuentra "Málaga", "GARCIA" encuentra "García").
- Campos buscados, en el orden de las columnas de los módulos: Nombre, Primer apellido, Segundo apellido, Documento, Teléfono, Correo electrónico, Dirección, Código postal, Ciudad, Provincia, Estado (Activo/Inactivo; Pendiente/Descartado), Fecha de alta (dd/MM/aaaa; un futuro cliente sin fecha no busca por fecha) y Observaciones. **Tareas** (specs/005): Título, Descripción, registro vinculado (por su nombre resuelto), Fecha límite, Estado y Prioridad. **Recordatorios** (specs/007): Asunto, registro vinculado, Fecha y hora y Estado. **Presupuestos** (specs/009): Fecha, Precio (formato español), Referencia, Descripción, Estado y registro vinculado. **Pedidos y abonos** (specs/009): Tipo (por su etiqueta «Pedido»/«Abono»), Fecha, Precio, Referencia, Descripción y Cliente. **Oportunidades** (specs/011): Título, Descripción, Valor estimado (formato español; sin valor no se busca), Estado (por su etiqueta), Fecha de creación, Cierre previsto y registro vinculado.
- El «—» de un vínculo roto se muestra pero no se busca.
- Un registro ocupa **una fila**. `SearchMatch` expone el registro completo (`Client`/`Contact`/`Task`/`Reminder`/`Quote`/`Order`/`Opportunity`) y conserva internamente los campos coincidentes (`MatchedText`); para tareas, recordatorios, presupuestos, pedidos y oportunidades añade `RelatedName` con el registro vinculado resuelto. El nombre para mostrar es nombre + apellidos no vacíos (razón social en empresas), o el título/asunto en tareas, recordatorios y oportunidades.
- Orden: primero clientes, luego futuros clientes, después tareas, recordatorios, presupuestos, pedidos y por último oportunidades, en el orden de las tablas.

## 5. Navegación al resultado

- Doble clic o **Enter** sobre un resultado (en cualquiera de las dos tablas): `SearchForm` lanza `NavigateRequested(módulo, Id)` y `MainForm` muestra el módulo correspondiente y marca la fila con la selección existente (borde grueso), desplazando la tabla hasta hacerla visible (`SelectClientById` / `SelectContactById` / `SelectTaskById` / `SelectReminderById` / `SelectQuoteById` / `SelectOrderById` / `SelectOpportunityById`).
- Clientes y Futuros clientes se inicializan una sola vez, tanto si el primer acceso es desde el menú como desde Búsqueda. Sus botones abren Tareas, Presupuestos, Historial y Oportunidades del titular marcado, además de Pedidos en Clientes.
- Con una **edición en curso** (`IsEditing`) se avisa y se permanece en Búsqueda. Si hay otros cambios pendientes, se conservan la tabla y los filtros: solo se puede navegar a una fila que ya esté visible. Si el registro ha desaparecido o no se puede mostrar, se avisa sin abandonar los resultados.
- Sin cambios pendientes, Tareas, Presupuestos, Pedidos y Oportunidades vuelven a la vista de todos los titulares. Clientes, Futuros clientes y Recordatorios actualizan su tabla si ha cambiado la base. Se localiza la fila por su identificador.
- Si la fila está oculta, en Presupuestos y Pedidos se cambia el año a «Todos» únicamente si el seleccionado excluye su fecha. Si sigue oculta, se limpia la búsqueda local del módulo (también en Clientes, Futuros clientes y Oportunidades). Se conservan el texto y el año compatibles, y se actualizan los contadores y totales mediante los filtros habituales.
- `GridNavigation` comprueba la visibilidad antes de asignar la celda y desplazar la tabla. Marca expresamente la fila, incluso si la celda ya era la actual y se había retirado la selección. Búsqueda e Historial comparten esta navegación por identificador.

## 6. Protección de datos

- La conexión se inicia al buscar. Si falla la apertura o la lectura, se muestra un error, se limpian ambas tablas y se oculta el panel de resultados de actividad (constitución, punto 5).
- La búsqueda **nunca escribe** en disco.

## 7. Fuera de alcance

- Filtro por columna dentro de cada módulo.
- Módulos futuros (contactos, servicios, ventas): se añadirán a la búsqueda cuando existan.

## 8. Pruebas (xUnit)

`RecordNavigationTests`: primer acceso por Búsqueda y botones de ambos titulares, doble clic y Enter en las dos tablas, filtros de titular, año y texto, desplazamiento en listados largos, conservación de ediciones y bajas pendientes, resultados desactualizados y navegación de detalle desde Historial.

`SearchServiceTests` (22): término vacío; parcial sin mayúsculas ni tildes; coincidencia total por documento; coincidencia por cualquier campo (observaciones); futuro cliente sin fecha no coincide con 01/01/0001; estado en español; fecha en dd/MM/aaaa; varios campos coincidentes en una sola fila; clientes antes que futuros clientes; sin resultados; nombre para mostrar con apellidos; registro completo expuesto; tarea por título con vínculo resuelto (`RelatedName`); tarea por descripción/estado/prioridad en español; recordatorio por asunto y por fecha con hora; vínculo roto mostrado como «—» y no buscable; orden clientes → futuros → tareas → recordatorios; presupuesto por descripción/referencia/precio en formato español; pedido/abono por su etiqueta y orden completo clientes → futuros → tareas → recordatorios → presupuestos → pedidos; oportunidad por título/descripción/estado/valor en formato español y fecha de cierre; oportunidad al final del orden de módulos; oportunidad sin valor no busca números. Además `SearchFormUiTests` (2): las dos tablas se rellenan según el módulo (con Tag correcto y tabla inferior vacía sin coincidencias) y el doble clic en la tabla inferior pide navegar con módulo e identificador.
