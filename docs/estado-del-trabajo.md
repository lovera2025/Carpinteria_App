# Estado del trabajo — la caja del taller

Última actualización: **2026-12-29**. Publicado: **v2.0.2**, y **en pausa**.

**Las cinco tandas están hechas** —A2, A, B, C y la revisión de Inventario—, la suite está en
verde (325/325) y **no queda nada de plata abierto**: el riesgo de pagar dos veces un jornal
se cerró el 2026-09-06.

**Publicado como `v2.0.0` el 2026-09-07**, con las cinco tandas adentro en una sola versión,
y **ensayada la actualización completa** desde la 1.9.1 con una base en el esquema real del
taller. Ver «Publicado» para cómo llega y qué se probó.

**La `v2.0.1` salió el mismo día**, con el arreglo del guardián y el campo del monto.

**La `v2.0.2` agrega una sola cosa: poder pausar la app a distancia.** Se publicó el 2026-12-29
con la pausa ya puesta. Ver «La pausa a distancia».

Ojo al cambiar a una rama vieja: la base local de prueba está en **esquema v15**, así que una
rama que maneje hasta v14 no la abre. No es una falla —el guardián avisa y no toca los datos—
y al carpintero no le puede pasar actualizando: su base va siempre hacia adelante.

Este documento existe para poder retomar desde cero. Si arrancás una conversación nueva, leé esto primero.

---

## De dónde salió todo esto

Una grabación del carpintero que usa la app (Metro Carpintería, en producción, una sola notebook). Reportó tres cosas que resultaron ser cinco problemas distintos:

1. **Las señas y pagos a cuenta no aparecían en su Caja.** Un cobro solo entraba si el medio era Efectivo; una transferencia bajaba el saldo del cliente y no dejaba rastro en ningún lado, sin aviso.
2. **Los movimientos no decían de dónde venía la plata.** *"Yo sé que me pagó María"*, pero el renglón decía solo `Seña: Mostrador`.
3. **No podía aprobar un presupuesto sin materiales cargados.**
4. **«Al darle recalcular se descajetaba todo»** — el precio que pactaba con el cliente se borraba solo.
5. Los **16.000 sin explicar** que había reportado en agosto.

Y debajo de todo eso, la causa de fondo: **la app modelaba una caja registradora y él tiene una caja fuerte.**

---

## Decisiones de producto (no se deducen del código)

Están en la memoria del proyecto, en `caja-es-caja-fuerte-no-registradora`. Resumen:

- **La caja no tiene sesiones.** No se abre ni se cierra, no hay arqueo. Es un saldo que corre y nunca se reinicia.
- **Entra toda la plata cobrada**, sea cual sea el medio.
- **La plata es una sola.** No se parte el total en «en el banco» / «en el cajón» — el taller no hace esa división. El medio se muestra **en cada movimiento**, no en el total. *(Esto se probó y se revirtió: ver «Lo que se descartó».)*
- **Aprobar un presupuesto no mueve plata.** Lo corrigió él expresamente: aprobar es que el cliente dijo que sí, no que pagó. Solo «Registrar cobro» mueve la caja.
- **Nada se descuenta por estar «marcado».** La caja se mueve cuando él registra que cobró o pagó.
- **Se corrige, no se borra.** Ningún borrado duro: las correcciones compensan y los dos renglones quedan visibles.
- **Lo ya cargado no se toca.** Los pagos que marcó a mano antes quedan como están: sin etiqueta nueva, sin cartel, sin registro retroactivo.
- **Sin ceremonia.** Pedirle que lea un desglose y apriete un botón para seguir usando la app es ceremonia. Los avisos aparecen solo cuando hay algo real que decir.

Reglas de trabajo que puso él:

- **Los números primero.** Un bug de pantalla molesta; uno de números le hace perder confianza en todo lo demás.
- **Nada de errores en silencio.** Ver «Barandas» abajo.
- **No se borra ningún test.** Las aserciones se pliegan en los archivos que ya existen.

---

## Lo que está hecho

Todo commiteado, **315/315 tests en verde**, y probado abriendo la app contra la base local
real. Las tandas van en orden: A2, B, A, C y la revisión de Inventario; al final, lo que
salió el día de la publicación.

### Tanda A2 — el precio pactado (rama `precio-pactado-no-se-pisa`)

`feacfe2` · **Migración v13**

