# Zona Cero: Renacer. Documento de diseño

Juego de gestión y construcción de colonias con progresión incremental, para PC (Steam). El jugador dirige una expedición que recupera una zona contaminada, sector a sector, hasta contener el reactor averiado.

**Fantasía central:** ver cómo un mapa gris y muerto se vuelve verde y habitado gracias a mis decisiones.
**Tono:** serio, esperanzador y respetuoso. Sin zombis, mutantes ni burlas de la tragedia.

> Los números de este documento describen el diseño. **La fuente de verdad son los archivos de `game/data/`**, y los tests comprueban las fórmulas.

## 1. Estado

| Fase | Contenido | Estado |
|---|---|---|
| 0 | Diseño y arquitectura | Hecha |
| 1 | Prototipo jugable del sector 1 | Hecha, pendiente de tu prueba |
| 2 | Incremental: mejoras, investigación, hitos, automatización, progreso cerrado | Sin empezar |
| 3 | Colonia: roles, moral, medicina, mantenimiento, eventos | Sin empezar |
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
3. El jugador actúa solo mediante métodos de `Simulation` (`Place`, `Measure`, `CleanManually`...). Si algo no se puede, devuelven el motivo (`Refusal`) y la interfaz lo traduce.
4. Lo que pasa se comunica con `SimEvent`. La presentación lee el estado, nunca lo modifica.
5. No hay números de balance en el código. Los JSON se validan al cargar y un nombre mal escrito es un error, no un silencio.

**Orden de un tick:** viento, polvo y vegetación (cada 1 s) → dosis (cada 0,5 s) → energía y producción → colonos → fugas, llegadas, objetivos y alertas (cada 1 s).

## 3. Radiación

El mapa es una cuadrícula. Cada celda guarda su contaminación del suelo.

```
dosis = max(0, suelo + Σ fuentes + polvo × 40 − blindaje)
fuente a distancia d = intensidad / (1 + (d / 2)²)      (por debajo de 0,5 se ignora)
```

| Nivel | µSv/h | Símbolo | Se puede construir | Turno máximo |
|---|---|---|---|---|
| Segura | < 2 | ✓ | Todo | Sin límite |
| Precaución | 2 a 10 | ! | Todo menos vivienda e invernadero | 240 s |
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

**Limpieza.** Contaminación retirada × 0,03 = residuos. Bajo el suelo de un foco está el fragmento, unas 6,7 veces más duro. Cada celda paga chatarra una sola vez.

**Residuos.** Si se supera la capacidad, un 2 % por segundo del exceso vuelve al suelo alrededor de los almacenes. Los colonos paran al 95 % y el jugador puede forzar hasta el 125 %.

## 4. Economía

`coste = base × crecimiento^cantidad`, redondeado hacia arriba. Crecimiento entre 1,10 y 1,18 según el tipo.

| Edificio | Coste base | Crec. | Trabajo | Produce/min | Consume/min | Otros |
|---|---|---|---|---|---|---|
| Refugio (inicial) | | | | | | 5 camas, almacén básico, blindaje 12 |
| Generador (inicial) | | | | 12 energía | | |
| Pasillo sellado | 1 chatarra | 1 | 1 s | | | Conecta, lleva energía, blindaje 3 |
| Almacén de residuos | 30 ch., 5 mat. | 1,12 | 25 s | | | +50 residuos; emite hasta 12 |
| Compactador | 50 ch., 20 mat. | 1,15 | 43 s | | 8 residuos, 5 energía | 1 trabajador |
| Extractor de agua | 25 ch., 10 mat. | 1,15 | 29 s | 6 agua | 4 energía | 1 trabajador |
| Invernadero | 30 ch., 15 mat. | 1,15 | 36 s | 4,5 comida | 2 agua, 3 energía | 1 trabajador |
| Panel solar | 30 ch., 10 mat. | 1,14 | 25 s | 8 energía | | |
| Desguace | 40 ch. | 1,15 | 32 s | 7 chatarra | 3 energía | 1 trabajador |
| Taller | 45 ch. | 1,16 | 40 s | 3 materiales | 6 chatarra, 4 energía | 1 trabajador |
| Vivienda | 40 ch., 25 mat. | 1,16 | 43 s | | | 4 camas |
| Depósito | 35 ch., 10 mat. | 1,12 | 29 s | | | Amplía el almacén |
| Pino | 2 ch., 1 agua | 1 | 3 s | | | Fija el polvo (radio 2) |
| Berma de tierra | 6 ch. | 1 | 6 s | | | −4 de dosis alrededor |

