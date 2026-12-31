# Zona Cero: Renacer. Documento de diseño

Juego de gestión y construcción de colonias con progresión incremental, para PC (Steam). El jugador dirige una expedición que recupera una zona contaminada, sector a sector, hasta contener el reactor averiado.

**Fantasía central:** ver cómo un mapa gris y muerto se vuelve verde y habitado gracias a mis decisiones.
**Tono:** serio, esperanzador y respetuoso. Sin zombis, mutantes ni burlas de la tragedia.

> Los números de este documento describen el diseño. **La fuente de verdad son los archivos de `game/data/`**, y los tests comprueban las fórmulas.

## 1. Estado

| Fase | Contenido | Estado |
|---|---|---|
| 0 | Diseño y arquitectura | Hecha |
| 1 | Prototipo jugable del sector 1 | Hecha |
| 1b | Cambios pedidos tras probarlo: especialidades, minas, medicina, agua, repuestos, lluvia, mapa grande, interiores | Hecha |
| 1c | Llegada en helicóptero, caja de suministros, seis edificios, enfermedades, radiación, estabilidad, refuerzos y saqueadores | Hecha |
| 1d | Tres dificultades e inicio desde cero, sin refugio | Hecha |
| 1e | Día y noche, viento en km/h, turbinas, recolector, cables, interiores editables, pasillos continuos, pantalla más limpia y unidades | Hecha |
| 1f | Tutorial opcional, misiones que llegan con la base en pie, precios más bajos y alerta general | Hecha |
| 1g | El Estado: hitos, puntos, helicópteros de suministros y recetas de edificios avanzados | Hecha |
| 1h | Puesto minero, extracción por unidades con barra de progreso y animaciones propias de cada oficio. Edificios que se giran, constructores repartidos y postes en las esquinas | Hecha, pendiente de tu prueba |
| 1i | Malnutrición a los 30 días sin carne y cura en la enfermería, científicos bajo techo en sus ratos libres, cordilleras que obligan a crecer por los pasos y minas excavadas desde un puesto minero | Hecha |
| 1j | Montañas distintas en cada partida y bomba de oxígeno imprescindible, con su paso en el tutorial | Hecha |
| 1k | Vetas que se agotan, estación de distribución, ríos y pantanos con puentes y agua potabilizada, y vertederos de bidones enterrados | Hecha, pendiente de probar |
| 2 | Incremental: mejoras, investigación, hitos, automatización, progreso cerrado | Sin empezar |
| 3 | Colonia: moral, relaciones, más eventos (roles, medicina, mantenimiento y lluvia ya están en la 1b) | Sin empezar |
| 4 | Sectores 2 a 7 y contención del reactor | Sin empezar |
| 5 | Prestigio, Steam, opciones, mando, exportación final | Sin empezar |

## 2. Arquitectura

```
src/ZonaCero.Sim          Reglas del juego. C# puro, no conoce a Godot.
tests/ZonaCero.Sim.Tests  Tests xUnit de las reglas.
game/                     Proyecto de Godot: gráficos, entrada, sonido e interfaz.
  data/                   Balance, edificios, sectores, objetivos, hitos, suministros y nombres (JSON).
  locale/                 Textos (un archivo .po por idioma).
  scripts/Platform/       IPlatformService: la única puerta hacia Steam.
```

**Reglas**

1. La simulación avanza en ticks fijos de 0,1 s. x2 y x4 ejecutan más ticks, no ticks más largos, así que el resultado es el mismo.
2. Es determinista: misma semilla y mismas órdenes en los mismos ticks dan la misma partida, bit a bit. El azar sale de un generador propio (`Rng`) cuyo estado se guarda.
3. El jugador actúa solo mediante métodos de `Simulation` (`Place`, `OrderSurvey`, `MarkForCleaning`, `LayCable`, `Furnish`, `OpenCrate`, `RequestReinforcements`, `RequestSupplies`, `BuyBlueprint`...). Si algo no se puede, devuelven el motivo (`Refusal`) y la interfaz lo traduce.
4. Lo que pasa se comunica con `SimEvent`. La presentación lee el estado, nunca lo modifica.
5. No hay números de balance en el código. Los JSON se validan al cargar y un nombre mal escrito es un error, no un silencio.

**Orden de un tick:** viento, polvo y vegetación (cada 1 s) → dosis de cada celda (cada 0,5 s) → energía, producción y desgaste → científicos y su salud → mediciones → lluvia, fugas, vuelos, saqueadores, estabilidad, objetivos y alertas.

## 3. Radiación

El mapa es una cuadrícula. Cada celda guarda su contaminación del suelo.

```
dosis = max(0, suelo + Σ fuentes + polvo × 40 − blindaje)
fuente a distancia d = intensidad / (1 + (d / 2)²)      (por debajo de 0,5 se ignora)
```

| Nivel | µSv/h | Símbolo | Se puede construir | Oxígeno del traje |
|---|---|---|---|---|
| Segura | < 2 | ✓ | Todo | 480 s |
| Precaución | 2 a 10 | ! | Todo menos lo que se habita o cultiva | 240 s |
| Peligrosa | 10 a 50 | !! | Pasillos, almacén de residuos, pinos y bermas | 60 s |
| Letal | ≥ 50 | ✕ | Nada | No entran a trabajar |

Los valores están adaptados al juego y no pretenden ser reales.

- **Fuentes:** focos enterrados y almacenes de residuos (más cuanto más llenos).
- **Blindaje:** las bermas protegen las celdas vecinas; los edificios y pasillos, a quien está dentro.
- **Zona recuperada:** porcentaje de celdas con el suelo por debajo de 1. Se pierde si vuelve a pasar de 2; ese margen evita parpadeos.

**Polvo y viento.** Cada segundo:

```
levantado  = suelo × 0,00005 × viento × (1 − fijación)
fijación   = 1 − (1 − 0,6 × vegetación) × (1 − pinos)       (máximo 0,95)
depositado = polvo × 0,1 × (1 + fijación)
```

La contaminación no se crea ni desaparece: solo se mueve o sale por el borde del mapa (hay un test que lo comprueba). Sin tormentas es una presión lenta: una celda limpia junto a terreno sucio aguanta más de 20 minutos. Las tormentas (fase 3) multiplicarán lo levantado.

**Limpieza.** Contaminación retirada × 0,012 = residuos. Bajo el suelo de un foco está el fragmento, unas 6,7 veces más duro. Cada celda paga chatarra una sola vez.

**Residuos.** Si se supera la capacidad, un 2 % por segundo del exceso vuelve al suelo alrededor de los almacenes. Los descontaminadores paran al 95 %.

**Lluvia radiactiva.** La primera cae a los 8 min y después cada 6 a 11 min. Avisa 30 s antes y dura 50 s: suma 6 µSv/h al aire libre, ensucia un poco el suelo y desgasta los equipos eléctricos. Quien se moja puede resfriarse.

## 4. Economía

**Recursos:** energía, agua, comida, carne de laboratorio, chatarra, mineral, circonio, micelio, repuestos, armas, plantas medicinales, suministros médicos, agua sin tratar, contenedores blindados y residuos.

**Unidades.** Lo que se produce o se gasta se escribe siempre con su medida: potencia en kW, energía guardada en kWh, agua en L, el resto en kg o unidades, y por minuto real lo que no es energía. Una hora del juego son 20 s, así que 3 kW gastan 9 kWh por minuto real.

- **Circonio** (en lugar de "metal"): sale del mineral de las minas. Es un metal real que se usa junto a la radiación porque la soporta bien, así que encaja con el tema.
- **Micelio prensado** (en lugar de "bioplástico"): hongo cultivado y prensado en paneles ligeros y aislantes. Es un material real de construcción.
- Los nombres viven solo en `es.po`: cambiarlos no toca código.