`Project.Budget` guardaba dos cosas que no se distinguían: la salida de la fórmula y el precio acordado con el cliente. Como `SaveCalculation` corre **en cada salida de campo de la calculadora**, alcanzaba con tocar cualquier dato para perder el precio negociado.

- `Project.IsPriceManual` separa las dos cosas.
- `SaveCalculation` y `SaveCommercialTerms` ya no pisan el total pactado.
- Con IVA, el bloque comercial se arma **al revés desde el total pactado**.
- `QuoteService.RestoreCalculatedPrice(projectId)` es su propio método: `SetFinalPrice` con el número calculado seguía marcándolo como manual.
- El relleno solo marca los presupuestos que repartieron el recorte (los únicos que dejaron rastro). Los que solo redondearon no se pueden reconocer sin recalcularlos, y marcarlos por las dudas congelaría precios que deben seguir a la fórmula.

### Tanda B — la caja fuerte (rama `caja-fuerte`)

`7db60ac` · **Migración v14** — el núcleo

- Todo cobro asienta en Caja, con su medio. Se fue el `if (method == Cash)`.
- `CashMovement` gana `Method`, `Origin`, `ProjectId`, `ProjectPaymentId`, `EmployeeId`, `ProjectLaborLineId`. `CashSessionId` pasa a nullable.
- La migración **no borra nada**: rellena el origen de lo ya cargado, convierte aperturas y diferencias de arqueo en movimientos, y asienta los cobros que nunca entraron **con su fecha original**. Excluye los que ya tenían movimiento (si no, cada seña en efectivo se duplicaría).
- Anular un cobro pasa a **baja lógica** (`CancelledAtUtc`, `CancelReason`). Hubo que revisar **ocho lugares** donde se suman cobros.
- `CashRegisterService` reescrito: se van las sesiones, entran `GetBalance`, `GetMovements`, `CorrectAmount`, `UpdateReason`, `GetPaidByLaborLine`.
- Blast radius arreglado: `ReportService` y `HomeViewModel` informaban estado de sesiones que ya no existen.

`7b36771` · el aviso de aperturas dudosas
`290accd` · **la pantalla salía en blanco** — faltaba el trigger de opacidad
`639f016` · **bindings rotos** dejan de pasar en silencio
`a0c7ec3` · un cobro anulado se lee como anulado y no puede emitir recibo
`ba0631c`, `f09e61e`, `e4fd3b7` · la tarjeta de la caja, simplificada en tres pasadas

`1c1c7a5` · **el saldo deja de partirse por medio, esta vez en serio**

Se había sacado de la tarjeta de Caja, pero sobrevivía en las dos pantallas que se
reescribieron para quitarles las sesiones. Inicio decía «En efectivo: …» y Reportes mostraba
«En efectivo — lo que tendría que haber en billetes». Con la base de prueba daba **−$ 3.500**:
un imposible en billetes, porque los gastos quedan en efectivo y los cobros entran con su
medio real. `CashOnHand` sigue existiendo porque dos tests la usan para verificar que una seña
por transferencia no suma al efectivo.

### Tanda A — aprobar sin materiales (en `master`)

`47b815b` · Se fue la validación. Sin precio se sigue bloqueando; sin materiales ya no.

- Los tres textos que prometían descontar dejaron de prometerlo cuando no hay nada que
  descontar: el diálogo, el botón (vuelve a ser «Aprobar» a secas) y el aviso posterior.
- Probado en la app: presupuesto de $ 45.000 con cero materiales, aprobado, y después
  devuelto a presupuesto con «Cancelar trabajo» — que es la prueba de que aprobar **no** es
  irreversible, el argumento con el que se justificaba la validación.

### Tanda C — la liquidación de los terminados

`bf72917` · Lo último que pidió en la grabación: *"una vez terminado tendría que ir a
Proyectos terminados… ahí tiene que estar el desglose… cuánto es del desperdicio, cuánto de
las herramientas, cuánto es lo mío, cuánto lo de Alejandro y cuánto lo de Javi. Entonces yo a
Alejandro le pongo Pagar."*

- **Vive adentro de Caja, no en el menú.** Lo pidió Maximiliano: la barra lateral ya tenía
  diez entradas. La tarjeta de Caja dice cuánto falta pagar y abre la liquidación; se vuelve
  con un botón. Además es donde corresponde: pagarle a un operario es plata que sale de ahí.
