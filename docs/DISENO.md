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
| 1f | Tutorial opcional, misiones que llegan con la base en pie, precios más bajos y alerta general | Hecha, pendiente de tu prueba |
| 1g | Helicópteros de suministros a cambio de puntos | Solo diseñada (sección 12) |
| 2 | Incremental: mejoras, investigación, hitos, automatización, progreso cerrado | Sin empezar |
| 3 | Colonia: moral, relaciones, más eventos (roles, medicina, mantenimiento y lluvia ya están en la 1b) | Sin empezar |
| 4 | Sectores 2 a 7 y contención del reactor | Sin empezar |
| 5 | Prestigio, Steam, opciones, mando, exportación final | Sin empezar |

## 2. Arquitectura

```
src/ZonaCero.Sim          Reglas del juego. C# puro, no conoce a Godot.
tests/ZonaCero.Sim.Tests  Tests xUnit de las reglas.
game/                     Proyecto de Godot: gráficos, entrada, sonido e interfaz.
  data/                   Balance, edificios, sectores, objetivos y nombres (JSON).
  locale/                 Textos (un archivo .po por idioma).
  scripts/Platform/       IPlatformService: la única puerta hacia Steam.
```

**Reglas**

1. La simulación avanza en ticks fijos de 0,1 s. x2 y x4 ejecutan más ticks, no ticks más largos, así que el resultado es el mismo.
2. Es determinista: misma semilla y mismas órdenes en los mismos ticks dan la misma partida, bit a bit. El azar sale de un generador propio (`Rng`) cuyo estado se guarda.
3. El jugador actúa solo mediante métodos de `Simulation` (`Place`, `OrderSurvey`, `MarkForCleaning`, `LayCable`, `Furnish`, `OpenCrate`, `RequestReinforcements`...). Si algo no se puede, devuelven el motivo (`Refusal`) y la interfaz lo traduce.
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

**Recursos:** energía, agua, comida, carne de laboratorio, chatarra, mineral, circonio, micelio, repuestos, armas, plantas medicinales, suministros médicos y residuos.

**Unidades.** Lo que se produce o se gasta se escribe siempre con su medida: potencia en kW, energía guardada en kWh, agua en L, el resto en kg o unidades, y por minuto real lo que no es energía. Una hora del juego son 20 s, así que 3 kW gastan 9 kWh por minuto real.

- **Circonio** (en lugar de "metal"): sale del mineral de las minas. Es un metal real que se usa junto a la radiación porque la soporta bien, así que encaja con el tema.
- **Micelio prensado** (en lugar de "bioplástico"): hongo cultivado y prensado en paneles ligeros y aislantes. Es un material real de construcción.
- Los nombres viven solo en `es.po`: cambiarlos no toca código.

`coste = base × crecimiento^cantidad`, redondeado hacia arriba. El crecimiento se queda en el mínimo del encargo (1,10; la fábrica, 1,12) y las bases son bajas: **se tiene que poder crecer sin una sola recompensa**. Lo comprueban los tests, que juegan con todas las recompensas quitadas.

