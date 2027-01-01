# Especificación 011: Oportunidades

**Estado:** Activa y **implementada** en su alcance: modelo `Opportunity`, tabla `Opportunities` en SQLite (specs/006), `OpportunityService` con las reglas de negocio, `OpportunityForm` (carga, edición completa, registro actual, búsqueda en vivo, totales y vistas filtradas por registro), item «Oportunidades» en el menú de `MainForm`, botón «Oportunidades» en ClientForm y ContactForm, revinculación automática al convertir un futuro en cliente y ampliación de la búsqueda global (specs/004). Fuera de v1: la integración en el Historial (specs/010), el enlace presupuesto↔oportunidad y los avisos de cierre previsto.

## 1. Objetivo

Registrar **posibles ventas concretas** de clientes o futuros clientes: el interés detectado, su valor estimado, su estado y su desenlace. Es el eslabón anterior al presupuesto (specs/009): cubre el «Ana comenta que quiere renovar los equipos, unos 3.000 €, decide en marzo», antes de que exista precio formal. Las Ganadas/Perdidas quedan como historial para mirar atrás.

Decisiones del usuario (25/11/2026): vínculo a cliente **o** futuro cliente (con revinculación al convertir, como Tareas/Recordatorios/Presupuestos); valor estimado **opcional**; cierre previsto **obligatorio**; fecha de creación **editable** con la regla de presupuestos (no anterior a hoy solo al alta); celdas blancas sin colores; alcance completo en una ronda.

## 2. Modelo (Models/Opportunity.cs)

| Campo             | Tipo               | Descripción                                        |
|-------------------|--------------------|----------------------------------------------------|
| Id                | Guid               | Identificador único (no se muestra)                |
| Title             | string             | Título de la oportunidad (obligatorio)             |
| RelatedId         | Guid               | Registro vinculado (obligatorio)                   |
| RelatedType       | TaskRelatedType    | Cliente o futuro cliente (reutilizado de specs/005)|
| Description       | string             | Descripción (opcional)                             |
| EstimatedValue    | decimal?           | Valor estimado (opcional; > 0 si se indica)        |
| Status            | OpportunityStatus  | Nueva / En curso / Ganada / Perdida                |
| CreatedAt         | DateTime           | Fecha de creación (dd/MM/aaaa)                     |
| ExpectedCloseAt   | DateTime           | Cierre previsto (dd/MM/aaaa, obligatorio)          |

- `OpportunityStatus`: `New`, `InProgress`, `Won`, `Lost` (código en inglés; etiquetas «Nueva», «En curso», «Ganada», «Perdida»).
- Sin vínculo con presupuestos: el enlace `Quote.OportunidadId` de docs/02 queda fuera de alcance.

## 3. Formulario `OpportunityForm`