- **El pago ES el movimiento de caja**, con proyecto, empleado y línea de mano de obra
  anotados. Nada de booleanos que puedan discrepar, y pagar en varias veces sale solo.
- **Saldado es `pagado >= le toca`**, no `==`.
- El importe viene precargado con lo que falta y es editable. Pagar de más no se bloquea:
  puede ser un adelanto, y la fila lo dice.
- **El jefe no aparece**: no es línea de mano de obra, lo suyo es un egreso normal.
- El tilde de «pagado» se fue de Proyectos y de Personal. El dato viejo **no se borra**, pero
  deja de mostrarse donde ahora podría contradecir a la liquidación. Personal pasa a mostrar
  **«Le debés»** con plata, sacada de la misma cuenta que la liquidación; antes decía
  «A cobrar: 1», un conteo de tildes en una columna que se lee como pesos.
- Archivar un trabajo con jornales sin pagar lo avisa en el diálogo.
- Siete tests nuevos, en `CommercialTests`, que es donde vive la plata.

`c504399` · **El historial de Inventario dejaba de mostrarse entero** — ver la baranda 3.

### Tanda D — la revisión de Inventario (rama `inventario-revision`)

Se hizo porque el bug del historial apareció **de costado**, mirando la pantalla mientras se
revisaba otra cosa. Si uno así sobrevivió sin que nadie lo notara, la sección merecía una
pasada entera antes de publicar.

`cc370d2` · **Migración v15** — dos datos que se leían del producto vivo quedan congelados

- La **unidad de cada movimiento**. Antes salía de `Products.Unit`, así que corregir la unidad
  de un producto —lo que uno hace al notar que la cargó mal— reescribía todo el pasado: un
  movimiento de 1500 u. pasaba a leerse como 1500 m².
- El **costo de cada material asignado** a un trabajo. Salía de `Products.CostPrice`, así que
  lo gastado en un mueble de agosto cambiaba solo en octubre al subir la melamina.
- El relleno usa lo que el producto dice hoy: es la mejor verdad disponible, y lo que ya se
  haya cambiado alguna vez no se puede recuperar ni se inventa.

`af11ef2` · **El material cargado después de aprobar lo decide él**

Aprobar sin materiales (tanda A) volvió normal un camino que antes casi no pasaba: cargar la
madera después, desde Proyectos. Ese camino descontaba stock, pero la plata la resolvía la app
sola y siempre para el mismo lado —salía del bolsillo del taller, sin preguntar—.

- Al asignar material a un trabajo con precio acordado, **pregunta**. Si lo pone él, el precio
  no se mueve. Si se lo suma al cliente, la app propone material + desperdicio + desgaste con
  los porcentajes de ese trabajo, y él puede cambiar el número.
- Cobrarlo marca el precio como **pactado a mano**: lo decidió él y ningún recálculo lo pisa.
- Quitar el material devuelve las dos cosas, stock y recargo. Cancelar el trabajo también.
- En Terminados, cuando gastó más de lo cotizado, una línea lo explica: cuánto cotizó, cuánto
  gastó, y si esa diferencia se la sumó al cliente o sale de su ganancia.

`49a1367` · **Lo que salió de la recorrida, pantalla por pantalla**

- Con «Solo alertas» puesto y nada bajo el mínimo, Inventario decía «Todavía no hay productos.
  Cargá el primero»: le avisaba que se le borró el inventario. **Él trabaja con los filtros
  puestos**, así que ahora el vacío nombra el filtro y dice cuál destildar.
- Cambiar la unidad de un producto con stock avisa: el historial está a salvo, pero el número
  del stock no se convierte.
- Archivar un producto con stock dice cuánto se va a dejar de contar.
- El historial sin producto elegido trae los de todos, y ahora lo dice.
- Se avisa cuando la lista está cortada en los últimos 30.

`3d033ff` · **El jornal marcado a mano avisa antes de pagarse dos veces**

Era lo último de plata que quedaba abierto. El tilde viejo (`ProjectAssignment.IsPaid`) no
movía un peso, así que un jornal marcado así no dejó egreso y la liquidación lo da pendiente:
pagarlo desde Terminados sería pagarlo dos veces.

- **Se avisa y no se toca un número.** De las tres salidas que estaban anotadas se tomó la
  del medio. Que el tilde saldara el jornal dejaría a la caja y a la liquidación diciendo
  cosas distintas sobre la misma plata —justo lo que esta pantalla existe para evitar—;
  dejarlo así dejaba el riesgo puesto. Las otras dos siguen a un cambio de distancia.