- **Excepción:** pasillos, pinos y bermas no encarecen. Se colocan por decenas y subir su precio castigaría construir bien.
- **Energía:** si falta, todos los edificios bajan de rendimiento por igual; nada se apaga de golpe.
- **Sin callejones sin salida:** el taller, el desguace y el pasillo no cuestan materiales, y el generador inicial no se puede demoler. Siempre se puede volver a empezar limpiando.
- **Demoler** devuelve el 50 %, o todo si la obra no estaba terminada.

## 5. Colonos

Eligen solos según tres prioridades del jugador (construir, operar, limpiar; de 0 a 3). A igual prioridad van a lo más cercano y, al operar, a lo que más escasea.

| Necesidad | Regla |
|---|---|
| Agua | 0,7/min. Sin agua, deshidratación en 3 min y después pierden salud |
| Comida | 0,5/min. Sin comida, hambre en 6 min y después pierden salud |
| Descanso | Unos 8 min despiertos, 1 min de sueño |
| Turno | Se agota según el nivel de radiación; se recupera en 25 s a cubierto |
| Dosis | Dosis de la celda × 0,03 mSv por segundo. Baja 5/min en lugar seguro |

Dosis acumulada: desde 100 mSv rinden menos (mínimo 40 %), desde 250 enferman y se retiran hasta bajar de 120, con 600 mueren.

**Llegadas:** grupos de 3 cuando hay camas y una reserva de 2 de agua y 1,5 de comida por persona, contando a los que llegan. Así la exigencia crece con la colonia y una llegada no la condena. Se anuncian 45 s antes y hay 180 s entre grupos.

## 6. Sector 1: Puesto avanzado

48 × 48 celdas generadas con semilla. La contaminación crece con la distancia al campamento (`4 + 0,5 × distancia`, ±45 % de ruido). Hay 5 focos con intensidad de 16 a 40, escombros con chatarra y árboles secos que reviven al limpiar.

**Objetivos:** siempre hay uno corto, uno medio y uno largo. El corto hace de tutorial y sigue después con metas de crecimiento; los tests comprueban que los tres existen al menos hasta el 60 %.

Ritmo medido con el piloto automático de los tests, que decide al instante pero hace solo un clic por segundo:

| Momento | Piloto automático |
|---|---|
| Limpiar 5 celdas | 0,5 min |
| Agua y comida aseguradas | 1 min |
| Vivienda construida | 4 min |
| Llega el primer grupo | 5 min |
| 10 % recuperado | 6 min |
| 20 % recuperado | 15 min |
| 35 a 45 % recuperado | 30 min |
| 90 % recuperado (fin del sector) | 60 min |

## 7. Progresión prevista (fases 2 a 5)

Punto de partida, por ajustar con la herramienta de simulación de la fase 2.

| Sector | Contaminación media | Herramienta que lo hace viable | Mecánica propia | Recompensa permanente |
|---|---|---|---|---|
| 1. Puesto avanzado | ×1 | Limpieza manual y colonos | Aprender el bucle | Acceso al mapa |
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
- **Versión de formato** (`format`), con conversiones paso a paso. Una partida de una versión más nueva se rechaza con un mensaje claro.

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
- El contador Geiger se sintetiza: chasquidos al azar cuya frecuencia media depende de la dosis bajo el cursor.

## 11. Decisiones menores

| Decisión | Motivo |
|---|---|
| Medir es una acción gratuita, con 1 s de espera | Es el primer verbo del juego; no debe frenar |
| Los colonos ya limpian zonas marcadas en la fase 1 | Hace visible el paso de "limpio yo" a "limpian ellos" |
| Los pasillos llevan también la energía | Una sola red que entender |
| Se puede caminar por cualquier celda, con preferencia por pasillos y suelo limpio | Nadie queda atrapado |
| El generador inicial no gasta combustible | El combustible llega con los recursos avanzados |
| En pausa se puede construir y marcar, pero no limpiar a mano | La limpieza es trabajo, y el trabajo lleva tiempo |
| Marcar ignora el suelo con menos de 0,3 | Mandar a alguien por un resto de polvo solo gasta su turno |
| Shift al marcar desmarca; Shift al construir repite el edificio | Menos clics sin añadir botones |
| El `.exe` acepta `--smoke`, `--shots` y `--stress` tras `--` | Permite probar el ejecutable real. Usan una carpeta de partidas aparte |
| Código e identificadores en inglés; textos y documentación en español | Convención habitual y repositorio preparado para colaborar |