| Edificio | Sección | Celdas | Coste base | Crec. | Obra | Produce | Consume | Otros |
|---|---|---|---|---|---|---|---|---|
| Caja de suministros | Comunes | 2×2 |  |  |  |  |  | se abre una vez; abierta guarda un poco de todo |
| Mina natural | Extracción y almacén | 3×3 |  |  |  |  |  | hasta 4 mineros |
| Panel solar | Energía y servicios | 3×3 | 24 chatarra | 1,1 | 30 s | 14 kW |  | solo de día; se desgasta; se une sola con un cable |
| Turbina eólica | Energía y servicios | 2×2 | 28 chatarra, 4 circonio | 1,1 | 35 s | 12 kW |  | según el viento; se desgasta; se une sola con un cable |
| Recolector de energía | Energía y servicios | 2×2 | 18 chatarra, 3 circonio | 1,1 | 30 s |  |  | guarda 200 kWh; se une sola con un cable |
| Extractor de agua | Energía y servicios | 3×3 | 20 chatarra, 8 circonio | 1,1 | 40 s | 9 agua | 5 kW | se desgasta; se une sola con un cable |
| Tanque de agua | Energía y servicios | 2×2 | 15 chatarra, 5 circonio | 1,1 | 25 s |  |  | guarda 80 agua; se une sola con un cable |
| Almacén de residuos | Energía y servicios | 3×3 | 18 chatarra, 3 circonio | 1,1 | 30 s |  |  | guarda 60 residuos; se une sola con un cable |
| Compactador | Energía y servicios | 3×3 | 30 chatarra, 10 circonio | 1,1 | 45 s |  | 10 residuos, 5 kW | se desgasta; se une sola con un cable |
| Bomba de oxígeno puro | Energía y servicios | 3×3 | 22 chatarra, 8 circonio | 1,1 | 40 s |  | 5 kW, 2 agua | oxígeno puro para 16; se desgasta; se une sola con un cable |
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
| Pino | Terreno y pasillos | 1×1 | 2 chatarra, 1 agua | 1 | 3 s |  |  | fija el polvo |
| Berma de tierra | Terreno y pasillos | 1×1 | 4 chatarra | 1 | 6 s |  |  | blindaje alrededor |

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
- **Sin callejones sin salida:** el taller, el desguace, el panel solar y el pasillo solo cuestan chatarra, y la caja no se puede reciclar mientras sea el único almacén de algo. Siempre se puede volver a empezar limpiando.
- **Demoler** devuelve el 50 %, o todo si la obra no estaba terminada.

## 5. Científicos

Cada científico tiene una especialidad fija, que se reconoce por el color del traje y por su icono.

| Especialidad | Trabajo |
|---|---|
| Técnico | Construye al doble de velocidad, atiende talleres, fábrica y desguace, y repara |
| Dosimetrista | Mide bloques de 9 × 9 celdas. Hasta 4 por bloque; cada uno que se suma acelera a todos un 25 % |
| Descontaminador | Limpia lo marcado y extrae focos |
| Botánico | Cultiva en las cúpulas y en el laboratorio |
| Minero | Extrae mineral y lo lleva a la base. 5 % de riesgo por minuto de romperse un hueso |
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
| Proteínas | Se agotan en 45 min sin carne. Cada comida con 0,4 de carne repone un 25 % |
| Descanso | Unos 10 min despiertos, 1 min de sueño. Sin cama, el doble |
| Oxígeno del traje | Se gasta fuera según el nivel de radiación (sección 3). Se recarga en 25 s a cubierto, 5 s en una exclusa, 50 s en el campamento |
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
| Malnutrición | Sin proteínas | Rinde un 60 %, baja la salud hasta 30 | Volver a comer carne |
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

La pista de aterrizaje es la única forma de sumar gente. El jugador elige cuántos de cada especialidad: 4 plazas con estabilidad «Buena», 6 con «Excelente». Hacen falta camas, 6 de agua y 5 de comida por persona pedida. El vuelo tarda 45 s y hay 150 s de espera entre vuelos. La reserva no depende de cuántos viven ya en la base: si dependiera, una colonia con poca comida no podría pedir botánicos. Una terminal de radio encendida en el centro de seguridad acorta el vuelo un 40 %. En el panel de la pista se elige qué helicópteros acepta: científicos, comercio o ambos. El comercio aún no vuela (sección 12) y la interfaz lo dice.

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

**Llegada.** Una cinemática dentro del propio mapa: el helicóptero militar entra, los científicos bajan por la escalera, deja la caja colgada de un cable y se va. La carga es un péndulo que se balancea con el movimiento y el viento, y la escalera, una cuerda con peso; el cálculo es siempre el mismo, así que saltar o repetir la escena no la cambia. La simulación espera a que termine. Se puede saltar con Espacio, Esc o el botón, y solo se ve al empezar una partida.

**Caja de suministros:** 40 agua, 36 comida, 200 chatarra, 80 circonio, 30 micelio, 4 repuestos y 10 suministros médicos. Alcanza para todo lo esencial (panel, extractor, cúpula, dormitorios, taller y pista) con un pequeño margen; lo demás hay que producirlo. Hasta abrirla solo hay 20 de energía, 10 de agua y 9 de comida.

**Empezar de cero.** No hay ningún edificio. El suelo donde aterrizan está sucio (precaución, unos 3 µSv/h), con escombros y árboles secos, y solo se conocen 10 celdas alrededor. La cúpula y los dormitorios piden terreno seguro, así que primero hay que limpiar.