- **El cruce es por legajo y también por nombre**, y eso salió de mirar la base y no de
  suponerla: la asignación marcada apunta a la ficha de Javier, pero el operario de ese
  presupuesto está **tecleado suelto, sin legajo**. Cruzando solo por legajo el aviso quedaba
  mudo en el único caso que existe de verdad. El nombre puede errarle y por eso no decide
  plata: un falso positivo le pide que mire, un falso negativo le cuesta un jornal.
- Avisa en tres lugares, y en ninguno cuando no hay nada que decir: la lista de trabajos, la
  fila del operario y el panel de pago. Nombra **lo que falta**, no el jornal entero: es el
  número que movería el botón que tiene abajo.
- Verificado contra la base real: aparece en `asdasdasd` y no en `casa`.

**Lo que la recorrida NO encontró**, y conviene que quede escrito: ninguna cantidad se compara
del lado de SQL —todas pasan por `AsEnumerable`, que es la trampa de las columnas `TEXT`—, las
validaciones de stock insuficiente y producto archivado se respetan y se explican bien en
pantalla, el botón gris de Eliminar dice por qué está gris, y `ApplyPendingStock` **sí** tenía
test, al revés de lo que suponía el plan.

### 2026-09-07 — lo que salió el día de publicar

Cuatro cosas, todas nacidas de preguntas de Maximiliano y no de un plan.

`4310106` · **Dos cuentas de mano de obra que no seguían a la caja.** Salieron de preguntar
si pagar un operario podía duplicar algo. Se escribió un test por sospecha antes de afirmar
nada, y los dos fallaron.

- La **deuda de una persona se partía en dos filas**: en un trabajo la elegía de la lista y
  en otro tecleaba el mismo nombre, y agrupando por legajo a secas salía dos veces, con el
  mismo nombre en ambas y ninguna diciendo lo que realmente le debe. Ahora un nombre suelto
  que coincide con el de alguien de la lista cuenta como esa persona; dos fichas distintas
  con el mismo nombre **no** se juntan.
- **Lo pagado por línea miraba solo los egresos.** Una corrección se asienta al revés y
  lleva la misma línea anotada, así que corregir un pago para abajo dejaba la liquidación
  diciendo que el operario cobró más de lo que la caja dice que salió. Ahora se netea.
  *Todavía no se puede disparar desde la app —`CorrectAmount` no está cableado a ninguna
  pantalla—; se arregló porque es una trampa puesta para el día que se cablee.*
- Lo que **no** se encontró: pagar dos veces de un clic. Cada pago es un movimiento, el
  botón se apaga solo, y en pago parcial el importe se recarga con lo que falta.

`5da5cfe` · **Tapar los importes cuando hay alguien mirando.** Botón en la barra de arriba y
Ctrl+H. Está en Caja, en Trabajos terminados y en la tarjeta de Caja de Inicio.

- **Tapa solo los importes, no las pantallas.** El primer intento difuminaba zonas enteras y
  estaba mal por dos motivos: un importe borroso deja ver de cuántas cifras es, y se llevaba
  puesto lo que él quiere seguir mirando —qué trabajos cerró, de quién es cada uno—. Un modo
  que tapa todo no se usa. `PrivacyMaskConverter` cambia por puntos únicamente el texto que
  tiene un importe adentro: «Todo pagado» y «Sin operarios» pasan enteros, y en la lista de
  deudas queda el nombre y se va el número.
- **Se guarda entre sesiones** a propósito: el momento más descuidado es abrir la app con el
  cliente al lado. Se puede guardar sin riesgo porque lo tapado se lee como tapado —puntos,
  no un número cambiado—.
- El atajo va por `PreviewKeyDown` y no por `InputBindings`, por lo mismo que Esc. **Probado:
  por `InputBindings` no hacía nada adentro de Trabajos terminados**, porque el botón que
  abre esa pantalla ya no existe y el foco queda en el aire.

`d2effce` · **La actualización lista avisa donde se ve.** Ya bajaba sola y se instalaba al
cerrar, pero lo único que lo decía era un badge en la barra lateral y un texto adentro de
Configuración. Ahora sale también el aviso flotante.

`6ddd762` · **El guardián deja de ser un callejón sin salida.** Ver «Lo que falta».