`coste = base × crecimiento^cantidad`, redondeado hacia arriba. El crecimiento se queda en el mínimo del encargo (1,10; la fábrica, 1,12) y las bases son bajas: **se tiene que poder crecer sin una sola recompensa**. Lo comprueban los tests, que juegan con todas las recompensas quitadas.

| Edificio | Sección | Celdas | Coste base | Crec. | Obra | Produce | Consume | Otros |
|---|---|---|---|---|---|---|---|---|
| Caja de suministros | Comunes | 2×2 |  |  |  |  |  | se abre una vez; abierta guarda un poco de todo |
| Mina | Extracción y almacén | 3×3 |  |  | 60 s |  |  | no se construye: la abren los mineros de un puesto en una montaña; hasta 4 mineros |
| Puesto minero | Extracción y almacén | 3×2 | 16 chatarra | 1,1 | 25 s |  |  | solo mineros; a 4 celdas o menos de una montaña; elige y abre ahí la entrada de una mina; no necesita energía ni conexión |
| Panel solar | Energía y servicios | 3×3 | 24 chatarra | 1,1 | 30 s | 14 kW |  | solo de día; se desgasta; se une sola con un cable |
| Turbina eólica | Energía y servicios | 2×2 | 28 chatarra, 4 circonio | 1,1 | 35 s | 12 kW |  | según el viento; se desgasta; se une sola con un cable |
| Recolector de energía | Energía y servicios | 2×2 | 18 chatarra, 3 circonio | 1,1 | 30 s |  |  | guarda 200 kWh; se une sola con un cable |
| Extractor de agua | Energía y servicios | 3×3 | 20 chatarra, 8 circonio | 1,1 | 40 s | 9 agua | 5 kW | se desgasta; se une sola con un cable |
| Tanque de agua | Energía y servicios | 2×2 | 15 chatarra, 5 circonio | 1,1 | 25 s |  |  | guarda 80 agua; se une sola con un cable |
| Estación de distribución | Energía y servicios | 3×3 | 40 chatarra, 12 circonio | 1,1 | 45 s |  | 3 kW | lleva la energía y el agua enteras a 25 celdas; se desgasta; se une sola con un cable |
| Toma de río | Energía y servicios | 3×3 | 26 chatarra, 10 circonio | 1,1 | 45 s | 55 agua sin tratar | 5 kW | en la orilla de un río, se orienta sola; guarda 40; se desgasta; se une sola con un cable |
| Planta potabilizadora | Energía y servicios | 5×5, 7×5, 7×7 | 34 chatarra, 14 circonio, 5 micelio | 1,12 | 55 s |  |  | se amuebla con destiladores; guarda 60 agua sin tratar y 60 agua; se une sola con un cable |
| Almacén de residuos | Energía y servicios | 3×3 | 18 chatarra, 3 circonio | 1,1 | 30 s |  |  | guarda 60 residuos; se une sola con un cable |
| Compactador | Energía y servicios | 3×3 | 30 chatarra, 10 circonio | 1,1 | 45 s |  | 10 residuos, 5 kW | se desgasta; se une sola con un cable |
| Bomba de oxígeno puro | Energía y servicios | 3×3 | 22 chatarra, 8 circonio | 1,1 | 40 s |  | 5 kW, 2 agua | oxígeno puro para 25 científicos; imprescindible; se desgasta; se une sola con un cable |
| Cantina | Comunes | 5×5, 7×5, 7×7 | 25 chatarra, 8 circonio, 5 micelio | 1,1 | 45 s |  |  | viene con 3 × mesa para 4 |
| Dormitorios | Comunes | 5×5, 7×5, 7×7 | 28 chatarra, 10 circonio, 5 micelio | 1,1 | 50 s |  |  | viene con 3 × litera |
| Cúpula botánica | Comunes | 5×5, 7×5, 9×7 | 24 chatarra, 8 circonio | 1,1 | 50 s |  |  | viene con 2 × rabanitos, 2 × papa; guarda 20 plantas med. |
| Taller de recursos | Comunes | 5×5, 7×5, 7×7 | 30 chatarra | 1,1 | 50 s |  |  | viene con 1 × horno de fundición, 1 × tanque de micelio; guarda 40 mineral |
| Fábrica | Comunes | 6×5, 8×5, 8×7 | 38 chatarra, 15 circonio | 1,12 | 60 s |  |  | viene con 1 × máquina de repuestos |
| Enfermería | Comunes | 5×4, 6×5, 8×5 | 25 chatarra, 8 circonio, 5 micelio | 1,1 | 45 s |  |  | viene con 4 × camilla, 1 × armario médico |
| Exclusa | Comunes | 2×2 | 12 chatarra, 4 circonio | 1,1 | 20 s |  | 2 kW | recarga los trajes 5 veces más rápido |
| Laboratorio | Comunes | 5×5, 7×5, 7×7 | 30 chatarra, 12 circonio, 5 micelio | 1,1 | 50 s |  |  | viene con 1 × cultivador de carne; guarda 30 carne, 20 plantas med. |
| Centro de seguridad | Comunes | 5×4, 6×5, 8×5 | 28 chatarra, 10 circonio, 5 micelio | 1,1 | 50 s |  |  | viene con 1 × terminal de cámaras; guarda 8 armas |
| Pista de aterrizaje | Comunes | 5×5 | 30 chatarra, 8 circonio | 1,1 | 45 s |  |  | refuerzos; se une sola con un cable |
| Desguace | Extracción y almacén | 4×4 | 22 chatarra | 1,1 | 40 s | 12 chatarra | 3 kW | 1 técnico; se une sola con un cable |
| Depósito | Extracción y almacén | 3×3 | 20 chatarra, 5 circonio | 1,1 | 35 s |  |  | guarda 60 kWh, 60 comida, 200 chatarra, 100 mineral, 150 circonio, 100 micelio, 30 repuestos, 20 sum. médicos, 40 carne, 10 armas, 60 plantas med.; se une sola con un cable |
| Pasillo sellado | Terreno y pasillos | 1×1 | 1 chatarra | 1 | 1 s |  |  | conecta y lleva energía |
| Puente | Terreno y pasillos | 2 × el ancho del agua | 5 chatarra por celda de largo | 1 | 40 s |  |  | de orilla a orilla, hasta 18 celdas |
| Pino | Terreno y pasillos | 1×1 | 2 chatarra, 1 agua | 1 | 3 s |  |  | fija el polvo |
| Berma de tierra | Terreno y pasillos | 1×1 | 4 chatarra | 1 | 6 s |  |  | blindaje alrededor |

Los diez edificios avanzados están en la sección 12.

Varios tamaños: el primero es el normal; los otros cuestan en proporción a su superficie.

### Interiores

Los edificios comunes se amueblan por dentro (F, o «Amueblar» en su panel). El interior es una cuadrícula de 1 m: 2 casillas por celda, menos las paredes. Cada pieza se coloca, gira, mueve, apaga o quita (devuelve la mitad). Camas, asientos, camillas, máquinas y cultivos son piezas: el edificio vacío no hace nada. La exclusa y la pista no se amueblan.