**Campamento.** Mientras no haya base, comen, duermen y recargan el traje junto a la caja, peor que a cubierto: descansan a la mitad de velocidad y la radiación del cuerpo no baja. En cuanto hay un edificio con espacio duermen en su suelo, y en cuanto hay camas, en ellas.

120 × 120 celdas (240 × 240 m) generadas con semilla. La contaminación crece con la distancia al campamento (`3 + 0,2 × distancia`, ±45 % de ruido). Hay 6 montañas bajas, 4 de ellas con una mina natural, y 8 focos con intensidad de 18 a 48, además de escombros con chatarra y árboles secos que reviven al limpiar.

Las montañas no se cruzan ni se construye encima, y no cuentan en el porcentaje recuperado. El generador garantiza que se pueda llegar a pie a toda celda libre.

**Tutorial (se elige al empezar, junto a la dificultad).** Una ficha con un paso cada vez: abrir la caja, medir el terreno marcado con estacas (18 × 18 celdas), limpiarlo y levantar energía, agua, comida, dormitorios, taller y pista. «Enséñame dónde» lleva la cámara y prepara la herramienta. Los pasos cuentan aunque se hagan en otro orden, no dan recompensa y se pueden saltar. Con tutorial se empieza con solo 3 celdas medidas alrededor y la primera lluvia tarda 15 minutos en lugar de 8.

**Misiones.** No hay ninguna hasta que la base tiene lo esencial (esos seis edificios), con tutorial o sin él. Entonces una ventana presenta la historia principal, repoblar la ciudad devastada, y se abren: tres cortas para elegir, una media (recuperar la Zona) y una larga (la historia). Dan recompensas, pero nada depende de ellas.

Ritmo medido con el piloto automático de los tests, que decide al instante. Una persona tardará más. Son 9 partidas de 80 minutos, 3 por dificultad, sin ninguna muerte:

| Momento | Fácil | Normal | Difícil |
|---|---|---|---|
| Llega el primer grupo de refuerzos | 3 a 5 min | 4 a 9 min | 5 a 15 min |
| 80 % recuperado (fin del sector) | 66 a 74 min | 69 a 77 min | desde 77 min |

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
- **Versión de formato** (`format`), con conversiones paso a paso. Una partida de una versión más nueva se rechaza con un mensaje claro. Las de las rondas 1b a 1e (formatos 2 a 5) se convierten y conservan todo, también su refugio y su generador, y sus edificios reciben los muebles que les corresponden; las anteriores a la 1d cuentan como Fácil. **Las del primer prototipo (formato 1) no se convierten:** el mapa, los recursos y los científicos son otros. El menú lo explica y el archivo no se toca hasta que se borra.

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
- **Puertas y pasillos:** las puertas se calculan según lo que haya al lado: una abertura hacia cada pasillo o edificio que lo toca y una puerta a la calle. Los pasillos se dibujan como un solo túnel con sus curvas y cruces.
- **Luz:** el sol se mueve, cambia de color al amanecer y al atardecer, y de noche hay luna y ventanas encendidas. La luz ambiente la fija el juego en lugar de sacarla del cielo, que sería caro.
- **Pantalla:** las misiones son un botón que se despliega (O) y no aparece hasta que las hay; los avisos leves, un icono con su número; el panel de la derecha muestra lo esencial y «Más» añade las explicaciones. Con una herramienta en la mano se oculta.
- **Sonido:** brisa suave que sigue al viento, lluvia cuando llueve, rotor del helicóptero y sirena de la alerta, sintetizados. Se quitaron los chasquidos del contador Geiger; la dosis bajo el cursor se lee en pantalla.
- Hierba, árboles y escombros se dibujan por cuadros de 20 × 20 celdas y se actualiza uno por fotograma, para que el mapa grande no pese.

## 11. Decisiones menores