---

## Barandas nuevas (por qué ya no falla en silencio)

WPF falla callado de tres formas, y las tres ahora tienen test:

1. **Pantalla invisible.** Cada vista arranca en `Opacity 0` y un trigger la muestra. Si se pierde, la pantalla se dibuja entera y no se ve nada — no falla al compilar, no tira excepción, no sale en el log. Un test recorre las diez pantallas y exige el trigger. *Verificado sacándolo a propósito.*
2. **Binding roto.** Un binding a una propiedad que no existe deja el valor por omisión y sigue. Un test escucha las trazas de WPF mientras dibuja las diez pantallas, cada una con su ViewModel. **Encontró uno al primer intento.**
3. **Lista vacía.** El estilo global de `ListViewItem` dibujaba las filas con un `GridViewRowPresenter`, que solo entiende columnas de un `GridView` e **ignora el `ItemTemplate`**: la lista quedaba con sus renglones y ni una letra. Acá no hay binding roto que rastrear —el binding está bien—, la pantalla no está invisible y el log no dice nada. Un test dibuja una lista con `ItemTemplate` y exige ver su contenido. *Verificado sacando el arreglo a propósito: dice «se dibujó: NADA».*

Además: **el saldo se calcula en un solo lugar** (`CashRegisterService.Signed`) y **se suma en memoria, nunca con `SUM()` de SQL** — `Amount` es `TEXT` y SQLite lo pasaría por punto flotante, devolviendo un número parecido y mal.

---

## Publicado — v2.0.0, el 2026-09-07

El número lo eligió Maximiliano: el salto de 1.9 a 2.0 es porque la caja dejó de ser una
registradora, que es un cambio de fondo y no una tanda de arreglos.

**Cada tag se autoinstala solo en la notebook del taller. Confirmar con Maximiliano antes
de empujarlo, siempre.**

### Cómo llega al taller

1. El tag dispara `.github/workflows/release.yml`: compila en Release, **corre la suite
   entera**, y recién ahí empaqueta con `vpk` y sube el release. Una versión con las pruebas
   en rojo no se publica — ese paso existe porque antes solo compilaba.
2. Al abrir la app, `App.StartUpdateCheckInBackground` consulta y **descarga sola** en
   segundo plano. Sin internet no pasa nada y la app abre igual.
3. Cuando terminó de bajar avisa: aviso flotante, badge en el menú, y el detalle en
   Configuración.
4. **Se instala sola al cerrar la app** (`ApplyPendingUpdateOnExit`). Él no aprieta nada.

### El ensayo del camino real (lo más importante de este día)

Maximiliano no podía abrir su copia instalada y preguntó si al carpintero le iba a pasar lo
mismo. **Se ensayó en vez de contestarlo de memoria**, y esa es la única prueba que vale:

Se puso el respaldo `carpinteria_20260905_173708.db` —**esquema v12**, el estado exacto del
taller— y se abrió la **1.9.1 instalada**, no el build de desarrollo. Abrió sin guardián,
encontró la 2.0.0, bajó el **delta** (un parche contra la 1.9.1, 454 KB, no los 78 MB), se
instaló al cerrar, y al reabrir migró sola `v12 → v15` con los datos intactos.

Lo que le pasaba a Maximiliano era de escritorio y no se repite en el taller: su base estaba
en v15 porque **el build de desarrollo comparte `Documents\MetroCarpinteria` con la copia
instalada**. El carpintero no tiene build de desarrollo. Ojo con esto al desarrollar: correr
el build de acá te migra la base que también usa tu copia instalada.

---

## La pausa a distancia (desde la v2.0.2)

La app lee al abrir un archivo de GitHub que dice si está pausada. Si lo está, muestra un
candado con «La aplicación está pausada» y no abre nada más. **Pausar y reactivar no necesita
publicar una versión.**

### Cómo se usa

`estado.json`, en la rama **`estado`** del repositorio, que no tiene otra cosa:

```json
{ "pausada": true, "mensaje": "No es una falla. …" }
```

- **Pausar o reactivar**: en GitHub, elegir la rama `estado`, abrir `estado.json`, el lápiz,
  cambiar `true` por `false` (o al revés) y Commit. GitHub tarda hasta 5 minutos en mostrarlo.
- **Vale recién en la próxima apertura.** Si la app está abierta sigue andando hasta que la
  cierre; y para reactivar tiene que cerrar el aviso y volver a abrir.