| Pieza | Dónde | Casillas | Coste | Produce/min | Consume/min | Otros |
|---|---|---|---|---|---|---|
| Litera | Dormitorios | 1×2 | 7 chatarra, 2 circonio, 2 micelio |  |  | 2 camas |
| Cama individual | Dormitorios | 1×2 | 5 chatarra, 2 micelio |  |  | 1 cama; comodidad para 1 |
| Mesa para 2 | Cantina | 3×1 | 4 chatarra |  |  | 2 asientos |
| Mesa para 4 | Cantina | 3×2 | 6 chatarra |  |  | 4 asientos |
| Preparador de raciones | Cantina | 2×2 | 22 chatarra, 9 circonio | 2,5 comida | 1,5 agua, 0,4 micelio, 3 kW |  |
| Fuente de agua | Cantina | 1×1 | 6 chatarra, 2 circonio |  | 0,1 agua, 0,5 kW | comodidad para 6 |
| Televisor | Cantina, Dormitorios | 2×1 | 9 chatarra, 4 circonio |  | 1 kW | comodidad para 12 |
| Rabanitos | Cúpula botánica | 3×1 | 5 chatarra, 1 circonio | 1,8 comida | 0,6 agua, 1 kW | 20 % del tiempo de un botánico; cosecha cada 45 s |
| Acelga | Cúpula botánica | 3×1 | 5 chatarra, 1 circonio | 2,1 comida | 0,7 agua, 1 kW | 25 % del tiempo de un botánico; cosecha cada 75 s |
| Papa | Cúpula botánica | 3×1 | 6 chatarra, 2 circonio | 2,4 comida | 0,6 agua, 1 kW | 15 % del tiempo de un botánico; cosecha cada 200 s |
| Tomate | Cúpula botánica | 3×1 | 7 chatarra, 2 circonio | 3,2 comida | 0,9 agua, 1 kW | 40 % del tiempo de un botánico; cosecha cada 160 s |
| Plantas medicinales | Cúpula botánica | 3×1 | 6 chatarra, 2 circonio | 1,2 plantas med. | 0,5 agua, 1 kW | 25 % del tiempo de un botánico; cosecha cada 120 s |
| Horno de fundición | Taller de recursos | 2×2 | 19 chatarra | 6 circonio | 7,5 mineral, 5 kW | 1 técnico |
| Tanque de micelio | Taller de recursos | 2×2 | 16 chatarra, 3 circonio | 3,5 micelio | 1 comida, 2 agua, 4 kW | 1 técnico |
| Máquina de repuestos | Fábrica | 3×2 | 22 chatarra, 6 circonio | 2,2 repuestos | 2 circonio, 1 micelio, 5 kW | 1 técnico |
| Máquina de armas | Fábrica | 3×2 | 22 chatarra, 9 circonio | 1 armas | 3 circonio, 0,8 micelio, 5 kW | 1 técnico |
| Prensa de contenedores | Fábrica | 3×2 | 22 chatarra, 8 circonio | 2 contenedores | 5 circonio, 8 chatarra, 5 kW | 1 técnico |
| Destilador de agua | Planta potabilizadora | 3×2 | 24 chatarra, 12 circonio | 22 agua, 0,8 residuos | 26 agua sin tratar, 9 kW | 1 técnico |
| Camilla | Enfermería | 1×2 | 6 chatarra, 2 micelio |  |  | 1 paciente |
| Armario médico | Enfermería | 2×1 | 7 chatarra, 2 circonio |  |  | guarda 20 sum. médicos |
| Cultivador de carne | Laboratorio | 2×2 | 25 chatarra, 9 circonio | 2,5 carne | 1 micelio, 2 agua, 5 kW | 1 botánico |
| Mesa de preparación | Laboratorio | 3×2 | 22 chatarra, 7 circonio | 1,5 sum. médicos | 1,5 plantas med., 1 micelio, 1 agua, 3 kW | 1 médico |
| Terminal de cámaras | Centro de seguridad | 3×1 | 16 chatarra, 5 circonio |  | 1 kW | 2 guardias; vigilancia |
| Terminal de radio | Centro de seguridad | 2×1 | 19 chatarra, 7 circonio |  | 1 kW | vuelos un 40 % más cortos |

- **Cultivos.** Lo que producen es el promedio: la cosecha llega entera al final del ciclo. Rabanitos y acelga dan pronto; la papa es lenta y casi no pide cuidados; el tomate rinde más y da más trabajo. Un botánico atiende varias bancadas hasta llenar su tiempo.
- **Preparador de raciones.** Es una máquina propia (agua y micelio), no una expendedora, para no parecerse a Planetbase.
- **Suministros médicos.** Se siembran plantas medicinales en la cúpula y un médico las prepara en el laboratorio con micelio.

### Energía, sol y viento

- **Un día dura 8 minutos** a velocidad normal: 5 de luz (de 6 a 21 h) y 3 de noche. Es largo para poder planificar y corto para que la noche no aburra. Se empieza a las 8.
- **Panel solar:** 14 kW × altura del sol × 1,4 (tope 100 %); con lluvia, al 40 %. De noche, nada.
- **Turbina eólica:** 12 kW × (viento − 10) / 35, con el viento en km/h: arranca a 10 y llega al máximo a 45. El viento cambia cada 1 a 2 minutos, entre 3 y 60 km/h, y es el mismo que arrastra el polvo.
- **Recolector de energía:** guarda 200 kWh de lo que sobra. Una alerta avisa antes de la noche si lo guardado no alcanza.
- La barra de abajo a la derecha dice el rendimiento del sol y del viento, y al pasar el puntero, cuántos kW da cada uno y cuál conviene.

### Cables

Los edificios de servicios, los de extracción y la pista ya no tienen que tocarse: al construirlos aparte se tiende solo un cable al edificio más cercano de la base, y su coste se ve antes. Con la herramienta Cable (K) se unen dos edificios cualesquiera, hasta 30 celdas de distancia, por 0,5 de chatarra cada celda. Pulsar otra vez la misma pareja lo retira. Un cable conecta igual que un pasillo, pero no protege a quien camina.

### Reglas

- **Equipos eléctricos:** los paneles, las turbinas, el extractor, el compactador y la bomba de oxígeno pierden estado con el tiempo, con la dosis y con la lluvia. Por debajo del 65 % un técnico los repara con 1 repuesto; por debajo del 50 % rinden menos y al 0 % se paran. Los que dan energía o agua nunca bajan del 40 %: siempre se puede fabricar el repuesto que los arregla.
- **Primero las personas:** las máquinas no tocan el último minuto de agua y de comida que necesitan los científicos, y las cúpulas tienen preferencia sobre las demás. Al llegar a esa reserva salta la alerta.
- **Red de la base:** los edificios que se tocan o se unen con pasillos o cables forman un grupo. El más grande es la base y solo él funciona. No hay un edificio central.
- **Agua:** el extractor la saca y el tanque la guarda. Son edificios separados.
- **Excepción:** pasillos, pinos y bermas no encarecen. Se colocan por decenas y subir su precio castigaría construir bien.
- **Energía:** si falta, todos los edificios bajan de rendimiento por igual; nada se apaga de golpe.
- **Sin callejones sin salida:** el taller, el desguace, el panel solar, el puesto minero y el pasillo solo cuestan chatarra, y la caja no se puede reciclar mientras sea el único almacén de algo. Siempre se puede volver a empezar limpiando.
- **Abrir una mina:** al colocar un puesto minero al pie de una montaña se elige el tramo de roca de 3×3 más cercano con salida a pie, y se marca antes de confirmar. Al terminar el puesto, la roca cede y solo los mineros abren la entrada (60 s de trabajo). Entre dos minas quedan al menos 8 celdas. Si se demuele el puesto, la mina queda abierta y otro puesto la retoma; si aún no se había abierto, la montaña queda como estaba.
- **Minas:** solo se trabajan desde un puesto minero terminado, uno por mina. Cada minero que está dentro saca unidades de una en una, 4 s cada una si está en forma; con 8 las lleva a la base. Si tiene que irse a mitad de una unidad, la retoma al volver.
- **Girar:** al colocar, T (o el botón del menú) da un cuarto de vuelta al edificio. Cambian las celdas que ocupa, el lado de la puerta y los muebles con los que viene; el precio y lo que produce, no. Pasillos, pinos y bermas no se giran: ocupan una celda y son iguales por todos lados.
- **Demoler** devuelve el 50 %, o todo si la obra no estaba terminada.

## 5. Científicos

Cada científico tiene una especialidad fija, que se reconoce por el color del traje y por su icono.