| Decisión | Motivo |
|---|---|
| Las teclas 1 a 4 son las alertas; la velocidad pasa a «,» y «.» | Pedido: la alerta amarilla en el 2. Las cuatro juntas se encuentran sin mirar |
| La lluvia ácida es la lluvia radiactiva que ya existía | Dos lluvias distintas pedirían la misma respuesta |
| La alerta se levanta sola al pasar el peligro | Olvidarla encendida pararía la base sin que se note por qué |
| La alerta no la da el juego por su cuenta: solo sugiere cuál | Es la decisión del jugador; una terminal que la automatice puede ser una mejora de la fase 2 |
| Las misiones se abren con seis edificios, no con un tiempo | Quien va deprisa no espera y quien va despacio no recibe encargos que no puede cumplir |
| Se bajaron las bases, no el crecimiento | El encargo fija el crecimiento entre 1,10 y 1,18 |
| La ciudad no tiene nombre en los textos | Es un lugar inventado; el nombre se puede elegir más adelante |
| Medir y limpiar son órdenes que cumplen los científicos; el jugador ya no lo hace a mano | Pedido tras probar el prototipo |
| La mina se descubre al medir su entrada; la montaña se ve desde el principio | Hay algo a lo que apuntar y algo que descubrir |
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

## 12. Helicópteros de suministros (diseño, sin implementar)

**Idea.** La pista también recibe carga. Se paga con puntos que la colonia gana por estar bien, no con recursos.

**Qué son los puntos.** Se propone una moneda aparte, *puntos de estado*, y no gastar la propia estabilidad. Si comprar bajara la estabilidad, pedir ayuda cerraría los refuerzos y castigaría justo a quien la necesita.

**Cómo se ganan** (valores de partida, por ajustar con el piloto automático)

| Fuente | Puntos |
|---|---|
| Terminar un día con estabilidad Buena / Excelente | 4 / 8 |
| Regular o menos | 0 |
| Objetivo medio cumplido | 10 |
| Rechazar a un grupo de saqueadores | 3 |
| Un día entero sin enfermos graves | 2 |

Máximo guardado: 60, para que se usen en lugar de acumularse.

**Qué se compra**

| Lote | Contenido | Puntos |
|---|---|---|
| Alimentos | 40 comida y 10 carne | 10 |
| Agua | 60 agua | 8 |
| Médico | 6 suministros médicos | 12 |
| Repuestos | 5 repuestos | 12 |
| Construcción | 60 circonio y 30 micelio | 15 |
| Seguridad | 2 armas | 14 |

No se venden energía, chatarra ni mineral: son la base del bucle y comprarlos lo vaciaría.

**Límites**

- Personas y carga comparten pista, helicóptero y espera: cada vuelo es una elección.
- Hasta 3 lotes por vuelo. El precio de un lote sube un 25 % cada vez que se repite y baja con los días.
- No exige estabilidad «Buena»: es la salida de una mala racha, con los puntos ganados antes.
- **Ayuda de emergencia:** con 0 de agua o de comida y sin puntos, un único lote gratis por partida.
- Lo que no cabe en los depósitos espera en la caja hasta que haya sitio.

**Ya preparado (1e).** La pista permite aceptar comercio y existe la terminal de radio, que sería el requisito para hablar con estos helicópteros.

**Interfaz.** El panel de la pista tendría dos pestañas, *Refuerzos* y *Suministros*, con el mismo botón de llamada y el mismo motivo cuando no se puede. Los puntos irían en ese panel y en Colonia, no en la barra superior, que ya está llena.

**Riesgos y cómo evitarlos**

| Riesgo | Medida |
|---|---|
| Comprar sale mejor que producir | Un lote equivale a unos 5 minutos de un edificio; se comprueba con el piloto automático |
| Bola de nieve: a quien le va bien le va mejor | Tope de 60 puntos y precios que suben |
| Esperar sin hacer nada para juntar puntos | Los objetivos pesan más que los días |

**Pasos de implementación**

1. Simulación: puntos en `GameState`, sistema que los suma al cerrar el día, lotes en `balance.json`, orden `RequestSupplies` y sus motivos de rechazo.
2. Guardado: un formato nuevo con su conversión.
3. Vuelo: `ArrivalSystem` pasa a llevar personas o carga. Se reutilizan el helicóptero, el cable y la caja que se abre.
4. Interfaz: pestañas de la pista, avisos y textos.
5. Tests y balance: que comprar nunca supere a producir en 8 partidas simuladas de 2 horas.

**Por decidir:** si «puntos de estado» debe ser esta moneda aparte o la propia estabilidad, y si la ayuda de emergencia encaja con la dificultad buscada.
