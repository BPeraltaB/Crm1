# Especificación 001: Formularios en blanco

**Estado:** Activa. Rige la creación de formularios vacíos para que el usuario los diseñe después en el diseñador de Visual Studio. La especificación `specs/000-fundamentos.md` sigue vigente para el diseño general del proyecto. Excepciones: `ClientForm` ya tiene diseño propio (specs/002-formulario-clientes.md), `ContactForm` (Futuros clientes) también (specs/003-formulario-futuros-clientes.md), `SearchForm` (Búsqueda) también (specs/004-busqueda-global.md), `TaskForm` (Tareas) tiene diseño propio solo visual, sin lógica (specs/005-tareas.md) y `ReminderForm` (Recordatorios) está especificado e implementado en specs/007-recordatorios.md.

## 1. Objetivo

Crear formularios Windows Forms **en blanco**: sin lógica, sin controles y sin eventos. Cada formulario se entrega vacío para que el usuario diseñe su interfaz (menús, etiquetas, botones, etc.) con el diseñador de Visual Studio.

## 2. Proceso

- Los formularios se crean **de uno en uno**, únicamente cuando el usuario lo pida.
- El formulario principal `MainForm` **queda siempre intacto**: no se modifica ni se le añade código. Únicas excepciones, ya implementadas: "Clientes" muestra `ClientForm`, "Futuros clientes" muestra `ContactForm`, "Búsqueda" muestra `SearchForm`, "Tareas" muestra `TaskForm` (specs/005), "Recordatorios" muestra `ReminderForm` (specs/007), "Oportunidades" muestra `OpportunityForm` (specs/011), "Presupuestos" muestra `QuoteForm` y "Pedidos" muestra `OrderForm` (specs/009), embebidos en su área central (`panelContent`), y `MainForm` también aloja embebido `HistoryForm` (specs/010) al pulsar el botón «Historial» de ClientForm/ContactForm — sin item de menú propio.
- Ningún formulario nuevo se conecta al menú lateral de `MainForm`, salvo las excepciones anteriores.
- **Protección al arrancar** (specs/006 y 008): si no se puede verificar la base, `MainForm` indica que no está disponible en la barra de estado, deja solo «Salir» activo y omite los avisos y la caducidad automática al abrir y cerrar. Se conserva el diseño existente.

## 3. Patrón de cada formulario

- `ClientForm` y `ContactForm` ya no siguen este patrón: su diseño (tabla y botones) se rige por specs/002-formulario-clientes.md y specs/003-formulario-futuros-clientes.md respectivamente. `TaskForm` tampoco: se rige por specs/005-tareas.md (módulo completo en su alcance).
- Ubicación: `Crm1.WindowsForms/Forms/`.
- Dos archivos por formulario, patrón estándar de Visual Studio:
  - `XForm.cs`: clase parcial con el constructor llamando a `InitializeComponent()`.
  - `XForm.Designer.cs`: `InitializeComponent()` vacío y `Dispose` estándar del diseñador.
- Nomenclatura en inglés con sufijo `Form` (mismo patrón que `MainForm`).
- Código en inglés; comentarios en español (constitución, punto 6).
- Sin lógica de negocio ni acceso a datos (la constitución los exige fuera de los formularios y se especificarán en specs posteriores).

## 4. Formularios pendientes (12)

| # | Módulo (texto en español) | Archivo           | Estado             |
|---|---------------------------|-------------------|--------------------|
| 1 | Clientes                  | `ClientForm`      | Creado (specs/002) |
| 2 | Búsqueda                  | `SearchForm`      | Creado (specs/004) |
| 3 | Futuros clientes          | `ContactForm`     | Creado (specs/003) |
| 4 | Contactos                 | Por decidir       | Pendiente          |
| 5 | Oportunidades             | `OpportunityForm` | Creado (specs/011) |
| 6 | Tareas                    | `TaskForm`        | Creado (specs/005) |
| 7 | Recordatorios             | `ReminderForm`    | Creado (specs/007) |
| 8 | Presupuestos              | `QuoteForm`       | Creado (specs/009) |
| 9 | Pedidos                   | `OrderForm`       | Creado (specs/009) |
| 10| Servicios                 | `ServiceForm`     | Pendiente          |
| 11| Ventas                    | `SaleForm`        | Pendiente          |
| 12| Historial                 | `HistoryForm`     | Creado (specs/010) |

Cada formulario se marcará como creado en esta tabla al entregarse; `ClientForm` está creado y diseñado según specs/002-formulario-clientes.md, `ContactForm` (Futuros clientes) según specs/003-formulario-futuros-clientes.md, `SearchForm` (Búsqueda) según specs/004-busqueda-global.md y `TaskForm` (Tareas) según specs/005-tareas.md (solo diseño, sin lógica ni eventos). `ReminderForm` (Recordatorios) nació en blanco según esta especificación y hoy está especificado e implementado en specs/007-recordatorios.md. `QuoteForm` (Presupuestos) y `OrderForm` (Pedidos) están especificados e implementados en specs/009-presupuestos-y-pedidos.md, `OpportunityForm` (Oportunidades) en specs/011-oportunidades.md y `HistoryForm` (Historial) en specs/010-historial.md — este último sin item de menú: solo se abre embebido y filtrado desde el botón «Historial» de ClientForm/ContactForm.

## 5. Fuera de alcance

- Cualquier lógica, evento o acceso a datos dentro de los formularios.
- Modificar `MainForm` o su menú (excepciones ya implementadas: "Clientes" muestra `ClientForm`, "Futuros clientes" muestra `ContactForm`, "Búsqueda" muestra `SearchForm`, "Tareas" muestra `TaskForm`, "Recordatorios" muestra `ReminderForm` (specs/007, implementado), "Oportunidades" `OpportunityForm` (specs/011), "Presupuestos" `QuoteForm` y "Pedidos" `OrderForm` (specs/009), y `HistoryForm` embebido sin menú desde el botón «Historial» (specs/010), embebidos en el área central).
- Conectar formularios entre sí (salvo la muestra embebida de `ClientForm` y `ContactForm` desde el menú, ya implementada).
- Pruebas automatizadas (no hay lógica que probar; la constitución las exige para negocio y persistencia, que se especificarán aparte).