- Patrón consolidado de los módulos (skills «modificar», «borrar» y «seleccionar-cliente»), calcado de QuoteForm simplificado (sin flujo Aceptar, sin filtro de año, sin conversiones en línea).
- Botonera de 5 (fila única): Nuevo, Modificar, Eliminar, Guardar y Cancelar (120×35 en 12, 144, 276, 408 y 540).
- Barra (`filterPanel`): «Buscar:» con **búsqueda en vivo** (parcial, sin mayúsculas ni tildes, sobre las columnas visibles vía `OpportunityService.MatchesFilter`), contador «Mostrando X de Y», `showAllButton` «Ver todas» y `filterLabel` «Oportunidades de: …» (solo con vista filtrada), y `totalsLabel`.
- Tabla `opportunitiesDataGridView` con 7 columnas: **Título** (texto), **Cliente/Futuro cliente** (desplegable con prefijos, « (2)» en duplicados y «—» en vínculos rotos), **Descripción** (texto), **Valor estimado (€)** (formato español, vacío = sin valor), **Estado** (combo Nueva/En curso/Ganada/Perdida), **Fecha de creación** y **Cierre previsto** (CalendarColumn dd/MM/aaaa).
- Solo lectura por defecto; fila nueva arriba que nace con Estado «Nueva» e IsEmptyRow que la ignora (descartar Nuevos por accidente); Cancelar con instantánea; Eliminar identifica la oportunidad por su **título entrecomillado y su registro vinculado** y solo persiste al Guardar; celdas siempre blancas, borde rojo de errores (2 px) y borde grueso de selección (3 px, #64748B).
- **Orden por fecha de creación descendente**, reordenado tras Guardar manteniendo la marca del registro actual (mismo mecanismo que Presupuestos).
- Totales de las visibles: «N oportunidad(es) — M en curso — Total estimado: X €», donde X suma los valores estimados de las visibles **que no estén Perdidas** (el dinero en juego; las perdidas no se suman).
- Recarga por sello temporal al volver a mostrarse (sin cambios pendientes); `HasUnsavedChanges` consultado por MainForm al cerrar la aplicación.

## 4. Reglas de negocio (OpportunityService)

1. **Título** obligatorio («La celda está vacía.»).
2. **Fecha de creación** obligatoria y válida; al ALTA no puede ser anterior a hoy («La fecha no puede ser anterior a hoy.»). Modificar un existente nunca se bloquea por su fecha histórica (misma regla que presupuestos, specs/009 §5).
3. **Cierre previsto** obligatorio («La celda está vacía.») y nunca anterior a la fecha de creación («El cierre previsto no puede ser anterior a la fecha de creación.»).
4. **Valor estimado** opcional; si se indica, mayor que cero («El valor debe ser mayor que cero.») y en formato español («El valor no es válido (usa el formato 1234,56).»).
5. **Vínculo** obligatorio con un cliente o futuro cliente existente («Debes elegir un cliente o futuro cliente.»), incluida la coherencia del tipo.
6. **Estado** del desplegable (etiqueta no válida → «El estado no es válido.»).
7. Al Guardar, solo se validan las filas **nuevas o modificadas** (comparación por Id con la última copia guardada): una fila histórica idéntica se reescribe tal cual sin revalidar su fecha (historial).
8. Un error por fila, borde rojo en la celda y mensajes cortos, igual que el resto de módulos. Descripción sin validación.

## 5. Almacenamiento (SQL)

- Tabla `Opportunities` en `Data/crm1.db` (specs/006): `Id`, `Title`, `Description`, `EstimatedValue` (TEXT en cultura invariable, cadena vacía = sin valor), `Status`, `CreatedAt` y `ExpectedCloseAt` (ISO `yyyy-MM-dd`), `RelatedId` y `RelatedType`. `LoadOpportunities`/`SaveOpportunities` transaccionales (DELETE+INSERT), fuera de `IDataStore`. Sin migración: dato nuevo.
- **Revinculación**: `RelinkRelatedRecords(prospectId, clientId)` reasigna también las `Opportunities` del futuro convertido (transacción con Tasks, Reminders y Quotes); los mensajes de conversión de ContactForm y QuoteForm lo mencionan.
- Las oportunidades impiden eliminar a su titular. `SaveOpportunityChanges` comprueba los titulares en la transacción y permite cancelar el alta si el vínculo dejó de ser válido.
- Un fallo de lectura o escritura es un error visible; salir sin guardar nunca toca la base (constitución, punto 5).

## 6. Menú y vistas por registro

- Item «Oportunidades» en el menú lateral de `MainForm` (entre Recordatorios y Presupuestos, siguiendo el flujo de negocio futuro → oportunidad → presupuesto → pedido), con instancia única embebida vía `ShowModule`; desde el menú siempre se ven todas.
- Botón **«Oportunidades»** en la fila 2 de la botonera de ClientForm y ContactForm (x=540 en ClientForm, x=550 en ContactForm): requiere registro marcado (sin selección → aviso), inactivo durante la edición o con error de carga, lanza `OpportunitiesRequested(id, nombre)` y MainForm abre `OpportunityForm` filtrado (`ShowOpportunitiesOf`/`ShowAllOpportunities`): aviso «Oportunidades de: …» + «Ver todas», fila nueva **pre-vinculada** con la celda de vínculo bloqueada y Guardar que conserva las ocultas. Mismo patrón que Tareas (specs/005 §7).
- Con la fila nueva de la vista filtrada, el vínculo pre-llenado no cuenta como contenido para IsEmptyRow.

## 7. Búsqueda global (specs/004)

- `SearchModule.Opportunity` + `SearchMatch.Opportunity`: la tabla inferior gana el tipo «Oportunidad» (Título, registro vinculado, Fecha de creación dd/MM/aaaa y Estado en español) y la etiqueta pasa a «Tareas, recordatorios, presupuestos, pedidos y oportunidades».
- Campos buscados: Título, Descripción, Valor estimado (formato español; sin valor no se busca), Estado (por su etiqueta), Fecha de creación, Cierre previsto y registro vinculado por su nombre resuelto.
- Orden de resultados: oportunidades al final (clientes → futuros → tareas → recordatorios → presupuestos → pedidos → oportunidades).
- Navegación: sin cambios pendientes se vuelve a la vista de todos los titulares y `SelectOpportunityById` limpia el texto local solo si oculta la oportunidad. Si hay una edición en curso o no se puede mostrar la fila sin alterar una vista con cambios pendientes, se avisa y se permanece en Búsqueda.

## 8. Pruebas (xUnit, `Crm1.Tests`)

- `OpportunityServiceTests` (15): una por regla (título, fecha vacía, fecha pasada solo al alta, modificación histórica permitida, cierre vacío, cierre anterior a la creación, cierre el mismo día, valor ausente válido, valor no positivo, vínculo desconocido, tipo discordante), ValidateOpportunities con un error por fila, MatchesFilter y StatusText.
- `SqlDataStoreTests` (+4): roundtrip con todos los campos, valor nulo, independencia de tablas y revinculación de oportunidades.
- `OpportunityFormUiTests` (15): carga descendente con totales, alta completa (con y sin valor), errores de fecha pasada/cierre vacío/cierre anterior, modificación histórica no bloqueada, modificar+cancelar, modificar sin selección, marca por selección, eliminar sin selección/rechazado/aceptado-solo-al-Guardar, caja de búsqueda, vista filtrada con conservación de ocultas, fila nueva pre-vinculada, SelectOpportunityById (con edición falla).
- `ClientFormUiTests`/`ContactFormUiTests` (+2 cada una): botón Oportunidades sin selección y con registro marcado.
- `SearchServiceTests` (+3): oportunidad por título/descripción/estado/precio/fecha, orden con oportunidad al final, y sin valor no busca números.

## 9. Fuera de alcance (pendiente)

- **Historial** (specs/010): las oportunidades no entran todavía en la vista cronológica (pendiente de decidir si las abiertas se detallan y las resueltas se agrupan por año, como tareas).
- **Enlace presupuesto↔oportunidad** (`Quote.OportunidadId` de docs/02): los presupuestos ya funcionan con su propio flujo de aceptación.
- Colores por estado (docs/04 original): rechazados; celdas blancas como el resto de módulos.
- Avisos de cierre próximo (equivalente a la caducidad de presupuestos), formatos TXT/binario y exportación.