- **`mensaje` es público**, como todo el repositorio: ni teléfonos ni nombres. Sin mensaje, usa
  el que trae la app.
- **No borrar la rama ni el archivo para reactivar.** Eso se lee como «no pude preguntar» y la
  app que estaba pausada sigue pausada. Se reactiva con `false`.
- Alcanza a **todas** las copias instaladas, no solo a la del taller.

### Que no se esquive instalando otra versión

Lo pidió Maximiliano. Hay dos barandas:

- **De la v2.0.2 en adelante, todas la llevan.** Un test corta la publicación si alguien saca la
  consulta del arranque o la deja para después de abrir la base.
- **Los instaladores anteriores se ocultan al publicar** (último paso de `release.yml`). Pasan a
  borrador, no se borran: se ven y se vuelven a publicar desde GitHub, en Releases. A las copias
  instaladas no les cambia nada, porque buscan siempre en la última.

Lo que queda abierto: quien ya tenga guardado un instalador viejo lo puede usar. La v2.0.0 y la
v2.0.1 abren, pero con internet bajan solas la nueva y a la apertura siguiente quedan pausadas.
De la v1.2.0 a la v1.9.1 no abren: el guardián ve que la base es más nueva. La v1.1.0 no tiene
guardián, y es otro motivo para que no esté a mano.

### Lo que no se deduce del código

- **Sin internet vale lo último que se supo** (`estado-remoto.json`, en la carpeta de datos). Si
  nunca pudo preguntar, abre: el taller trabaja sin conexión y no puede quedar trabado por eso.
- **Un archivo mal escrito se ignora.** Ni pausa ni reactiva.
- **Espera 3 segundos como mucho.** Si la respuesta llega después, queda para la próxima.
- **Pausada no toca los datos**: se decide antes de `AppHost.Initialize()`, así que no abre la
  base, no migra y no respalda. El cartel dice «tus datos no se tocaron» y tiene que ser cierto.
- **Pausada sigue buscando actualizaciones.** Si no, un error en la pausa misma no se podría
  arreglar a distancia. Ensayado el 2026-12-29: una copia pausada encontró la v2.0.1, la bajó y
  se instaló al cerrar el aviso.
- **El camino del taller se ensayó el día que se publicó**: una v2.0.1 abrió normal, bajó la
  v2.0.2, se instaló al cerrar y a la apertura siguiente quedó pausada. Si la reabre en los
  primeros segundos después de cerrar, Velopack todavía está instalando y se la cierra: hay que
  abrirla de nuevo. Es así con cualquier actualización, no es de la pausa.
- **En Debug no pregunta**, para no dejar sin trabajar a quien la arregla. Para probarla ahí,
  la variable `METRO_ESTADO_URL` con la dirección del archivo.
- **Es un aviso, no un candado.** El código es público y los datos están en su máquina.
- **Sin acceso a los datos mientras dure**, por decisión de Maximiliano: se le ofreció un botón
  a los respaldos y un modo de solo lectura, y eligió solo el aviso.

---

## Lo que falta

### El guardián dejó de ser un callejón sin salida (publicado en la v2.0.1)

`6ddd762`:

Si la base es más nueva que el programa, `AppHost.Initialize()` tira antes de llegar a la
línea que busca actualizaciones. El cartel decía «actualizá antes de abrirla» y actualizar
era justo lo único que la app no podía hacer. Ahora esa ventana tiene «Actualizar ahora»:
consulta, baja, instala y reabre sola. Aparece **solo** en ese fallo —un problema de
permisos no se arregla actualizando— y se probó forzando el caso real: `PRAGMA user_version
= 99` sobre la base local, abrir la app, ver la ventana, y devolverla a 15.

Por el camino normal el carpintero no lo toca, y eso quedó probado en el ensayo de arriba. Es
una red por si una actualización se aplica a medias o queda dando vueltas una copia vieja.

### Lo único sin verificar

Que él **vea** el aviso de actualización. El camino técnico está probado de punta a punta,
pero el aviso de este salto lo dibuja la 1.9.1, que solo tiene el badge — el aviso flotante
va a estar recién de la próxima actualización en adelante. Vale preguntarle si lo notó.

### Opcional, si alguna vez hace falta