| Especialidad | Trabajo |
|---|---|
| Técnico | Construye al doble de velocidad, atiende talleres, fábrica y desguace, y repara |
| Dosimetrista | Mide bloques de 9 × 9 celdas. Hasta 4 por bloque; cada uno que se suma acelera a todos un 25 % |
| Descontaminador | Limpia lo marcado y extrae focos |
| Botánico | Cultiva en las cúpulas y en el laboratorio |
| Minero | Entra en la mina desde su puesto, saca mineral y lo lleva a la base. 5 % de riesgo por minuto de romperse un hueso |
| Médico | Cura a heridos y enfermos, y fabrica suministros |
| Seguridad | Vigila desde el centro de seguridad |

- La dificultad decide cuántos llegan. Es lo único que cambia entre ellas:

| Dificultad | Total | Técnico | Dosimetrista | Descontaminador | Botánico | Minero | Médico |
|---|---|---|---|---|---|---|---|
| Fácil | 10 | 3 | 2 | 2 | 1 | 1 | 1 |
| Normal | 8 | 2 | 1 | 2 | 1 | 1 | 1 |
| Difícil | 6 | 1 | 1 | 1 | 1 | 1 | 1 |

- Quien no tiene tarea propia ayuda a construir. Los técnicos siguen las prioridades del jugador (reparar, construir, operar; de 0 a 3).
- **Si falta por completo una especialidad**, los técnicos la cubren a medio ritmo. Así, perder al único médico no condena la partida.

### Estadísticas

| Estadística | Regla |
|---|---|
| Salud | Baja con hambre, sed y enfermedades; sube 6/min si no hay ninguna |
| Hidratación | 0,7 de agua/min. Sin agua se agota en 3 min y después baja la salud |
| Alimentación | Van a comer 2 raciones cada 4 min, en la cantina (gasta un 20 % menos) o en el campamento |
| Días sin carne | A los 30 seguidos aparece la malnutrición; a los 25 avisa el juego. Una comida con su ración de carne (0,4) vuelve a empezar la cuenta |
| Descanso | Unos 10 min despiertos, 1 min de sueño. Sin cama, el doble |
| Oxígeno del traje | Se gasta fuera según el nivel de radiación (sección 3). Se recarga en 25 s a cubierto, 5 s en una exclusa, 50 s en el campamento. **Sin bomba de oxígeno**, a cubierto solo llega al 25 % y va cinco veces más lento; con menos bombas de las que hacen falta, algo intermedio |
| Radiación | De 0 a 100 %. Ver abajo |

**Radiación acumulada.** Fuera sube despacio (0,8 %/min por el aire, menos cuanto más recuperada está la zona) y además según la celda: 0,0075 % por segundo y µSv/h. A cubierto baja 2 %/min, y hasta 8 %/min con oxígeno puro para todos.

| Radiación | Efecto |
|---|---|
| 25 % | Rinde menos |
| 40 % | Riesgo de infecciones si está fuera |
| 60 % | El centro de seguridad obliga a entrar |
| 90 % | Se retira por su cuenta |
| 100 % | Síndrome agudo por radiación |

### Enfermedades

| Enfermedad | Causa | Efecto | Cura |
|---|---|---|---|
| Resfriado | Lluvia o cansancio | Rinde un 70 % | Sola en 5 min |
| Esguince | Trabajar fuera | En cama | Sola, 2,5 min en cama |
| Hueso quebrado | Accidente en la mina | En cama, pierde salud | Médico y 1 suministro |
| Malnutrición | 30 días seguidos sin comer carne de laboratorio | Rinde un 60 %, baja la salud hasta 30 | Espera al médico en una cama de la enfermería. Médico y 1 suministro |
| Infección pulmonar | Mucho tiempo fuera con más de 40 % de radiación | En cama, pierde salud | Médico y 1 suministro, u oxígeno puro (5 min en cama) |
| Infección cutánea | Igual | En cama, baja la salud hasta 20 | Igual |
| Síndrome agudo por radiación | 100 % de radiación | En cama, mortal en unos 25 min | Médico y **3 suministros**; después, **2 días completos** en cama |

En la enfermería la cura dura la mitad. Un día dura 8 minutos a velocidad normal; la noche se ve.

### Estabilidad

De 0 a 100. Se acerca 12 puntos por minuto a lo que merece la situación: suma de nueve factores, cada uno de 0 a 1 por su peso.

| Agua | Comida | Salud | Energía | Radiación | Equipos | Camas | Medicinas | Comodidad |
|---|---|---|---|---|---|---|---|---|
| 18 | 18 | 20 | 8 | 12 | 6 | 5 | 5 | 8 |

Las reservas de agua y comida puntúan completas con 3 minutos de consumo. La comodidad compara la que dan televisores, fuentes y camas individuales con la gente que hay. Una muerte resta 20 y un robo 12; esa marca se borra a 2 por minuto.

| Mala | Inestable | Regular | Buena | Excelente |
|---|---|---|---|---|
| 0 a 24 | 25 a 44 | 45 a 64 | 65 a 84 | 85 a 100 |

### Refuerzos

La pista de aterrizaje es la única forma de sumar gente. El jugador elige cuántos de cada especialidad: 4 plazas con estabilidad «Buena», 6 con «Excelente». Hacen falta camas, 6 de agua y 5 de comida por persona pedida. El vuelo tarda 45 s y hay 150 s de espera entre vuelos. La reserva no depende de cuántos viven ya en la base: si dependiera, una colonia con poca comida no podría pedir botánicos. Una terminal de radio encendida en el centro de seguridad acorta el vuelo un 40 %. En el panel de la pista se elige qué helicópteros acepta: científicos, suministros del Estado (sección 12) o ambos.

### Saqueadores

Desde el minuto 30, cada 10 a 16 min se acerca un grupo de 2 a 8 personas (más cuanto mayor es la colonia). No atacan a nadie: si llegan, se llevan el 25 % de la comida, la chatarra, las medicinas y los repuestos, o el 10 % con los almacenes cerrados por la alerta. Un guardia armado por cada 3 saqueadores basta para que den la vuelta, sin disparar. Cada vez se gasta media arma por guardia necesario.

### Alerta general

Llega con el primer centro de seguridad, que la presenta con una ventana. Se da con las teclas 1 a 4 o con sus botones; repetir la tecla la quita.

| Tecla | Alerta | Peligro | Qué hacen |
|---|---|---|---|
| 1 | Sin alerta |  | Vuelven al trabajo |
| 2 | Amarilla | Lluvia radiactiva | Quien está fuera corre a cubierto; dentro se sigue trabajando |
| 3 | Naranja | Saqueadores | Todos a cubierto, los guardias a su puesto y los almacenes con llave |
| 4 | Roja | Radiación en los cuerpos | Todos paran y se quedan dentro hasta bajar del 30 % |

- Corren 1,7 veces más rápido que andando y dejan lo que tengan entre manos.
- El botón que pide el peligro actual late, y los avisos de lluvia y saqueadores dicen qué tecla pulsar.
- Se levanta sola cuando pasa el peligro por el que se dio. Si se da sin peligro, dura hasta quitarla.
- Quien esté a punto de desfallecer de hambre puede salir a comer: una alerta larga no mata.
- Cada nivel tiene su color, su icono, su texto y su ritmo de sirena. La sirena suena 6 segundos y calla; el cartel sigue. Mientras dura hay un faro encendido en el centro de seguridad.

## 6. Sector 1: Puesto avanzado

**Llegada.** Una cinemática dentro del propio mapa: el helicóptero militar entra, los científicos bajan por la escalera, deja la caja colgada de un cable y se va. La carga cuelga de un cable siempre tenso: se queda un poco atrás cuando el helicóptero frena y se mece despacio, nunca más de unos 7 grados (lo comprueba la partida de prueba). La escalera es una cuerda con peso; el cálculo es siempre el mismo, así que saltar o repetir la escena no la cambia. La simulación espera a que termine. Se puede saltar con Espacio, Esc o el botón, y solo se ve al empezar una partida.

**Caja de suministros:** 40 agua, 36 comida, 225 chatarra, 90 circonio, 30 micelio, 4 repuestos y 10 suministros médicos. Alcanza para todo lo esencial (panel, extractor, bomba de oxígeno, cúpula, dormitorios, taller y pista) con un pequeño margen; lo demás hay que producirlo. Hasta abrirla solo hay 20 de energía, 10 de agua y 9 de comida.

