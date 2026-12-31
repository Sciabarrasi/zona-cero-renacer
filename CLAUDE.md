# Zona Cero: Renacer

Juego de gestión de colonias para Steam. Godot 4.8 (.NET), C# y .NET 10. Diseño, fórmulas y decisiones: [docs/DISENO.md](docs/DISENO.md).

## Forma de trabajo

- **Una fase por vez.** Al cerrar cada una: verificar, explicar cómo probarla y detenerse hasta que la persona a cargo confirme.
- Decisiones menores: tomarlas y anotarlas en `docs/DISENO.md`. Preguntar solo si cambia el concepto.
- Nada de botones sin función ni sistemas fingidos. Lo pendiente se dice.
- Responder en español.

## Comandos

```powershell
powershell -ExecutionPolicy Bypass -File verify.ps1            # compila, testea y juega en Godot sin ventana
powershell -ExecutionPolicy Bypass -File verify.ps1 -Export    # además exporta y prueba el .exe de Windows
dotnet build ZonaCero.sln
dotnet test ZonaCero.sln
```

Herramientas del juego, tras `--` (no tocan las partidas): `--smoke` juega, guarda, carga y prueba ratón y teclado; `--shots=<carpeta>` saca capturas a 1280×800; `--stress` mide el rendimiento con 200 edificios y 150 científicos. Con `--part=1`, `2` o `3`, `--shots` saca solo un tercio: los tres a la vez tardan 40 s. `--part=4` saca el panel del Estado y los edificios avanzados; `--part=5`, los oficios fotograma a fotograma y la mina; `--part=6`, edificios girados, postes y una cuadrilla; `--part=7`, ríos, puentes, potabilizadora, estación de distribución, bidones y mina agotada. El ratón y teclado de `--smoke` van con `--headless`; con ventana, el ratón real los estropea.

## Convenciones

- `src/ZonaCero.Sim` no referencia a Godot, no lee archivos de datos y no usa `System.Random` ni la hora.
- El estado cambia solo dentro de la simulación. `game/` lee el estado y llama a métodos de `Simulation`.
- Números de balance: siempre en `game/data/*.json`. Textos visibles: siempre claves en `game/locale/es.po`.
- Código, nombres y commits en inglés; documentación en español. `Nullable` activado.
- Campo nuevo en el estado = añadirlo a `SaveData`. Si cambia el formato, subir `CurrentFormat` y añadir la conversión.
- Nada puede depender de las recompensas de las misiones: `PlaythroughTests` juega sin ninguna.
- Las capturas y pruebas empiezan con la cinemática: llamar a `session.Intro!.Skip()` antes de avanzar la simulación.
- Edificio nuevo = entrada en `buildings.json`, textos `BUILDING_<ID>` y `BUILDING_<ID>_DESC`, y forma en `BuildingMeshes` (sin girar y con la puerta hacia +Z, que el giro lo pone `BuildingsView`; cuerpo y tapa que oculta Tab; los avanzados, en `AdvancedMeshes`). Los tests avisan si faltan textos.
- Hito nuevo = entrada en `milestones.json` y textos `MILESTONE_<id>` y `_HINT`. Caja de suministros nueva = `supplies.json` y `SUPPLY_<id>`. Con edificios avanzados nuevos, revisar que la suma de recetas no supere la de puntos.
- En `DevTools`, `Advance` juega con el piloto automático, que también gasta puntos; para probar algo exacto, usar `Sim.Tick`. Las ventanas en cola se cierran con `DismissAnnouncements`.
- Mueble o máquina nueva = entrada en `furniture.json`, textos `FURNITURE_<id>` y `FURNITURE_<id>_DESC`, forma y sitios para personas en `FurnitureMeshes`, e icono en `InteriorPanel`.
- Trabajo nuevo de un científico = su gesto en `Motions` (función del reloj, sin estado) y, si usa una herramienta, su forma en `Figures.PropShapes`. Comprobarlo con `--shots --part=5`.
- Celdas: `IsLand` (ni roca ni agua) para construir y contar; `IsWalkable` (incluye puentes) para caminar; `Zone == HomeZone` para saber si se llega a pie. Tras cambiar roca o agua a mano, `Recount` y `OnBuildingsChanged`.
- Lo que solo existe en mapas nuevos (río, bidones) no se puede exigir en una misión: `ObjectiveSystem.IsPossible`.
- Unidades: energía en kW (potencia) y kWh (guardada); lo demás, por minuto real. Para escribirlas, `Text.Amount`, `Text.Rate` y `Text.Flow`.

## Trampas conocidas

- Godot termina con código 0 aunque falle: hay que buscar `ERROR` en su salida (lo hace `verify.ps1`).
- En `game/`, los datos se leen con `FileAccess` de Godot (`res://` no existe en disco al exportar). `System.IO` solo para las partidas.
- `python` y `python3` se cuelgan en este PC: usar `node` para scripts.
- Los `.ps1` con acentos se guardan en UTF-8 con BOM.