Ensayar con la base **del carpintero**. La app ya hace respaldo al cerrar (hasta 30 copias).
Cerrá la app antes de copiar (la base corre en modo WAL) y guardala en `.local/` —
**agregar `.local/` al `.gitignore` antes**, tiene nombres y teléfonos de sus clientes.

---

## Lo que se descartó, y por qué

Para no volver a proponerlo:

- **Partir el saldo en «en el banco» / «en el cajón».** Se implementó y se sacó: el taller no hace esa división, la plata es toda de uno. **Volvió dos veces** — quedó vivo en Inicio y en Reportes hasta `1c1c7a5`. Si aparece de nuevo, mirar el comentario de `CashOnHand`, que es de donde rebrotaba.
- **Una tarjeta de «revisá el saldo y confirmalo»** después de migrar. Se implementó y se sacó: era ceremonia, y repetía lo que el historial ya dice renglón por renglón.
- **Mostrar «Entró / Salió» al lado del saldo por medio.** Cuatro números para decir dos cosas, y dos de ellos dando igual sin explicación.
- **Registrar retroactivamente en Caja los pagos a operarios que él ya marcó.** Serían movimientos con fecha de hoy por plata que salió hace semanas.
- **Borrar los 16.000.** Si son un monto de apertura, borrarlos le descuadra el saldo real.

---

## Datos útiles

- **Base de pruebas local**: `Documentos\MetroCarpinteria\data\carpinteria.db`. Tiene datos de tecleo (`Casdasdasdasdasdasd`, `blabla`, `wwwwwmax`) — **no sirve para validar la migración de la caja**, no tiene historia real que contrastar.
- Respaldo previo a la v14: `Documentos\MetroCarpinteria\PRE_v14_*.db`.
- La base quedó con datos de prueba metidos el 2026-09-05: un egreso de $3.500 y una seña de $100.000.
- El 2026-09-06, probando la Parte A, el presupuesto `wwwww` (de `max`) quedó con precio
  **$ 45.000** donde antes decía «—». Se le borró el jornal para dejarlo como estaba, pero el
  total guardado no se limpia solo: el paso 2 avisa «falta el valor del jornal» y la barra de
  abajo sigue mostrando el importe. Es un rincón chico y viejo, nadie lo pidió.
- También del 2026-09-06, probando la liquidación: se le pagaron **$ 5.000 a Javier** por el
  trabajo `asdasdasd`. Es un egreso de caja de verdad, así que no se borra —se corrige, no se
  borra—; queda como el primer pago de mano de obra registrado.
- Y probando el material extra en ese mismo trabajo quedaron dos movimientos de stock del
  Tornillo, una salida de 2 u. y su devolución: se asignaron cobrándoselos al cliente y después
  se quitaron, para ver que el precio subía y volvía. El stock y el precio quedaron como
  estaban; los dos renglones del historial no, porque no se borran.
- **La copia instalada de Maximiliano vive en `%LOCALAPPDATA%\MetroCarpinteria`** y comparte
  la carpeta de datos con el build de desarrollo. Correr el build de acá **le migra la base
  que también usa su copia instalada**: es lo que el 2026-09-07 le dejó la instalada sin
  poder abrir, hasta que se actualizó a la 2.0.0.
- **Ver el esquema de un archivo**: `PRAGMA user_version`. Los respaldos de
  `Documentos\MetroCarpinteriaackups` van de v10 a v15; el último en v12 —el estado en que
  está el taller— es `carpinteria_20260905_173708.db`, y sirve para volver a ensayar una
  actualización desde cero.
- El plan de esta ronda está en `~/.claude/plans/eventual-baking-parrot.md`.
- **Correr todo**: `dotnet build -warnaserror` y después `dotnet run --no-build` en `tests\MetroCarpinteria.SmokeTest`.
- **Correr lo mismo que corre la publicación**: `dotnet build MetroCarpinteria.sln -c Release
  --nologo -warnaserror` y `dotnet run --project tests/MetroCarpinteria.SmokeTest -c Release
  --no-build`. Conviene antes de empujar un tag: si eso falla, la publicación se corta a
  mitad de camino.
- **Abrir la app**: `src\MetroCarpinteria.App\bin\Debug\net8.0-windows\MetroCarpinteria.exe`. Cerrarla antes de recompilar o el build falla por archivo bloqueado.
- El plan completo original está en `~/.claude/plans/fijate-esto-me-dijo-jaunty-penguin.md`.