**Empezar de cero.** No hay ningún edificio. El suelo donde aterrizan está sucio (precaución, unos 3 µSv/h), con escombros y árboles secos, y solo se conocen 10 celdas alrededor. La cúpula y los dormitorios piden terreno seguro, así que primero hay que limpiar.

**Campamento.** Mientras no haya base, comen, duermen y recargan el traje junto a la caja, peor que a cubierto: descansan a la mitad de velocidad y la radiación del cuerpo no baja. En cuanto hay un edificio con espacio duermen en su suelo, y en cuanto hay camas, en ellas.

120 × 120 celdas (240 × 240 m) generadas con semilla. La contaminación crece con la distancia al campamento (`3 + 0,2 × distancia`, ±45 % de ruido). También hay 8 focos con intensidad de 18 a 48, además de escombros con chatarra y árboles secos que reviven al limpiar.

**Montañas.** Cada partida sortea una de estas seis formas de repartirlas (`sectors.json`) y las levanta al azar hasta ocupar su parte del mapa, entre el 20 y el 42 %:

| Forma | Qué sale |
|---|---|
| Cordilleras | Largas y sinuosas, con algún paso |
| Cañones | Cordilleras paralelas con valles largos entre ellas |
| Macizos | Pocas montañas, grandes y redondeadas |
| Muralla | Casi todo a un lado del campamento; el otro queda abierto |
| Laberinto | Muchas crestas cortas y curvas |
| Peñascos | Muchas rocas sueltas y mucho espacio entre ellas |

Solo se garantiza lo necesario para jugar: el solar del tutorial libre, entre el 60 y el 94 % de terreno abierto a menos de 27 celdas del campamento (sitio para empezar y roca para la primera mina) y paso por el borde oeste. Si un mapa no cumple, se levanta otro.

Las montañas no se cruzan ni se construye encima, y no cuentan en el porcentaje recuperado. El generador garantiza que se pueda llegar a pie a toda celda libre, o con un puente si hay agua de por medio.

**Vetas.** Cada mina tiene el mineral de la montaña que la rodea: 10 kg por celda de roca a menos de 9 celdas de la entrada, con un mínimo de 150. Se lee al colocar el puesto. Lo que ya ocupa otra mina, agotada o no, no cuenta dos veces. Avisa al quedar el 20 %. Agotada, la entrada se tapia y el puesto se recoge devolviendo todo lo que costó.

**Red a distancia.** El campamento da servicio completo en 18 celdas. Más lejos, energía y agua llegan un 2 % peor por celda, hasta perder el 60 %, y las máquinas rinden en esa proporción. Una **estación de distribución** da servicio completo en 25 celdas. Si su zona toca la de otra o la del campamento, no pierde nada; si queda un hueco, pierde un 2 % por cada celda de hueco. Al colocarla se dibujan los alcances, y al colocar cualquier otra máquina se lee lo que le llegaría.

**Ríos y pantanos.** Cada mapa tiene un río que lo cruza y algunos pantanos, distintos en cada partida. No se cruzan ni se construye encima, pero siempre hay sitio y un foco de radiación al alcance sin puentes.
- **Puente:** se apunta al agua y va solo de orilla a orilla; T lo cruza en el otro sentido. No se puede quitar mientras haga falta para volver.
- **Agua del río:** la toma da agua sin tratar, que no se bebe. Un destilador dentro de la planta potabilizadora la convierte en agua potable, más del doble que un extractor, a cambio de energía, un técnico y residuos. El agua de los pantanos no sirve.

**Vertederos ocultos.** De 3 a 5 zonas con 6 a 10 bidones enterrados cada una. No se ven hasta que un dosimetrista las mide. Cada bidón irradia poco, pero juntos pesan, y no se puede construir encima.
- El descontaminador lo desentierra (14 s), lo mete en un contenedor blindado y lo lleva al almacén: 6 kg de residuos por bidón.
- Sin contenedores no se empieza ninguno, y una alerta lo dice.
- La lluvia ensucia el suelo alrededor de los que siguen enterrados.

**Tutorial (se elige al empezar, junto a la dificultad).** Una ficha con un paso cada vez: abrir la caja, medir el terreno marcado con estacas (18 × 18 celdas), limpiarlo y levantar energía, agua, oxígeno, comida, dormitorios, taller y pista. «Enséñame dónde» lleva la cámara y prepara la herramienta. Los pasos cuentan aunque se hagan en otro orden, no dan recompensa y se pueden saltar. Con tutorial se empieza con solo 3 celdas medidas alrededor y la primera lluvia tarda 15 minutos en lugar de 8.

**Misiones.** No hay ninguna hasta que la base tiene lo esencial (esos siete edificios), con tutorial o sin él. Entonces una ventana presenta la historia principal, repoblar la ciudad devastada, y se abren: tres cortas para elegir, una media (recuperar la Zona) y una larga (la historia). Dan recompensas, pero nada depende de ellas.

Ritmo medido con el piloto automático de los tests, que decide al instante. Una persona tardará más. Son 9 partidas de 80 minutos, 3 por dificultad, sin ninguna muerte:

| Momento | Fácil | Normal | Difícil |
|---|---|---|---|
| Llega el primer grupo de refuerzos | 3 a 5 min | 4 a 9 min | 5 a 15 min |
| 80 % recuperado (fin del sector) | 66 a 74 min | 69 a 77 min | desde 77 min |

Con los ríos, las vetas y los vertederos (ronda 1k) se tarda más: en ocho partidas de 90 minutos en Fácil, sin muertes, el 80 % llega entre los minutos 65 y 87, y una se quedó en el 75 %. En Difícil y sin una sola recompensa, tres de cuatro partidas lo alcanzan entre los minutos 108 y 117; la otra iba por el 67 % a las dos horas.

Sin ninguna recompensa, otras 9 partidas de 60 minutos llegan a entre 56 y 80 científicos, sin muertes y con el centro de seguridad entre los minutos 18 y 35. Antes de la 1f, en 3 de 9 moría gente de hambre y alguna se quedaba en 5 personas.

## 7. Progresión prevista (fases 2 a 5)

Punto de partida, por ajustar con la herramienta de simulación de la fase 2.

| Sector | Contaminación media | Herramienta que lo hace viable | Mecánica propia | Recompensa permanente |
|---|---|---|---|---|
| 1. Puesto avanzado | ×1 | Cuadrillas de limpieza | Aprender el bucle | Acceso al mapa |
| 2. Afueras de la ciudad | ×9 | Retirada de suelo | Restaurar viviendas | + reputación |
| 3. Kopachi | ×80 | Maquinaria | Chatarra enterrada | + chatarra |
| 4. Bosque Rojo | ×700 | Fitorremediación | Polvo intenso | + fijación |
| 5. Prípiat | ×6 000 | Robots | Edificios restaurables | + población |
| 6. Estanque de refrigeración | ×50 000 | Planta de tratamiento | Agua e industria | + agua y energía |
| 7. Central y Reactor 4 | ×400 000 | Torres de filtrado y contención | Contención por etapas | Prestigio |

- Cada nivel tecnológico multiplica la potencia por 8 a 10, en paralelo a la contaminación.
- Multiplicador total = nivel × investigación × especialización × hitos (10, 25, 50 y 100 unidades).
- Los umbrales de dosis no cambian: lo que crece es la potencia de limpieza, los trajes y el blindaje.
- **Progreso con el juego cerrado:** máximo 8 h, eficiencia del 50 %, sin muertes ni desastres.
- **Mapa:** los sectores serán regiones contiguas de una misma cuadrícula, para ver el verde avanzar hacia la central.

**Geografía inventada.** El mapa, los edificios y los personajes son ficticios y no reproducen la ciudad real. Los nombres de los sectores son los del encargo y viven solo en los textos, así que se pueden cambiar sin tocar código.

## 8. Guardado

- Tres ranuras en `user://partidas/`, autoguardado cada 30 s, guardado manual con F5.
- **Sin tirones:** en el hilo principal solo se copia el estado; convertirlo a texto y escribirlo ocurre en otro hilo.
- **Seguro:** se escribe un temporal, se vuelca al disco y reemplaza al anterior, que queda como `.bak`. Si el principal está dañado, se carga la copia y se avisa.
- **Versión de formato** (`format`), con conversiones paso a paso. Una partida de una versión más nueva se rechaza con un mensaje claro. Las anteriores a la ronda 1k (formato 9) conservan su mapa, sin ríos ni bidones, y cada mina recibe la veta que le toca a su montaña. Las de las rondas 1b a 1f (formatos 2 a 7) se convierten y conservan todo, también su refugio y su generador, y sus edificios reciben los muebles que les corresponden; las anteriores a la 1d cuentan como Fácil. Las anteriores a la 1g reciben al abrirse los hitos que ya habían cumplido. Las minas de una partida anterior a la 1h quedan a la espera de su puesto: una alerta lo avisa. **Las del primer prototipo (formato 1) no se convierten:** el mapa, los recursos y los científicos son otros. El menú lo explica y el archivo no se toca hasta que se borra. Las anteriores a la 1i conservan su terreno y sus minas, que quedan abiertas, y la cuenta de días sin carne empieza de cero para quien está sano. En las anteriores a la 1j que ya tenían la base en pie, la bomba de oxígeno cuenta como hecha para no volver al tutorial; si no la tienen, una alerta lo avisa.

## 9. Steam

**Elección: [Steamworks.NET](https://github.com/rlabrecque/Steamworks.NET)**, mediante el paquete NuGet `Steamworks.NET.AnyCPU`. Se integra en la fase 5.

| Criterio (diciembre de 2026) | Steamworks.NET | Facepunch.Steamworks |
|---|---|---|
| Última versión | 2025.165.0, octubre de 2026 | 2.5.2, abril de 2026; en NuGet, 2.3.3 |
| Steamworks SDK | 1.65 | Sin confirmar en sus notas |
| .NET 10 (el de Godot 4.8 aquí) | El paquete compila para `net10.0` | .NET Standard 2.0 |
| Estilo | Fiel a la documentación de Valve | API propia, más cómoda |
| Licencia | MIT | MIT |

Pesa más que la documentación oficial de Valve sirva tal cual y que el paquete siga al SDK. Contra: `AnyCPU` lo publica un colaborador y no el autor principal, así que en la fase 5 se fijará la versión exacta y se probará en Windows y Linux exportados.

Descartado GodotSteam: está orientado a GDScript y obliga a usar una extensión nativa o un Godot modificado.

**Aislamiento.** El juego solo conoce `IPlatformService`. Hoy existe `NullPlatformService`, que no hace nada: el juego funciona sin Steam. App ID 480 en desarrollo; el definitivo irá en configuración. Ninguna credencial entra en el repositorio (`.gitignore` ya excluye `steam_appid.txt`, `*.vdf` y el SDK).

## 10. Presentación

- Interfaz creada por código con nodos Control y un único Theme (`ThemeFactory`).
- El suelo es una malla con un shader que lee dos texturas de datos (contaminación, vegetación, dosis, medido) que la simulación actualiza.
- Mapa de calor (tecla H): color **y** trama distinta por nivel, para no depender del color.
- **Sustituir modelos:** si existe `game/models/<id>.glb`, se usa en lugar de la malla generada por código.
- **Interiores (Tab):** cada edificio tiene un cuerpo (suelo, media pared con sus puertas) y una tapa (resto de pared y techo). Tab oculta las tapas y muestra a los científicos en sus camas, mesas y puestos. Es solo una forma de mirar: no cambia nada en el juego. Un modelo propio puede traer su tapa en `<id>_roof.glb`, y un mueble, ir en `models/furniture/<id>.glb`.
- **Científicos:** cada figura tiene cabeza, torso, brazos y piernas que se mueven por separado (`Figures`), y cada oficio sus gestos y herramientas (`Motions`):

| Trabajo | Lo que se ve |
|---|---|
| Medir | Camina en círculo barriendo el suelo con la sonda, que emite pulsos, y se detiene a leer el medidor |
| Limpiar | Tanque a la espalda y lanza a presión; después friega con una rodilla en tierra. Los escombros, con pala |
| Construir | El técnico alterna martillo y soldadura; los demás ayudan con la pala. Trabajan desde el borde de la obra, cada uno en un sitio distinto: quien se suma ocupa el más alejado del resto |
| Desenterrar | Cava con la pala y un contenedor a la espalda; después lleva el bidón en brazos hasta el almacén de residuos |
| Reparar | De rodillas, llave inglesa y algo de soldadura |
| Máquinas | Palanca y botones; el horno se atiza con chispas y el tanque de micelio se remueve |
| Cultivar | Riega y después trabaja la tierra con las manos |
| Laboratorio y enfermería | Mira el frasco al trasluz y gotea; al paciente lo venda y le pone una inyección |
| Vigilar | Cámaras y radio, con el fusil a la espalda; en un saqueo, en las manos |
| Resto | Camina con la herramienta de su próxima tarea, carga el mineral en un cajón, come sentado y se agacha en una alerta (en la roja, se cubre) |

  Son funciones de un reloj, sin estado: se detienen con la pausa y no afectan a la simulación. Los mineros no se ven dentro de la mina: sobre ella hay una barra por cada uno, que se llena con cada unidad de mineral.
- **Cables:** los postes van siempre en una esquina del edificio, donde no tapan puertas ni ventanas. De todas las parejas de esquinas se elige la más corta que no caiga sobre otro edificio ni cruce por encima de los dos que une. Si después se construye en esa esquina, el poste pasa a otra.
- **Puertas y pasillos:** las puertas se calculan según lo que haya al lado: una abertura hacia cada pasillo o edificio que lo toca y una puerta a la calle. Los pasillos se dibujan como un solo túnel con sus curvas y cruces.
- **Luz:** el sol se mueve, cambia de color al amanecer y al atardecer, y de noche hay luna y ventanas encendidas. La luz ambiente la fija el juego en lugar de sacarla del cielo, que sería caro.
- **Pantalla:** las misiones son un botón que se despliega (O) y no aparece hasta que las hay; los avisos leves, un icono con su número; el panel de la derecha muestra lo esencial y «Más» añade las explicaciones. Con una herramienta en la mano se oculta.
- **Sonido:** brisa suave que sigue al viento, lluvia cuando llueve, rotor del helicóptero y sirena de la alerta, sintetizados. Se quitaron los chasquidos del contador Geiger; la dosis bajo el cursor se lee en pantalla.
- Hierba, árboles y escombros se dibujan por cuadros de 20 × 20 celdas y se actualiza uno por fotograma, para que el mapa grande no pese.

## 11. Decisiones menores

| Decisión | Motivo |
|---|---|
| Los puntos de Estado son una moneda aparte y solo salen de los hitos | Pedido. Ganarlos por esperar días premiaría no hacer nada |
| Sin tope de puntos ni subida de precios por repetir | Los puntos son finitos: cada caja ya aleja una receta. Con un tope no se podría ahorrar |
| Sin ayuda de emergencia gratis | La partida se puede sostener sin ella y quitaría sentido a guardar unos puntos |
| Suministros y refuerzos tienen esperas distintas y comparten pista | Pedir comida no debe cerrar la llegada de gente; una segunda pista tiene así una razón |
| Los edificios avanzados siguen las reglas de todos: terreno seguro, energía, personal y desgaste | Son mejores, no gratis |
| El primer hito abre una ventana y los demás son avisos breves | Explicar los puntos una vez sin interrumpir después |
| Las teclas 1 a 4 son las alertas; la velocidad pasa a «,» y «.» | Pedido: la alerta amarilla en el 2. Las cuatro juntas se encuentran sin mirar |
| La lluvia ácida es la lluvia radiactiva que ya existía | Dos lluvias distintas pedirían la misma respuesta |
| La alerta se levanta sola al pasar el peligro | Olvidarla encendida pararía la base sin que se note por qué |
| La alerta no la da el juego por su cuenta: solo sugiere cuál | Es la decisión del jugador; una terminal que la automatice puede ser una mejora de la fase 2 |
| Las misiones se abren con siete edificios, no con un tiempo | Quien va deprisa no espera y quien va despacio no recibe encargos que no puede cumplir |
| Se bajaron las bases, no el crecimiento | El encargo fija el crecimiento entre 1,10 y 1,18 |
| La ciudad no tiene nombre en los textos | Es un lugar inventado; el nombre se puede elegir más adelante |
| Medir y limpiar son órdenes que cumplen los científicos; el jugador ya no lo hace a mano | Pedido tras probar el prototipo |
| Las montañas se ven desde el principio y cualquiera sirve para una mina | Pedido. La decisión es dónde: lejos cuesta más viajes, y cada mina ocupa su tramo |
| Las montañas se sortean por formas y no con una plantilla que se gira | Pedido: tres partidas seguidas parecían la misma. Un test compara 20 mapas entre sí |
| Sin bomba los trajes se llenan algo, no nada | Sin aire del todo, una avería o una noche sin energía dejaría la base bloqueada. Así cuesta caro (en una hora se recupera casi la mitad menos de terreno), pero se puede arreglar |
| Acampados al raso respiran de las botellas que trajeron | El primer edificio con espacio ya necesita la bomba; por eso el tutorial la pide antes que la cúpula |
| Solo los mineros abren la entrada (o un técnico si no hay ninguno) | Es su oficio; el puesto sí lo levanta cualquiera |
| Nadie cruza una celda letal si hay otro camino | En los pasos estrechos se quedaban sin oxígeno al pasar junto a un foco |
| Quien tiene malnutrición trabaja hasta que haya cama y suministros | Si todos se acostaran a la vez, la base se pararía sin remedio |
| Siempre queda alguien de pie que pueda curar; un técnico cubre al médico que está en cama | Si no, se esperarían unos a otros para siempre |
| Si queda poca carne, se reserva para quien lleva más de 10 días sin probarla | Con un reparto al azar, alguien enfermaba habiendo carne para todos |
| Comer carne ya no cura la malnutrición, solo la evita | Pedido: la cura un médico |
| Los ratos libres se pasan en una sala, mejor con camas o asientos, y uno de cada veinte sale a pasear | Pedido: tendencia a estar dentro. Exclusas y enfermerías no cuentan, para no estorbar |
| Un puesto por mina, a 4 celdas como mucho. No sirve de almacén | Pedido: a pocas casillas de la entrada. Si guardara mineral, el viaje a la base perdería sentido |
| T gira y R sigue cambiando el tamaño | R ya tenía ese uso al construir. Dentro de un edificio las dos giran el mueble |
| El giro de un panel solar no cambia lo que produce | Es solo estético; premiar una orientación obligaría a girarlos todos igual |
| Una barra por minero, no una por mina | Con varios dentro, una sola se llenaría varias veces por segundo y no se leería |
| Si no queda ningún minero, un técnico entra en su lugar, más despacio | La misma regla que en los demás oficios: ninguna pérdida bloquea la partida |
| Las partidas anteriores no reciben puestos gratis | Aparecerían edificios que nadie puso; cuestan 16 de chatarra y la alerta los pide |
| Las animaciones van como mucho al doble de velocidad, aunque el juego vaya a ×4 | Más rápido no se distinguiría nada |
| El extractor de agua funciona sin personal | Ya depende de energía y repuestos |
| Las recetas pasan a ser máquinas que se colocan dentro | Pedido: cada edificio se edita por dentro. Trabajan a la vez si hay gente |
| Los cables se tienden solos al construir lejos | Que unir edificios no sea otra tarea. La herramienta queda para quien quiera decidir el trazado |
| Los cables solo cuestan chatarra y no se rompen | Evitar fricción; si hiciera falta un riesgo, sería en una fase posterior |
| Los edificios se agrandan al construirlos, no después | Ampliar uno ya rodeado obligaría a mover lo de alrededor |
| El armario médico guarda 20 suministros | Pedido |
| Las partidas viejas conservan sus dos camas, mesas y máquinas como muebles | No perder lo construido |
| La lluvia no hiere por sí sola a quien está a cubierto | Es una presión sobre equipos y suelo, no un castigo al azar |
| Los pasillos llevan también la energía | Una sola red que entender |
| Se puede caminar por cualquier celda, con preferencia por pasillos y suelo limpio | Nadie queda atrapado |
| Difícil lleva 6 personas, una por oficio | «Reducir a 1» se refiere a cada especialidad: son los seis esenciales que se pidieron |
| Normal quita un técnico y un dosimetrista | Son los oficios repetidos que más acortan los primeros minutos; con un solo descontaminador ya sería Difícil |
| La dificultad solo cambia las personas | Es lo que se pidió. Recursos y riesgos pueden ajustarse después de probarla |
| Sin refugio tampoco hay generador inicial | Empezar de cero es de cero. El panel solar deja de costar circonio para que siempre haya energía |
| Se puede vivir al raso junto a la caja, peor que bajo techo | Sin ningún edificio nadie podría dormir ni recargar el traje |
| En pausa se pueden dar todas las órdenes | Pensar con calma forma parte del género |
| Marcar ignora el suelo con menos de 0,3 | Mandar a alguien por un resto de polvo solo gasta su turno |
| Comedor pasa a llamarse cantina | Pedido; era el mismo edificio |
| Se quitó el cambio de especialidad | Pedido: no resultaba útil. Lo sustituye pedir la especialidad que falta |
| Ya no llega gente sola | La pista de aterrizaje perdería su sentido |
| Saqueadores y especialidad Seguridad | Sin una amenaza, el centro de seguridad y las armas serían un adorno. No hay combate, para mantener el tono |
| El turno pasa a ser oxígeno del traje y la dosis en mSv, un porcentaje de radiación | Lo que se pidió, y más fácil de leer |
| El tanque de agua y el almacén de residuos no se desgastan | No tienen maquinaria |
| Un día dura 8 minutos, 5 de luz y 3 de noche | Tiempo para aprovechar el sol sin que la noche se haga larga. Los 2 días de cama son 16 minutos |
| Shift al medir o limpiar retira la orden; Shift al construir repite el edificio | Menos clics sin añadir botones |
| El `.exe` acepta `--smoke`, `--shots` y `--stress` tras `--` | Permite probar el ejecutable real. Usan una carpeta de partidas aparte |
| Quienes viven en la base son científicos, y su especialidad es su clase | Pedido tras probar la fase 1b. En el código la clase sigue llamándose `Colonist` |
| Código e identificadores en inglés; textos y documentación en español | Convención habitual y repositorio preparado para colaborar |
| El campamento da servicio en 18 celdas sin ninguna estación | Los primeros minutos no cambian: la distancia pesa cuando la base ya es grande |
| Las estaciones con zonas que se tocan no pierden nada | Con la regla estricta, el piloto automático levantaba diez estaciones sin ganar casi nada |
| La pérdida también vale para el agua y baja el rendimiento, no apaga nada | Un edificio lejano sirve, solo que peor |
| El agua sin tratar no sale en la barra superior | Solo interesa a la planta, y su panel dice cuánta queda |
| El puente mide 2 celdas de ancho y cuesta por su largo | Cabe todo el mundo y el precio sigue al tamaño del río |
| Los bidones se marcan con la misma herramienta que limpia | Una herramienta menos en la barra |
| Un mapa sin ríos o sin bidones no pide sus misiones | Las partidas de antes no se quedan con una misión imposible |

## 12. El Estado: hitos, suministros y recetas

Los **puntos de Estado** son la moneda con la que se trata con el Estado que envió la expedición a repoblar la zona. No tienen que ver con la estabilidad. Se ganan solo con hitos y se gastan en dos cosas: suministros, que ayudan hoy, o recetas de edificios, que piden ahorrar casi toda la partida.

Todo está en el panel **Estado** (tecla P), con tres pestañas: Hitos, Suministros y Recetas. Los puntos se ven en su botón de la barra inferior.

### Hitos

Son logros propios del juego, cada uno se reconoce una vez y están abiertos desde el primer minuto. Las misiones guían y dan recursos; los hitos miden toda la partida y dan puntos. Cada etapa da más que la anterior. En la fase 5, cada hito será también un logro de Steam: `IPlatformService` ya recibe el aviso.

| Etapa | Puntos | Hitos |
|---|---|---|
| Llegada | 48 | termina una pista de aterrizaje (5); recibe al primer grupo de científicos (5); recupera el 5 % de la zona (6); lleva 100 kg de mineral a la base (6); llega a 15 científicos (8); lleva la estabilidad a 95 (8); elimina un foco radiactivo (10) |
| Arraigo | 99 | fabrica 40 repuestos (12); extrae 1000 L de agua (12); recupera el 20 % de la zona (15); llega a 30 científicos (15); rechaza un saqueo (15); abre 4 minas (15); saca 5 bidones enterrados (15) |
| Crecimiento | 225 | llega al día 8 (25); produce 1500 kg de comida (25); ten 80 edificios en pie (30); rechaza 4 saqueos (30); elimina 4 focos radiactivos (35); recupera el 50 % de la zona (40); llega a 60 científicos (40) |
| Ciudad | 560 | produce 1000 kg de circonio (60); llega al día 15 (60); construye un edificio avanzado (60); saca 20 bidones enterrados (60); rechaza 10 saqueos (70); elimina los 8 focos radiactivos (80); recupera el 80 % de la zona (80); llega a 100 científicos (90) |
| Renacer | 2000 | produce 20 000 kg de comida (150); rechaza 25 saqueos (180); llega a 150 científicos (180); recupera toda la zona (150); llega al día 30 (200); ten 5 edificios avanzados distintos (160); construye el barrio vertical (250); llega a 200 científicos (300); lleva 6000 kg de mineral a la base (180); llega al día 45 (250) |

Total: 2932 puntos.

### Suministros

Un helicóptero trae hasta 3 cajas colgadas de un cable y las deja en la pista. Tarda 45 s (un 40 % menos con la terminal de radio) y hay 150 s de espera entre pedidos.

| Caja pequeña | Contenido | Puntos |
|---|---|---|
| Alimentos | 40 comida, 10 carne | 3 |
| Agua | 60 agua | 2 |
| Medicina | 6 sum. médicos, 6 plantas med. | 4 |
| Repuestos | 6 repuestos | 4 |
| Materiales de construcción | 60 chatarra, 40 circonio, 15 micelio | 5 |
| Seguridad | 3 armas | 4 |

Las medianas llevan 4 veces más y cuestan 3; las grandes, 12 y 8.

- Se paga al pedir. Si al llegar no hay pista, se devuelven los puntos.
- Lo que no cabe en los almacenes no se pierde: queda por encima de la capacidad hasta gastarlo.
- Una pista atiende los dos tipos de vuelo, uno cada vez. Con dos pistas pueden venir a la vez. En el panel de cada pista se elige qué recibe.
- No se venden energía ni mineral: son la base del bucle.

### Recetas y edificios avanzados

Cinco líneas con dos escalones. En cada escalón se multiplican el tamaño, lo que da y lo que cuesta. La receta se consigue una vez y vale para construir tantos como se quiera; la segunda de cada línea pide la primera.

| Edificio | Mejora a | Celdas | Receta | Coste base | Da (por minuto) |
|---|---|---|---|---|---|
| Campo solar | Panel solar | 6×6 | 120 | 240 chatarra, 60 circonio | 84 kW con sol |
| Torre solar | Campo solar | 11×11 | 420 | 900 chatarra, 380 circonio, 30 repuestos | 360 kW de día y de noche; guarda 4000 kWh |
| Pozo profundo | Extractor de agua | 5×5 | 120 | 200 chatarra, 90 circonio | 54 agua |
| Planta de aguas | Pozo profundo | 9×9 | 400 | 800 chatarra, 400 circonio, 30 repuestos | 320 agua y su reserva |
| Granja vertical | Cúpula botánica | 7×7 | 140 | 240 chatarra, 110 circonio, 60 micelio | 60 comida, 2 botánicos |
| Biosfera | Granja vertical | 11×11 | 440 | 950 chatarra, 420 circonio, 240 micelio | 320 comida, 6 botánicos; alegra a 80 |
| Residencia | Dormitorios | 7×7 | 140 | 260 chatarra, 130 circonio, 80 micelio | 80 camas, 24 plazas de comedor, aire para 40 |
| Barrio vertical | Residencia | 11×11 | 520 | 1000 chatarra, 480 circonio, 280 micelio | 400 camas, 120 plazas, aire para 300 |
| Planta de reciclaje | Desguace | 6×6 | 160 | 220 chatarra, 120 circonio | 72 chatarra, 2 técnicos; almacena |
| Complejo de materiales | Planta de reciclaje | 10×10 | 380 | 900 chatarra, 450 circonio, 40 repuestos | 320 chatarra, 80 circonio y 6 repuestos con 90 mineral, 5 técnicos; almacena |

Todas cuestan 2840 puntos de los 2857 que existen: tenerlas todas pide todos los hitos y casi no gastar en suministros. Su coste crece un 18 % por unidad, el máximo del encargo. Los del segundo escalón cuestan más de lo que cabe en un almacén corriente, así que antes hay que ampliar los depósitos; el panel lo marca en rojo. No se amueblan por dentro: ya traen lo suyo.

### Equilibrio medido

El piloto automático jugó siete partidas de 180 minutos (cuatro en Fácil, dos en Normal y una en Difícil) ahorrando siempre para recetas, sin ninguna muerte. Decide al instante; una persona tardará más.

| Momento | Minuto |
|---|---|
| Primera receta | 41 a 49 |
| Las cinco recetas del primer escalón | 79 a 92 |
| Primera receta del segundo escalón | 109 a 119 |
| Tercera del segundo escalón, si llega | 146 a 158 |

Tras 180 minutos había ganado unos 2000 de los 2857 puntos de entonces: las dos últimas recetas quedan para quien siga más allá.

Gastar en suministros no adelanta a producir: en partidas de 90 minutos, el piloto que gasta los puntos en pedidos (5 a 7 vuelos) acabó con la misma gente que el que los ahorra (100 a 102 frente a 82 a 110).

Reglas que comprueban los tests: nadie necesita puntos para avanzar (ninguna misión pide un edificio avanzado), cada etapa de hitos da más que la anterior y cada escalón de edificios multiplica tamaño, beneficio y coste.

Con el puesto minero y la extracción por unidades (ronda 1h), en ocho partidas en Fácil de 180 minutos el mineral va cerca de un 10 % más lento: los 6000 kg del último hito llegan entre los minutos 144 y 167, antes entre el 137 y el 146. Tampoco hubo muertes.

## 13. Ideas en estudio

Hablado con el autor el 31 de diciembre de 2026. Las cuatro para este mapa (vetas que se agotan, estación de distribución, ríos y pantanos, vertederos ocultos) están hechas en la ronda 1k: ver la sección 6. **Lo que sigue no está hecho.**

**Túneles:** descartados de momento.

### Para otro mapa, más adelante

**Recordárselo al autor cuando se empiece el segundo mapa.**

- **Suelo inestable:** algunas zonas piden cimientos antes de construir y encarecen la obra.
- **Tormentas de polvo:** vuelven a ensuciar lo que no esté protegido por montañas o pinos.
